using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Echolot.Tests.Crew;

/// <summary>A WebSocket by hand, as in tests/relay.mjs, so that the tests can also say what no decent client says.</summary>
public sealed class RawPeer : IDisposable
{
    private readonly Socket _socket;
    private readonly bool _deaf;
    private readonly Lock _gate = new();
    private readonly List<JsonObject> _messages = [];
    private readonly Dictionary<string, JsonObject> _seen = [];
    private volatile bool _closed, _paused;

    private RawPeer(Socket socket, bool deaf)
    {
        _socket = socket;
        _deaf = deaf;
    }

    public int Status { get; private set; }
    public string Id { get; private set; } = "";
    public int Code { get; private set; }
    public int Pings { get; private set; }
    public long Bytes { get; private set; }
    public bool Closed => _closed;

    public int Count
    {
        get
        {
            lock (_gate) return _messages.Count;
        }
    }

    public JsonObject Message(int i)
    {
        lock (_gate) return _messages[i];
    }

    public bool Any(Func<JsonObject, bool> test)
    {
        lock (_gate) return _messages.Any(test);
    }

    /// <summary>What this one knows of the others.</summary>
    public Dictionary<string, JsonObject> Seen
    {
        get
        {
            lock (_gate) return new(_seen);
        }
    }

    public JsonObject? Of(RawPeer other) => Seen.GetValueOrDefault(other.Id);

    public static async Task<RawPeer> Dial(IPEndPoint at, Dictionary<string, string?>? headers = null, string path = "/__crew", bool deaf = false)
    {
        var socket = new Socket(at.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await socket.ConnectAsync(at);
        var h = new Dictionary<string, string?>
        {
            ["Host"] = at.ToString(), ["Origin"] = $"http://{at}", ["Upgrade"] = "websocket", ["Connection"] = "Upgrade", ["Sec-WebSocket-Version"] = "13",
            ["Sec-WebSocket-Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)),
        };
        foreach (var (name, value) in headers ?? []) h[name] = value;
        await socket.SendAsync(Encoding.Latin1.GetBytes($"GET {path} HTTP/1.1\r\n{string.Concat(h.Where(x => x.Value is not null).Select(x => $"{x.Key}: {x.Value}\r\n"))}\r\n"));
        var peer = new RawPeer(socket, deaf);
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(() => peer.Listen(answered));
        await answered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        return peer;
    }

    public static async Task<RawPeer> Join(IPEndPoint at, string room, string? key = null, Dictionary<string, string?>? headers = null, bool deaf = false)
    {
        var peer = await Dial(at, headers, deaf: deaf);
        Assert.Equal(101, peer.Status);
        peer.Send(key is null ? $$"""{"j":"{{room}}"}""" : $$"""{"j":"{{room}}","k":"{{key}}"}""");
        await Until(() => peer.Id.Length > 0 || peer.Closed, "id");
        return peer;
    }

    /// <summary>One request without a WebSocket; returns the whole answer.</summary>
    public static async Task<string> Ask(IPEndPoint at, string text)
    {
        using var socket = new Socket(at.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(at);
        await socket.SendAsync(Encoding.Latin1.GetBytes(text));
        var answer = new StringBuilder();
        var buffer = new byte[4096];
        using var limit = new CancellationTokenSource(5000);
        while (await socket.ReceiveAsync(buffer, limit.Token) is > 0 and var n) answer.Append(Encoding.Latin1.GetString(buffer, 0, n));
        return answer.ToString();
    }

    public static async Task Until(Func<bool> done, string what, int ms = 4000)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.ElapsedMilliseconds < ms, "Took too long: " + what);
            await Task.Delay(10);
        }
    }

    public static byte[] Frame(int op, byte[] body, bool final = true, bool masked = true, int reserved = 0, long? length = null)
    {
        var n = length ?? body.Length;
        var key = RandomNumberGenerator.GetBytes(4);
        var m = masked ? 0x80 : 0;
        List<byte> f = [(byte)((final ? 0x80 : 0) | reserved << 4 | op)];
        if (n < 126) f.Add((byte)(m | (int)n));
        else if (n < 65536) f.AddRange([(byte)(m | 126), (byte)(n >> 8), (byte)n]);
        else f.AddRange([(byte)(m | 127), 0, 0, 0, 0, (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n]);
        if (masked) f.AddRange(key);
        f.AddRange(masked ? body.Select((b, i) => (byte)(b ^ key[i & 3])) : body);
        return [.. f];
    }

    public static byte[] Frame(string text) => Frame(1, Encoding.UTF8.GetBytes(text));

    public void Send(string text) => Raw(Frame(text));

    /// <summary>False = the line is closed.</summary>
    public bool Raw(byte[] bytes)
    {
        try
        {
            _socket.Send(bytes);
            return true;
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>Reads nothing any more, or goes on reading.</summary>
    public void Pause(bool on) => _paused = on;

    public async Task Closes(int code, string what)
    {
        await Until(() => Closed, "closes: " + what);
        Assert.True(code == Code, $"{what}: code {Code} instead of {code}");
    }

    public void Dispose() => _socket.Dispose();

    private async Task Listen(TaskCompletionSource answered)
    {
        var buffer = new byte[1 << 20];
        int used = 0;
        try
        {
            while (true)
            {
                while (_paused) await Task.Delay(5);
                var n = await _socket.ReceiveAsync(buffer.AsMemory(used));
                if (n == 0) break;
                used += n;
                Bytes += n;
                if (Status == 0)
                {
                    var end = buffer.AsSpan(0, used).IndexOf("\r\n\r\n"u8);
                    if (end < 0) continue;
                    var status = int.Parse(Encoding.Latin1.GetString(buffer, 9, 3));
                    Status = status;
                    answered.TrySetResult();
                    if (status != 101) break;
                    used -= end + 4;
                    buffer.AsSpan(end + 4, used).CopyTo(buffer);
                }
                var at = Frames(buffer.AsSpan(0, used));
                used -= at;
                buffer.AsSpan(at, used).CopyTo(buffer);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            // Closed.
        }
        _closed = true;
        answered.TrySetResult();
        _socket.Dispose();
    }

    private int Frames(ReadOnlySpan<byte> all)
    {
        var at = 0;
        while (all.Length - at >= 2)
        {
            var b = all[at..];
            int length = b[1] & 127, head = 2;
            if (length == 126)
            {
                if (b.Length < 4) break;
                length = b[2] << 8 | b[3];
                head = 4;
            }
            else if (length == 127)
            {
                if (b.Length < 10) break;
                length = b[6] << 24 | b[7] << 16 | b[8] << 8 | b[9];
                head = 10;
            }
            if (b.Length < head + length) break;
            var body = b.Slice(head, length);
            var op = b[0] & 15;
            at += head + length;
            if (op == 8) Code = body[0] << 8 | body[1];
            else if (op == 9)
            {
                Pings++;
                if (!_deaf) Raw(Frame(10, body.ToArray()));
            }
            else if (op == 1)
            {
                Told(JsonNode.Parse(body)!.AsObject());
            }
        }
        return at;
    }

    private void Told(JsonObject m)
    {
        lock (_gate)
        {
            _messages.Add(m);
            foreach (var (id, state) in m["s"]?.AsObject() ?? [])
            {
                if (state is null) _seen.Remove(id);
                else _seen[id] = state.AsObject();
            }
            if (m["w"] is { } w) Id = w.GetValue<string>();
        }
    }
}
