using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core.Game;

namespace Echolot.Core.Crew.Net;

/// <summary>
/// Port of LanLink in src/crew/net/lan.ts: membership in a room of a <see cref="Relay"/>. After a gap it comes back by itself, with the
/// same id and therefore the same seat.
/// </summary>
/// <remarks>
/// The connection lives on the thread pool. Between it and the game lies <see cref="_in"/>: only the newest state of every player, for at
/// most <see cref="MaxPeers"/> of them, so it cannot grow however long the game stands still. The game fetches it in <see cref="Peers"/>;
/// only the two single events, "joined" and "ended", go through the task queue of the game.
/// </remarks>
public sealed class RelayLink : ILink
{
    /// <summary>Largest packet; the relay takes 6144.</summary>
    public const int MaxBytes = 5900;

    private const int MaxPeers = 16, MaxMessage = 131072;
    /// <summary>Shortest time between two packets, from when on a gap counts, silence until a new attempt, all in ms.</summary>
    private const int Every = 33, Grace = 3000, Silent = 13000, Answer = 8000;
    /// <summary>Attempts to return (about two minutes), attempts for the first time, and the time these may take in all.</summary>
    private const int Tries = 45, FirstTries = 3, FirstMs = 9000;
    private const int GoodbyeMs = 1000, FlushMs = 100;

    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonDocumentOptions NoDuplicates = new() { AllowDuplicateProperties = false };
    /// <summary>One state that is nested too deeply must not cost the message all others are in; <see cref="Read"/> sorts it out.</summary>
    private static readonly JsonDocumentOptions AnyDepth = new() { MaxDepth = 65536 };

    private readonly Uri _url;
    private readonly byte[] _hello;
    private readonly TaskQueue _game = TaskQueue.Current;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _work = new(0, 1);
    private readonly List<Action<LinkEnd>> _ends = [];

    // Shared with the connection, guarded by _in.
    private readonly Dictionary<string, PeerInfo> _in = [];
    private bool _changed, _live, _over, _dirty;
    private string _me = "";
    private long _since = Environment.TickCount64;
    private byte[]? _out;

    // Only the thread of the game.
    private JsonObject _mine = [];
    private double _at = Environment.TickCount64;
    private IReadOnlyList<PeerInfo>? _list;

    public RelayLink(Uri url, string room)
    {
        _url = url;
        _hello = JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["j"] = room, ["k"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24)) });
        Ended = Task.Run(async () =>
        {
            try
            {
                await Run();
            }
            catch (Exception)
            {
                // Whatever it was: the player hears that the line is gone, instead of waiting for ever.
                End(LinkEnd.Lost);
                throw;
            }
        });
    }

    public string Kind => "lan";

    /// <summary>Resolved as soon as the relay has taken us in, otherwise a <see cref="JoinRefused"/>.</summary>
    public GameTask Ready { get; } = new();

    /// <summary>The connection is closed, and the goodbye said.</summary>
    internal Task Ended { get; }

    /// <summary>Packets that were too large and therefore not sent. Must stay 0.</summary>
    public int TooLarge { get; private set; }

    public string Me
    {
        get
        {
            lock (_in) return _me;
        }
    }

    /// <summary>A gap of less than 3 s is none.</summary>
    public bool Up
    {
        get
        {
            lock (_in) return !_over && (_live || (_me.Length > 0 && Environment.TickCount64 - _since < Grace));
        }
    }

    /// <summary>During a gap the last state of the others stays. Without a change it is the same list.</summary>
    public IReadOnlyList<PeerInfo> Peers()
    {
        lock (_in)
        {
            if (_over) return [];
            if (_list is null || _changed) _list = [new PeerInfo(_me, true, _mine, _at), .. _in.Values];
            _changed = false;
            return _list;
        }
    }

    public void OnEnd(Action<LinkEnd> handler) => _ends.Add(handler);

    public void Set(JsonObject patch)
    {
        // A new object each time: whoever holds the old one keeps what they have read.
        var next = new JsonObject();
        foreach (var (key, value) in _mine) if (!patch.ContainsKey(key)) next[key] = value?.DeepClone();
        foreach (var (key, value) in patch) if (value is not null) next[key] = value.DeepClone();
        _mine = next;
        _at = Environment.TickCount64;
        _list = null;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["p"] = next.DeepClone() }, Plain);
        if (bytes.Length > MaxBytes)
        {
            TooLarge++;
            return;
        }
        lock (_in)
        {
            if (_over) return;
            _out = bytes;
            _dirty = true;
        }
        Wake();
    }

    public void Leave() => End(null);

    private void Wake()
    {
        try
        {
            if (_work.CurrentCount == 0) _work.Release();
        }
        catch (SemaphoreFullException)
        {
            // Somebody else woke it in the same moment.
        }
    }

    /// <summary>Null = left by ourselves: nobody is told.</summary>
    private void End(LinkEnd? why, JoinFail fail = JoinFail.Lost)
    {
        bool polite;
        lock (_in)
        {
            if (_over) return;
            polite = why is null && _live;
            _over = true;
            _live = false;
            _in.Clear();
        }
        // The writer still sends the last state and says goodbye; then the relay closes the line.
        if (polite)
        {
            _stop.CancelAfter(GoodbyeMs);
            Wake();
        }
        else _stop.Cancel();
        _game.Post(() =>
        {
            if (!Ready.IsDone) Ready.Reject(new JoinRefused(fail));
            if (why is not { } w) return;
            foreach (var f in _ends.ToArray()) f(w);
        });
    }

    // ---------- Connection, on the thread pool ----------

    private async Task Run()
    {
        var deadline = Environment.TickCount64 + FirstMs;
        var tries = 0;
        while (!Over)
        {
            tries++;
            var known = Me.Length > 0;
            var code = await Connect(known ? Answer : (int)Math.Clamp(deadline - Environment.TickCount64, 1, Answer), () => tries = 0);
            if (Over) return;
            known = Me.Length > 0;
            switch (code)
            {
                case Relay.RoomFull:
                    End(LinkEnd.Refused, JoinFail.Refused);
                    return;
                case Relay.Replaced:
                    End(LinkEnd.Lost);
                    return;
                case Relay.TooMany when !known:
                    End(LinkEnd.Refused, JoinFail.TooOften);
                    return;
            }
            var wait = Math.Min(3000, 250 * Math.Pow(1.6, Math.Min(8, tries - 1))) * (0.8 + 0.4 * Random.Shared.NextDouble());
            if (tries >= (known ? Tries : FirstTries) || (!known && Environment.TickCount64 + wait >= deadline))
            {
                End(LinkEnd.Lost);
                return;
            }
            await Task.Delay((int)wait, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <summary>One connection from beginning to end. Returns the close code, 0 = none.</summary>
    private async Task<int> Connect(int answer, Action joined)
    {
        using var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.Zero;
        ws.Options.SetRequestHeader("Origin", $"{(_url.Scheme == "wss" ? "https" : "http")}://{_url.Authority}");
        // Within the own network no proxy of the system may stand in between.
        if (_url.Scheme == "ws") ws.Options.Proxy = null;
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        quiet.CancelAfter(answer);
        using var gone = new CancellationTokenSource();
        var writing = Task.CompletedTask;
        var heard = Environment.TickCount64;
        try
        {
            await ws.ConnectAsync(_url, quiet.Token);
            await ws.SendAsync(_hello, WebSocketMessageType.Text, true, quiet.Token);
            var buffer = new byte[16384];
            var used = 0;
            while (true)
            {
                var got = await ws.ReceiveAsync(buffer.AsMemory(used), quiet.Token);
                if (got.MessageType == WebSocketMessageType.Close) return (int)(ws.CloseStatus ?? 0);
                used += got.Count;
                if (!got.EndOfMessage)
                {
                    if (used >= MaxMessage) return 0;
                    if (used == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
                    continue;
                }
                heard = Environment.TickCount64;
                if (Take(buffer.AsMemory(0, used)))
                {
                    joined();
                    writing = Task.Run(() => Write(ws, gone.Token));
                }
                used = 0;
                // The relay says something every 5 s.
                if (Live) quiet.CancelAfter(Silent);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or InvalidOperationException or JsonException)
        {
            return ws.HttpStatusCode == HttpStatusCode.TooManyRequests ? Relay.TooMany : (int)(ws.CloseStatus ?? 0);
        }
        finally
        {
            lock (_in)
            {
                // After a long silence the gap began when we last heard something.
                if (_live) _since = quiet.IsCancellationRequested ? heard : Environment.TickCount64;
                _live = false;
            }
            await gone.CancelAsync();
            await writing;
        }
    }

    private bool Live
    {
        get
        {
            lock (_in) return _live;
        }
    }

    private bool Over
    {
        get
        {
            lock (_in) return _over;
        }
    }

    /// <summary>Sends the newest own state, at most 30 times a second, and at the end the goodbye. If the line is jammed, only the last state follows.</summary>
    private async Task Write(ClientWebSocket ws, CancellationToken stop)
    {
        try
        {
            while (true)
            {
                byte[]? next = null;
                bool last;
                lock (_in)
                {
                    if (_dirty) next = _out;
                    _dirty = false;
                    last = _over;
                }
                if (next is not null)
                {
                    await ws.SendAsync(next, WebSocketMessageType.Text, true, stop);
                    if (!last) await Task.Delay(Every, stop);
                }
                if (last)
                {
                    // The relay only passes on what is newest: without a pause the others would see the leaving, but not the last state.
                    await Task.Delay(FlushMs, stop);
                    await ws.SendAsync("{\"l\":1}"u8.ToArray(), WebSocketMessageType.Text, true, stop);
                    return;
                }
                await _work.WaitAsync(stop);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or InvalidOperationException)
        {
            // The reader notices it too and connects again.
        }
    }

    /// <summary>One message of the relay: the own id if it is the welcome, and the states in it. Null = not one.</summary>
    internal static (string? Me, List<(string Id, JsonObject? Data)> States)? Split(ReadOnlyMemory<byte> text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text, AnyDepth);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            var me = doc.RootElement.TryGetProperty("w", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;
            var states = new List<(string Id, JsonObject? Data)>();
            if (doc.RootElement.TryGetProperty("s", out var s) && s.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in s.EnumerateObject()) states.Add((p.Name, p.Value.ValueKind == JsonValueKind.Object ? Read(p.Value) : null));
            }
            return (me, states);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // Not JSON, or the relay itself writes half characters.
            return null;
        }
    }

    /// <summary>Takes over a message. True = this was the welcome.</summary>
    private bool Take(ReadOnlyMemory<byte> text)
    {
        if (Split(text) is not var (me, states)) return false;
        var now = Environment.TickCount64;
        lock (_in)
        {
            if (_over) return false;
            if (me is not null)
            {
                _me = me;
                _in.Clear();
                _live = _changed = true;
                // The relay may have been started anew and know nothing of us.
                _dirty = _out is not null;
            }
            if (!_live) return false;
            foreach (var (id, data) in states)
            {
                if (id == _me) continue;
                if (data is null) _changed |= _in.Remove(id);
                else if (_in.ContainsKey(id) || _in.Count < MaxPeers)
                {
                    _in[id] = new PeerInfo(id, false, data, now);
                    _changed = true;
                }
            }
        }
        if (me is not null) _game.Post(() =>
        {
            if (!Ready.IsDone) Ready.Resolve();
        });
        return me is not null;
    }

    /// <summary>
    /// An object with the same key twice or with half a character is nonsense from a manipulated game: it counts as "is there, but shows
    /// nothing". Such a text would otherwise throw only later, when the game reads it.
    /// </summary>
    internal static JsonObject Read(JsonElement state)
    {
        try
        {
            if (JsonNode.Parse(state.GetRawText(), documentOptions: NoDuplicates) is not JsonObject data) return [];
            Touch(data);
            return data;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            return [];
        }
    }

    private static void Touch(JsonNode? node)
    {
        if (node is JsonObject o) foreach (var (_, value) in o) Touch(value);
        else if (node is JsonArray a) foreach (var value in a) Touch(value);
        else if (node is JsonValue v && v.GetValueKind() == JsonValueKind.String) _ = v.GetValue<string>();
    }
}
