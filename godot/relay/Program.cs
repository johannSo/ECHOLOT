using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Echolot.Core.Crew.Net;

// The relay for playing together over the internet, behind a reverse proxy that ends https (README.md).
// It writes what it was started with and why it could not start, and nothing else: no names, no codes, no addresses of players.

if (args is ["--health"]) return await Healthy() ? 0 : 1;

static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

static int Fail(string text)
{
    Console.Error.WriteLine(text);
    return 1;
}

if (Env("PUBLIC_URL") is not { } url) return Fail("PUBLIC_URL is missing: the address players use, for example https://relay.example.com");
if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme is not ("https" or "http") || address.AbsolutePath != "/")
{
    return Fail($"PUBLIC_URL must be a full address without a path, for example https://relay.example.com, not: {url}");
}
if (!int.TryParse(Env("PORT") ?? "8080", out var port) || port is < 1 or > 65535) return Fail("PORT must be a number from 1 to 65535.");
if (!IPAddress.TryParse(Env("LISTEN") ?? "127.0.0.1", out var ip)) return Fail("LISTEN must be an address of this computer, for example 127.0.0.1 or 0.0.0.0.");
var proxies = new List<IPNetwork>();
foreach (var text in (Env("TRUSTED_PROXY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
{
    if (IPNetwork.TryParse(text, out var net)) proxies.Add(net);
    else if (IPAddress.TryParse(text, out var one)) proxies.Add(new IPNetwork(one, one.AddressFamily == AddressFamily.InterNetwork ? 32 : 128));
    else return Fail($"TRUSTED_PROXY must be addresses or networks, separated by commas, for example 172.18.0.0/16, not: {text}");
}

Relay relay;
try
{
    relay = Relay.Start(RelayOptions.Server(new IPEndPoint(ip, port), address, proxies));
}
catch (SocketException e)
{
    return Fail($"Cannot listen on {ip}:{port}: {e.Message}");
}

Console.WriteLine($"Relay for {address.GetLeftPart(UriPartial.Authority)} listens on {ip}:{port}.");
if (proxies.Count == 0) Console.WriteLine("TRUSTED_PROXY is not set: all players behind a proxy count as one computer, so at most 8 can play. See README.md.");
var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
void Stop(PosixSignalContext c)
{
    c.Cancel = true;
    stopped.TrySetResult();
}
using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop))
using (PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop))
using (relay)
{
    await stopped.Task;
}
return 0;

// Health check of the container, without curl in the image.
static async Task<bool> Healthy()
{
    // "Everywhere" is no address one could ask.
    var ip = IPAddress.TryParse(Env("LISTEN"), out var l) ? l : IPAddress.Loopback;
    if (ip.Equals(IPAddress.Any)) ip = IPAddress.Loopback;
    if (ip.Equals(IPAddress.IPv6Any)) ip = IPAddress.IPv6Loopback;
    var host = ip.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{ip}]" : ip.ToString();
    try
    {
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(3) };
        using var answer = await http.GetAsync($"http://{host}:{Env("PORT") ?? "8080"}/healthz");
        return answer.IsSuccessStatusCode;
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
    {
        return false;
    }
}
