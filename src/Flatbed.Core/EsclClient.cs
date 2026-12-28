using System.Net;
using System.Text;
using System.Xml.Linq;

namespace Flatbed.Core;

public sealed record PaperSize(string Name, double WidthInches, double HeightInches)
{
    public static readonly PaperSize Letter = new("Letter (8.5 × 11 in)", 8.5, 11);
    public static readonly PaperSize A4 = new("A4 (210 × 297 mm)", 210 / 25.4, 297 / 25.4);
    public static readonly PaperSize FullGlass = new("Whole glass", 100, 100);
    public static readonly IReadOnlyList<PaperSize> All = [Letter, A4, FullGlass];
    public override string ToString() => Name;
}

public sealed record ScanOptions(PaperSize Paper, int Resolution, bool Color);

/// <summary>A failure with a message that can be shown to the user as it is.</summary>
public sealed class ScannerException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Scans over the network with eSCL, the HTTP protocol behind AirPrint scanning.</summary>
public sealed class EsclClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly Uri _base;

    /// <summary>Wait between tries while the scanner is busy or still warming up.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);
    public int MaxRetries { get; init; } = 60;

    public EsclClient(Uri baseUri)
    {
        _base = baseUri.AbsoluteUri.EndsWith('/') ? baseUri : new Uri(baseUri.AbsoluteUri + "/");
        var handler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(5) };
        if (_base.Scheme == Uri.UriSchemeHttps)
        {
            // Printers use certificates they signed themselves, so there is no authority to check against.
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        }
        // A 600 dpi page can take minutes to arrive.
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(5) };
    }

    /// <summary>Accepts what a person might type: an IP address, a host name or a full address.</summary>
    public static Uri ParseAddress(string text)
    {
        text = text.Trim();
        if (!text.Contains("://")) text = "http://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https") || uri.Host == "")
            throw new ScannerException("That doesn't look like a printer address. Try something like 192.168.1.50.");
        return uri.AbsolutePath == "/" ? new Uri(uri, "/eSCL/") : uri;
    }

    public async Task<ScannerCapabilities> GetCapabilitiesAsync(CancellationToken cancel = default)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Get, new Uri(_base, "ScannerCapabilities"), null, cancel, TimeSpan.FromSeconds(15));
        if (!response.IsSuccessStatusCode)
            throw new ScannerException($"The device answered, but not as a scanner (HTTP {(int)response.StatusCode}).");
        try
        {
            return ScannerCapabilities.Parse(await response.Content.ReadAsStringAsync(cancel));
        }
        catch (Exception e) when (e is System.Xml.XmlException or InvalidDataException)
        {
            throw new ScannerException("The device answered, but not as a flatbed scanner.", e);
        }
    }

    public async Task<ScannedPage> ScanAsync(ScannerCapabilities caps, ScanOptions options, CancellationToken cancel = default)
    {
        int width = Math.Min((int)Math.Round(options.Paper.WidthInches * 300), caps.MaxWidth);
        int height = Math.Min((int)Math.Round(options.Paper.HeightInches * 300), caps.MaxHeight);
        string settings = BuildSettings(caps, options, width, height);

        Uri job = await CreateJobAsync(settings, cancel);
        try
        {
            byte[] jpeg = await DownloadPageAsync(job, cancel);
            JpegInfo info;
            try { info = Jpeg.ReadInfo(jpeg); }
            catch (InvalidDataException e) { throw new ScannerException(e.Message, e); }

            // Trust the pixels for the page size, unless the scanner ignored the requested resolution.
            double w = (double)info.Width / options.Resolution, h = (double)info.Height / options.Resolution;
            if (Math.Abs(w - width / 300.0) > 0.25)
            {
                w = width / 300.0;
                h = w * info.Height / info.Width;
            }
            return new ScannedPage(jpeg, w, h);
        }
        finally
        {
            // Without this, some scanners stay busy until the job times out.
            await DeleteJobAsync(job);
        }
    }

    private static string BuildSettings(ScannerCapabilities caps, ScanOptions options, int width, int height)
    {
        XNamespace scan = "http://schemas.hp.com/imaging/escl/2011/05/03";
        XNamespace pwg = "http://www.pwg.org/schemas/2010/12/sm";
        string wanted = options.Color ? "RGB24" : "Grayscale8";
        string mode = caps.ColorModes.Count == 0 || caps.ColorModes.Contains(wanted) ? wanted : "RGB24";
        var root = new XElement(scan + "ScanSettings",
            new XAttribute(XNamespace.Xmlns + "scan", scan),
            new XAttribute(XNamespace.Xmlns + "pwg", pwg),
            new XElement(pwg + "Version", caps.Version),
            new XElement(pwg + "ScanRegions",
                new XElement(pwg + "ScanRegion",
                    new XElement(pwg + "ContentRegionUnits", "escl:ThreeHundredthsOfInches"),
                    new XElement(pwg + "XOffset", 0),
                    new XElement(pwg + "YOffset", 0),
                    new XElement(pwg + "Width", width),
                    new XElement(pwg + "Height", height))),
            new XElement(pwg + "InputSource", "Platen"),
            new XElement(scan + "ColorMode", mode),
            new XElement(pwg + "DocumentFormat", "image/jpeg"),
            new XElement(scan + "XResolution", options.Resolution),
            new XElement(scan + "YResolution", options.Resolution));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + root.ToString(SaveOptions.DisableFormatting);
    }

    private async Task<Uri> CreateJobAsync(string settings, CancellationToken cancel)
    {
        using HttpResponseMessage response = await SendWhenReadyAsync(HttpMethod.Post, new Uri(_base, "ScanJobs"), settings, cancel);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new ScannerException(response.StatusCode switch
            {
                HttpStatusCode.ServiceUnavailable => "The scanner is still busy. Check its screen, then try again.",
                HttpStatusCode.Conflict => "The scanner rejected these settings. Try another resolution or paper size.",
                _ => $"The scanner refused to start (HTTP {(int)response.StatusCode}).",
            });
        }
        string? location = response.Headers.TryGetValues("Location", out var values) ? values.FirstOrDefault() : null;
        if (string.IsNullOrWhiteSpace(location))
            throw new ScannerException("The scanner accepted the scan but didn't say where to collect it.");
        // Keep only the path: printers often report a host name that this PC can't resolve.
        string path = new Uri(_base, location).AbsolutePath;
        return new Uri(_base, path.TrimEnd('/') + "/");
    }

    private async Task<byte[]> DownloadPageAsync(Uri job, CancellationToken cancel)
    {
        using HttpResponseMessage response = await SendWhenReadyAsync(HttpMethod.Get, new Uri(job, "NextDocument"), null, cancel);
        if (!response.IsSuccessStatusCode)
        {
            throw new ScannerException(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone
                ? "The scanner stopped before sending the page. Check its screen for a message."
                : $"The scanner couldn't deliver the page (HTTP {(int)response.StatusCode}).");
        }
        try
        {
            return await response.Content.ReadAsByteArrayAsync(cancel);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw new ScannerException("The connection dropped in the middle of the scan. Please scan this page again.", e);
        }
    }

    private async Task DeleteJobAsync(Uri job)
    {
        try
        {
            using HttpResponseMessage _ = await SendAsync(HttpMethod.Delete, new Uri(job.AbsoluteUri.TrimEnd('/')), null, CancellationToken.None, TimeSpan.FromSeconds(5));
        }
        catch (ScannerException)
        {
            // Best effort: the scanner may already have closed a finished job.
        }
    }

    /// <summary>Asks again while the scanner answers that it is busy, and returns its last answer.</summary>
    private async Task<HttpResponseMessage> SendWhenReadyAsync(HttpMethod method, Uri uri, string? xml, CancellationToken cancel)
    {
        for (int attempt = 0; ; attempt++)
        {
            HttpResponseMessage response = await SendAsync(method, uri, xml, cancel);
            if (response.StatusCode != HttpStatusCode.ServiceUnavailable || attempt >= MaxRetries) return response;
            response.Dispose();
            await Task.Delay(RetryDelay, cancel);
        }
    }

    /// <param name="cancel">The person's own cancel, which is passed on as a cancellation.</param>
    /// <param name="limit">A time limit; when it ends the call, that is a failure.</param>
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, Uri uri, string? xml, CancellationToken cancel, TimeSpan? limit = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (xml != null) request.Content = new StringContent(xml, Encoding.UTF8, "text/xml");
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        if (limit != null) limited.CancelAfter(limit.Value);
        try
        {
            return await _http.SendAsync(request, limited.Token);
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            throw new ScannerException("Can't reach the scanner. Check that it's switched on and on the same network as this PC.", e);
        }
    }

    public void Dispose() => _http.Dispose();
}
