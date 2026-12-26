using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Tests.Crew;

/// <summary>On the way: packets, ship and seat, away, leaving, own journeys.</summary>
public sealed partial class SessionTests
{
    private static readonly From Itself = new(0, true, null, _ => true);

    private static int Size(JsonNode node) => Encoding.UTF8.GetByteCount(JsJson.Write(node));

    private static JsonObject Own(CrewClient c) => c.Link.Peers().Single(p => p.Me).Data;

    /// <summary>Everything that can go into one packet of a host who also flies.</summary>
    private static void Fill(CrewClient c, Rng r, int keys, bool six)
    {
        double[] Six() => [.. Enumerable.Range(0, 6).Select(_ => -r.Next() * 12345.678901)];
        DVec3 Vec(double k) => new((r.Next() * 2 - 1) * k, (r.Next() * 2 - 1) * k, (r.Next() * 2 - 1) * k);
        DVec3 Spot(string body) => Vec(1).Normalized() * (Bodies.Get(body).R * (1 + r.Next() * 0.05) + 2);
        MachinePacket Machine(string id) => new()
        {
            Id = id, Phase = MachinePhase.Hammer, Awake = true, Open = true, Battery = true, Hits = 2, Need = 5, Target = 3, T = 98765.432, Ring = 98764.1,
            Pos = Spot(Check.MachineBody[id]), Fwd = Vec(1).Normalized(), Horn = 0.3, Fill = 0.7, Speed = 1.2, Listen = 12.5,
        };
        var x = c.Crew;
        for (var i = 0; i < 8; i++) x.Claim("sehr_langer_name_" + i, six ? Six() : [1.5, 2.5]);
        foreach (var name in Enum.GetValues<Signal>())
            if (name is not (Signal.Seat or Signal.Launch)) x.Signal(name, name == Signal.Course ? [3, 11] : [123]);
        for (var i = 0; i < 6; i++) x.Event(EventKind.Help, Six()[..4]);
        for (var i = 0; i < keys; i++) x.Settle($"entschieden_lang_{i:00}", new Rec(3, six ? Six() : i % 3 != 0 ? [] : [12.345678901, -122.34567, 0.5, 1.25]));
        x.Put(Feeds.Spoken, new SpokenPacket(99, Lines.Ids[^1], 98765.432, true));
        x.Put(Feeds.Storm, new StormPacket
        {
            Phase = "da", Fixed = [true, false, true], Loose = 1, State = 3, T = 98765.4, Lean = -0.3, FallX = 0.2, FallY = 0.4, Creak = 2, Missed = 17, CreakT = 300,
        });
        x.Put(Feeds.Ice, new IcePacket { State = "läuft", Live = 63, T = 123.4, Sample = 0.6, Hits = 17, Crack = [0.1, 0.2, 0.3, 0.4, 0.5, 0.6], Broken = 33 });
        x.Put(Feeds.Pieces, [.. Enumerable.Range(0, 6).Select(i => new IcePacketPiece(i, true, 9, 5, Vec(9), Vec(9), 2))]);
        x.Put(Feeds.Machines, [Machine("moon"), Machine("zwei")]);
        var place = Places.All.MaxBy(p => p.Id.Length)!;
        x.Put(Feeds.Cruise, new CruisePacket(
            99, "enceladus", place.Body, place.Id, 98765.432, 123.456, 2461234.567891, 0.123, Spot("enceladus") * 1000, new DQuat(0.5, -0.5, 0.5, -0.5)));
    }

    [Fact]
    public void Everything_said_at_once_fits_into_the_largest_packet()
    {
        var t = new Table(14, net: new LoopOptions()).Start(4);
        var a = t.All[0];
        var s = a.Session;
        var r = new Rng(11);
        var from = Itself with { Seat = s.Roster.Seat };
        // The largest card there is: 553 bytes in the reference run.
        var card = Convert.ToBase64String(new byte[552]);

        a.Run(() =>
        {
            s.Old = Enumerable.Range(0, 12).ToDictionary(i => "voriger_schlue_" + i, i => new Rec(1, i % 3 != 0 ? [] : [1.25, 2.5]));
            Fill(a, r, 12, false);
            (s.CardText, s.CardAt, s.SentAt) = (card, 1e9, -1e9);
            Assert.InRange(Size(s.Build(false)), 2500, Wire.Cap);
            s.Send("x");
        });
        Assert.DoesNotContain(a.Errors, x => x.StartsWith("Packet"));
        var usual = Own(a);
        var without = (JsonObject)usual.DeepClone();
        without.Remove("z");
        Assert.NotNull(Check.Packet(without, from));

        a.Run(() =>
        {
            Fill(a, r, 24, true);
            s.Old = Enumerable.Range(0, 24).ToDictionary(i => "voriger_schlue_" + i, _ => new Rec(1, [.. Enumerable.Range(0, 6).Select(_ => -r.Next() * 12345.678901)]));
            Assert.True(Size(s.Build(false)) > Wire.Cap);
            s.Send("y");
        });
        var cut = Own(a);
        Assert.NotSame(usual, cut);
        foreach (var key in new[] { "h", "p", "u", "r" }) Assert.True(cut.ContainsKey(key), "Sign of life is missing: " + key);
        Assert.InRange(Size(cut), 1, Wire.Cap);
        cut = (JsonObject)cut.DeepClone();
        cut.Remove("z");
        Assert.NotNull(Check.Packet(cut, from));
        Assert.False(t.Hub.Touched);
    }

    /// <summary>Flies in circles.</summary>
    private static bool Fly(Table t, CrewClient c)
    {
        var w = t.T * 0.4;
        c.G.Ship.Decoupled = true;
        c.G.Ship.Vel = new DVec3(120 * Math.Cos(w), 40, 120 * Math.Sin(w));
        return false;
    }

    private static double ToSegment(in DVec3 p, in DVec3 a, in DVec3 b)
    {
        var w = b - a;
        var k = w.LengthSq > 0 ? MathX.Saturate((p - a).Dot(w) / w.LengthSq) : 0;
        return a.AddScaled(w, k).DistanceTo(p);
    }

    [Fact]
    public void Others_see_the_ship_on_its_path_and_the_seat_changes_hands()
    {
        const double v = 126;
        var t = new Table(30).Start(3);
        var (a, b) = (t.All[0], t.All[1]);
        var path = new List<(double T, DVec3 Pos)>();
        double error = 0, jump = 0;
        DVec3? last = null;
        Assert.True(a.Crew.Pilot && !b.Crew.Pilot, "Mika does not fly");
        t.Run(3, () => Fly(t, a));
        var t0 = t.T;
        t.Run(8, () =>
        {
            path.Add((a.Crew.Now(), a.G.Ship.Pos));
            var shown = b.G.Ship.Pos;
            if (t.T >= t0 + 1)
            {
                var off = double.PositiveInfinity;
                for (var i = 1; i < path.Count; i++)
                    if (path[i].T > b.Crew.Now() - 1) off = Math.Min(off, ToSegment(shown, path[i - 1].Pos, path[i].Pos));
                error = Math.Max(error, off);
                if (last is { } was) jump = Math.Max(jump, was.DistanceTo(shown));
                last = shown;
            }
            return Fly(t, a);
        });
        Assert.InRange(error, 0, 0.5);
        Assert.InRange(jump, 0, v * Table.Dt * 1.5 + 0.5);

        Do(b, x => x.TakeSeat());
        t.Run(3);
        Assert.True(a.Crew.Pilot && !b.Crew.Pilot, "The seat is gone without consent");
        var at = a.G.Ship.Pos;
        Do(a, x => x.LeaveSeat());
        Assert.True(t.Run(4, () => b.Crew.Pilot && !a.Crew.Pilot), "The seat does not change hands");
        t.Run(1.5);
        Assert.Single(t.Here, x => x.Crew.Pilot);
        Assert.InRange(a.G.Ship.Pos.DistanceTo(b.G.Ship.Pos), 0, v * 0.5 + 1);
        Assert.InRange(at.DistanceTo(b.G.Ship.Pos), 0, v * 6 + 20);
        t.Off(b);
        var t1 = t.T;
        Assert.True(t.Run(30, () => a.Crew.Pilot), "Nobody flies on");
        Assert.InRange(t.T - t1, 0, 6);
        t.AssertClean();
    }

    private static T Hidden<T>(object of, string field) => (T)Field(of, field).GetValue(of)!;

    private static FieldInfo Field(object of, string field) =>
        of.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance) ?? throw new InvalidOperationException($"No field {field} (part of the co-op flight)");

    [Fact]
    public void Cruise_is_the_same_flight_for_all()
    {
        var t = new Table(30).Start(3);
        var (a, c) = (t.All[0], t.All[2]);
        Cruise Of(CrewClient x) => x.G.Get<Cruise>("cruise")!;
        t.Run(3);
        Assert.False(c.Run(() => Of(c).Start(new TravelTarget("mars"))), "A passenger starts");
        Assert.True(a.Run(() => Of(a).Start(new TravelTarget("moon"))), "The cruise does not start");
        Assert.True(t.Run(5, () => Of(c).Active), "A passenger stays behind");
        t.Run(4);
        Assert.InRange(Math.Abs(Hidden<double>(Of(a), "_t") - Hidden<double>(Of(c), "_t")), 0, 0.35);
        a.Run(() => Of(a).Skip());
        Assert.True(
            t.Run(40, () => t.Here.TrueForAll(x => x.G.Mode == "flight" && x.G.World.Ref.Id == "moon")),
            "Arrival " + string.Join(' ', t.Here.Select(x => x.G.Mode + x.G.World.Ref.Id)));
        t.Run(4);
        Assert.InRange(a.G.Ship.Pos.DistanceTo(c.G.Ship.Pos), 0, a.G.Ship.Speed * 0.5 + 1);
        Assert.InRange(Math.Abs(a.G.World.Jd - c.G.World.Jd) * 86400, 0, 5);

        // The pilot does not know the flight before (started again), and their ground still loads: the others fly along and do not arrive
        // before them.
        Field(Of(a), "_lastSeq").SetValue(Of(a), 0);
        Do(a, x => x.Put(Feeds.Cruise, null));
        Field(Of(a), "_net").SetValue(Of(a), null);
        a.Bench.GroundReady = false;
        Assert.True(a.Run(() => Of(a).Start(new TravelTarget("mars"))), "The second cruise does not start");
        Assert.True(t.Run(5, () => Of(c).Active), "The second time a passenger stays behind");
        double arrivedA = 0, arrivedC = 0;
        t.Run(60, () =>
        {
            if (arrivedA == 0 && a.G.Mode == "flight") arrivedA = t.T;
            if (arrivedC == 0 && c.G.Mode == "flight") arrivedC = t.T;
            return arrivedA > 0 && arrivedC > 0;
        });
        Assert.True(arrivedA > 0 && arrivedC > 0, "The second cruise does not end");
        Assert.InRange(Math.Abs(arrivedA - arrivedC), 0, 0.6);
        t.AssertClean();
    }

    [Fact]
    public void Away_back_again_broken_data_and_leaving()
    {
        var t = new Table(33).Start(3);
        var (a, b, c) = (t.All[0], t.All[1], t.All[2]);
        static void Wake(params CrewClient[] all)
        {
            foreach (var x in all) x.G.Input.MouseDX += 4;
        }
        Member Seen() => a.Crew.Members.Single(m => m.Slot == c.Crew.Me);
        Assert.True(t.Run(130, () =>
        {
            Wake(a, b);
            return Seen().Away;
        }), $"Not away after {c.Crew.My.Idle:0} s");
        Assert.Equal(2, a.Crew.Active.Count);
        Assert.False(a.Crew.My.Away || b.Crew.My.Away);
        for (var i = 0; i < 3; i++)
        {
            Wake(c);
            t.Run(1);
        }
        Assert.Equal(3, a.Crew.Active.Count);

        // A stranger who claims to be the host and otherwise sends nonsense.
        Do(a, x => x.Lobby.Lock(true));
        t.Run(1);
        var n = t.Hub.Net().Join("ABCDE").Value;
        var hello = (JsonArray)Own(b)["h"]!.DeepClone();
        hello[6] = "fremderSchlu";
        for (var i = 0; i < 40; i++)
        {
            n.Set(new JsonObject
            {
                ["h"] = hello.DeepClone(), ["z"] = "x", ["s"] = Array(1), ["a"] = Array(i, 1),
                ["r"] = Array(a.Session.Top + 3, Array(n.Me, a.Id, b.Id, c.Id), 0, 1, 2, Array(0, 0, 0, 0), new JsonArray()),
            });
            t.Run(0.1, () =>
            {
                Wake(a, b, c);
                return false;
            });
        }
        Assert.Equal([a], t.Leads);
        t.AssertSame();

        Do(c, x => x.Leave());
        var t0 = t.T;
        t.Run(3, () => a.Crew.Members.All(m => m.Slot != c.Crew.Me || m.Lost));
        Assert.InRange(t.T - t0, 0, 1.5);
        t.Run(1);
        Assert.Equal(1, c.Lefts);
        Assert.NotNull(c.Storage.Get(CoopSaves.NewestKey));
        c.Gone = true;
        Assert.Equal(2, a.Crew.Active.Count);
        t.AssertClean();
    }

    [Fact]
    public void Removed_or_line_dead_goes_on_alone()
    {
        var t = new Table(40).Start(3);
        var (a, b, c) = (t.All[0], t.All[1], t.All[2]);
        Do(a, x => x.Lobby.Kick(c.Crew.Me));
        t.Run(6);
        Assert.True(c.Crew.Host && c.Crew.Pilot, "Removed, but not alone");
        Assert.Equal(1, c.Crew.N);
        Assert.Single(c.Crew.Members);
        Assert.Equal(2, a.Crew.Members.Count);
        Assert.Equal(2, t.Leads.Count);
        Do(c, x => x.Settle("x", new Rec(c.Crew.Me, [])));
        t.Run(1);
        Assert.Null(a.Crew.Rec("x"));

        t.Hub.End(b.Id, LinkEnd.Lost);
        t.Run(24);
        Assert.True(b.Crew.Host && a.Crew.Host);
        Assert.Equal((1, 1), (a.Crew.N, b.Crew.N));
        Assert.NotEqual(a.Session.Me, b.Session.Me);
        t.AssertClean();
    }

    /// <summary>The solo journey played by the bot: every save game by its stage. Played once for all tests.</summary>
    private static readonly Lazy<Dictionary<string, string>> Journey = new(() =>
    {
        var before = Loc.Here;
        Loc.Here = Lang.De;
        try
        {
            var bench = new StoryBench(record: false);
            var saves = new Dictionary<string, string>();
            bench.G.Events.On<SaveEvent>("save", e => saves[$"{e.Step}/{e.Stage}"] = bench.G.Storage.Get(SaveGame.Key)!);
            bench.Play(new BotOptions { Choice = "answer" });
            return saves;
        }
        finally
        {
            Loc.Here = before;
        }
    });

    [Theory]
    [InlineData(20, "m3/gewaechshaus")]
    [InlineData(21, "m5/anflug")]
    [InlineData(22, "free/")]
    public void Crew_loads_a_solo_journey(uint seed, string at)
    {
        var saves = Journey.Value;
        var key = saves.ContainsKey(at) ? at : saves.Keys.First(x => x.StartsWith(at.Split('/')[0] + "/"));
        var storage = new MemoryStorage();
        storage.Set(SaveGame.Key, saves[key]);
        var t = new Table(seed).Start(2, CastOff.Solo, storage);
        var (a, b) = (t.All[0], t.All[1]);
        t.Run(45, () => t.Here.TrueForAll(c => c.Story.Running || c.Story.Done) && b.Crew.Active.Count == 2 && t.Differences() == "");
        t.Run(3);
        static string Where(CrewClient c) => $"{c.Story.Step}/{c.Story.Stage?.Id}";
        static string Names(JsonNode? table) => string.Join(',', (table as JsonObject ?? []).Select(x => x.Key).Order());
        static string Stand(CrewClient c) => $"{Names(c.Story.Flags["posts"])} {Names(c.Story.Flags["machines"])} "
            + string.Join(',', c.Story.Flags.Select(x => x.Key).Where(x => x.StartsWith("done_")).Order());
        Assert.Equal(Where(a), Where(b));
        t.AssertSame();
        Assert.InRange(Math.Abs(a.G.World.Jd - b.G.World.Jd) * 86400, 0, 10);
        Assert.Equal(a.G.World.Ref.Id, b.G.World.Ref.Id);
        Assert.Equal(Stand(a), Stand(b));
        // The solo journey stays as it is, and nobody else gets one.
        Assert.Equal(saves[key], storage.Get(SaveGame.Key));
        Assert.Null(b.Storage.Get(SaveGame.Key));
        Assert.NotNull(a.Storage.Get(CoopSaves.NewestKey));
        Assert.NotNull(b.Storage.Get(CoopSaves.NewestKey));
        t.AssertClean();
    }
}
