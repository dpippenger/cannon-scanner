using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Flatbed.Core;

public sealed record FoundScanner(string Name, Uri Address)
{
    public override string ToString() => $"{Name} ({Address.Host})";
}

/// <summary>Finds eSCL scanners on the local network with mDNS (Bonjour).</summary>
public static class ScannerDiscovery
{
    private static readonly IPEndPoint Multicast = new(IPAddress.Parse("224.0.0.251"), 5353);
    private static readonly string[] Services = ["_uscan._tcp.local", "_uscans._tcp.local"];

    public static async Task<IReadOnlyList<FoundScanner>> FindAsync(TimeSpan duration, CancellationToken cancel = default)
    {
        IPAddress[] interfaces;
        try
        {
            interfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                .ToArray();
        }
        catch (NetworkInformationException)
        {
            // Windows can fail here while an adapter is connecting or being removed. Searching again works.
            return [];
        }

        // Asking on every interface matters on PCs with virtual adapters, such as WSL or a VPN.
        IReadOnlyList<FoundScanner>[] results = await Task.WhenAll(interfaces.Select(a => QueryAsync(a, duration, cancel)));
        // When a scanner offers both HTTP and HTTPS, HTTP is used.
        return results.SelectMany(r => r).OrderBy(s => s.Address.Scheme == Uri.UriSchemeHttps).DistinctBy(s => s.Address.Host).ToArray();
    }

    private static async Task<IReadOnlyList<FoundScanner>> QueryAsync(IPAddress local, TimeSpan duration, CancellationToken cancel)
    {
        var records = new MdnsRecords();
        try
        {
            using var socket = new UdpClient(new IPEndPoint(local, 0));
            byte[] query = BuildQuery();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(duration);
            await socket.SendAsync(query, Multicast, limit.Token);
            Task resend = ResendAsync(socket, query, limit.Token);
            try
            {
                while (true)
                {
                    UdpReceiveResult reply = await socket.ReceiveAsync(limit.Token);
                    records.Add(reply.Buffer, reply.RemoteEndPoint.Address);
                }
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { }
            await resend;
        }
        catch (SocketException)
        {
            // This interface can't do multicast; the others still might.
        }
        return records.Scanners();
    }

    private static async Task ResendAsync(UdpClient socket, byte[] query, CancellationToken cancel)
    {
        try
        {
            // UDP can lose the first question, especially over Wi-Fi.
            await Task.Delay(700, cancel);
            await socket.SendAsync(query, Multicast, cancel);
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException) { }
    }

    private static byte[] BuildQuery()
    {
        var bytes = new List<byte> { 0, 0, 0, 0, 0, (byte)Services.Length, 0, 0, 0, 0, 0, 0 };
        foreach (string name in Services)
        {
            foreach (string label in name.Split('.'))
            {
                bytes.Add((byte)label.Length);
                bytes.AddRange(Encoding.ASCII.GetBytes(label));
            }
            // PTR record; the top class bit asks for a reply straight to us.
            bytes.AddRange([0, 0, 12, 0x80, 1]);
        }
        return bytes.ToArray();
    }
}

/// <summary>Collects the parts of mDNS replies that describe scanners.</summary>
internal sealed class MdnsRecords
{
    private readonly Dictionary<string, (int Port, IPAddress Sender)> _services = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, string>> _texts = new(StringComparer.OrdinalIgnoreCase);

    public void Add(byte[] packet, IPAddress sender)
    {
        try { Parse(packet, sender); }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException)
        {
            // Another device sent a malformed packet; ignore it.
        }
    }

    public IReadOnlyList<FoundScanner> Scanners()
    {
        var found = new List<FoundScanner>();
        foreach ((string instance, (int port, IPAddress sender)) in _services)
        {
            int split = instance.IndexOf("._uscan", StringComparison.OrdinalIgnoreCase);
            if (split <= 0) continue;
            bool secure = instance.Contains("._uscans.", StringComparison.OrdinalIgnoreCase);
            _texts.TryGetValue(instance, out Dictionary<string, string>? text);
            string path = text?.GetValueOrDefault("rs")?.Trim('/') is { Length: > 0 } rs ? rs : "eSCL";
            string name = text?.GetValueOrDefault("ty") is { Length: > 0 } ty ? ty : instance[..split];
            found.Add(new FoundScanner(name, new Uri($"{(secure ? "https" : "http")}://{sender}:{port}/{path}/")));
        }
        return found;
    }

    private void Parse(byte[] p, IPAddress sender)
    {
        int U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(at));
        if (p.Length < 12) return;
        int position = 12;
        for (int i = U16(4); i > 0; i--) { ReadName(p, ref position); position += 4; }

        int count = U16(6) + U16(8) + U16(10);
        for (int i = 0; i < count; i++)
        {
            string name = ReadName(p, ref position);
            int type = U16(position), length = U16(position + 8), data = position + 10;
            position = data + length;
            if (type == 33) _services[name] = (U16(data + 4), sender);
            else if (type == 16) _texts[name] = ReadText(p.AsSpan(data, length));
        }
    }

    private static Dictionary<string, string> ReadText(ReadOnlySpan<byte> data)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (data.Length > 0)
        {
            string entry = Encoding.UTF8.GetString(data.Slice(1, data[0]));
            data = data[(1 + data[0])..];
            int equals = entry.IndexOf('=');
            if (equals > 0) values.TryAdd(entry[..equals], entry[(equals + 1)..]);
        }
        return values;
    }

    private static string ReadName(byte[] p, ref int position)
    {
        var labels = new List<string>();
        int at = position;
        bool jumped = false;
        for (int steps = 0; steps < 128; steps++)
        {
            int length = p[at];
            if (length == 0)
            {
                if (!jumped) position = at + 1;
                return string.Join('.', labels);
            }
            if ((length & 0xC0) == 0xC0)
            {
                int target = (length & 0x3F) << 8 | p[at + 1];
                if (!jumped) position = at + 2;
                jumped = true;
                at = target;
                continue;
            }
            labels.Add(Encoding.UTF8.GetString(p, at + 1, length));
            at += 1 + length;
        }
        throw new InvalidDataException("Name is too long.");
    }
}
