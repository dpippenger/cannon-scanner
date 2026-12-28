using System.Net;
using System.Text;
using System.Xml.Linq;

namespace FakeScanner;

/// <summary>A stand-in for a network flatbed, so the app can be tested without the printer.</summary>
public sealed class FakeEsclServer : IDisposable
{
    public const string CapabilitiesXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <scan:ScannerCapabilities xmlns:scan="http://schemas.hp.com/imaging/escl/2011/05/03" xmlns:pwg="http://www.pwg.org/schemas/2010/12/sm">
          <pwg:Version>2.5</pwg:Version>
          <pwg:MakeAndModel>Simulated flatbed</pwg:MakeAndModel>
          <scan:Platen><scan:PlatenInputCaps>
            <scan:MinWidth>16</scan:MinWidth><scan:MaxWidth>2550</scan:MaxWidth>
            <scan:MinHeight>16</scan:MinHeight><scan:MaxHeight>3508</scan:MaxHeight>
            <scan:SettingProfiles><scan:SettingProfile>
              <scan:ColorModes><scan:ColorMode>Grayscale8</scan:ColorMode><scan:ColorMode>RGB24</scan:ColorMode></scan:ColorModes>
              <scan:SupportedResolutions><scan:DiscreteResolutions>
                <scan:DiscreteResolution><scan:XResolution>150</scan:XResolution><scan:YResolution>150</scan:YResolution></scan:DiscreteResolution>
                <scan:DiscreteResolution><scan:XResolution>300</scan:XResolution><scan:YResolution>300</scan:YResolution></scan:DiscreteResolution>
                <scan:DiscreteResolution><scan:XResolution>600</scan:XResolution><scan:YResolution>600</scan:YResolution></scan:DiscreteResolution>
              </scan:DiscreteResolutions></scan:SupportedResolutions>
            </scan:SettingProfile></scan:SettingProfiles>
          </scan:PlatenInputCaps></scan:Platen>
        </scan:ScannerCapabilities>
        """;

    private readonly HttpListener _listener = new();
    private readonly byte[] _color, _gray;
    private byte[] _next = [];
    private int _jobs;

    public Uri Address { get; }
    public List<XElement> Requests { get; } = [];
    public List<string> DeletedJobs { get; } = [];
    public int BusyRepliesOnCreate { get; set; }
    public int BusyRepliesOnDownload { get; set; }
    public HttpStatusCode? CreateFailure { get; set; }
    public bool LosePage { get; set; }
    public TimeSpan ScanTime { get; set; }
    /// <summary>Real printers often report a host name that the PC can't resolve.</summary>
    public string JobsLocation { get; set; } = "http://PRINTER-ABC.local/eSCL/ScanJobs";
    /// <summary>Completes when a page is first asked for.</summary>
    public TaskCompletionSource PageRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakeEsclServer(byte[] color, byte[] gray, int port)
    {
        (_color, _gray) = (color, gray);
        Address = new Uri($"http://127.0.0.1:{port}/eSCL/");
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = ServeAsync();
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            _ = Task.Run(async () =>
            {
                try { await HandleAsync(context); }
                catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException) { }
            });
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        string path = context.Request.Url!.AbsolutePath;
        string method = context.Request.HttpMethod;
        HttpListenerResponse response = context.Response;
        byte[] body = [];
        response.StatusCode = 404;

        if (method == "GET" && path == "/eSCL/ScannerCapabilities")
        {
            response.StatusCode = 200;
            body = Encoding.UTF8.GetBytes(CapabilitiesXml);
        }
        else if (method == "POST" && path == "/eSCL/ScanJobs")
        {
            XElement settings = XElement.Load(context.Request.InputStream);
            if (CreateFailure is { } failure) response.StatusCode = (int)failure;
            else if (BusyRepliesOnCreate > 0) { BusyRepliesOnCreate--; response.StatusCode = 503; }
            else
            {
                Requests.Add(settings);
                _next = settings.Elements().First(e => e.Name.LocalName == "ColorMode").Value == "RGB24" ? _color : _gray;
                response.StatusCode = 201;
                response.Headers["Location"] = $"{JobsLocation}/{++_jobs}";
            }
        }
        else if (method == "GET" && path.EndsWith("/NextDocument") && !LosePage)
        {
            if (BusyRepliesOnDownload > 0) { BusyRepliesOnDownload--; response.StatusCode = 503; }
            else
            {
                PageRequested.TrySetResult();
                await Task.Delay(ScanTime);
                response.StatusCode = 200;
                response.ContentType = "image/jpeg";
                body = _next;
            }
        }
        else if (method == "DELETE")
        {
            DeletedJobs.Add(path);
            response.StatusCode = 200;
        }

        response.ContentLength64 = body.Length;
        await response.OutputStream.WriteAsync(body);
        response.Close();
    }

    public void Dispose() => _listener.Close();
}
