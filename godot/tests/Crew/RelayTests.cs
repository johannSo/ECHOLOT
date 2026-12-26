using System.Net;
using System.Net.Sockets;
using System.Text;
using Echolot.Core.Crew.Net;
using static Echolot.Tests.Crew.RawPeer;

namespace Echolot.Tests.Crew;

/// <summary>Port of the checks of the relay in tests/relay.mjs, against the C# relay. Without the pages it served and without tab and hosted.</summary>
public sealed class RelayTests : RelayBench
{
    [Fact]
    public async Task OnlyHealthAndWebSocket()
    {
        var at = AtHome().Endpoints[0];
        string Get(string path, string method = "GET") => $"{method} {path} HTTP/1.1\r\nHost: {at}\r\n\r\n";
        Assert.EndsWith("\r\n\r\nok\n", await Ask(at, Get("/healthz")));
        Assert.StartsWith("HTTP/1.1 405", await Ask(at, Get("/healthz", "POST")));
        Assert.StartsWith("HTTP/1.1 426", await Ask(at, Get("/__crew")));
        foreach (var path in new[] { "/", "/__lan", "/../secret", "/index.html" }) Assert.StartsWith("HTTP/1.1 404", await Ask(at, Get(path)));
        Assert.Equal("", await Ask(at, "nonsense\r\n\r\n"));
        await Alive(at);
    }

    [Fact]
    public async Task FourTogether_LateJoiner_Goodbye()
    {
        var r = AtHome();
        var c = new RawPeer[4];
        for (var i = 0; i < 4; i++) c[i] = await Join(i == 3 ? r.Endpoints[^1] : r.Endpoints[0]);
        Assert.Equal(4, c.Select(x => x.Id).Distinct().Count());
        var other = await Join(r.Endpoints[0], "crew-zzzzz");
        for (var i = 0; i < 4; i++) c[i].Send(P($$"""{"i":{{i}},"t":"ä€😀","__proto__x":1}"""));
        foreach (var x in c)
        {
            await Until(() => c.Where(y => y != x).All(y => (int?)x.Of(y)?["i"] == Array.IndexOf(c, y)), "everybody");
            Assert.Equal(3, x.Seen.Count);
        }
        Assert.Equal("ä€😀", (string?)c[0].Of(c[1])!["t"]);
        var e = await Join(r.Endpoints[0]);
        Assert.Equal([0, 1, 2, 3], e.Seen.Values.Select(o => (int)o["i"]!).Order());
        Assert.Equal(e.Id, (string?)e.Message(0)["w"]);
        c[0].Send("""{"l":1}""");
        await c[0].Closes(1000, "goodbye");
        c[1].Dispose();
        await Until(() => e.Seen.Count == 2, "gone");
        Assert.Empty(other.Seen);
        // Combined: 200 states in a row, few messages, and the last one arrives.
        var before = e.Count;
        for (var k = 0; k < 200; k++) c[2].Send(P($$"""{"k":{{k}}}"""));
        await Until(() => (int?)e.Of(c[2])?["k"] == 199, "last state");
        Assert.True(e.Count - before < 20, $"{e.Count - before} messages");
    }

    [Fact]
    public async Task SameKey_TakesOverTheSeat()
    {
        var at = AtHome().Endpoints[0];
        var key = new string('a', 48);
        var a = await Join(at, key: key);
        var b = await Join(at);
        a.Send("""{"p":{"x":7}}""");
        await Until(() => (int?)b.Of(a)?["x"] == 7, "there");
        var again = await Join(at, key: key);
        Assert.Equal(a.Id, again.Id);
        await a.Closes(4002, "old connection");
        await Task.Delay(100);
        Assert.Equal(7, (int?)b.Of(a)?["x"]);
        Assert.False(b.Any(m => m["s"]?.AsObject() is { } s && s.ContainsKey(a.Id) && s[a.Id] is null), "was reported as gone");
        Assert.NotEqual(a.Id, (await Join(at, key: a.Id + "xxxxxxxx")).Id);
    }

    [Fact]
    public async Task Handshake_OnlyFromTheSamePlace()
    {
        var r = AtHome();
        var at = r.Endpoints[0];
        var port = at.Port;
        async Task No(int code, string what, Dictionary<string, string?> h, IPEndPoint? to = null) => Assert.True(code == (await Dial(to ?? at, h)).Status, what);
        await No(403, "without Origin", new() { ["Origin"] = null });
        await No(403, "strange Origin", new() { ["Origin"] = "http://evil.example" });
        await No(403, "https", new() { ["Origin"] = $"https://127.0.0.1:{port}" });
        await No(403, "other port", new() { ["Origin"] = $"http://127.0.0.1:{port + 1}" });
        await No(403, "null", new() { ["Origin"] = "null" });
        await No(403, "name bent to here", new() { ["Host"] = $"evil.example:{port}", ["Origin"] = $"http://evil.example:{port}" });
        await No(403, "Host without a port", new() { ["Host"] = "127.0.0.1", ["Origin"] = "http://127.0.0.1" });
        await No(403, "strange address", new() { ["Host"] = $"10.9.8.7:{port}", ["Origin"] = $"http://10.9.8.7:{port}" });
        await No(400, "version", new() { ["Sec-WebSocket-Version"] = "8" });
        await No(400, "key", new() { ["Sec-WebSocket-Key"] = "short" });
        Assert.Equal(404, (await Dial(at, path: "/")).Status);
        Assert.Equal(101, (await Dial(at, new() { ["Host"] = $"localhost:{port}", ["Origin"] = $"http://localhost:{port}" })).Status);
        if (Own is null) return;
        await No(403, "from the network with 127.0.0.1", new() { ["Host"] = $"127.0.0.1:{port}", ["Origin"] = $"http://127.0.0.1:{port}" }, r.Endpoints[1]);
        await No(403, "from the network with localhost", new() { ["Host"] = $"localhost:{port}", ["Origin"] = $"http://localhost:{port}" }, r.Endpoints[1]);
    }

    [Fact]
    public async Task FramesAndNonsense()
    {
        var at = AtHome().Endpoints[0];
        async Task T(string name, int code, params byte[][] frames)
        {
            var c = await Join(at);
            foreach (var f in frames) c.Raw(f);
            await c.Closes(code, name);
        }
        static byte[] B(string s) => Encoding.UTF8.GetBytes(s);
        await T("without mask", 1002, Frame(1, B("""{"p":{}}"""), masked: false));
        await T("piece", 1003, Frame(1, B("""{"p":"""), final: false), Frame(0, B("{}}")));
        await T("continuation", 1003, Frame(0, B("x")));
        await T("binary", 1003, Frame(2, B("""{"p":{}}""")));
        await T("reserved bit", 1002, Frame(1, B("""{"p":{}}"""), reserved: 4));
        await T("unknown frame", 1002, Frame(5, B("x")));
        await T("long ping", 1002, Frame(9, new byte[200]));
        await T("7 KiB", 1009, Frame(Large(7168)));
        await T("length 2^31", 1009, Frame(1, B("x"), length: 1L << 31));
        await T("no UTF-8", 1007, Frame(1, [0x7b, 0xff, 0xfe, 0x7d]));
        await T("no JSON", 1007, Frame("""{"p":"""));
        await T("two objects", 1007, Frame("""{"p":{}}{}"""));
        await T("deeply nested", 1007, Frame(new string('[', 6000)));
        foreach (var m in new[] { "[]", "1", "null", "{}", """{"p":[]}""", """{"p":1}""", """{"x":1}""", """{"j":"crew-ab3cd"}""" }) await T("wrong message " + m, 1008, Frame(m));
        foreach (var m in new[]
        {
            """{"j":"crew-AB3CD"}""", """{"j":"crew-ab3cd9"}""", """{"j":"crew-ab3cd\n"}""", """{"j":"__proto__"}""", """{"j":"crew-ab3cd","k":"short"}""",
            """{"j":"crew-ab3cd","k":5}""", """{"p":{}}""", """{"l":1}""",
        })
        {
            var c = await Dial(at);
            c.Send(m);
            await c.Closes(1008, m);
        }
        var a = await Join(at);
        var b = await Join(at);
        a.Send(Large(6144));
        await Until(() => ((string?)b.Of(a)?["x"])?.Length == 6130, "6 KiB go through");
        foreach (var x in Frame("""{"p":{"z":3}}"""))
        {
            a.Raw([x]);
            await Task.Delay(1);
        }
        await Until(() => (int?)b.Of(a)?["z"] == 3, "byte by byte");
        a.Raw([.. Frame(9, B("hi")), .. Frame("""{"p":{"z":4}}"""), .. Frame("""{"p":{"z":5}}""")]);
        await Until(() => (int?)b.Of(a)?["z"] == 5, "several in one block");
        a.Send("""{"p":{"__proto__":{"x":1},"constructor":2}}""");
        await Until(() => (int?)b.Of(a)?["constructor"] == 2, "strange names");
        await Alive(at);
    }

    [Fact]
    public async Task Limits_NinthPlayer_ThirtyThirdConnection()
    {
        var at = AtHome().Endpoints[0];
        var c = new List<RawPeer>();
        for (var i = 0; i < 8; i++) c.Add(await Join(at));
        var ninth = await Dial(at);
        ninth.Send($$"""{"j":"{{Room}}"}""");
        await ninth.Closes(4001, "ninth");
        c[7].Dispose();
        await Task.Delay(100);
        c[7] = await Join(at);
        while (c.Count < 32) c.Add(await Dial(at));
        Assert.Equal(503, (await Dial(at)).Status);
        c[31].Dispose();
        await Task.Delay(100);
        Assert.Equal(101, (await Dial(at)).Status);
    }

    [Fact]
    public async Task OneComputer_DoesNotTakeEveryPlace()
    {
        if (Own is null) return;
        var r = AtHome();
        var c = new List<RawPeer>();
        for (var i = 0; i < 8; i++)
        {
            c.Add(await Dial(r.Endpoints[1]));
            Assert.Equal(101, c[i].Status);
        }
        Assert.Equal(503, (await Dial(r.Endpoints[1])).Status);
        while (c.Count < 32)
        {
            c.Add(await Dial(r.Endpoints[0]));
            Assert.Equal(101, c[^1].Status);
        }
        c[0].Dispose();
        c[31].Dispose();
        await Task.Delay(100);
        Assert.Equal(101, (await Dial(r.Endpoints[1])).Status);
    }

    [Fact]
    public async Task Flood()
    {
        var at = AtHome().Endpoints[0];
        var a = await Join(at);
        var b = await Join(at);
        for (var i = 0; i < 20; i++)
        {
            for (var k = 0; k < 10; k++) b.Send(P($$"""{"k":{{i * 10 + k}}}"""));
            await Task.Delay(200);
        }
        Assert.False(b.Closed, "50 a second are allowed");
        for (var k = 0; k < 20000 && a.Raw(Frame("""{"p":{"x":1}}""")); k++) { }
        await Until(() => a.Closed, "flood ended");
        await Until(() => !b.Seen.ContainsKey(a.Id), "is gone");
        var c = await Join(at);
        for (var k = 0; k < 20000 && c.Raw(Frame(9, new byte[100])); k++) { }
        await Until(() => c.Closed, "flood of pings ended");
        Assert.False(b.Closed, "the other one stays");
        await Alive(at);
    }

    [Fact]
    public async Task RandomBytes()
    {
        var at = AtHome().Endpoints[0];
        var rnd = new Random(7);
        var good = Frame("""{"p":{"x":[1,2,{"a":"b"}]}}""");
        for (var i = 0; i < 400; i++)
        {
            using var c = i % 2 == 1 ? await RawPeer.Join(at, "crew-" + new string("abcde"[i % 5], 5)) : await RawPeer.Dial(at);
            byte[] b;
            if (i % 3 != 0)
            {
                b = [.. good];
                for (var k = 0; k < 3; k++) b[rnd.Next(b.Length)] = (byte)rnd.Next(256);
            }
            else
            {
                rnd.NextBytes(b = new byte[1 + rnd.Next(3000)]);
            }
            c.Raw(b);
            if (i % 7 == 0) await Task.Delay(5);
        }
        for (var i = 0; i < 100; i++)
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await s.ConnectAsync(at);
            var b = new byte[200];
            rnd.NextBytes(b);
            await s.SendAsync(b);
        }
        await Alive(at);
    }

    [Fact]
    public async Task BehindAProxy()
    {
        var at = OnServer().Endpoints[0];
        async Task<int> Code(Dictionary<string, string?> h)
        {
            using var c = await RawPeer.Dial(at, h);
            return c.Status;
        }
        Assert.Equal(101, await Code(Via("203.0.113.5")));
        Assert.Equal(403, await Code(Via("203.0.113.5", origin: $"http://{Site}")));
        Assert.Equal(403, await Code(Via("203.0.113.5", origin: "https://evil.example")));
        Assert.Equal(403, await Code(Via("203.0.113.5", "evil.example", "https://evil.example")));
        Assert.Equal(403, await Code(new() { ["Host"] = at.ToString(), ["Origin"] = $"http://{at}" }));
        var c = await Join(at, headers: Via("203.0.113.5"));
        var d = await Join(at, headers: Via("203.0.113.6"));
        c.Send("""{"p":{"x":1}}""");
        await Until(() => (int?)d.Of(c)?["x"] == 1, "exchange");
        for (var i = 0; i < 8; i++) Assert.Equal(101, (await Dial(at, Via("203.0.113.7"))).Status);
        Assert.Equal(503, await Code(Via("203.0.113.7")));
        Assert.Equal(503, await Code(Via("198.51.100.1, 203.0.113.7")));
        Assert.Equal(101, await Code(Via("203.0.113.7, 203.0.113.8")));
    }

    [Fact]
    public async Task ForwardedAddress_OnlyFromAKnownProxy()
    {
        // The proxy would be somebody else: everybody here is 127.0.0.1, whatever they write into the header.
        var at = OnServer(proxy: "10.0.0.0/8").Endpoints[0];
        for (var i = 0; i < 8; i++) Assert.Equal(101, (await Dial(at, Via($"203.0.113.{i}"))).Status);
        Assert.Equal(503, (await Dial(at, Via("203.0.113.99"))).Status);
    }

    [Fact]
    public async Task Server_AtMost128Connections()
    {
        var r = OnServer();
        for (var i = 0; i < 128; i++) Assert.Equal(101, (await Dial(r.Endpoints[0], Via($"203.0.113.{i / 8}"))).Status);
        Assert.Equal(503, (await Dial(r.Endpoints[0], Via("198.51.100.1"))).Status);
        Assert.Equal(128, r.Connections);
    }

    [Fact]
    public async Task Relay_RejectsCodeGuessing()
    {
        var at = OnServer().Endpoints[0];
        var key = new string('k', 48);
        var friend = await Join(at, "crew-hhhhh", key, Via("203.0.113.9"));
        var host = await Join(at, headers: Via("203.0.113.5"));
        for (var i = 0; i < 9; i++) (await Join(at, "crew-aaaa" + (char)('a' + i), headers: Via("203.0.113.9"))).Dispose();
        // Joining an existing room costs nothing.
        (await Join(at, headers: Via("203.0.113.9"))).Dispose();
        async Task<int> Try(string room, string from, string? k = null)
        {
            using var c = await RawPeer.Dial(at, Via(from));
            c.Send(k is null ? $$"""{"j":"{{room}}"}""" : $$"""{"j":"{{room}}","k":"{{k}}"}""");
            await Until(() => c.Id.Length > 0 || c.Closed, "answer");
            return c.Code;
        }
        // The eleventh miss. A hit is refused in the same way, so nobody learns which codes exist.
        Assert.Equal(Relay.TooMany, await Try("crew-zzzz2", "203.0.113.9"));
        Assert.Equal(Relay.TooMany, await Try(Room, "203.0.113.9"));
        // Others are not affected, and whoever has a seat gets back to it.
        Assert.Equal(0, await Try(Room, "203.0.113.10"));
        Assert.Equal(0, await Try("crew-hhhhh", "203.0.113.9", key));
        Assert.False(host.Closed);
        await friend.Closes(4002, "same key");
    }

    [Fact]
    public async Task KeepsNothing()
    {
        var r = AtHome();
        var a = await Join(r.Endpoints[0]);
        a.Send("""{"p":{"x":1}}""");
        Assert.Equal(1, r.Rooms);
        a.Dispose();
        await Until(() => r.Rooms == 0 && r.Connections == 0, "empty");
        Assert.Empty((await Join(r.Endpoints[0])).Seen);
    }
}

// Long waits: a class each, so that they run at the same time.

public sealed class RelaySilentTests : RelayBench
{
    [Fact, Trait("Suite", "relay"), Trait("Category", "Long")]
    public async Task SilentConnection_IsClosedAfterTenSeconds()
    {
        var at = AtHome().Endpoints[0];
        var silent = await Dial(at);
        var joined = await Join(at);
        await Until(() => silent.Closed, "silent", 17000);
        Assert.Equal(1008, silent.Code);
        Assert.False(joined.Closed);
    }
}

public sealed class RelayDeafTests : RelayBench
{
    [Fact, Trait("Suite", "relay"), Trait("Category", "Long")]
    public async Task Deaf_IsDroppedAfterFortySeconds()
    {
        var at = AtHome().Endpoints[0];
        var deaf = await Join(at, deaf: true);
        var b = await Join(at);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Until(() => deaf.Closed, "dropped", 52000);
        Assert.True(clock.Elapsed.TotalSeconds > 38, $"after {clock.Elapsed.TotalSeconds:0} s");
        Assert.False(b.Closed);
        Assert.True(b.Pings >= 2);
    }
}

public sealed class RelaySlowReaderTests : RelayBench
{
    /// <summary>Six players with large packets, one of them does not read for 20 s: no backlog in the relay, and it catches up.</summary>
    [Fact, Trait("Suite", "relay"), Trait("Category", "Long")]
    public async Task SlowReader_CostsNoMemory()
    {
        var at = AtHome().Endpoints[0];
        var c = new List<RawPeer>();
        for (var i = 0; i < 6; i++) c.Add(await Join(at));
        var lazy = await Join(at);
        var quick = await Join(at);
        lazy.Pause(true);
        var big = new string('y', 5500);
        long start = GC.GetTotalMemory(true), messages = quick.Count, bytes = quick.Bytes;
        for (var k = 0; k < 500; k++)
        {
            foreach (var x in c) x.Send(P($$"""{"k":{{k}},"big":"{{big}}"}"""));
            await Task.Delay(40);
        }
        await Until(() => c.All(x => (int?)quick.Of(x)?["k"] == 499), "the quick one has everything");
        long received = quick.Bytes - bytes, before = lazy.Bytes;
        lazy.Pause(false);
        await Until(() => c.All(x => (int?)lazy.Of(x)?["k"] == 499), "the slow one catches up");
        // The buffers of the system hold some MB.
        Assert.True(lazy.Bytes - before < received * 0.7, $"backlog: {lazy.Bytes - before} of {received} bytes");
        Assert.True((quick.Count - messages) / 20.0 <= 32, "too often");
        _ = start;
        await Alive(at);
    }
}
