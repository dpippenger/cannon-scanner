using FakeScanner;

if (args.Length != 3)
{
    Console.WriteLine("Usage: FakeScanner <port> <color.jpg> <gray.jpg>");
    return 1;
}
using var server = new FakeEsclServer(File.ReadAllBytes(args[1]), File.ReadAllBytes(args[2]), int.Parse(args[0])) { ScanTime = TimeSpan.FromSeconds(2) };
Console.WriteLine($"Simulated scanner at {server.Address}. Press Ctrl+C to stop.");
await Task.Delay(Timeout.Infinite);
return 0;
