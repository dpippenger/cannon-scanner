using System.Net;
using System.Net.Sockets;
using System.Text;
using FakeScanner;
using Flatbed.Core;

namespace Flatbed.Tests;

public sealed class ScanTests : IDisposable
{
    private static readonly byte[] Color = File.ReadAllBytes("fixtures/color.jpg");
    private static readonly byte[] Gray = File.ReadAllBytes("fixtures/gray.jpg");
    private readonly FakeEsclServer _server = new(Color, Gray, FreePort());
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("flatbed-tests-");
    private readonly EsclClient _client;

    public ScanTests() => _client = new EsclClient(_server.Address) { RetryDelay = TimeSpan.FromMilliseconds(5), MaxRetries = 5 };

    public void Dispose() { _client.Dispose(); _server.Dispose(); _temp.Delete(recursive: true); }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private async Task<ScannedPage> Scan(PaperSize paper, int dpi, bool color, CancellationToken cancel = default) =>
        await _client.ScanAsync(await _client.GetCapabilitiesAsync(), new ScanOptions(paper, dpi, color), cancel);

    private string Setting(string name) => _server.Requests.Last().Descendants().First(e => e.Name.LocalName == name).Value;

    [Fact]
    public async Task ReadsCapabilities()
    {
        ScannerCapabilities caps = await _client.GetCapabilitiesAsync();
        Assert.Equal("Simulated flatbed", caps.Model);
        Assert.Equal([150, 300, 600], caps.Resolutions);
        Assert.Equal((2550, 3508), (caps.MaxWidth, caps.MaxHeight));
    }

    [Fact]
    public void ReadsRealTs6000Capabilities()
    {
        ScannerCapabilities caps = ScannerCapabilities.Parse(File.ReadAllText("fixtures/ts6000-capabilities.xml"));
        Assert.Equal(("TS6000 series", "2.62", 2550, 3508), (caps.Model, caps.Version, caps.MaxWidth, caps.MaxHeight));
        Assert.Equal([75, 100, 150, 200, 300, 600, 1200], caps.Resolutions);
        Assert.Equal(["Grayscale8", "RGB24"], caps.ColorModes);
    }

    [Fact]
    public async Task ScansColorPageAndReleasesTheJob()
    {
        ScannedPage page = await Scan(PaperSize.Letter, 300, color: true);
        Assert.Equal(Color, page.JpegData);
        Assert.Equal((8.5, 11.0), (page.WidthInches, page.HeightInches));
        Assert.Equal(("2550", "3300", "RGB24", "Platen"), (Setting("Width"), Setting("Height"), Setting("ColorMode"), Setting("InputSource")));
        Assert.Equal(["/eSCL/ScanJobs/1"], _server.DeletedJobs);
    }

    [Fact]
    public async Task ScansGrayAndLimitsAreaToTheGlass()
    {
        await Scan(PaperSize.FullGlass, 150, color: false);
        Assert.Equal(("2550", "3508", "Grayscale8", "150"), (Setting("Width"), Setting("Height"), Setting("ColorMode"), Setting("XResolution")));
    }

    [Fact]
    public async Task KeepsRealPageSizeWhenScannerIgnoresResolution()
    {
        ScannedPage page = await Scan(PaperSize.Letter, 600, color: true); // the simulator always sends 300 dpi
        Assert.Equal((8.5, 11.0), (page.WidthInches, page.HeightInches));
    }

    [Fact]
    public async Task StaysWithTheScannerWhenTheJobPathLooksLikeAHostName()
    {
        _server.JobsLocation = "http://PRINTER-ABC.local//elsewhere.invalid/eSCL/ScanJobs";
        Assert.Equal(Color, (await Scan(PaperSize.Letter, 300, true)).JpegData);
        Assert.Single(_server.DeletedJobs);
    }

    [Fact]
    public async Task WaitsWhileBusy()
    {
        _server.BusyRepliesOnCreate = 2;
        _server.BusyRepliesOnDownload = 3;
        Assert.Equal(Color, (await Scan(PaperSize.Letter, 300, true)).JpegData);
    }

    [Fact]
    public async Task GivesUpWhenAlwaysBusy()
    {
        _server.BusyRepliesOnCreate = 100;
        Assert.Contains("busy", (await Assert.ThrowsAsync<ScannerException>(() => Scan(PaperSize.Letter, 300, true))).Message);
    }

    [Fact]
    public async Task ReportsRejectedSettings()
    {
        _server.CreateFailure = HttpStatusCode.Conflict;
        Assert.Contains("rejected", (await Assert.ThrowsAsync<ScannerException>(() => Scan(PaperSize.Letter, 300, true))).Message);
    }

    [Fact]
    public async Task ReportsLostPageAndStillReleasesTheJob()
    {
        _server.LosePage = true;
        await Assert.ThrowsAsync<ScannerException>(() => Scan(PaperSize.Letter, 300, true));
        Assert.Single(_server.DeletedJobs);
    }

    [Fact]
    public async Task CancelReleasesTheJob()
    {
        _server.ScanTime = TimeSpan.FromSeconds(5);
        using var cancel = new CancellationTokenSource();
        Task<ScannedPage> scan = Scan(PaperSize.Letter, 300, true, cancel.Token);
        await _server.PageRequested.Task;
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan);
        Assert.Single(_server.DeletedJobs);
    }

    [Fact]
    public async Task ReportsUnreachableScanner()
    {
        using var client = new EsclClient(new Uri($"http://127.0.0.1:{FreePort()}/eSCL/"));
        Assert.Contains("Can't reach", (await Assert.ThrowsAsync<ScannerException>(() => client.GetCapabilitiesAsync())).Message);
    }

    [Theory]
    [InlineData("192.168.1.50", "http://192.168.1.50/eSCL/")]
    [InlineData(" https://printer.local ", "https://printer.local/eSCL/")]
    [InlineData("10.0.0.2:8080/eSCL/", "http://10.0.0.2:8080/eSCL/")]
    public void ParsesTypedAddress(string typed, string expected) => Assert.Equal(expected, EsclClient.ParseAddress(typed).AbsoluteUri);

    [Theory]
    [InlineData("")]
    [InlineData("not an address")]
    public void RejectsBadAddress(string typed) => Assert.Throws<ScannerException>(() => EsclClient.ParseAddress(typed));

    [Fact]
    public void WritesMultiPagePdf()
    {
        string path = Path.Combine(_temp.FullName, "test.pdf");
        PdfWriter.Save(path, [new(Color, 8.5, 11), new ScannedPage(Gray, 8.5, 11).Rotate(-90)]);
        byte[] pdf = File.ReadAllBytes(path);
        string text = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Count 2", text);
        Assert.Contains("/Rotate 270", text);
        Assert.Contains("/DeviceGray", text);
        Assert.True(pdf.AsSpan().IndexOf(Color) > 0, "the scan should be embedded unchanged");
        int xref = int.Parse(text.Split("startxref\n")[1].Split('\n')[0]);
        Assert.Equal("xref", text.Substring(xref, 4));
    }

    [Fact]
    public void FailedSaveKeepsTheExistingFile()
    {
        string path = Path.Combine(_temp.FullName, "keep.pdf");
        File.WriteAllText(path, "original");
        Assert.Throws<InvalidDataException>(() => PdfWriter.Save(path, [new([1, 2, 3, 4], 1, 1)]));
        Assert.Equal("original", File.ReadAllText(path));
    }

    [Fact]
    public void ParsesMdnsReplyWithCompressedNames()
    {
        var p = new List<byte> { 0, 0, 0x84, 0, 0, 0, 0, 2, 0, 0, 0, 0 };
        void Label(string s) { p.Add((byte)s.Length); p.AddRange(Encoding.UTF8.GetBytes(s)); }
        Label("Canon TS6000 series"); Label("_uscan"); Label("_tcp"); Label("local"); p.Add(0);
        p.AddRange([0, 33, 0, 1, 0, 0, 0, 120, 0, 8, 0, 0, 0, 0, 0, 80, 0xC0, 12]);
        byte[] text = [.. "\u0007rs=eSCL\u0010ty=Canon TS6000 "u8];
        p.AddRange([0xC0, 12, 0, 16, 0, 1, 0, 0, 0, 120, 0, (byte)text.Length]);
        p.AddRange(text);

        var records = new MdnsRecords();
        records.Add([1, 2, 3], IPAddress.Loopback);
        records.Add(p.ToArray(), IPAddress.Parse("10.0.0.9"));
        FoundScanner found = Assert.Single(records.Scanners());
        Assert.Equal(("Canon TS6000 ", "http://10.0.0.9/eSCL/"), (found.Name, found.Address.AbsoluteUri));
    }
}
