using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m4.ts: Jupiter with several players (docs/CREW.md 6.2).</summary>
internal static partial class M4
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
    [
        ("anflug", Arrival), ("wolken", Clouds), ("schweber", Floaters),
    ];

    private static async GameTask Arrival(CrewCtx c)
    {
        Jobs.Start(c, [Jobs.Show(c, "jupiter"), .. Jobs.Voyage(c)]);
        await c.Travel("jupiter", text: Loc.L("Kurs auf Jupiter", "Course for Jupiter"), depart: ["m3_06", "m3_08"], find: FindId.FindJupiter);
        c.Title(Loc.L("Atem", "Breath"), Loc.L("Jupiter · 5,1 Astronomische Einheiten", "Jupiter · 5.1 astronomical units"), 5);
        await c.Delay(2);
        await c.Say("m4_01");
        await c.Delay(5);
        await c.Say("m4_02");
        c.Unlock("wis_magnetschweif");
    }

    // ---------- Clouds ----------

    private static async GameTask Clouds(CrewCtx c)
    {
        var g = c.G;
        var s = g.Ship;
        var crew = c.Crew;
        await c.Travel("jupiter");
        c.Site("jupiter_wolken").Api("begin");
        Herd(c);
        c.Goal(new Goal { Kind = "alt", Min = -3000, Max = 5000 });
        c.Objective(Loc.L("Unter die obersten Wolken sinken: 1 bar", "Descend below the highest clouds: 1 bar"), Txt.Live(() => crew.Pilot
            ? Loc.L($"{Height()}   ·   Nase nach unten, W  Schub", $"{Height()}   ·   Nose down, W  thrust")
            : Height()));

        var layers = new Layers(c);
        var jobs = Jobs.Start(c,
        [
            Jobs.HoldLine(c),
            layers.Measure(),
            Jobs.Power(c, "kuehlen", Loc.L("Der Rumpf wird heiß: kühlen", "The hull is getting hot: cool it")) with
            {
                Nr = [1], When = () => AtJupiter(c) && s.HullHeat > 0.25, Again = 12,
            },
            Jobs.Survey(c),
            Jobs.Power(c, "kraft", Loc.L("Dem Piloten beim Sinken Kraft geben", "Give the pilot power for the descent")) with { Nr = [2], When = () => AtJupiter(c), Again = 14 },
            Jobs.Sights(c),
            Jobs.Look(c, "heimat", () => g.World.BodyPos("sun"), Loc.L("Noch einmal zur Sonne sehen, bevor die Wolken sie verdecken",
                "One more look at the Sun before the clouds cover it"), r: 0.12) with
            {
                When = () => AtJupiter(c),
                Word = () => Loc.L("Von hier aus ist sie ein Fünftel so breit wie zu Hause. Warm wird davon niemand mehr.",
                    "From here it is a fifth as wide as at home. It no longer warms anyone."),
            },
        ]);
        await c.Once("nah", () => AtJupiter(c) && s.Alt < 120000);
        c.Cue("m4_descent");
        // LOT speaks up as soon as the power is back, and always before the sentence about the pressure.
        if (await Strokes(c, jobs) > 0) await c.Say("m4_l1");
        await c.Once("tief", () => AtJupiter(c) && s.Alt < 14000);
        _ = c.Talk("m4_03");
        await c.Once("druck", () => AtJupiter(c) && s.Alt < 6500);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        await c.Spoken();

        string Height() => Loc.L($"Höhe {MathX.FormatDistance(s.Alt)} über 1 bar", $"Altitude {MathX.FormatDistance(s.Alt)} above 1 bar");
    }

    private static bool AtJupiter(CrewCtx c) => c.G.World.Ref.Id == "jupiter";

    /// <summary>The herd looks for a free place near the pilot, and then stands there for all.</summary>
    private static void Herd(CrewCtx c)
    {
        var crew = c.Crew;
        var site = c.Site("jupiter_wolken");
        var sent = -1;
        for (var i = 0; i < 3; i++)
        {
            var before = i == 0 ? null : "herde_" + (i - 1);
            c.Aside("herde_" + i, () =>
            {
                if (!crew.Pilot || (before is not null && crew.Rec(before) is null) || Where() is not { } w || w.N == sent) return false;
                sent = w.N;
                return true;
            }, r =>
            {
                if (!crew.Pilot && r.V.Length == 4 && Math.Abs(r.V[0]) <= 90 && r.V[2] is > 6e7 and < 8e7) site.Api("put", r.V);
            }, v: () => Where()?.V ?? []);
        }

        FloaterHerd.Whereabouts? Where() => site.Api("where") as FloaterHerd.Whereabouts;
    }

    /// <summary>Three layers on the way down: the head at the belly sees them first. Each is measured by one, in turn; all hear the result.</summary>
    private sealed class Layers
    {
        /// <summary>From these heights (m) on each of them can be measured.</summary>
        private static readonly double[] Top = [400000, 90000, 40000];

        private readonly CrewCtx c;
        private readonly bool[] _mine = new bool[3];
        private int _layer, _seen = -1;
        /// <summary>Since when the present layer can be measured.</summary>
        private double _since = 1e9;

        public Layers(CrewCtx ctx)
        {
            c = ctx;
            string[] words =
            [
                Loc.L("Ganz oben Eiskristalle aus Ammoniak. Es würde nach Stall riechen.", "Ice crystals of ammonia at the very top. It would smell of stables."),
                Loc.L("Darunter wird es braun. Warum, weiß bis heute niemand genau.", "Below that it turns brown. To this day nobody knows exactly why."),
                Loc.L("Und ganz unten Wolken aus Wasser. Von dort kommen die Blitze.", "And at the very bottom, clouds of water. That's where the lightning comes from."),
            ];
            for (var n = 0; n < 3; n++)
            {
                var i = n;
                c.Aside("schicht_" + i, () => _mine[i], _ =>
                {
                    _layer = Math.Max(_layer, i + 1);
                    c.Notify(words[i]);
                });
            }
        }

        public Job Measure()
        {
            var down = Sterne.Ahead(c, 1);
            Func<DVec3?> under = () => AtJupiter(c) && !c.G.Ship.Landed ? down() : null;
            return Jobs.Key(c, "schicht", "scan", Loc.L("Die Wolkenschicht unter uns messen", "Measure the layer of cloud below us"),
                Loc.L("3  Bauchkopf   ·   R  halten", "3  belly head   ·   R  hold"), held: 2.5, pos: under, r: 0.2) with
            {
                Again = 7, Bar = Loc.L("Schicht", "Layer"), Mark = new JobMark(under, Loc.L("Unter uns", "Below us")), When = () => Ripe() && MyTurn(),
                Done = () =>
                {
                    if (_layer < 3) _mine[_layer] = true;
                },
            };
        }

        private bool Ripe()
        {
            if (!AtJupiter(c) || _layer > 2 || c.G.Ship.Alt >= Top[_layer]) return false;
            if (_seen != _layer)
            {
                _seen = _layer;
                _since = c.G.Time;
            }
            return true;
        }

        private bool MyTurn()
        {
            var heads = 0;
            foreach (var m in c.Crew.Active) if (m.Station != Station.Pilot) heads++;
            var n = Math.Max(1, heads);
            // Whoever is due cannot: then all help.
            return _layer % n == Math.Max(0, c.Job - 1) % n || c.G.Time - _since > 14;
        }
    }

    /// <summary>Two close strokes on the way down, set by the host and at the same moment for all. Returns how many there were.</summary>
    private static async GameTask<int> Strokes(CrewCtx c, JobList jobs)
    {
        var g = c.G;
        var s = g.Ship;
        var crew = c.Crew;
        double calm = 0;
        var hits = 0;
        for (var i = 1; i <= 2; i++)
        {
            var first = i == 1;
            var v = await c.Decide("blitz" + i, () => Plan(first), Possible);
            if (v.Length < 4 || !(v[0] > 0)) break;
            hits++;
            jobs.Add(Stroke(c, i, v[0], new DVec3(v[1], v[2], v[3])));
            await c.Until(() => c.Fast || crew.Now() > v[0] + 3.2);
        }
        return hits;

        // Moment, and the direction in which the ship flies; zeros = too low already.
        double[]? Plan(bool first)
        {
            if (!AtJupiter(c)) return null;
            if (s.Alt < (first ? 24000 : 15000)) return [0, 0, 0, 0];
            var ok = g.Mode == "flight" && !c.S.Radio.Busy && !c.S.Cine && s.Alt < (first ? 62000 : 40000) && !crew.Repair.Busy;
            calm = ok ? calm + c.S.Dt : 0;
            if (calm < 1) return null;
            calm = 0;
            var up = s.Pos.Normalized();
            var ahead = new DVec3(0, 0, -1).Rotate(s.Quat);
            ahead = ahead.AddScaled(up, -ahead.Dot(up));
            if (ahead.LengthSq < 0.02) ahead = up.Cross(DVec3.UnitY);
            ahead = ahead.Normalized();
            return [crew.Now() + 4.2, ahead.X, ahead.Y, ahead.Z];
        }

        bool Possible(double[] v) => v.Length == 4 && (v[0] == 0 || (Math.Abs(v[0] - crew.Now()) < 40 && Math.Abs(MathX.Hypot(v[1], v[2], v[3]) - 1) < 0.02));
    }

    /// <summary>
    /// A close stroke: four seconds before, the charge glows in the cloud. Whoever keeps it in the beam until it has drained
    /// away is thanked by the cockpit.
    /// </summary>
    private static Job Stroke(CrewCtx c, int i, double at, DVec3 ahead)
    {
        var g = c.G;
        var s = g.Ship;
        var crew = c.Crew;
        var key = "ab_" + i;
        var side = i == 1 ? 1 : -1;
        var mine = false;
        c.Aside(key, () => mine, _ => { });
        c.Bg(Fall());
        return Jobs.Key(c, "ladung_" + i, "scan", Loc.L("Da lädt sich eine Wolke auf: Strahl darauf, bis sie sich entlädt", "A cloud is charging up: keep the beam on it so it drains"),
            Loc.L("R  halten", "R  hold"), held: 1, pos: Pos, r: 0.14) with
        {
            First = true, Nr = [i - 1], When = () => crew.Now() < at && crew.Now() > at - 6, Mark = new JobMark(Pos, Loc.L("Ladung", "Charge")),
            Bar = Loc.L("Ladung fließt ab", "Charge draining"), Done = () => mine = true,
        };

        DVec3? Pos()
        {
            if (!AtJupiter(c)) return null;
            var up = s.Pos.Normalized();
            return s.Pos.AddScaled(ahead, 1150).AddScaled(ahead.Cross(up), 300 * side).AddScaled(up, 250);
        }

        async GameTask Fall()
        {
            await c.Until(() => crew.Now() >= at);
            if (c.Fast || crew.Now() > at + 1.5) return;
            var saved = crew.Rec(key) is not null;
            if (Pos() is { } place) g.Get<IJolts>("jolts")?.Hit(place, saved ? 0.4 : 1.5);
            crew.Repair.Offer(RepairKind.Blitz, [.. crew.Active.Where(m => m.Station != Station.Pilot).Select(m => m.Slot)]);
            await c.Delay(3);
            if (saved)
            {
                c.Notify(Loc.L("Der größte Teil der Ladung war schon abgeflossen. Der Strom ist gleich wieder da.",
                    "Most of the charge had already drained away. The power is back at once."));
            }
        }
    }
}
