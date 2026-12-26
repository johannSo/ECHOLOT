using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;

namespace Echolot.Tests.Crew;

/// <summary>
/// Port of the checks of tests/crewunit.mjs that need several games at one table: slots, change of host, coming back, stages. This part:
/// lobby, keys for coming back, forged packets.
/// </summary>
public sealed partial class SessionTests
{
    private static JsonArray Array(params object?[] items) => [.. items.Select(x => x switch
    {
        null => (JsonNode?)0,
        JsonNode node => node,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        _ => JsonValue.Create(Convert.ToDouble(x)),
    })];

    private static void Do(CrewClient c, Action<ICrew> action) => c.Run(() => action(c.Crew));

    private static bool Aboard(CrewClient at, CrewClient who) => at.Crew.Members.Any(m => m.Peer == who.Id && !m.Lost);

    [Fact]
    public void Lobby_gives_slots_and_cards_removes_and_locks()
    {
        var t = new Table(5);
        for (var i = 0; i < 4; i++) t.Add(i == 0, "schluesselN" + i);
        t.Run(10, () => t.Here.TrueForAll(c => c.Crew.Members.Count == 4));
        var (a, b, c, d) = (t.All[0], t.All[1], t.All[2], t.All[3]);
        Assert.All(t.Here, x => Assert.Equal(4, x.Crew.Members.Count));
        Assert.Equal(4, t.Here.Select(x => x.Crew.Me).Distinct().Count());

        Do(b, x => x.Lobby.Pick(Who.Kim));
        Do(c, x => x.Lobby.Pick(Who.Kim));
        t.Run(3);
        Assert.Single(t.Here, x => x.Crew.My.Picked);
        Assert.Equal(4, a.Crew.Members.Select(m => m.Who).Distinct().Count());

        var e = t.Add(key: "schluesselN9");
        t.Run(9);
        Assert.Equal(Refusal.Full, e.Crew.Lobby.Refused);
        Assert.True(e.Crew.Lobby.Waiting);

        Do(a, x => x.Lobby.Kick(d.Crew.Me));
        t.Run(12);
        Assert.False(e.Crew.Lobby.Waiting, "The free slot is not given");
        Assert.True(d.Crew.Lobby.Waiting || d.Crew.Lobby.Refused is not null, "Removed and still there");
        Assert.DoesNotContain(a.Crew.Members, m => m.Peer == d.Id);

        Do(a, x => x.Lobby.Lock(true));
        t.Off(e);
        t.Run(25);
        var f = t.Add(key: "schluesselN8");
        t.Run(5);
        Assert.Equal(Refusal.Locked, f.Crew.Lobby.Refused);
        t.AssertClean();
    }

    [Fact]
    public void Keys_events_and_signals_reach_everybody()
    {
        var t = new Table(6).Start(3);
        var (a, b, c) = (t.All[0], t.All[1], t.All[2]);
        t.AssertSame();
        var got = new List<(int, EventKind, double)>();
        c.Crew.OnEvent((from, kind, v) => got.Add((from, kind, v[0])));
        Do(b, x =>
        {
            x.Claim("erst", 4.25);
            x.Signal(Signal.Skip, 3);
            x.Event(EventKind.Ping, 7);
            x.Event(EventKind.Ping, 8);
        });
        Assert.True(t.Run(3, () => a.Crew.Met("erst") is not null && c.Crew.Signals(Signal.Skip).ContainsKey(b.Crew.Me)), "Does not arrive");
        Do(b, x => x.Settle("erst", new Rec(1, [])));
        Assert.Null(b.Crew.Rec("erst"));
        Do(a, x => x.Settle("erst", x.Met("erst")!));
        Assert.True(t.Run(3, () => t.Here.TrueForAll(x => x.Crew.Rec("erst") is { V: [4.25, ..] } r && r.Slot == b.Crew.Me)), "The decision is missing");
        t.Run(1);
        Assert.Equal([(b.Crew.Me, EventKind.Ping, 7), (b.Crew.Me, EventKind.Ping, 8)], got);
        Do(a, x => x.Revoke("erst"));
        t.Run(1.5);
        Assert.All(t.Here, x => Assert.Null(x.Crew.Rec("erst")));

        b.Run(() =>
        {
            b.Bench.Scan.Done.Add("body_mars");
            b.G.Get<Core.Story.Logbook>("log")!.Unlock("body_mars");
        });
        static bool Knows(CrewClient x) => x.Bench.Scan.Done.Contains("body_mars") && x.G.Get<Core.Story.Logbook>("log")!.Has("body_mars");
        Assert.True(t.Run(12, () => t.Here.TrueForAll(Knows)), "Measured things stay with one");
        var clocks = t.Here.ConvertAll(x => x.Crew.Now());
        Assert.InRange(clocks.Max() - clocks.Min(), 0, 0.08);
        t.AssertClean();
    }

    [Fact]
    public void Key_for_coming_back_is_secret_and_counts_once()
    {
        const string name = "echolot.crew.key";
        // The key lies on the computer.
        var t = new Table(61, "lan");
        var shared = new MemoryStorage();
        var wire = new List<string>();
        var a = t.Add(true);
        var b = t.Add(storage: shared);
        Assert.True(t.Run(8, () => !b.Crew.Lobby.Waiting), "Does not get aboard");
        var first = shared.Get(name);
        var slot = b.Crew.Me;
        Assert.NotNull(first);
        Do(a, x => x.Lobby.Pick(Who.Mika));
        Do(b, x => x.Lobby.Pick(Who.Robin));
        t.Run(3);
        Do(a, x => x.Lobby.CastOff(CastOff.New));
        t.Run(15, () => t.Here.TrueForAll(c => c.Crew.At.No > 0));
        bool See()
        {
            foreach (var p in a.Link.Peers()) wire.Add(p.Data["h"]?.ToJsonString() ?? "");
            return false;
        }
        t.Run(3, See);
        Assert.DoesNotContain(wire, x => x.Contains(first));

        // A second game on the same computer.
        var second = t.Add(storage: shared, name: "Jo");
        Assert.True(t.Run(10, () => !second.Crew.Lobby.Waiting), "The second game does not get aboard");
        Assert.NotEqual(slot, second.Crew.Me);
        Assert.Equal(slot, b.Crew.Me);
        Assert.Contains(b.Crew.Members, m => m.Me);
        t.Off(second);
        shared.Set(name, first);
        t.Run(12);

        // The name alone is not enough.
        t.Off(b);
        t.Run(12);
        var thief = t.Add(name: "Jo");
        t.Run(20);
        Assert.False(thief.Crew.Me == slot && !thief.Crew.Lobby.Waiting, "The name alone is enough");
        t.Off(thief);
        t.Run(2);
        var again = t.Add(storage: shared, name: "Jo");
        t.Run(15, () => See() || !again.Crew.Lobby.Waiting);
        Assert.False(again.Crew.Lobby.Waiting, $"Does not come back: {again.Crew.Lobby.Refused}");
        Assert.Equal(slot, again.Crew.Me);
        t.Run(2);
        Assert.NotNull(shared.Get(name));
        Assert.NotEqual(first, shared.Get(name));
        t.AssertClean();
    }

    [Fact]
    public void Silent_lobby_on_a_slow_line_calls_nobody_mute()
    {
        // The relay reports only what changes.
        var t = new Table(67, "lan", new LoopOptions { Delay = (0.2, 1.2) }).Crewed(3, true);
        t.Run(5);
        var longest = 0.0;
        t.Run(120, () =>
        {
            foreach (var c in t.Here) foreach (var m in c.Crew.Members) if (!m.Me) longest = Math.Max(longest, m.Gap);
            return false;
        });
        Assert.InRange(longest, 0, 3);
        t.AssertClean();
    }

    /// <summary>Somebody without a game who claims to be the host.</summary>
    private static void Forge(Table t, ILink x, long epoch) => x.Set(new JsonObject
    {
        ["h"] = Array(CrewTables.Proto, Check.ContentHash, "de", "Eve", -1, 0, "fremderSchlu"),
        ["a"] = Array(Math.Floor(t.T * 10), 1),
        ["r"] = Array(epoch, Array(x.Me, 0, 0, 0), 0, 1, 0, Array(0, 0, 0, 0), new JsonArray()),
    });

    [Theory]
    [InlineData(71)]
    [InlineData(72)]
    [InlineData(73)]
    [InlineData(74)]
    public void Forged_host_in_the_lobby_is_not_believed(uint seed)
    {
        var t = new Table(seed, "lan");
        // Joined first: their id is the smaller one.
        var x = t.Hub.Net().Join("ABCDE").Value;
        t.Crewed(2, true);
        var (a, b) = (t.All[0], t.All[1]);
        bool Go()
        {
            Forge(t, x, 1);
            return false;
        }
        t.Run(12, Go);
        Assert.True(Aboard(a, b) && Aboard(b, a));
        Assert.Equal(a.Id, a.Session.HostId);
        Assert.Equal(a.Id, b.Session.HostId);
        var f = t.Add(name: "Ümit");
        Assert.True(t.Run(25, () => Go() || !f.Crew.Lobby.Waiting), "A friend waits in front of the wrong ship");
        Assert.Equal(a.Id, f.Session.HostId);
        t.AssertClean();
    }

    [Fact]
    public void Forged_host_on_the_way_and_whoever_is_left_out_hears_of_it()
    {
        // With a higher number, and the host is missing in the roster: that is believed (a new host), but whoever is missing hears of it soon.
        var t = new Table(75).Start(3);
        var (a, c) = (t.All[0], t.All[2]);
        JsonArray? r = null;
        c.Link.Forge = p =>
        {
            if (!p.ContainsKey("h")) return p;
            r ??= Array(
                a.Session.Top + 1, Array([.. a.Session.Roster.Peers.Select(x => x == a.Id ? null : x)]), c.Crew.Me, 9, 2 | (2 << 6) | (3 << 9),
                Array(0, 0, 0, 0), new JsonArray());
            p["r"] = r.DeepClone();
            return p;
        };
        Assert.True(t.Run(40, () => a.Session.Out), "Whoever falls out of the roster does not hear of it");
    }

    [Theory]
    [InlineData(1e9)]
    [InlineData(1099511627776.0)]
    [InlineData(9007199254740991.0)]
    public void Host_number_at_the_limit_does_not_block_a_change_of_host(double epoch)
    {
        var t = new Table(70).Start(3);
        var (a, b, c) = (t.All[0], t.All[1], t.All[2]);
        var on = true;
        c.Link.Forge = p =>
        {
            if (on && p.ContainsKey("h")) p["r"] = Array(epoch, Array([.. a.Session.Roster.Peers]), c.Crew.Me, 1, 2, Array(0, 0, 0, 0), new JsonArray());
            return p;
        };
        c.Session.SentAt = -1e9;
        t.Run(4);
        Assert.Equal(epoch, b.Link.Peers().Single(p => p.Id == c.Id).Data["r"]![0]!.GetValue<double>());
        Assert.Equal(a.Id, b.Session.HostId);
        Assert.InRange(b.Session.Top, 0, 100);
        t.Off(a);
        Assert.True(t.Run(40, () => b.Crew.Host || c.Crew.Host), "Nobody takes over");
        on = false;
        c.Link.Set(new JsonObject { ["r"] = null });
        t.Run(6);
        Assert.Single(t.Leads);
        Assert.InRange(t.Leads[0].Session.Roster.Epoch, 0, 1000);
        t.AssertSame();
        t.AssertClean();
    }
}
