using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Flatbed.Core;

namespace Flatbed.App;

public sealed partial class MainWindow : Window
{
    private sealed record Quality(int Dpi)
    {
        public override string ToString() => Dpi switch
        {
            <= 150 => $"{Dpi} dpi (small file)",
            300 => "300 dpi (documents)",
            600 => "600 dpi (fine detail, slow)",
            _ => $"{Dpi} dpi",
        };
    }

    private readonly Settings _settings = Settings.Load();
    private readonly ObservableCollection<PageItem> _pages = [];
    private readonly ObservableCollection<FoundScanner> _scanners = [];
    private EsclClient? _client;
    private ScannerCapabilities? _caps;
    private CancellationTokenSource? _scan;
    private bool _working, _unsaved, _closeAfterScan;

    public MainWindow()
    {
        InitializeComponent();
        PageList.ItemsSource = _pages;
        ScannerBox.ItemsSource = _scanners;
        PaperBox.ItemsSource = PaperSize.All;
        PaperBox.SelectedIndex = Math.Clamp(_settings.Paper, 0, PaperSize.All.Count - 1);
        ColorBox.SelectedIndex = _settings.Color ? 0 : 1;
        ShowResolutions([_settings.Resolution]); // until a scanner says what it offers
        _pages.CollectionChanged += (_, _) => { for (int i = 0; i < _pages.Count; i++) _pages[i].Number = i + 1; _unsaved = _pages.Count > 0; Refresh(); };
        Opened += async (_, _) => await StartAsync();
        Closing += OnClosing;
        Refresh();
    }

    // ---- Finding the scanner ----

    private async Task StartAsync()
    {
        if (_settings.ScannerAddress is { } saved && Uri.TryCreate(saved, UriKind.Absolute, out Uri? address) &&
            address.Scheme is "http" or "https" &&
            await ConnectAsync(new FoundScanner(_settings.ScannerName ?? "Scanner", address)))
            return;
        await FindAsync();
    }

    private async Task FindAsync()
    {
        IReadOnlyList<FoundScanner> found;
        SetWorking("Looking for scanners on your network…");
        try { found = await ScannerDiscovery.FindAsync(TimeSpan.FromSeconds(3)); }
        finally { SetWorking(null); }

        if (found.Count == 0)
        {
            Status.Text = "No scanner found. Check that the printer is switched on, or enter its IP address.";
            AddressPanel.IsExpanded = true;
            return;
        }
        foreach (FoundScanner scanner in found)
            if (_scanners.All(s => s.Address != scanner.Address)) _scanners.Add(scanner);
        await ConnectAsync(found[0]);
    }

    private async Task<bool> ConnectAsync(FoundScanner scanner)
    {
        var client = new EsclClient(scanner.Address);
        SetWorking($"Connecting to {scanner.Name}…");
        try
        {
            ScannerCapabilities caps = await client.GetCapabilitiesAsync();
            _client?.Dispose();
            (_client, _caps) = (client, caps);
        }
        catch (ScannerException e)
        {
            client.Dispose();
            SetWorking(null);
            Status.Text = e.Message;
            ScannerBox.SelectedItem = _scanners.FirstOrDefault(s => s.Address.AbsoluteUri == _settings.ScannerAddress && _client != null);
            return false;
        }

        scanner = scanner with { Name = _caps.Model };
        FoundScanner? known = _scanners.FirstOrDefault(s => s.Address == scanner.Address);
        if (known == null) _scanners.Add(known = scanner);
        (_settings.ScannerAddress, _settings.ScannerName) = (scanner.Address.AbsoluteUri, scanner.Name);
        _settings.Save();
        ShowResolutions(_caps.Resolutions);
        ScannerBox.SelectedItem = known; // still marked as working, so this doesn't connect a second time
        SetWorking(null);
        Status.Text = $"Ready to scan with {scanner.Name}.";
        ScanButton.Focus();
        return true;
    }

    private void ShowResolutions(IReadOnlyList<int> all)
    {
        int wanted = (ResolutionBox.SelectedItem as Quality)?.Dpi ?? _settings.Resolution;
        // Above 600 dpi a page is huge and gains nothing for documents.
        Quality[] choices = all.Where(r => r is >= 100 and <= 600).DefaultIfEmpty(all[0]).Select(r => new Quality(r)).ToArray();
        ResolutionBox.ItemsSource = choices;
        ResolutionBox.SelectedItem = choices.MinBy(c => Math.Abs(c.Dpi - wanted));
    }

    private async void OnFind(object? sender, RoutedEventArgs e) => await FindAsync();

    private async void OnScannerChosen(object? sender, SelectionChangedEventArgs e)
    {
        if (!_working && ScannerBox.SelectedItem is FoundScanner scanner && scanner.Address.AbsoluteUri != _settings.ScannerAddress)
            await ConnectAsync(scanner);
    }

    private async void OnConnect(object? sender, RoutedEventArgs e) => await ConnectToTypedAddressAsync();

    private async void OnAddressKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await ConnectToTypedAddressAsync();
    }

    private async Task ConnectToTypedAddressAsync()
    {
        try
        {
            if (await ConnectAsync(new FoundScanner("Scanner", EsclClient.ParseAddress(AddressBox.Text ?? "")))) AddressPanel.IsExpanded = false;
        }
        catch (ScannerException error)
        {
            Status.Text = error.Message;
        }
    }

    // ---- Scanning ----

    private async void OnScan(object? sender, RoutedEventArgs e)
    {
        if (_client == null || _caps == null || _working) return;
        var options = new ScanOptions((PaperSize)PaperBox.SelectedItem!, ((Quality)ResolutionBox.SelectedItem!).Dpi, ColorBox.SelectedIndex == 0);
        (_settings.Paper, _settings.Resolution, _settings.Color) = (PaperBox.SelectedIndex, options.Resolution, options.Color);
        _settings.Save();

        string result;
        using (_scan = new CancellationTokenSource())
        {
            SetWorking($"Scanning page {_pages.Count + 1}…");
            try
            {
                ScannedPage page = await _client.ScanAsync(_caps, options, _scan.Token);
                _scan.Token.ThrowIfCancellationRequested(); // cancelled while the scanner was finishing the job
                PageItem item = await Task.Run(() => new PageItem(page));
                _pages.Add(item);
                PageList.SelectedItem = item;
                PageList.ScrollIntoView(item);
                result = $"Page {_pages.Count} scanned. Place the next page on the glass, or save the PDF.";
            }
            catch (ScannerException error) { result = error.Message; }
            catch (OperationCanceledException) { result = "Scan cancelled."; }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException) { result = "The scanned image couldn't be opened. Please scan this page again."; }
        }
        _scan = null;
        SetWorking(null);
        Status.Text = result;
        ScanButton.Focus();
        if (_closeAfterScan)
        {
            _closeAfterScan = false;
            Close();
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        _scan?.Cancel();
        Status.Text = "Cancelling…";
    }

    // ---- Pages ----

    private void OnPageSelected(object? sender, SelectionChangedEventArgs e) => ShowSelectedPage();

    private void ShowSelectedPage()
    {
        var old = Preview.Source as Bitmap;
        Preview.Source = PageList.SelectedItem is PageItem item ? PageItem.Decode(item.Page, 1200) : null;
        old?.Dispose();
        Refresh();
    }

    private void Rotate(int degrees)
    {
        if (PageList.SelectedItem is not PageItem item) return;
        item.Page = item.Page.Rotate(degrees);
        _unsaved = true;
        Refresh();
    }

    private void Move(int by)
    {
        int from = PageList.SelectedIndex, to = from + by;
        if (from < 0 || to < 0 || to >= _pages.Count) return;
        _pages.Move(from, to);
        PageList.SelectedIndex = to;
    }

    private void OnRotateLeft(object? sender, RoutedEventArgs e) => Rotate(-90);
    private void OnRotateRight(object? sender, RoutedEventArgs e) => Rotate(90);
    private void OnMoveUp(object? sender, RoutedEventArgs e) => Move(-1);
    private void OnMoveDown(object? sender, RoutedEventArgs e) => Move(1);

    private async void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (PageList.SelectedItem is not PageItem item) return;
        if (!await new ConfirmDialog("Delete page", $"Delete page {item.Number}? You would need to scan it again.", "Delete", "Keep").ShowDialog<bool>(this)) return;
        int index = _pages.IndexOf(item);
        _pages.Remove(item);
        item.Dispose();
        PageList.SelectedIndex = Math.Min(index, _pages.Count - 1);
    }

    // ---- Saving ----

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_pages.Count == 0 || _working) return;
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save as PDF",
            SuggestedFileName = $"Scan {DateTime.Now:yyyy-MM-dd HHmm}",
            DefaultExtension = "pdf",
            ShowOverwritePrompt = true,
            SuggestedStartLocation = await StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Documents),
            FileTypeChoices = [new FilePickerFileType("PDF document") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;

        ScannedPage[] pages = _pages.Select(p => p.Page).ToArray();
        string result;
        SetWorking("Saving…");
        try
        {
            await Task.Run(() => PdfWriter.Save(path, pages));
            _unsaved = false;
            result = $"Saved {pages.Length} {(pages.Length == 1 ? "page" : "pages")} to {path}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            result = $"Couldn't save the PDF: {error.Message}";
        }
        SetWorking(null);
        Status.Text = result;
    }

    private async void OnNew(object? sender, RoutedEventArgs e)
    {
        if (!await ConfirmDiscardAsync("Start a new document")) return;
        PageItem[] old = _pages.ToArray();
        _pages.Clear();
        ShowSelectedPage();
        foreach (PageItem item in old) item.Dispose();
        Status.Text = "Place the first page on the glass.";
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_unsaved)
        {
            e.Cancel = true;
            if (!await ConfirmDiscardAsync("Close")) return;
            _unsaved = false;
            Close();
        }
        else if (_scan != null)
        {
            // Stay open until the scan has ended and its job is deleted, or the scanner is left busy.
            e.Cancel = true;
            _closeAfterScan = true;
            _scan.Cancel();
            Status.Text = "Cancelling…";
        }
    }

    private async Task<bool> ConfirmDiscardAsync(string title) =>
        !_unsaved || await new ConfirmDialog(title, "These pages haven't been saved as a PDF. Discard them?", "Discard pages", "Go back").ShowDialog<bool>(this);

    // ---- State ----

    private void SetWorking(string? message)
    {
        _working = message != null;
        if (message != null) Status.Text = message;
        Refresh();
    }

    private void Refresh()
    {
        bool hasPages = _pages.Count > 0;
        var selected = PageList.SelectedItem as PageItem;
        ScanLabel.Text = hasPages ? "Scan next page" : "Scan page";
        ScanButton.IsEnabled = _client != null && !_working;
        // While a scan runs, Cancel takes the Scan button's place.
        ScanButton.IsVisible = _scan == null;
        CancelButton.IsVisible = _scan != null;
        PagesTitle.Text = hasPages ? $"Pages ({_pages.Count})" : "Pages";
        NoPages.IsVisible = !hasPages;
        SaveButton.IsEnabled = NewButton.IsEnabled = hasPages && !_working;
        Options.IsEnabled = PageTools.IsEnabled = !_working;
        Busy.IsVisible = _working;
        EmptyHint.IsVisible = !hasPages;
        PreviewPanel.IsVisible = selected != null;
        PreviewRotation.LayoutTransform = new RotateTransform(selected?.Rotation ?? 0);
        UpButton.IsEnabled = PageList.SelectedIndex > 0;
        DownButton.IsEnabled = selected != null && PageList.SelectedIndex < _pages.Count - 1;
    }
}
