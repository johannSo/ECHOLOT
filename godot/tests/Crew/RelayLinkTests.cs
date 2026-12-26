using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;

namespace Echolot.Tests.Crew;

/// <summary>The client of the game against a relay: port of the checks of lan.ts in tests/relay.mjs. The test is the thread of the game.</summary>
public abstract class LinkBench : RelayBench
{
    protected static readonly Stopwatch Clock = Stopwatch.StartNew();

    /// <summary>Another test may have left the queue of its game on this thread, and that one hands errors on to its game.</summary>
    protected LinkBench() => TaskQueue.Current = new TaskQueue();

    /// <summary>One turn of the game after the other until it is so.</summary>
    protected static void Until(Func<bool> done, string what, int ms = 4000, Action? turn = null)
    {
        var end = Clock.ElapsedMilliseconds + ms;
        while (true)
        {
            TaskQueue.Current.Run();
            turn?.Invoke();
            if (done()) return;
            Assert.True(Clock.ElapsedMilliseconds < end, "Took too long: " + what);
            Thread.Sleep(5);
        }
    }

    protected static void Play(int ms, Action? turn = null)
    {
        var end = Clock.ElapsedMilliseconds + ms;
        Until(() => Clock.ElapsedMilliseconds >= end, "", ms + 1000, turn);
    }

    protected static ILink Join(INet net, string code)
    {
        var t = net.Join(code);
        Until(() => t.IsDone, "join", 12000);
        return t.Value;
    }

    protected static JoinFail Fails(INet net, string code, int ms = 12000)
    {
        var t = net.Join(code);
        Until(() => t.IsDone, "refusal", ms);
        return Assert.IsType<JoinRefused>(t.Error).Why;
    }

    protected static INet To(IPEndPoint at) => Nets.OpenNet(new Home(new HomeAddress(at.Address, at.Port)));

    protected static IReadOnlyList<PeerInfo> Others(ILink l) => [.. l.Peers().Where(p => !p.Me)];

    protected static long Turn(ILink of) => Others(of).Select(p => (long?)p.Data["n"] ?? -1).DefaultIfEmpty(-1).Min();
}

public sealed class RelayLinkTests : LinkBench
{
    [Fact]
    public void Exchange()
    {
        var at = AtHome().Endpoints[0];
        ILink a = Join(To(at), "AB3CD"), b = Join(To(at), "ab3cd");
        Assert.NotEqual(a.Me, b.Me);
        Assert.Empty(a.Peers()[0].Data);
        Assert.True(a.Peers()[0].Me);
        a.Set(new JsonObject { ["x"] = 1, ["y"] = 2 });
        a.Set(new JsonObject { ["y"] = null, ["z"] = new JsonArray(3) });
        Until(() => Others(b) is [{ } p] && p.Data.ContainsKey("z"), "state");
        Assert.Equal("""{"x":1,"z":[3]}""", Others(b)[0].Data.ToJsonString());
        Assert.Same(b.Peers(), b.Peers());
        // Too large: stays here, and the line goes on.
        a.Set(new JsonObject { ["big"] = new string('x', 6000) });
        Assert.Equal(1, ((RelayLink)a).TooLarge);
        a.Set(new JsonObject { ["big"] = null, ["ok"] = 1 });
        Until(() => Others(b)[0].Data.ContainsKey("ok"), "afterwards");
        a.Leave();
        Until(() => b.Peers().Count == 1, "goodbye");
        Assert.False(a.Up);
        Assert.Empty(a.Peers());
    }

    [Fact]
    public void Full()
    {
        var at = AtHome().Endpoints[0];
        for (var i = 0; i < 8; i++) Join(To(at), "AB3CD");
        Assert.Equal(JoinFail.Refused, Fails(To(at), "AB3CD"));
    }

    /// <summary>A game that shows nonsense: the others see it as somebody without a state, and nobody else suffers.</summary>
    [Fact]
    public void Nonsense_HurtsNobody()
    {
        var at = AtHome().Endpoints[0];
        var joining = Join(at);
        Until(() => joining.IsCompleted, "raw peer");
        var bad = _peers[0];
        bad.Send("""{"p":{"x":1,"x":2}}""");
        ILink a = Join(To(at), "AB3CD"), b = Join(To(at), "AB3CD");
        a.Set(new JsonObject { ["n"] = 1 });
        Until(() => Others(b).Any(p => p.Data.ContainsKey("n")), "state");
        Assert.Empty(Others(b).Single(p => p.Id == bad.Id).Data);
    }

    [Fact]
    public void NobodyThere_And_NotSetUp()
    {
        Assert.Equal(JoinFail.Lost, Fails(To(new IPEndPoint(IPAddress.Loopback, 1)), "AB3CD"));
        Assert.Equal("", Nets.BuiltInRelay);
        Assert.Equal(JoinFail.NotSetUp, Fails(Nets.OpenNet(new Online()), "AB3CD"));
    }

    [Fact]
    public void TooManyWrongCodes()
    {
        var at = OnServerFor("http://127.0.0.1", 3);
        for (var i = 0; i < 3; i++) Join(To(at), "AAAA" + "ABC"[i]).Leave();
        Assert.Equal(JoinFail.TooOften, Fails(To(at), "AAAAD"));
    }

    private IPEndPoint OnServerFor(string url, int misses)
    {
        var port = FreePort();
        return Keep(Relay.Start(RelayOptions.Server(new(IPAddress.Loopback, port), new Uri($"{url}:{port}"), []) with { EmptyJoinsPerMinute = misses })).Endpoints[0];
    }

    [Fact]
    public void Home_ListensOnlyWhileAShipIsOpen()
    {
        bool Answers(IPAddress ip, int port)
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                s.Connect(ip, port);
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }
        var net = (HomeNet)Nets.OpenNet(new Home());
        Assert.False(net.Listening);
        Assert.Empty(net.Addresses);
        var host = Join(net, "AB3CD");
        Assert.True(net.Listening);
        if (Own is not null)
        {
            var address = net.Addresses[0].Address;
            Assert.Equal(Own, address.Ip);
            Assert.True(Answers(address.Ip, address.Port));
            var friend = Join(Nets.OpenNet(new Home(HomeAddress.Parse(address.ToString(), out _))), "AB3CD");
            host.Set(new JsonObject { ["x"] = 1 });
            Until(() => Others(friend) is [{ } p] && p.Data.ContainsKey("x"), "state");
            net.Close();
            Until(() => !Answers(address.Ip, address.Port), "closed");
            friend.Leave();
        }
        net.Close();
        Assert.False(net.Listening);
        Assert.False(host.Up);
    }

    [Fact]
    public void Addresses()
    {
        static OwnAddress A(string name, string ip) => new(name, IPAddress.Parse(ip));
        // The list of tests/relay.mjs.
        var sorted = Nets.Usable([
            A("lo", "127.0.0.1"), A("VirtualBox Host-Only", "192.168.56.1"), A("vEthernet (Default Switch)", "172.28.0.1"), A("docker0", "172.17.0.1"),
            A("tailscale0", "100.101.2.3"), A("utun3", "10.8.0.2"), A("WLAN", "192.168.1.20"), A("Hamachi", "25.1.2.3"), A("ppp0", "84.1.2.3"),
            A("eth9", "172.32.0.1"), A("eth8", "100.128.0.1"), A("eth7", "fe80::1"),
        ]);
        Assert.Equal(["192.168.1.20", "10.8.0.2", "100.101.2.3", "25.1.2.3", "192.168.56.1", "172.28.0.1", "172.17.0.1"], sorted.Select(a => a.Ip.ToString()));

        Assert.Equal("192.168.1.20", HomeAddress.Parse(" 192.168.1.20 ", out _)?.ToString());
        Assert.Equal("192.168.1.20:4281", HomeAddress.Parse("http://192.168.1.20:4281/#crew=ab3cd", out var code)?.ToString());
        Assert.Equal("AB3CD", code);
        foreach (var bad in new[] { "", "192.168.1", "192.168.1.300", "192.168.1.20:99999", "friend", "https://192.168.1.20", "192.168.1.20/x" }) Assert.Null(HomeAddress.Parse(bad, out _));

        Assert.Equal("wss://relay.example.com/__crew", Nets.RelayAddress("relay.example.com")?.ToString());
        Assert.Equal("wss://relay.example.com/__crew", Nets.RelayAddress("wss://relay.example.com/__crew")?.ToString());
        Assert.Equal("ws://127.0.0.1:8080/__crew", Nets.RelayAddress("ws://127.0.0.1:8080")?.ToString());
        foreach (var bad in new[] { "", "ws://relay.example.com/__crew", "https://relay.example.com", "wss://relay.example.com/x", "wss://a:b@relay.example.com", "::" }) Assert.Null(Nets.RelayAddress(bad));

        for (var i = 0; i < 200; i++) Assert.True(Nets.IsCode(Nets.NewCode()));
        Assert.False(Nets.IsCode("AB3CD\n"));
        Assert.False(Nets.IsCode("ab3cd"));
    }

    [Fact]
    public void OldRelay_StartMjs()
    {
        using var old = new OldRelay(FreePort());
        ILink a = Join(To(old.At), "AB3CD"), b = Join(To(old.At), "AB3CD");
        a.Set(new JsonObject { ["x"] = 0.1, ["t"] = "ä€😀" });
        Until(() => Others(b) is [{ } p] && (string?)p.Data["t"] == "ä€😀" && (double?)p.Data["x"] == 0.1, "state");
        b.Set(new JsonObject { ["y"] = 1 });
        Until(() => Others(a) is [{ } p] && p.Data.ContainsKey("y"), "and back");
        for (var i = 0; i < 6; i++) Join(To(old.At), "AB3CD");
        Assert.Equal(JoinFail.Refused, Fails(To(old.At), "AB3CD"));
        a.Leave();
        Until(() => Others(b).All(p => p.Id != a.Me), "goodbye");
    }
}

/// <summary>
/// Tests that look at the real clock run while no other test does: many of them at once hold up the threads of the whole program, and then
/// a timer of the connection goes off seconds late.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RealClock
{
    public const string Name = "Real clock";
}

[Collection(RealClock.Name)]
public sealed class RelayUnreachableTests : LinkBench
{
    /// <summary>Somebody takes the call and says nothing, as behind many firewalls: the longest way to notice it.</summary>
    [Fact, Trait("Suite", "relay"), Trait("Category", "Long")]
    public void Relay_Unreachable_SaysSoWithin10s()
    {
        using var mute = new TcpListener(IPAddress.Loopback, 0);
        mute.Start();
        var from = Clock.ElapsedMilliseconds;
        Assert.Equal(JoinFail.Lost, Fails(To((IPEndPoint)mute.LocalEndpoint), "AB3CD"));
        Assert.True(Clock.ElapsedMilliseconds - from < 10000, $"{Clock.ElapsedMilliseconds - from} ms");
    }
}

[Collection(RealClock.Name)]
public sealed class RelayRestartTests : LinkBench
{
    /// <summary>The relay is gone for 5 s and starts anew, without any memory of the crew: everybody is the same again, with the whole state.</summary>
    [Fact, Trait("Suite", "relay"), Trait("Category", "Long")]
    public void Relay_Restart_PlayersReturn()
    {
        var port = FreePort();
        Relay New() => Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, port)] });
        var relay = New();
        var links = Enumerable.Range(0, 4).Select(_ => Join(To(new(IPAddress.Loopback, port)), "AB3CD")).ToArray();
        var ids = links.Select(l => l.Me).ToArray();
        var ended = 0;
        foreach (var (i, l) in links.Index())
        {
            l.Set(new JsonObject { ["i"] = i });
            l.OnEnd(_ => ended++);
        }
        long cut = 0, down = 0;
        void Turn()
        {
            foreach (var l in links) l.Set(new JsonObject { ["n"] = Clock.ElapsedMilliseconds });
            if (cut > 0 && down == 0 && !links[0].Up) down = Clock.ElapsedMilliseconds;
            Thread.Sleep(30);
        }
        Play(500, Turn);
        cut = Clock.ElapsedMilliseconds;
        relay.Dispose();
        Play(5000, Turn);
        Assert.InRange(down - cut, 2900, 4500);
        Assert.All(links, l => Assert.Equal(3, Others(l).Count));
        relay = Keep(New());
        var back = Clock.ElapsedMilliseconds;
        // Who is back first sees the others only as they come in one after the other.
        Until(() => links.All(l => l.Up && Others(l).Count == 3 && LinkBench.Turn(l) > back), "everybody back", 15000, Turn);
        Assert.Equal(ids, links.Select(l => l.Me));
        Assert.Equal(0, ended);
        Assert.All(links, l => Assert.Equal(3, Others(l).Select(p => p.Id).Intersect(ids).Count()));
        Assert.Equal(3, links.Select((_, i) => i).Count(i => i != 0 && Others(links[0]).Any(p => (int?)p.Data["i"] == i)));
    }

    /// <summary>The program of the relay stands still, but its lines stay open: noticed by the silence.</summary>
    [Fact, Trait("Suite", "relay"), Trait("Category", "Long")]
    public void Relay_StandsStill_PlayersReturn()
    {
        if (OperatingSystem.IsWindows()) return;
        using var old = new OldRelay(FreePort());
        ILink a = Join(To(old.At), "AB3CD"), b = Join(To(old.At), "AB3CD");
        string[] ids = [a.Me, b.Me];
        void Turn()
        {
            a.Set(new JsonObject { ["n"] = Clock.ElapsedMilliseconds });
            b.Set(new JsonObject { ["n"] = Clock.ElapsedMilliseconds });
            Thread.Sleep(30);
        }
        Play(300, Turn);
        old.Signal("STOP");
        Until(() => !a.Up, "silence noticed", 20000, Turn);
        old.Signal("CONT");
        var back = Clock.ElapsedMilliseconds;
        Until(() => a.Up && LinkBench.Turn(a) > back && LinkBench.Turn(b) > back, "back", 12000, Turn);
        Assert.Equal((ids[0], ids[1]), (a.Me, b.Me));
    }

    /// <summary>A manipulated game sends what no text may contain: noticed when it arrives, not when the game reads it.</summary>
    [Theory]
    [InlineData("""{"v":[2,"fda046"],"h":1}""", 2)]
    [InlineData("""{"\ud800":1}""", 0)]
    [InlineData("""{"h":[2,"\ud800x"]}""", 0)]
    [InlineData("""{"m":[1,{"a":{"\udc00":1}}]}""", 0)]
    [InlineData("""{"a":1,"a":2}""", 0)]
    [InlineData("""{"m":[{"a":1,"a":2}]}""", 0)]
    [InlineData("[1]", 0)]
    public void Broken_text_counts_as_nothing(string state, int fields)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(state);
        Assert.Equal(fields, RelayLink.Read(doc.RootElement).Count);
    }
}

/// <summary>The relay of the browser version: start.mjs in a folder of its own with an empty page.</summary>
internal sealed class OldRelay : IDisposable
{
    private readonly Process _node;
    private readonly string _folder = Directory.CreateTempSubdirectory("echolot-relay").FullName;

    public OldRelay(int port)
    {
        At = new IPEndPoint(IPAddress.Loopback, port);
        Directory.CreateDirectory(Path.Combine(_folder, "dist"));
        File.WriteAllText(Path.Combine(_folder, "dist/index.html"), "<!doctype html><html><head></head><body></body></html>");
        File.Copy(Path.Combine(Golden.Root, "start.mjs"), Path.Combine(_folder, "start.mjs"));
        _node = Process.Start(new ProcessStartInfo("node", ["start.mjs", "--no-open"])
        {
            WorkingDirectory = _folder, Environment = { ["PORT"] = port.ToString() }, RedirectStandardOutput = true,
        })!;
        while (_node.StandardOutput.ReadLine() is { } line && !line.Contains("is running")) { }
    }

    public IPEndPoint At { get; }

    public void Signal(string name) => Process.Start("kill", [$"-{name}", _node.Id.ToString()]).WaitForExit();

    public void Dispose()
    {
        _node.Kill();
        _node.WaitForExit();
        Directory.Delete(_folder, true);
    }
}
