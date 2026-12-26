using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;

namespace Echolot.Tests.Crew;

/// <summary>What the review of G2 found: each of these went wrong once.</summary>
public sealed class RelayHarshTests : LinkBench
{
    /// <summary>The thread of the game that stands still: nobody carries out what is posted to it.</summary>
    private sealed class Asleep : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    /// <summary>The relay at home lives in the game of the host and must go on while that game loads.</summary>
    [Fact]
    public void The_relay_does_not_need_the_thread_that_started_it()
    {
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new Asleep());
        Relay relay;
        try
        {
            relay = AtHome();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
        var at = relay.Endpoints[0];
        ILink a = Join(To(at), "AB3CD"), b = Join(To(at), "AB3CD");
        a.Set(new JsonObject { ["n"] = 1 });
        Until(() => Turn(b) == 1, "state");
    }

    private static string Deep(int levels) => "{\"p\":{\"n\":" + new string('[', levels) + new string(']', levels) + "}}";

    /// <summary>One player shows something nested very deeply: newcomers still get in, and the states of all others arrive.</summary>
    [Theory]
    [InlineData(20)]
    [InlineData(61)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(2500)]
    public void Deeply_nested_states_hurt_nobody(int levels)
    {
        var at = AtHome().Endpoints[0];
        var joining = Join(at);
        Until(() => joining.IsCompleted, "raw peer");
        _peers[0].Send(Deep(levels));
        Play(100);
        ILink a = Join(To(at), "AB3CD"), b = Join(To(at), "AB3CD");
        for (var n = 1; n <= 5; n++)
        {
            _peers[0].Send(Deep(levels));
            a.Set(new JsonObject { ["n"] = n });
            Until(() => Others(b).Any(p => p.Data["n"] is JsonValue v && v.GetValue<int>() == n), "state " + n);
        }
    }

    /// <summary>Another relay, for example the old one, may let such a state through; then only this one counts as nothing.</summary>
    [Theory]
    [InlineData(70)]
    [InlineData(2500)]
    public void A_deep_state_from_another_relay_does_not_cover_the_others(int levels)
    {
        var text = System.Text.Encoding.UTF8.GetBytes("{\"w\":\"me\",\"s\":{\"bad\":" + Deep(levels) + ",\"good\":{\"x\":1}}}");
        var states = RelayLink.Split(text);
        Assert.Equal("me", states!.Value.Me);
        Assert.Equal(["bad", "good"], states.Value.States.Select(s => s.Id));
        Assert.Empty(states.Value.States[0].Data!);
        Assert.Equal(1, (int)states.Value.States[1].Data!["x"]!);
    }

    [Fact]
    public void Half_a_character_as_a_key_is_refused_properly()
    {
        var at = AtHome().Endpoints[0];
        var joining = Join(at);
        Until(() => joining.IsCompleted, "raw peer");
        _peers[0].Send("""{"\ud800":1}""");
        Until(() => _peers[0].Closed, "closed");
        Assert.Equal(1007, _peers[0].Code);
    }

    /// <summary>Two games on one computer carry a ship each: the second takes another port.</summary>
    [Fact]
    public void Two_ships_on_one_computer_have_two_ports()
    {
        HomeNet a = new(), b = new();
        try
        {
            Join(a, "AB3CD");
            Join(b, "XY2ZK");
            Assert.NotEqual(a.Port, b.Port);
        }
        finally
        {
            a.Close();
            b.Close();
        }
    }

    [Fact]
    public void After_the_end_the_port_can_be_used_again_at_once()
    {
        var at = new IPEndPoint(IPAddress.Loopback, FreePort());
        for (var i = 0; i < 3; i++)
        {
            using var relay = Relay.Start(new RelayOptions { Listen = [at] });
            Join(To(at), "AB3CD").Leave();
        }
    }

    /// <summary>The last state and the goodbye still arrive when somebody closes the window.</summary>
    [Fact]
    public void The_last_state_arrives_when_leaving()
    {
        var at = AtHome().Endpoints[0];
        // By hand, because the client only shows the newest state.
        var joining = Join(at);
        Until(() => joining.IsCompleted, "raw peer");
        var arrived = 0;
        for (var i = 1; i <= 20; i++)
        {
            var net = To(at);
            var link = Join(net, "AB3CD");
            link.Set(new JsonObject { ["n"] = i });
            link.Set(new JsonObject { ["bye"] = i });
            link.Leave();
            net.Close(wait: 1000);
            var n = i;
            Until(() => !_peers[0].Seen.ContainsKey(link.Me), "gone " + i, 1000);
            if (_peers[0].Any(m => m["s"]?[link.Me]?["bye"] is { } bye && (int)bye == n)) arrived++;
        }
        Assert.Equal(20, arrived);
    }

    /// <summary>The program may not hang because of a relay that is gone.</summary>
    [Fact]
    public void Waiting_for_the_goodbye_has_a_limit()
    {
        var relay = AtHome();
        var net = To(relay.Endpoints[0]);
        Join(net, "AB3CD");
        relay.Dispose();
        var clock = Stopwatch.StartNew();
        net.Close(wait: 300);
        Assert.InRange(clock.ElapsedMilliseconds, 0, 900);
    }

    /// <summary>Connections that say nothing: from one other computer they may not keep the host out of its own ship.</summary>
    [Fact]
    public void Silent_strangers_do_not_lock_out_the_host()
    {
        if (Own is null) return;
        var relay = AtHome();
        var silent = new List<Socket>();
        try
        {
            for (var i = 0; i < 40; i++)
            {
                var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                silent.Add(s);
                // From its own network address, not from 127.0.0.1.
                s.Bind(new IPEndPoint(Own, 0));
                s.Connect(relay.Endpoints[1]);
            }
            Play(200);
            Assert.True(Join(To(relay.Endpoints[0]), "AB3CD").Up);
        }
        finally
        {
            foreach (var s in silent) s.Dispose();
        }
    }

    /// <summary>A provider gives a customer up to 65,536 networks of IPv6: together they still get only a part of the places.</summary>
    [Fact]
    public async Task One_customer_with_many_IPv6_networks_does_not_take_every_place()
    {
        var at = OnServer().Endpoints[0];
        var got = 0;
        for (var i = 0; i < 128; i++) if ((await Dial(at, Via($"2001:db8:7:{i / 4:x}::{i % 4 + 1:x}"))).Status == 101) got++;
        Assert.Equal(32, got);
        Assert.Equal(101, (await Dial(at, Via("2001:db8:8::1"))).Status);
    }

    [Fact]
    public async Task One_customer_with_many_IPv6_networks_cannot_guess_more()
    {
        var at = OnServer(misses: 2).Endpoints[0];
        var closed = 0;
        for (var i = 0; i < 12; i++)
        {
            var p = await Dial(at, Via($"2001:db8:7:{i:x}::1"));
            p.Send($$"""{"j":"crew-{{"abcdefghjkmn"[i]}}2345"}""");
            await RawPeer.Until(() => p.Id.Length > 0 || p.Closed, "answer");
            if (p.Closed && p.Code == 4029) closed++;
            p.Dispose();
        }
        Assert.Equal(4, closed);
    }
}
