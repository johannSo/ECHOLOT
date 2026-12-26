using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Echolot.Core.Crew.Net;

/// <summary>
/// Port of the relay in start.mjs (CREW.md 3.7): passes the state of every player on to the others in the same room. Used inside the
/// game of whoever opens a ship at home, and as a program of its own on a server (godot/relay). It keeps only the newest state of
/// everybody who is there, in memory, and writes no log.
/// </summary>
/// <remarks>
/// WebSocket on /__crew. In: {"j": room, "k": own key}, {"p": whole object}, {"l": 1}. Out: {"w": id, "s": everybody},
/// {"s": {id: object or null}}, every 5 s {} as a sign of life. Whoever reads slowly gets fewer states in between, never a backlog. The
/// id is the hash of the key: after a gap one is the same again, also after a restart of the relay, and nobody can pretend to be
/// somebody else. All sockets run on the thread pool; <see cref="_gate"/> guards rooms and clients.
/// </remarks>
public sealed partial class Relay : IDisposable
{
    public const string Path = "/__crew";
    public const int MaxFrame = 6144, MaxRoom = 8;

    /// <summary>Close codes of its own: room full, the same key has connected again, too many attempts.</summary>
    public const int RoomFull = 4001, Replaced = 4002, TooMany = 4029;

    private const int Rate = 60, Burst = 300, FlushMs = 33, PulseMs = 5000, SilentMs = 40000, NeverJoinedMs = 10000, HandshakeMs = 10000;
    private const int MaxAttemptEntries = 10000, WideFactor = 4;

    private readonly RelayOptions _options;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Dictionary<string, Client>> _rooms = [];
    private readonly HashSet<Client> _clients = [];
    private readonly Dictionary<string, Attempts> _attempts = [];
    private readonly List<TcpListener> _listeners = [];
    private readonly Timer _pulse;
    /// <summary>Connections that have not said yet what they want: of this computer, of others, and of others by address.</summary>
    private int _waitingHere, _waitingThere;
    private readonly Dictionary<string, int> _waiting = [];
    private int _beats;
    private volatile bool _closed;

    private readonly record struct Attempts(long Since, int Count);

    private Relay(RelayOptions options)
    {
        _options = options;
        _pulse = new Timer(_ => Pulse(), null, PulseMs, PulseMs);
    }

    /// <summary>Addresses it really listens on.</summary>
    public IReadOnlyList<IPEndPoint> Endpoints { get; private set; } = [];

    /// <summary>At least one address had this port in use already.</summary>
    public bool PortTaken { get; private set; }

    /// <summary>Number of open connections.</summary>
    public int Connections
    {
        get
        {
            lock (_gate) return _clients.Count;
        }
    }

    public int Rooms
    {
        get
        {
            lock (_gate) return _rooms.Count;
        }
    }

    /// <summary>Starts to listen. Addresses that cannot be opened are left out; if none is left, the reason is thrown.</summary>
    /// <exception cref="SocketException">No address could be opened, for example because the port is taken.</exception>
    public static Relay Start(RelayOptions options)
    {
        var relay = new Relay(options);
        SocketException? failed = null;
        var open = new List<IPEndPoint>();
        foreach (var at in options.Listen)
        {
            var listener = new TcpListener(at);
            try
            {
                // Never with ReuseAddress: on Linux two games would then share the port, and every other friend would end up at the wrong ship.
                listener.Start(64);
            }
            catch (SocketException e)
            {
                failed ??= e;
                relay.PortTaken |= e.SocketErrorCode == SocketError.AddressAlreadyInUse;
                listener.Dispose();
                continue;
            }
            relay._listeners.Add(listener);
            open.Add((IPEndPoint)listener.LocalEndpoint);
            // On the thread pool: in the game this is the thread of the game, and a long load would silence the whole crew.
            _ = Task.Run(() => relay.Accept(listener));
        }
        relay.Endpoints = open;
        if (open.Count > 0) return relay;
        relay.Dispose();
        throw failed ?? new SocketException((int)SocketError.AddressNotAvailable);
    }

    public void Dispose()
    {
        Client[] clients;
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            clients = [.. _clients];
        }
        _pulse.Dispose();
        foreach (var listener in _listeners) listener.Dispose();
        foreach (var c in clients) c.Drop();
    }

    private async Task Accept(TcpListener listener)
    {
        while (!_closed)
        {
            Socket socket;
            try
            {
                socket = await listener.AcceptSocketAsync();
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                if (_closed) return;
                // For example no file handles left: try again a little later instead of spinning.
                await Task.Delay(200);
                continue;
            }
            if (Enter(socket) is { } from) _ = Serve(socket, from);
            else socket.Dispose();
        }
    }

    /// <summary>Where a waiting connection comes from.</summary>
    /// <param name="Address">Null = from a proxy, behind which there are many.</param>
    private readonly record struct Waiting(bool Here, string? Address);

    /// <summary>
    /// Connections that have not said yet what they want have the same limits as the others, otherwise one silent computer could keep
    /// everybody out, even the host out of its own ship. Null = too many.
    /// </summary>
    private Waiting? Enter(Socket socket)
    {
        IPAddress remote;
        try
        {
            remote = Plain(((IPEndPoint)socket.RemoteEndPoint!).Address);
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            return null;
        }
        var here = _options.PublicUrl is null && IPAddress.IsLoopback(remote);
        var address = here || Trusted(remote) ? null : Group(remote);
        lock (_gate)
        {
            if (here)
            {
                if (_waitingHere >= _options.MaxConnections) return null;
                _waitingHere++;
            }
            else
            {
                if (_waitingThere >= _options.MaxConnections - _options.KeptForMyself) return null;
                if (address is not null)
                {
                    var same = _waiting.GetValueOrDefault(address);
                    if (same >= _options.MaxPerAddress) return null;
                    _waiting[address] = same + 1;
                }
                _waitingThere++;
            }
        }
        return new Waiting(here, address);
    }

    private void NoLongerWaiting(Waiting from)
    {
        lock (_gate)
        {
            if (from.Here)
            {
                _waitingHere--;
                return;
            }
            _waitingThere--;
            if (from.Address is null) return;
            if (_waiting[from.Address] > 1) _waiting[from.Address]--;
            else _waiting.Remove(from.Address);
        }
    }

    /// <summary>One connection from the first to the last byte. Never throws.</summary>
    private async Task Serve(Socket socket, Waiting from)
    {
        Client? client = null;
        var waiting = true;
        try
        {
            socket.NoDelay = true;
            using var limit = new CancellationTokenSource(HandshakeMs);
            var request = await HttpRequest.Read(socket, limit.Token);
            if (request is null) return;
            var status = Answer(request, socket, out client);
            if (client is null)
            {
                await socket.SendAsync(Encoding.ASCII.GetBytes(status), limit.Token);
                socket.Shutdown(SocketShutdown.Send);
                return;
            }
            await SendAll(socket, Encoding.ASCII.GetBytes(status), limit.Token);
            NoLongerWaiting(from);
            waiting = false;
            var writing = client.Write();
            await client.Read(request.Rest);
            client.Finish();
            await writing.WaitAsync(TimeSpan.FromSeconds(1));
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException or ObjectDisposedException or TimeoutException)
        {
            // The other side is gone, or was too slow.
        }
        finally
        {
            if (waiting) NoLongerWaiting(from);
            if (client is not null)
            {
                lock (_gate)
                {
                    Gone(client);
                    _clients.Remove(client);
                }
            }
            socket.Dispose();
        }
    }

    // ---------- Who is asking? ----------

    /// <summary>First line and headers of the answer; client is set if the connection becomes a WebSocket.</summary>
    private string Answer(HttpRequest q, Socket socket, out Client? client)
    {
        client = null;
        if (q.Path == "/healthz") return q.Method is "GET" or "HEAD" ? Reply("200 OK", q.Method == "GET" ? "ok\n" : "") : Reply("405 Method Not Allowed");
        if (q.Path != Path) return Reply("404 Not Found");
        if (!q.Is("Upgrade", "websocket")) return Reply("426 Upgrade Required", "", "Upgrade: websocket\r\n");
        var local = (IPEndPoint)socket.LocalEndPoint!;
        if (!FromHere(q, local)) return Reply("403 Forbidden");
        if (q.Method != "GET" || q["Sec-WebSocket-Version"] != "13" || !IsKey(q["Sec-WebSocket-Key"])) return Reply("400 Bad Request");
        var remote = Plain(((IPEndPoint)socket.RemoteEndPoint!).Address);
        var from = Sender(q, remote);
        var mine = _options.PublicUrl is null && IPAddress.IsLoopback(from);
        var address = Group(from);
        var wide = Wide(from);
        lock (_gate)
        {
            if (_closed || _clients.Count >= _options.MaxConnections) return Reply("503 Service Unavailable");
            if (!mine)
            {
                int strangers = 0, same = 0, near = 0;
                foreach (var c in _clients)
                {
                    if (!c.Mine) strangers++;
                    if (c.From == address) same++;
                    if (wide is not null && c.Wide == wide) near++;
                }
                if (strangers >= _options.MaxConnections - _options.KeptForMyself || same >= _options.MaxPerAddress || near >= WideFactor * _options.MaxPerAddress) return Reply("503 Service Unavailable");
            }
            client = new Client(this, socket, address, wide, mine);
            _clients.Add(client);
        }
        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(q["Sec-WebSocket-Key"] + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        return $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n";
    }

    private static string Reply(string status, string body = "", string headers = "") =>
        $"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Type: text/plain\r\n{headers}Content-Length: {body.Length}\r\n\r\n{body}";

    /// <summary>
    /// Host has to be the address the request arrived at (otherwise a strange page could point its name to this computer), Origin the same
    /// place. On a server both are the public address.
    /// </summary>
    private bool FromHere(HttpRequest q, IPEndPoint local)
    {
        var host = q["Host"];
        var origin = q["Origin"];
        if (host is null || origin is null) return false;
        if (_options.PublicUrl is { } url) return host == url.Authority && origin == url.GetLeftPart(UriPartial.Authority);
        if (origin != "http://" + host) return false;
        var address = Plain(local.Address);
        var name = address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]" : address.ToString();
        // Without a number the port is 80.
        if (local.Port == 80 && !host.Contains(':')) host += ":80";
        return host == $"{name}:{local.Port}" || (IPAddress.IsLoopback(address) && host.Equals($"localhost:{local.Port}", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Address of the player. Behind a proxy we know, it is the last one the proxies did not write for themselves.</summary>
    private IPAddress Sender(HttpRequest q, IPAddress remote)
    {
        if (!Trusted(remote) || q["X-Forwarded-For"] is not { } chain) return remote;
        var from = remote;
        foreach (var part in chain.Split(',').Reverse())
        {
            if (!IPAddress.TryParse(part.Trim(), out var address)) break;
            from = Plain(address);
            if (!Trusted(from)) break;
        }
        return from;
    }

    private bool Trusted(IPAddress address)
    {
        foreach (var net in _options.Proxies) if (net.Contains(address)) return true;
        return false;
    }

    private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    /// <summary>One household has a whole /64 of IPv6 addresses: they count as one.</summary>
    private static string Group(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
        var bytes = address.GetAddressBytes();
        return Convert.ToHexString(bytes, 0, 8);
    }

    /// <summary>
    /// Many providers give one customer a /48, that is 65,536 of these households: together they have <see cref="WideFactor"/> times the
    /// limits of one. Null = IPv4.
    /// </summary>
    private static string? Wide(IPAddress address) => address.AddressFamily == AddressFamily.InterNetworkV6 ? Convert.ToHexString(address.GetAddressBytes(), 0, 6) : null;

    private static bool IsKey(string? key)
    {
        if (key is not { Length: 24 }) return false;
        Span<byte> bytes = stackalloc byte[18];
        return Convert.TryFromBase64String(key, bytes, out var n) && n == 16;
    }

    // ---------- Guessing codes ----------

    private bool Exhausted(Client c) => Exhausted(c.From, _options.EmptyJoinsPerMinute) || (c.Wide is not null && Exhausted(c.Wide, WideFactor * _options.EmptyJoinsPerMinute));

    private bool Exhausted(string address, int limit) => _attempts.TryGetValue(address, out var a) && Now - a.Since < 60000 && a.Count >= limit;

    /// <summary>Somebody joined a room that did not exist.</summary>
    private void CountEmptyJoin(string address)
    {
        if (_attempts.Count >= MaxAttemptEntries && !_attempts.ContainsKey(address)) Forget(everything: true);
        _attempts[address] = _attempts.TryGetValue(address, out var a) && Now - a.Since < 60000 ? a with { Count = a.Count + 1 } : new Attempts(Now, 1);
    }

    private void Forget(bool everything = false)
    {
        if (_attempts.Count == 0) return;
        foreach (var (address, a) in _attempts.ToArray()) if (everything || Now - a.Since >= 60000) _attempts.Remove(address);
    }

    // ---------- Rooms ----------

    private static long Now => Environment.TickCount64;

    private static readonly byte[] Empty = "{}"u8.ToArray();

    /// <summary>First message of a connection. Null = all right, otherwise the code to close with.</summary>
    private int? Join(Client c, string room, string? key)
    {
        var id = Id(room, key);
        lock (_gate)
        {
            if (_closed || c.Shut) return 1001;
            var r = _rooms.GetValueOrDefault(room);
            var old = r?.GetValueOrDefault(id);
            // After too many misses a hit is refused as well, otherwise guessing would go on. Whoever comes back to a seat may.
            if (old is null && !c.Mine && _options.EmptyJoinsPerMinute > 0)
            {
                if (Exhausted(c)) return TooMany;
                if (r is null)
                {
                    CountEmptyJoin(c.From);
                    if (c.Wide is not null) CountEmptyJoin(c.Wide);
                }
            }
            r ??= [];
            if (old is null && r.Count >= MaxRoom) return RoomFull;
            c.Id = id;
            c.Room = room;
            if (old is not null) c.Data = old.Data;
            r[id] = c;
            _rooms[room] = r;
            old?.Close(Replaced);
            c.Greet(r);
            Tell(c, r);
        }
        return null;
    }

    private static string Id(string room, string? key)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes($"{room}|{key ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}"));
        return Convert.ToBase64String(hash)[..12].Replace('+', '-').Replace('/', '_');
    }

    private void Show(Client c, byte[] data)
    {
        lock (_gate)
        {
            if (c.Shut || c.Room is null) return;
            c.Data = data;
            Tell(c, _rooms[c.Room]);
        }
    }

    /// <summary>Everybody else in the room gets the new state of c.</summary>
    private static void Tell(Client c, Dictionary<string, Client> room)
    {
        foreach (var other in room.Values) if (other != c) other.Mark(c.Id);
    }

    /// <summary>Takes c out of its room, if it still is the one with its id. Call inside the gate.</summary>
    private void Gone(Client c)
    {
        c.Shut = true;
        // When the relay itself ends, nobody has left: all come back to the next one.
        if (_closed || c.Room is null || !_rooms.TryGetValue(c.Room, out var r) || !r.TryGetValue(c.Id, out var now) || now != c) return;
        r.Remove(c.Id);
        if (r.Count == 0) _rooms.Remove(c.Room);
        else Tell(c, r);
    }

    private void Pulse()
    {
        lock (_gate)
        {
            var ping = ++_beats % 3 == 0;
            Forget();
            foreach (var c in _clients.ToArray())
            {
                if (Now - c.Seen > SilentMs) c.Drop();
                else if (c.Room is null && Now - c.Born > NeverJoinedMs) c.Close(1008);
                else c.Beat(ping);
            }
        }
    }

    private static async Task SendAll(Socket socket, ReadOnlyMemory<byte> bytes, CancellationToken stop)
    {
        while (bytes.Length > 0) bytes = bytes[await socket.SendAsync(bytes, SocketFlags.None, stop)..];
    }
}
