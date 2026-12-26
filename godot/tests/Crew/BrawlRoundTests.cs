using System.Globalization;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Xunit.Abstractions;

namespace Echolot.Tests.Crew;

/// <summary>
/// The suite "kampf" of tests/crewsim.mjs: whole games fight the prospector on Mars (CREW.md 4, 6.1). Blow and ring have to come at the
/// same moment and at the same place for all, hits and end have to be the same.
/// </summary>
public sealed class BrawlRoundTests(ITestOutputHelper output)
{
    private readonly record struct Entry(double T, Mate Who, string Kind, int? N, DVec3 Pos);

    /// <summary>What happens after the first hit.</summary>
    private static readonly Dictionary<string, Action<Round>> Cases = new()
    {
        ["owner silent"] = r => Leaves(r, Owner(r), Going.Silent, 40),
        ["owner leaves"] = r => Leaves(r, Owner(r), Going.Leave, 20),
        ["host frozen"] = r => r.Freeze(r.Host!, 20),
        ["host cut off"] = r => r.Cut(r.Host!, 20),
        ["member leaves"] = r => r.Drop(r.Here.Find(c => !c.Crew.Host && !c.Crew.Pilot) ?? r.Here.Find(c => !c.Crew.Host)!),
    };

    private static Mate Owner(Round r) => r.Here.Find(c => c.Crew.Brawl.Owns("mars") && c.G.Mode == "eva") ?? r.Host!;

    private static void Leaves(Round r, Mate c, Going how, double back)
    {
        r.Drop(c, how);
        r.Back(c, back);
    }

    [Fact]
    public void Two_win() => Fight(2);

    [Fact]
    public void Three_lose_the_owner() => Fight(3, act: "owner silent");

    [Theory]
    [Trait("Category", "Long")]
    [InlineData(2, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 1)]
    [InlineData(4, 2)]
    [InlineData(4, 3)]
    public void Crew_wins(int n, uint seed) => Fight(n, seed);

    [Theory]
    [Trait("Category", "Long")]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Slow_line(int n) => Fight(n, net: (0.1, 0.35, 0.08));

    [Theory]
    [Trait("Category", "Long")]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void One_sleeps(int n) => Fight(n, style: [.. Enumerable.Repeat(Style.Normal, n - 1), Style.Faul]);

    [Theory]
    [Trait("Category", "Long")]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void One_wanders_about(int n) => Fight(n, style: [.. Enumerable.Repeat(Style.Normal, n - 1), Style.Wanderer]);

    [Theory]
    [Trait("Category", "Long")]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Host_sits_there_silently(int n) => Fight(n, style: [Style.Stumm, Style.Normal]);

    [Theory]
    [Trait("Category", "Long")]
    [InlineData(2, "owner silent")]
    [InlineData(4, "owner silent")]
    [InlineData(2, "owner leaves")]
    [InlineData(3, "owner leaves")]
    [InlineData(4, "owner leaves")]
    [InlineData(2, "host frozen")]
    [InlineData(3, "host frozen")]
    [InlineData(4, "host frozen")]
    [InlineData(2, "host cut off")]
    [InlineData(3, "host cut off")]
    [InlineData(4, "host cut off")]
    [InlineData(3, "member leaves")]
    [InlineData(4, "member leaves")]
    public void Something_goes_wrong(int n, string act) => Fight(n, act: act);

    private void Fight(int n, uint seed = 1, IReadOnlyList<Style>? style = null, (double, double, double)? net = null, string? act = null)
    {
        var hit = false;
        var log = new List<Entry>();
        double? from = null, to = null;
        int grips = 0, jams = 0, turns = 0;
        int? hunted = null;
        var struck = new Dictionary<Mate, int>();
        var worst = 0.0;
        var far = 0.0;
        var extra = "";
        var round = Round.Play(new RoundOptions
        {
            From = "m3/schuerfer", Until = "m3/posten", Limit = 260, Seed = seed, Style = style ?? [Style.Normal], Net = net, Crew = [.. CrewTables.Everybody.Take(n)],
        }, r =>
        {
            r.Trouble = act is not null;
            r.OnAdd = c => Listen(r, c);
        }, r =>
        {
            var target = r.Host is { Gone: false } h ? h.Crew.Brawl.Target("mars") : null;
            if (target is not null && target != hunted)
            {
                if (hunted is not null) turns++;
                hunted = target;
            }
            if (act is null || hit || r.Stage != "m3/schuerfer" || !log.Exists(e => e.Kind == "hit") || log.Exists(e => e.Kind == "off")) return;
            hit = true;
            r.Now = act;
            Cases[act](r);
        }, r =>
        {
            if (act is not null) Must(r, hit, "the case did not happen");
            var rings = Compare(r);
            if (act is null)
            {
                // Clocks ±40 ms, shortly after casting off up to ±75, and one frame (20 to 30 per second).
                Must(r, worst < 0.2, $"blow or ring {worst:F2} s apart");
                Must(r, far < 0.2, $"machine {far:F2} m apart at the ring");
            }
            var end = r.Here.ConvertAll(c => c.G.Get<Machines>("machines")!.Get("mars") is { } x ? $"{x.Hits} of {x.Need} {x.Off}" : "none");
            Must(r, end.Distinct().Count() == 1 && end[0].EndsWith("True", StringComparison.Ordinal), "end: " + string.Join(" | ", end));
            Must(r, to - from < 200, $"takes too long: from {from:F1} to {to:F1}");
            extra = string.Create(CultureInfo.InvariantCulture,
                $"fight {to - from:F1} s, {end[0]}, knocked over {string.Join('/', r.All.Select(c => struck.GetValueOrDefault(c)))}, held {grips}, new target {turns}, ")
                + string.Create(CultureInfo.InvariantCulture, $"jammed {jams}, blow at most {worst * 1000:F0} ms and ring {far * 100:F0} cm apart ({rings} compared)");
        });
        output.WriteLine(extra);
        output.WriteLine(round.Cause());
        output.WriteLine(string.Join("\n", round.Notes));
        round.AssertClean();

        void Listen(Round r, Mate c)
        {
            c.Story.StandIn = StandIns.Of;
            c.G.Events.On<MachineEvent>("machine", e =>
            {
                log.Add(new Entry(r.T, c, e.Kind, e.N, e.Pos));
                switch (e.Kind)
                {
                    case "struck":
                        struck[c] = struck.GetValueOrDefault(c) + 1;
                        break;
                    case "jam":
                        jams++;
                        break;
                    case "wake":
                        from ??= r.T;
                        break;
                    case "off":
                        to ??= r.T;
                        break;
                }
            });
            c.G.Events.On<IdEvent>("interact", e =>
            {
                if (e.Id.StartsWith("halten_", StringComparison.Ordinal)) grips++;
            });
        }

        // Every blow, ring and anchoring of the first player against the nearest one of all others.
        int Compare(Round r)
        {
            var rings = 0;
            foreach (var kind in (string[])["blow", "ring", "anchor"])
            {
                foreach (var e in log.Where(x => x.Kind == kind && x.Who == r.All[0]))
                {
                    foreach (var c in r.All)
                    {
                        if (c == e.Who || c.Gone || c.Joined > e.T - 5) continue;
                        var same = log.Where(x => x.Who == c && x.Kind == kind && x.N == e.N && Math.Abs(x.T - e.T) < 1.5).OrderBy(x => Math.Abs(x.T - e.T)).ToList();
                        if (same.Count == 0)
                        {
                            if (act is null) r.Bad("fight", $"{kind} at {e.T:F1} s is missing at slot {c.I}");
                            continue;
                        }
                        if (kind == "ring")
                        {
                            rings++;
                            far = Math.Max(far, same[0].Pos.DistanceTo(e.Pos));
                        }
                        worst = Math.Max(worst, Math.Abs(same[0].T - e.T));
                    }
                }
            }
            return rings;
        }
    }

    private static void Must(Round r, bool ok, string text)
    {
        if (!ok) r.Bad("case", text);
    }
}
