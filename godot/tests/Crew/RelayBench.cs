using System.Net;
using System.Net.Sockets;
using Echolot.Core.Crew.Net;
using static Echolot.Tests.Crew.RawPeer;

namespace Echolot.Tests.Crew;

/// <summary>Relays and raw connections of one test; everything is closed at its end.</summary>
public abstract class RelayBench : IDisposable
{
    protected const string Room = "crew-ab3cd";
    protected const string Site = "relay.example.com";

    /// <summary>Own address in the network, if this computer has one: from there one counts as somebody else.</summary>
    protected static readonly IPAddress? Own = Nets.OwnAddresses() is [var first, ..] ? first.Ip : null;

    protected readonly List<RawPeer> _peers = [];
    private readonly List<Relay> _relays = [];

    public void Dispose()
    {
        foreach (var p in _peers) p.Dispose();
        foreach (var r in _relays) r.Dispose();
    }

    /// <summary>Closes it at the end of the test.</summary>
    protected Relay Keep(Relay r)
    {
        _relays.Add(r);
        return r;
    }

    protected Relay AtHome()
    {
        // The same free port on both addresses.
        while (true)
        {
            var port = FreePort();
            var r = Relay.Start(new RelayOptions { Listen = Own is null ? [new(IPAddress.Loopback, port)] : [new(IPAddress.Loopback, port), new(Own, port)] });
            if (r.PortTaken)
            {
                r.Dispose();
                continue;
            }
            _relays.Add(r);
            return r;
        }
    }

    protected Relay OnServer(int misses = 10, string proxy = "127.0.0.0/8")
    {
        var r = Relay.Start(RelayOptions.Server(new(IPAddress.Loopback, 0), new Uri($"https://{Site}"), [IPNetwork.Parse(proxy)]) with { EmptyJoinsPerMinute = misses });
        _relays.Add(r);
        return r;
    }

    /// <summary>
    /// A port that is free now and stays so: not from the range from which the system serves connections, or a test running at the same time
    /// could get it while the relay of this one is down.
    /// </summary>
    protected static int FreePort()
    {
        while (true)
        {
            var port = Random.Shared.Next(20000, 30000);
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                s.Bind(new IPEndPoint(IPAddress.Loopback, port));
                return port;
            }
            catch (SocketException)
            {
                // Taken: another one.
            }
        }
    }

    protected static Dictionary<string, string?> Via(string from, string host = Site, string origin = $"https://{Site}") => new()
    {
        ["Host"] = host, ["Origin"] = origin, ["X-Forwarded-For"] = from,
    };

    protected async Task<RawPeer> Dial(IPEndPoint at, Dictionary<string, string?>? headers = null, string path = "/__crew")
    {
        var p = await RawPeer.Dial(at, headers, path);
        _peers.Add(p);
        return p;
    }

    protected async Task<RawPeer> Join(IPEndPoint at, string room = Room, string? key = null, Dictionary<string, string?>? headers = null, bool deaf = false)
    {
        var p = await RawPeer.Join(at, room, key, headers, deaf);
        _peers.Add(p);
        return p;
    }

    /// <summary>After every attack: the relay lives, and the others notice nothing.</summary>
    protected async Task Alive(IPEndPoint at)
    {
        var a = await Join(at, "crew-a2ive");
        var b = await Join(at, "crew-a2ive");
        a.Send("""{"p":{"x":1}}""");
        await Until(() => (int?)b.Of(a)?["x"] == 1, "exchange after the attack");
        a.Dispose();
        b.Dispose();
    }

    protected static string P(string state) => "{\"p\":" + state + "}";

    protected static string Large(int bytes) => P($$"""{"x":"{{new string('y', bytes - 14)}}"}""");
}
