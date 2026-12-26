using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Echolot.Core.Game;

namespace Echolot.Core.Crew.Net;

/// <summary>How to reach the others. Replaces the choice of transport.ts: the port knows a relay on the internet and one at home.</summary>
public abstract record NetWay;

/// <summary>Over the relay on the internet; only the code is needed.</summary>
/// <param name="Address">Address from the settings; empty = <see cref="Nets.BuiltInRelay"/>.</param>
public sealed record Online(string Address = "") : NetWay;

/// <summary>In the own network, without the internet.</summary>
/// <param name="Address">Address of whoever opened the ship; null = this game opens it, and with it a relay of its own.</param>
public sealed record Home(HomeAddress? Address = null) : NetWay;

/// <summary>Address of a game in the own network.</summary>
public sealed partial record HomeAddress(IPAddress Ip, int Port)
{
    [GeneratedRegex(@"^(?:http://)?(\d{1,3}(?:\.\d{1,3}){3}|localhost)(?::(\d{1,5}))?/?(?:#crew=([a-z0-9]{5}))?\z", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern { get; }

    /// <summary>What a person types: 192.168.1.20, 192.168.1.20:4281 or a whole link of the browser version, which carries the code too.</summary>
    public static HomeAddress? Parse(string text, out string? code)
    {
        code = null;
        var m = Pattern.Match(text.Trim());
        if (!m.Success) return null;
        var port = Nets.HomePort;
        if (m.Groups[2].Success && (!int.TryParse(m.Groups[2].Value, out port) || port is < 1 or > 65535)) return null;
        var ip = IPAddress.Loopback;
        if (!m.Groups[1].Value.Equals("localhost", StringComparison.OrdinalIgnoreCase) && !IPAddress.TryParse(m.Groups[1].Value, out ip)) return null;
        if (m.Groups[3].Success) code = m.Groups[3].Value.ToUpperInvariant();
        return new HomeAddress(ip!, port);
    }

    public override string ToString() => Port == Nets.HomePort ? Ip.ToString() : $"{Ip}:{Port}";
}

/// <summary>One own address under which friends can reach this computer.</summary>
/// <param name="Name">Name of the network, for example "Wi-Fi".</param>
public sealed record OwnAddress(string Name, IPAddress Ip);

/// <summary>Port of src/crew/net/transport.ts and of the list of addresses in start.mjs.</summary>
public static partial class Nets
{
    /// <summary>
    /// Address of the relay everybody uses who has not entered another one, in the form "wss://name/__crew". EMPTY AS LONG AS THERE IS NO
    /// SERVER: the game then says so and offers "at home".
    /// </summary>
    public const string BuiltInRelay = "";

    /// <summary>The port of the browser version, so that its addresses work here as well.</summary>
    public const int HomePort = 4280;

    /// <summary>Without I, L, O, 0 and 1.</summary>
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    [GeneratedRegex("^[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{5}\\z")] private static partial Regex Code { get; }

    public static bool IsCode(string text) => Code.IsMatch(text);
    public static string NewCode() => RandomNumberGenerator.GetString(Alphabet, 5);
    public static string RoomOf(string code) => "crew-" + code.ToLowerInvariant();

    /// <summary>
    /// Opens nothing and asks nobody yet; only joining does. An online net without an address refuses every join with
    /// <see cref="JoinFail.NotSetUp"/>.
    /// </summary>
    public static INet OpenNet(NetWay way) => way switch
    {
        Online online => new RelayNet(RelayAddress(online.Address)),
        Home { Address: { } at } => new RelayNet(new Uri($"ws://{at.Ip}:{at.Port}{Relay.Path}")),
        Home => new HomeNet(),
        _ => throw new ArgumentOutOfRangeException(nameof(way)),
    };

    /// <summary>
    /// The address of the setting, or the built-in one if it is empty. "relay.example.com" is enough. Null = none, or no usable one: without
    /// encryption only addresses in the own network are allowed.
    /// </summary>
    public static Uri? RelayAddress(string setting)
    {
        var text = setting.Trim();
        if (text.Length == 0) text = BuiltInRelay;
        if (text.Length == 0) return null;
        if (!text.Contains("://")) text = "wss://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var u) || u.UserInfo.Length > 0 || u.Query.Length > 0 || u.Fragment.Length > 0 || u.Host.Length == 0) return null;
        if (u.AbsolutePath == "/") u = new Uri(u, Relay.Path);
        if (u.AbsolutePath != Relay.Path) return null;
        return u.Scheme == "wss" || (u.Scheme == "ws" && (u.IsLoopback || (IPAddress.TryParse(u.Host, out var ip) && IsPrivate(ip)))) ? u : null;
    }

    /// <summary>Private ranges; 100.64 to 100.127 is used by Tailscale.</summary>
    public static bool IsPrivate(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    [GeneratedRegex("hamachi|radmin", RegexOptions.IgnoreCase)] private static partial Regex Vpn { get; }
    [GeneratedRegex("vir|vbox|vmnet|docker|br-|wsl|hyper|veth", RegexOptions.IgnoreCase)] private static partial Regex Virtual { get; }

    /// <summary>The own addresses for friends, the likeliest first.</summary>
    public static IReadOnlyList<OwnAddress> OwnAddresses()
    {
        try
        {
            var all = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus is OperationalStatus.Up or OperationalStatus.Unknown);
            return Usable(all.SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(a => new OwnAddress(n.Name, a.Address))));
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    /// <summary>Hamachi and Radmin have ranges of their own and can only be recognised by their name.</summary>
    public static IReadOnlyList<OwnAddress> Usable(IEnumerable<OwnAddress> all) =>
        [.. all.Where(a => a.Ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Ip) && (IsPrivate(a.Ip) || Vpn.IsMatch(a.Name))).OrderBy(Rank).Take(16)];

    private static int Rank(OwnAddress a)
    {
        var first = a.Ip.GetAddressBytes()[0];
        return (Virtual.IsMatch(a.Name) ? 10 : 0) + (first switch { 192 => 0, 10 => 1, 172 => 2, _ => 3 });
    }
}

/// <summary>Port of lanNet in src/crew/net/lan.ts: over a relay that somebody else runs.</summary>
public sealed class RelayNet(Uri? address) : INet
{
    private readonly List<RelayLink> _open = [];

    public string Kind => "lan";
    public Uri? Address => address;

    public GameTask<ILink> Join(string code)
    {
        var link = new GameTask<ILink>();
        if (address is null)
        {
            link.Reject(new JoinRefused(JoinFail.NotSetUp));
            return link;
        }
        Enter(new RelayLink(address, Nets.RoomOf(code)), link);
        return link;
    }

    private async void Enter(RelayLink l, GameTask<ILink> done)
    {
        // Known from the first moment, so that Close also ends a join that is still under way.
        _open.Add(l);
        l.OnEnd(_ => _open.Remove(l));
        try
        {
            await l.Ready;
            done.Resolve(l);
        }
        catch (JoinRefused e)
        {
            _open.Remove(l);
            done.Reject(e);
        }
    }

    public void Close(int wait = 0)
    {
        foreach (var l in _open.ToArray()) l.Leave();
        // WhenAny throws nothing, whatever has happened to a link.
        if (wait > 0 && _open.Count > 0) Task.WhenAny(Task.WhenAll(_open.Select(l => l.Ended)), Task.Delay(wait)).Wait();
        _open.Clear();
    }
}

/// <summary>
/// This game opens a ship to its own network: with the first join a relay starts to listen, with <see cref="Close"/> it stops. Friends
/// join under <see cref="Addresses"/>.
/// </summary>
public sealed class HomeNet : INet
{
    private const int Ports = 20;

    private Relay? _relay;
    private RelayNet? _net;

    public string Kind => "lan";
    public bool Listening => _relay is not null;
    /// <summary>Null = nothing is open.</summary>
    public int? Port => _relay?.Endpoints[0].Port;

    /// <summary>Empty = no address found that friends could use, or nothing is open yet.</summary>
    public IReadOnlyList<(string Name, HomeAddress Address)> Addresses { get; private set; } = [];

    public GameTask<ILink> Join(string code)
    {
        if (_net is not null || Open()) return _net!.Join(code);
        var none = new GameTask<ILink>();
        none.Reject(new JoinRefused(JoinFail.Lost));
        return none;
    }

    private bool Open()
    {
        var own = Nets.OwnAddresses();
        for (var port = Nets.HomePort; port < Nets.HomePort + Ports; port++)
        {
            Relay relay;
            try
            {
                relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, port), .. own.Select(a => new IPEndPoint(a.Ip, port))] });
            }
            catch (SocketException)
            {
                continue;
            }
            // The browser version may hold the port on some of the addresses: then friends would end up there.
            if (relay.PortTaken)
            {
                relay.Dispose();
                continue;
            }
            _relay = relay;
            Addresses = [.. own.Where(a => relay.Endpoints.Any(e => e.Address.Equals(a.Ip))).Select(a => (a.Name, new HomeAddress(a.Ip, port)))];
            _net = new RelayNet(new Uri($"ws://127.0.0.1:{port}{Relay.Path}"));
            return true;
        }
        return false;
    }

    public void Close(int wait = 0)
    {
        _net?.Close(wait);
        _net = null;
        Addresses = [];
        _relay?.Dispose();
        _relay = null;
    }
}
