using Echolot.Core.Crew;
using Echolot.Core.Game;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>
/// The journeys of the suite "trouble" of tests/crewsim.mjs (CREW.md 13.3): three players through all stages, and in every stage something else
/// goes wrong. Its other cases are the suite "faelle". Whoever goes comes back later, so that the next stage has three again.
/// </summary>
public abstract class TroubleSuite(ITestOutputHelper output)
{
    private sealed record Trouble(string Name, Action<Round> Do, Func<Round, bool>? When = null);

    private sealed class Job(string at, double t, Trouble what)
    {
        public string At => at;
        public double T => t;
        public Trouble What => what;
        public bool Fired { get; set; }
    }

    private static readonly Trouble[] Troubles =
    [
        new("goes", r =>
        {
            var c = r.Passenger();
            r.Drop(c);
            r.Plan.Add((r.T + 20, () => r.Late(new Player { Name = "Neu", Style = c.Player.Style, Lang = c.Player.Lang })));
        }),
        new("back again", r => Away(r, r.Passenger(), 8)),
        new("guest", r =>
        {
            if (r.Here.Count > 3) return;
            var c = r.Late(new Player { Name = "Gast" });
            r.Plan.Add((r.T + 40, () => r.Drop(c)));
        }),
        new("host goes", r => Away(r, r.Host!, 25, Going.Leave)),
        new("host frozen", r => r.Freeze(r.Host!, 20)),
        new("host cut off", r => r.Cut(r.Host!, 20)),
        new("pilot in flight", r => Away(r, r.Pilot!, 15), r => r.Flying()),
        new("pilot in the automatic landing", r => Away(r, r.Pilot!, 15), r => r.Flying() && r.Pilot!.Part<Flight>("flight").Auto is not null),
        new("pilot on the cruise", r => Away(r, r.Pilot!, 15), r => r.Pilot?.G.Mode == "cruise"),
        new("carrier", r => Away(r, r.Here.First(c => c.Story.Carry.Held is not null), 20, Going.Leave), r => r.Here.Exists(c => c.Story.Carry.Held is not null)),
        // The pilot (not the host) starts their game again within 4 s, without a goodbye: the ship stands, they are outside, in the dive.
        new("pilot starts again while the ship stands", Again, r => r.Guest() && r.Pilot!.G.Mode == "flight" && r.Pilot.G.Ship.Landed),
        new("pilot starts again on foot", Again, r => r.Guest() && r.Pilot!.G.Mode == "eva"),
        new("pilot starts again in the dive", Again, r => r.Guest() && r.Pilot!.G.Mode == "dive"),
        new("Mika", r =>
        {
            if (r.Here.Find(c => c.Crew.My.Who == Who.Mika) is { } c) Away(r, c, 40);
        }),
    ];

    private static void Away(Round r, Mate c, double seconds, Going how = Going.Away)
    {
        r.Drop(c, how);
        r.Back(c, seconds);
    }

    private static void Again(Round r) => Away(r, r.Pilot!, 4, Going.Cut);

    /// <summary>
    /// One journey through all stages. first = number of the trouble in the first stage; it happens wait s after the stage has begun.
    /// If it gets stuck, a fresh crew goes on at the next stage: so one run shows all errors.
    /// </summary>
    protected void Tour(int first, double wait)
    {
        var failed = new List<string>();
        var (done, skipped) = (0, 0);
        string? from = null;
        for (var guard = 0; guard < 45; guard++)
        {
            var jobs = new List<Job>();
            var r = Round.Play(new RoundOptions { Crew = People(3), Limit = 500, From = from }, r =>
            {
                r.Trouble = true;
                r.OnStage = (at, _) =>
                {
                    skipped += jobs.Count(j => !j.Fired);
                    jobs.Clear();
                    var i = Index(at);
                    if (i >= 0) jobs.Add(new Job(at, r.T + (wait > 0 ? wait : 0.3), Troubles[(i + first - 1) % Troubles.Length]));
                };
            }, r =>
            {
                foreach (var j in jobs)
                {
                    if (j.Fired || r.T < j.T || r.Here.Count < 2 || j.What.When?.Invoke(r) == false) continue;
                    j.Fired = true;
                    r.Now = $"{j.What.Name} at {j.At} +{wait} s";
                    r.Note(r.Now);
                    done++;
                    j.What.Do(r);
                    // It may have come to another stage meanwhile.
                    break;
                }
            });
            output.WriteLine(string.Join("\n", r.Notes));
            failed.AddRange(r.Fail.Select(f => $"[{f.Now ?? "before the first trouble"}] {f.T:F1} s {f.Stage} {f.Kind}: {f.Text}"));
            if (!r.Fail.Exists(f => f.Kind is "stuck" or "start") && r.Fail.Count < 25) break;
            failed.Add(r.Cause());
            var next = Index(r.Stage) + 1;
            if (next < 1 || next >= Round.Order.Count) break;
            from = Round.Order[next];
        }
        output.WriteLine($"{done} troubles, {skipped} without an opportunity");
        Assert.True(failed.Count == 0, string.Join("\n", failed.Take(16)));
        // Not in the original: a journey in which hardly anything goes wrong proves nothing. Usually 22 to 29. Every newcomer is called "Neu" there
        // as here, and whoever has the name of somebody missing waits 60 s for that slot: a few of them stay outside, and somebody flies the rest alone.
        Assert.True(done >= 15, $"only {done} troubles");

        static int Index(string stage) => Round.Order.ToList().IndexOf(stage);
    }
}

[Trait("Suite", "trouble")]
[Trait("Category", "Long")]
public sealed class TroubleSuiteEarlyTests(ITestOutputHelper output) : TroubleSuite(output)
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Journey_with_trouble_at_once(int first) => Tour(first, 0);
}

[Trait("Suite", "trouble")]
[Trait("Category", "Long")]
public sealed class TroubleSuiteEarlyMoreTests(ITestOutputHelper output) : TroubleSuite(output)
{
    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    public void Journey_with_trouble_at_once(int first) => Tour(first, 0);
}

[Trait("Suite", "trouble")]
[Trait("Category", "Long")]
public sealed class TroubleSuiteLaterTests(ITestOutputHelper output) : TroubleSuite(output)
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Journey_with_trouble_after_5_s(int first) => Tour(first, 5);
}

[Trait("Suite", "trouble")]
[Trait("Category", "Long")]
public sealed class TroubleSuiteLaterMoreTests(ITestOutputHelper output) : TroubleSuite(output)
{
    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    public void Journey_with_trouble_after_5_s(int first) => Tour(first, 5);
}
