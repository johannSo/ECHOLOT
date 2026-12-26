using System.Globalization;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Xunit.Abstractions;

namespace Echolot.Tests.Crew;

/// <summary>
/// The suite "eis" of tests/crewsim.mjs: whole games fight the ice in the plume (CREW.md 6.2). Each piece comes for all at once and at the
/// same place; sample, hits and what was blown apart are the same at the end; whoever keeps the beam going blows something apart too.
/// 11 cases for two, three and four players. They need the crew's stages m6/fontaene and m6/spalte.
/// </summary>
public abstract class IceSuite(ITestOutputHelper output)
{
    /// <summary>What a case is like. Act happens after the fifth piece.</summary>
    private sealed record Case
    {
        public uint Seed { get; init; } = 1;
        public (double, double, double)? Net { get; init; }
        /// <summary>The last one sleeps.</summary>
        public bool Sleeper { get; init; }
        /// <summary>The host sits there without a word.</summary>
        public bool Mute { get; init; }
        /// <summary>All beams do nothing from 8 to 26 s into the fight.</summary>
        public bool Deaf { get; init; }
        /// <summary>Only the automatic (T) aims.</summary>
        public bool Automatic { get; init; }
        public Action<Round>? Act { get; init; }
    }

    private static readonly Dictionary<string, Case> Cases = new()
    {
        ["seed 1"] = new(),
        ["seed 2"] = new() { Seed = 2 },
        ["slow line"] = new() { Net = (0.1, 0.35, 0.08) },
        ["one sleeps"] = new() { Sleeper = true },
        ["host silent at the table"] = new() { Mute = true },
        ["beams off for 18 s"] = new() { Deaf = true, Net = (0.06, 0.18, 0.08) },
        ["only the automatic aims"] = new() { Automatic = true },
        ["host falls silent"] = new() { Act = r => Leaves(r, r.Host!, Going.Silent, 40) },
        ["pilot leaves"] = new() { Act = r => Leaves(r, r.Pilot ?? r.Host!, Going.Leave, 20) },
        ["host frozen"] = new() { Act = r => r.Freeze(r.Host!, 20) },
        ["host cut off"] = new() { Act = r => r.Cut(r.Host!, 20) },
    };

    /// <summary>The names of all cases.</summary>
    public static TheoryData<string> All => [.. Cases.Keys];

    private readonly record struct Spawn(double T, Mate Who, DVec3 Off);

    private static void Leaves(Round r, Mate c, Going how, double back)
    {
        r.Drop(c, how);
        r.Back(c, back);
    }

    private protected void Play(int n, string name)
    {
        var o = Cases[name];
        var hit = false;
        var spawns = new List<Spawn>();
        var hits = new Dictionary<Mate, int>();
        var ends = new Dictionary<Mate, string>();
        var two = new Dictionary<Mate, double>();
        var iceEnd = 0.0;
        IReadOnlyList<Who> crew = o.Mute ? [Who.Robin, Who.Mika, Who.Kim, Who.Sascha] : CrewTables.Everybody;
        IReadOnlyList<Style> style = o.Mute ? [Style.Stumm, Style.Normal] : o.Sleeper ? [.. Enumerable.Repeat(Style.Normal, n - 1), Style.Faul] : [Style.Normal];
        var round = Round.Play(
            new RoundOptions { From = "m6/fontaene", Until = "m6/spalte", Limit = 400, Seed = o.Seed, Style = style, Net = o.Net, Crew = [.. crew.Take(n)] },
            r =>
            {
                r.Trouble = o.Act is not null;
                r.OnAdd = c => Listen(r, c);
            },
            r =>
            {
                foreach (var c in r.Here)
                    if (Ice(c).State == "läuft" && c.Crew.IceCrew.Free is not null) two[c] = two.GetValueOrDefault(c) + Round.Dt;
                if (o.Act is null || hit || r.Host is not { } h || spawns.Count(e => e.Who == h) <= 4) return;
                hit = true;
                r.Now = name;
                o.Act(r);
            },
            Judge);
        output.WriteLine(round.Cause());
        output.WriteLine(string.Join("\n", round.Notes));
        round.AssertClean();

        void Listen(Round r, Mate c)
        {
            var ice = Ice(c);
            c.G.Events.On<IceEvent>("ice", e =>
            {
                switch (e.Kind)
                {
                    case "spawn":
                        spawns.Add(new Spawn(r.T, c, e.Pos!.Value - c.G.Ship.Pos));
                        break;
                    case "hit":
                        hits[c] = hits.GetValueOrDefault(c) + 1;
                        break;
                    case "done":
                        iceEnd = r.T;
                        ends[c] = string.Create(CultureInfo.InvariantCulture, $"{ice.Hits} hits, {ice.Broken} blown apart, {MathX.Round(e.Sample!.Value * 100)} %");
                        break;
                }
            });
            if (o.Deaf) Team(c).Deaf = t => t is >= 8 and <= 26;
            if (o.Automatic && c.G.Get<Bot>("bot") is { } bot)
            {
                var keep = new Keeper(c.G);
                c.G.AddFirst(keep);
                bot.IceHand = keep.Play;
            }
        }

        void Judge(Round r)
        {
            var act = o.Act is not null;
            if (act) Must(r, hit, "the case did not happen");
            var a = r.All[0];
            double worst = 0, far = 0;
            foreach (var e in spawns.Where(x => !act && x.Who == a))
            {
                foreach (var c in r.All)
                {
                    if (c == a) continue;
                    var same = spawns.FindIndex(x => x.Who == c && Math.Abs(x.T - e.T) < 1.2 && x.Off.AngleTo(e.Off) < 0.12);
                    if (same < 0)
                    {
                        r.Bad("ice", $"piece at {e.T:F1} s is missing at slot {c.I}");
                        continue;
                    }
                    worst = Math.Max(worst, Math.Abs(spawns[same].T - e.T));
                    far = Math.Max(far, spawns[same].Off.AngleTo(e.Off));
                }
            }
            var end = r.Here.Where(c => ends.ContainsKey(c) && !(act && c.Joined > iceEnd - 40)).Select(c => ends[c]).ToList();
            Must(r, end.Distinct().Count() == 1, "end: " + string.Join(" | ", end));
            var most = r.All.Where(c => c.Player.Style == Style.Normal).Select(c => two.GetValueOrDefault(c)).DefaultIfEmpty().Max();
            if (!act)
            {
                Must(r, end.Count == r.Here.Count, $"end only for {end.Count}");
                Must(r, r.All.TrueForAll(c => hits.GetValueOrDefault(c) == hits.GetValueOrDefault(a)), "hits: " + string.Join(", ", r.All.Select(c => hits.GetValueOrDefault(c))));
                foreach (var c in r.All) if (c.Player.Style == Style.Normal) Must(r, Team(c).Shared > 0, $"slot {c.I} blows nothing apart");
                if (!o.Automatic && o.Net is null) Must(r, most < 6, $"{most:F1} s two at one head although one is free");
            }
            if (o.Deaf) Must(r, hits.GetValueOrDefault(a) > 1, "no piece got through");
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{(end.Count > 0 ? end[0] : "-")}, pieces {spawns.Count(e => e.Who == a)}, blown apart by slot {string.Join('/', r.All.Select(c => Team(c).Shared))}, ")
                + string.Create(CultureInfo.InvariantCulture, $"seen at most {worst:F2} s later and {far / MathX.Deg:F1}° beside, two at one head {most:F1} s"));
        }
    }

    private static IceFight Ice(Mate c) => c.G.Get<IceFight>("ice")!;
    private static IceCrew Team(Mate c) => (IceCrew)c.Crew.IceCrew;

    private static void Must(Round r, bool ok, string text)
    {
        if (!ok) r.Bad("case", text);
    }

    /// <summary>Switches the automatic on, leaves alone where it steers, and keeps the beam on.</summary>
    private sealed class Keeper(GameCore g) : IGameSystem
    {
        private double _yaw, _pitch;
        private bool _old;

        public string Name => "keeper";

        /// <summary>Before the bot, which empties the held keys: what the automatic has set in the frame before.</summary>
        public void Update(double dt)
        {
            if (dt <= 0 || !_old) return;
            _yaw = g.Input.Virtual.GetValueOrDefault("yaw");
            _pitch = g.Input.Virtual.GetValueOrDefault("pitch");
        }

        public void Play(IIce ice)
        {
            var keys = g.Input.Virtual;
            if (!((IceFight)ice).Auto) g.Input.Press("cruise");
            keys["brake"] = 1;
            if (_old)
            {
                keys["yaw"] = _yaw;
                keys["pitch"] = _pitch;
            }
            _old = true;
            if (ice.Target is not null) keys["scan"] = 1;
        }
    }
}

/// <summary>One short case; the rest of the suite is in the classes below, one for each number of players, so that they run side by side.</summary>
public sealed class IceSuiteTests(ITestOutputHelper output) : IceSuite(output)
{
    [Fact]
    public void Two_keep_the_ice_away() => Play(2, "seed 1");
}

[Trait("Suite", "eis")]
[Trait("Category", "Long")]
public sealed class IceSuiteOfTwoTests(ITestOutputHelper output) : IceSuite(output)
{
    [Theory]
    [MemberData(nameof(All))]
    public void Case_of_the_suite(string name) => Play(2, name);
}

[Trait("Suite", "eis")]
[Trait("Category", "Long")]
public sealed class IceSuiteOfThreeTests(ITestOutputHelper output) : IceSuite(output)
{
    [Theory]
    [MemberData(nameof(All))]
    public void Case_of_the_suite(string name) => Play(3, name);
}

[Trait("Suite", "eis")]
[Trait("Category", "Long")]
public sealed class IceSuiteOfFourTests(ITestOutputHelper output) : IceSuite(output)
{
    [Theory]
    [MemberData(nameof(All))]
    public void Case_of_the_suite(string name) => Play(4, name);
}
