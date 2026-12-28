using System.ComponentModel;
using Avalonia.Media.Imaging;
using Flatbed.Core;

namespace Flatbed.App;

/// <summary>A scanned page as shown in the page list.</summary>
public sealed class PageItem(ScannedPage page) : INotifyPropertyChanged, IDisposable
{
    private ScannedPage _page = page;
    private int _number;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Bitmap Thumbnail { get; } = Decode(page, 240);

    public ScannedPage Page
    {
        get => _page;
        set { _page = value; Changed(nameof(Rotation)); }
    }

    public double Rotation => _page.Rotation;

    public int Number
    {
        get => _number;
        set { _number = value; Changed(nameof(Label)); }
    }

    public string Label => $"Page {_number}";

    public static Bitmap Decode(ScannedPage page, int width)
    {
        using var stream = new MemoryStream(page.JpegData);
        return Bitmap.DecodeToWidth(stream, width);
    }

    public void Dispose() => Thumbnail.Dispose();

    private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
