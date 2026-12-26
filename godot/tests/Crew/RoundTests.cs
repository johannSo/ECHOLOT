using Echolot.Core.Crew;
using Echolot.Core.Game;

namespace Echolot.Tests.Crew;

/// <summary>The bench for whole games itself (class Round of tests/crewsim.mjs): does it sail, and does it notice what is wrong?</summary>
public sealed class RoundTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static List<Player> People(int n, Style style) =>
        [.. Enumerable.Range(0, n).Select(i => new Player { Who = (Who)i, Name = Table.Names[i], Style = style, Lang = (Core.Lang)(i % 2) })];

    [Fact]
    public void Crew_casts_off_plays_and_stays_even()
    {
        var r = new Round(new RoundOptions { Seed = 3 });
        Assert.True(r.Start(People(3, Style.Normal), CastOff.New), r.Cause());
        r.Run(60);
        output.WriteLine(r.Cause() + r.Report() + string.Join("\n", r.Notes));
        r.AssertClean();
    }

    private Round UnderWay(uint seed, int n = 3, Style style = Style.Hand)
    {
        var r = new Round(new RoundOptions { Seed = seed });
        Assert.True(r.Start(People(n, style), CastOff.New), r.Cause());
        r.Run(5);
        return r;
    }

    private static void Sail(Round r, double seconds)
    {
        for (var end = r.T + seconds; r.T < end;)
        {
            r.DoPlan();
            r.Step();
        }
    }

    [Theory]
    [InlineData(11, "member")]
    [InlineData(12, "host")]
    [InlineData(13, "silent")]
    [InlineData(14, "cut")]
    [InlineData(15, "line")]
    [InlineData(16, "frozen")]
    [InlineData(17, "guest")]
    public void Crew_stands_somebody_going_and_coming(uint seed, string what)
    {
        var r = UnderWay(seed);
        r.Trouble = true;
        r.Now = what;
        var (host, other) = (r.Host!, r.Here.First(c => !c.Crew.Host && !c.Crew.Pilot));
        switch (what)
        {
            case "member":
                r.Drop(other);
                r.Back(other, 12);
                break;
            case "host":
                r.Drop(host, Going.Close);
                r.Back(host, 12);
                break;
            case "silent":
                r.Drop(host, Going.Silent);
                r.Back(host, 25);
                break;
            case "cut":
                r.Drop(other, Going.Cut);
                r.Back(other, 4);
                break;
            case "line":
                r.Cut(host, 20);
                break;
            case "frozen":
                r.Freeze(host, 20);
                break;
            case "guest":
                r.Late(new Player { Name = "Gast" });
                break;
        }
        Sail(r, 75);
        output.WriteLine(r.Cause() + string.Join("\n", r.Notes));
        r.AssertClean();
        Assert.Equal(what == "guest" ? 4 : 3, r.Here.Count);
        Assert.All(r.Here, c => Assert.Equal(r.Here.Count, c.Crew.Members.Count(m => !m.Lost)));
        Assert.Single(r.Here, c => c.Crew.Host);
        Assert.Single(r.Here, c => c.Crew.Pilot);
    }

    [Fact]
    public void Round_notices_what_differs()
    {
        var r = UnderWay(21);
        // Long enough that everybody counts in the comparison.
        r.Run(35);
        r.AssertClean();
        var (a, b) = (r.Here[1], r.Here[2]);
        a.Story.Flags["wrong"] = true;
        r.Run(20);
        Assert.Contains(r.Fail, f => f.Kind == "differs" && f.Text.Contains("wrong"));
        r.Fail.Clear();
        // A passenger who does not hear where the ship is.
        b.C.Link.Bend = all => [.. all.Select(p => p with { Data = Without(p.Data, "u") })];
        r.Pilot!.G.Ship.Pos *= 1.01;
        r.Run(8);
        Assert.Contains(r.Fail, f => f.Kind == "ship" && f.Text.Contains(b.Describe()));
    }

    private static System.Text.Json.Nodes.JsonObject Without(System.Text.Json.Nodes.JsonObject data, string key)
    {
        var copy = (System.Text.Json.Nodes.JsonObject)data.DeepClone();
        copy.Remove(key);
        return copy;
    }

    [Fact]
    public void Rounds_in_parallel_threads_do_not_touch_each_other()
    {
        static string Trace(uint seed)
        {
            var r = new Round(new RoundOptions { Seed = seed });
            Assert.True(r.Start(People(3, Style.Wanderer), CastOff.New), r.Cause());
            r.Run(40);
            return $"{r.Hub.Sent} {r.Hub.Lost} {r.Hub.Max} {string.Join(' ', r.All.Select(c => $"{c.G.Ship.Pos} {c.G.Ship.Quat} {c.G.View.Quat} {c.Crew.Now():R}"))}";
        }
        uint[] seeds = [31, 32, 33];
        var alone = seeds.Select(Trace).ToArray();
        var together = new string[seeds.Length];
        var threads = seeds.Select((seed, i) => new Thread(() => together[i] = Trace(seed))).ToList();
        threads.ForEach(x => x.Start());
        threads.ForEach(x => x.Join());
        Assert.Equal(alone, together);
        Assert.Equal(3, alone.Distinct().Count());
    }

    [Fact]
    public void Crew_of_four_explores_freely_with_a_solo_journey()
    {
        var r = Round.Play(new RoundOptions
        {
            Seed = 41, From = "free/", Crew = CrewTables.Everybody, Style = [Style.Wanderer, Style.Normal, Style.Stumm, Style.Faul],
        });
        output.WriteLine(r.Cause() + string.Join("\n", r.Notes));
        r.AssertClean();
        Assert.Equal("free/", r.Stage);
    }

    /// <summary>
    /// Every minute somebody else goes, hangs or is cut off. Kinds "differs" and "catching up" do not count yet: until the stages for crews are
    /// ported (Echolot.Core.Story.Coop.CrewStages), each player decides alone what is decided together later.
    /// </summary>
    [Fact]
    [Trait("Category", "Slow")]
    public void Crews_sail_to_Mars_with_trouble_every_minute()
    {
        var rounds = new Round[3];
        var threads = rounds.Select((_, i) => new Thread(() =>
        {
            var (next, k) = (60.0, i * 3);
            rounds[i] = Round.Play(
                new RoundOptions { Seed = (uint)(100 + i), Until = "m3", Crew = [Who.Mika, Who.Robin, Who.Kim], Limit = 900 },
                r => r.Trouble = true,
                r =>
                {
                    if (r.T < next || r.Here.Count < 3 || r.Plan.Count > 0 || r.Host is not { } host) return;
                    next = r.T + 60;
                    Disturb(r, host, r.Here.First(c => c != host), k++ % 7);
                });
        })).ToList();
        threads.ForEach(x => x.Start());
        threads.ForEach(x => x.Join());
        foreach (var r in rounds)
        {
            output.WriteLine(r.Cause() + string.Join("\n", r.Notes));
            r.Fail.RemoveAll(f => f.Kind is "differs" or "catching up");
            r.AssertClean();
            Assert.StartsWith("m3/", r.Stage);
        }
    }

    private static void Disturb(Round r, Mate host, Mate other, int how)
    {
        r.Now = $"trouble {how} at {r.T:F0} s";
        r.Note(r.Now);
        switch (how)
        {
            case 0:
                r.Drop(host);
                r.Back(host, 25);
                break;
            case 1:
                r.Freeze(host, 20);
                break;
            case 2:
                r.Cut(host, 20);
                break;
            case 3:
                r.Drop(other, Going.Away);
                r.Back(other, 8);
                break;
            case 4:
                r.Drop(host, Going.Close);
                r.Back(host, 3);
                break;
            case 5:
                r.Drop(other, Going.Cut);
                r.Back(other, 4);
                break;
            default:
                if (r.Pilot is not { } pilot) return;
                r.Drop(pilot, Going.Silent);
                r.Back(pilot, 15);
                break;
        }
    }
}
