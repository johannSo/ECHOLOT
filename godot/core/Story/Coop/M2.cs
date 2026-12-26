using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m2.ts: Venus with several players (docs/CREW.md 6.2).</summary>
internal static class M2
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
    [
        ("anflug", Approach), ("wolken", Clouds), ("probe", Sample),
    ];

    /// <summary>Warmth (°C) in the air of Venus by height (km), after the reference model VIRA.</summary>
    private static readonly (double Km, double Warm)[] Warmth =
        [(45, 110), (50, 75), (55, 29), (60, -10), (65, -30), (70, -43), (75, -61), (80, -76), (90, -104)];

    private static bool AtVenus(CrewCtx c) => c.G.World.Ref.Id == "venus";

    // ---------- Own work ----------

    /// <summary>The n-th dark streak, counted from the ship; every head gets another one.</summary>
    private static Func<DVec3?> StreaksAhead(CrewCtx c, int n = 0)
    {
        var g = c.G;
        DVec3? found = null;
        double t = -9;
        return () =>
        {
            if (g.Get<IClouds>("clouds")?.Streaks is not { } streaks || !AtVenus(c)) return null;
            if (g.Time - t > 2)
            {
                t = g.Time;
                var near = streaks.Nearest(g.Ship.Pos, 3);
                var i = n + Math.Max(0, c.Job - 1);
                found = i < near.Count ? near[i] : null;
            }
            return found;
        };
    }

    /// <summary>What there is to measure in the clouds: the air and the wind. Whoever does not manage it here still can in the next stage.</summary>
    private static IEnumerable<Job> Air(CrewCtx c)
    {
        var s = c.G.Ship;
        var measured = c.S.JobMemory.Measured;
        Func<DVec3?> below = Sterne.Ahead(c, 1), haze = Sterne.Ahead(c, 0.12);
        if (!c.S.Radio.Heard.Contains("m2_02")) measured.Clear();
        return
        [
            Jobs.Look(c, "dunst", haze, Loc.L("Den Dunst über den Wolken ansehen", "Look at the haze above the clouds"), sec: 3, r: 0.25) with
            {
                Nr = [0, 1], Bar = Loc.L("Dunst", "Haze"),
                When = () => AtVenus(c) && s.Alt is > 60000 and < 118000 && !measured.Contains("dunst"), Done = () => measured.Add("dunst"),
                Word = () => Loc.L("Tröpfchen aus Schwefelsäure, feiner als Rauch. Unter uns werden sie dichter, bis man nichts mehr sieht.",
                    "Droplets of sulphuric acid, finer than smoke. Below us they get thicker, until you cannot see a thing."),
            },
            Jobs.Key(c, "luft", "scan", Loc.L("Die Luft draußen messen", "Measure the air outside"), Loc.L("R  halten", "R  hold"), held: 2.5) with
            {
                Nr = [0], Bar = Loc.L("Luft", "Air"), When = () => Low() && !measured.Contains("luft"), Done = () => measured.Add("luft"),
                Word = () => Loc.L("Gut der halbe Druck von zu Hause und warm wie im Hochsommer. Atmen kann man sie trotzdem nicht: Kohlendioxid und Schwefelsäure.",
                    "A good half of the pressure at home and as warm as high summer. You still cannot breathe it: carbon dioxide and sulphuric acid."),
            },
            Jobs.Look(c, "wind", below, Loc.L("Nach unten sehen: den Wind messen", "Look down: measure the wind"), sec: 3, r: 0.25) with
            {
                Nr = [1, 2], Bar = Loc.L("Wind", "Wind"), When = () => Low() && !measured.Contains("wind"), Done = () => measured.Add("wind"),
                Word = () => Loc.L("Der Wind trägt uns mit dreihundertfünfzig Kilometern pro Stunde. In vier Tagen ist er einmal um den Planeten herum.",
                    "The wind is carrying us at three hundred and fifty kilometres an hour. It gets round the planet in four days."),
            },
        ];

        bool Low() => AtVenus(c) && s.Alt < 62000;
    }

    /// <summary>On the way down the air is different at every height. This works again and again, and the pilot can be told.</summary>
    private static Job Depth(CrewCtx c)
    {
        var s = c.G.Ship;
        return Jobs.Key(c, "tiefe", "scan", Loc.L("Die Wärme in dieser Höhe messen", "Measure the temperature at this altitude"), Loc.L("R  halten", "R  hold"), held: 2.5) with
        {
            Nr = [3, 2], Again = 7, Bar = Loc.L("Wärme", "Temperature"), When = () => AtVenus(c) && s.Alt is < 90000 and > 45000, Word = () => WarmthAt(s.Alt / 1000),
        };
    }

    private static string WarmthAt(double h)
    {
        var i = Math.Max(1, Array.FindIndex(Warmth, w => w.Km >= h));
        var (a, x) = Warmth[i - 1];
        var (b, y) = Warmth[i];
        var t = MathX.Round(x + (y - x) * Math.Min(1, Math.Max(0, (h - a) / (b - a))));
        var k = MathX.Round(h);
        if (t < 0) return Loc.L($"{k} Kilometer hoch: {-t} Grad unter null.", $"{k} kilometres up: {-t} degrees below zero.");
        var like = t switch
        {
            > 24 and < 36 => Loc.L(". Wie an einem Sommertag", ". Like a summer day"),
            > 60 => Loc.L(". So heiß wie in einer Sauna", ". As hot as a sauna"),
            _ => "",
        };
        return Loc.L($"{k} Kilometer hoch: {t} Grad{like}.", $"{k} kilometres up: {t} degrees{like}.");
    }

    // ---------- Stages ----------

    private static async GameTask Approach(CrewCtx c)
    {
        // On the way everybody gets something on the own helmet.
        var crew = c.Crew;
        var g = c.G;
        GameTask? mail = null;
        var read = false;
        Jobs.Start(c, Jobs.Voyage(c));
        var begin = c.Bg(c.Until(() =>
        {
            if (mail is null && g.Mode == "cruise" && g.Get<Cruise>("cruise")?.Target?.Body == "venus")
            {
                mail = c.Bg(c.Window([new Letter(Who.Robin, "m1_r"), new Letter(Who.Kim, "m1_k"), new Letter(Who.Sascha, "m1_s")]));
                if (c.Mika && crew.Members.Count > 1) c.Role(Loc.L("Die anderen haben Post.", "The others have mail."));
            }
            return mail is not null || c.At("venus");
        }));
        _ = c.Bg(Read());
        await c.Travel("venus", text: Loc.L("Vergleichsmessung 1: Kurs auf die Venus", "Comparison reading 1: course for Venus"), find: FindId.FindSonne, talk: ["m1_r"],
            after: () => read);
        await begin;
        if (mail is { } post) await post;
        c.Role(null);
        c.Title(Loc.L("Fäden", "Threads"), Loc.L("Venus · Wolkenschicht", "Venus · Cloud layer"), 5);
        await c.Say("m2_01");

        async GameTask Read()
        {
            await begin;
            if (mail is { } letters) await letters;
            read = true;
            if (c.Mika) c.Role(null);
        }
    }

    private static async GameTask Clouds(CrewCtx c)
    {
        var g = c.G;
        var s = g.Ship;
        var crew = c.Crew;
        await c.Travel("venus");
        Func<bool> band = () => AtVenus(c) && s.Alt is > 51000 and < 55000;
        c.Goal(new Goal { Kind = "alt", Min = 52000, Max = 54000 });
        c.Objective(Loc.L("In die Wolken tauchen: 53 km Höhe", "Dip into the clouds: altitude 53 km"), Txt.Live(() => crew.Pilot
            ? Loc.L($"{Height()}   ·   Nase nach unten, W  Schub   ·   C  sinken", $"{Height()}   ·   Nose down, W  thrust   ·   C  descend")
            : Height()));

        var dark = StreaksAhead(c);
        Func<bool> calm = () => AtVenus(c) && s.Alt < 72000;
        Jobs.Start(c,
        [
            Jobs.Key(c, "schliere", "mark", Loc.L("Eine dunkle Schliere suchen und markieren", "Find a dark streak and mark it"),
                Loc.L("Ziel in die Mitte   ·   K  markieren", "Centre it   ·   K  mark"), pos: dark, r: 0.14) with
            {
                Nr = [0, 2], When = () => calm() && dark() is not null, Mark = new JobMark(dark, Loc.L("Dunkle Schliere", "Dark streak")), Again = 20,
                Word = () => Loc.L("Gute Augen. Der Pilot sieht die Marke.", "Good eyes. The pilot can see the mark."),
            },
            Jobs.Power(c, "kuehlen", Loc.L("Der Rumpf wird heiß: kühlen", "The hull is getting hot: cool it")) with
            {
                Nr = [1], When = () => AtVenus(c) && s.HullHeat > 0.25, Again = 12,
            },
            Jobs.Power(c, "kraft", Loc.L("Dem Piloten Kraft geben", "Give the pilot power")) with { Nr = [1], When = () => AtVenus(c), Again = 25 },
            .. Air(c),
            Depth(c),
            Jobs.Survey(c),
            Jobs.Look(c, "sonne_dunst", () => g.World.BodyPos("sun"), Loc.L("Die Sonne durch die Wolken suchen", "Find the Sun through the clouds")) with
            {
                When = calm,
                Word = () => Loc.L("Hier oben sieht man die Sonne noch als hellen Fleck. Am Boden ist es so hell wie an einem trüben Tag zu Hause.",
                    "Up here you can still make out the Sun as a bright patch. On the ground it is about as bright as an overcast day at home."),
            },
            Jobs.Sights(c),
        ]);

        await c.Once("nah", () => AtVenus(c) && s.Alt < 110000);
        c.Cue("m2_descent");
        _ = c.Talk("m2_02");
        await c.Once("band", band);
        c.Objective(Loc.L("Höhe halten: 51 bis 55 km", "Hold altitude: 51 to 55 km"), Txt.Live(() => crew.Pilot
            ? Loc.L($"{Height()}   ·   LEER  oder C  steigen, sinken", $"{Height()}   ·   LEER  or C  climb, descend")
            : Height()));
        await c.Keep("hoehe", band, 8, Loc.L("Höhe halten", "Hold altitude"));
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        await c.Spoken();

        string Height() => Loc.L($"Höhe {MathX.FormatDistance(s.Alt)}", $"Altitude {MathX.FormatDistance(s.Alt)}");
    }

    /// <summary>The streak to fly through, how dense it is where the ship is, and since when the collector gets power.</summary>
    private sealed class Collector(CrewCtx c)
    {
        private readonly GameCore g = c.G;
        private readonly IVenusStreaks? _streaks = c.G.Get<IClouds>("clouds")?.Streaks;
        private readonly Func<DVec3?> _spare = InnerSystem.Drifting(c, () => null, "venus", 3200, 53200);
        private DVec3? _target;

        /// <summary>When somebody gave power last.</summary>
        public double Given { get; set; } = -99;
        public double Rate => g.Time - Given < 6 ? 1.6 : 1;

        public DVec3? Pos()
        {
            if (!AtVenus(c)) return null;
            if (_streaks is null) return _spare();
            var p = g.Ship.Pos;
            if (_target is null || _target.Value.DistanceTo(p) > 14000) _target = _streaks.Nearest(p);
            // It wanders along the streak as soon as it is reached.
            if (_target is { } t && t.DistanceTo(p) < 320)
            {
                DVec3 a = _streaks.Along(t, 1400), b = _streaks.Along(t, -1400);
                var ahead = new DVec3(0, 0, -1).Rotate(g.Ship.Quat);
                _target = (a - p).Dot(ahead) > (b - p).Dot(ahead) ? a : b;
            }
            return _target ?? _spare();
        }

        public double Density()
        {
            if (!AtVenus(c)) return 0;
            if (_streaks is not null) return _streaks.Strength(g.Ship.Pos);
            return Pos() is { } p ? Math.Exp(-Math.Pow(p.DistanceTo(g.Ship.Pos) / 700, 2)) : 0;
        }
    }

    private static async GameTask Sample(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var radio = c.S.Radio;
        var collector = new Collector(c);
        Func<DVec3?> pos = collector.Pos;

        // LOT speaks of it as soon as the first one sees the streaks ahead, after 20 s at the latest.
        var since = g.Time;
        var told = false;
        c.Aside("schliere", Seen, _ => Tell());

        var off = crew.OnEvent((_, kind, _) =>
        {
            if (kind == EventKind.Power) collector.Given = g.Time;
        });
        c.Bg(c.Until(() => crew.Rec("sammler") is not null)).Finally(off);
        var first = false;
        Jobs.Start(c, [.. AtTheHeads(c, collector), .. AtTheControls(c, collector, () => first)]);

        radio.Ready(["m2_04", "m2_05", "m2_07"]);
        c.Goal(new Goal { Kind = "fly", Pos = pos, R = 120 });
        c.Marker("goal", pos, Loc.L("Dunkle Schliere", "Dark streak"));
        c.Objective(Loc.L("Durch die dunklen Schlieren fliegen", "Fly through the dark streaks"),
            Txt.Live(() => crew.Pilot ? Loc.L("Der Sammler ist offen", "The collector is open") : null));
        await c.Keep("sammler", () => collector.Density() > 0.22, 7, Loc.L("Sammler", "Collector"), decay: 0, rate: () => collector.Rate);
        first = true;
        Tell();
        c.Marker("goal", null);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        await c.Spoken();

        // Three recordings one after the other: whoever has a bad connection would otherwise come too late to the cruise.
        var end = await c.Stamp("schluss", crew.Radio.Length("m2_04") + crew.Radio.Length("m2_05") + crew.Radio.Length("m2_07") + 9);
        await c.Say("m2_04");
        c.Cue("life_first");
        await c.Delay(1.8);
        await c.Say("m2_05");
        c.Unlock("leben_schwebfaden", "wis_uv");
        g.Get<Scan>("scan")?.Done.Add("schwebfaden");
        g.Events.Emit("scanned", new Scanned("schwebfaden", true));
        await c.Delay(3);
        await c.Say("m2_07");
        await c.EndAt(end, 0);

        bool Seen()
        {
            if (g.Time - since > 20) return true;
            if (pos() is not { } p || p.DistanceTo(g.Ship.Pos) > 6000) return false;
            return new DVec3(0, 0, -1).Rotate(g.View.Quat).AngleTo(p - g.View.Pos) < 0.61;
        }

        void Tell()
        {
            if (told) return;
            told = true;
            _ = c.Talk("m2_03");
        }
    }

    /// <summary>The sample is on board as soon as LOT has said what it is.</summary>
    private static bool Known(CrewCtx c) => c.S.Radio.Heard.Contains("m2_05");

    /// <summary>
    /// At the heads: power for the collector, the next streak; when the sample is on board everybody measures something else about
    /// the threads.
    /// </summary>
    private static IEnumerable<Job> AtTheHeads(CrewCtx c, Collector collector)
    {
        var s = c.G.Ship;
        var next = StreaksAhead(c, 1);
        Func<DVec3?> right = Thread(0.7), left = Thread(-0.7), middle = Thread(0);
        Func<bool> got = () => Known(c);
        var threads = Loc.L("Fäden", "Threads");
        return
        [
            Jobs.Key(c, "zaehlen", "scan", Loc.L("Die Fäden zählen", "Count the threads"), Loc.L("R  auf die Fäden halten", "R  hold on the threads"), held: 3, pos: right, r: 0.3) with
            {
                Nr = [0], When = got, Mark = new JobMark(right, threads, "life"),
                Word = () => Loc.L("Gezählt: etwa ein Faden auf zehn Kubikmeter. Und die Wolke ist größer als jeder Ozean der Erde.",
                    "Counted: about one thread in every ten cubic metres. And the cloud is bigger than any ocean on Earth."),
            },
            Jobs.Look(c, "horchen", left, Loc.L("Nach einem Rhythmus horchen", "Listen for a rhythm"), sec: 6, r: 0.3, label: threads) with
            {
                Nr = [1], When = got, Bar = Loc.L("Horchen", "Listening"), Word = () => Loc.L("Nichts. Sie sind einfach nur da.", "Nothing. They are simply there."),
            },
            Jobs.Key(c, "strecke", "scan", Loc.L("Einen Faden der Länge nach messen", "Measure one thread from end to end"),
                Loc.L("R  auf die Fäden halten", "R  hold on the threads"), held: 3, pos: middle, r: 0.3) with
            {
                Nr = [2], When = got, Mark = new JobMark(middle, threads, "life"),
                Word = () => Loc.L("Der hier ist länger als mein Arm. Wenn ich einen hätte.", "This one is longer than my arm. If I had one."),
            },
            Jobs.Power(c, "sammeln", Loc.L("Kraft in den Sammler: dann geht es schneller", "Power for the collector: that speeds it up")) with
            {
                Nr = [0, 1], When = () => AtVenus(c) && collector.Density() > 0.15, Again = 8,
            },
            Jobs.Key(c, "schliere", "mark", Loc.L("Die nächste Schliere voraus markieren", "Mark the next streak ahead"),
                Loc.L("Ziel in die Mitte   ·   K  markieren", "Centre it   ·   K  mark"), pos: next, r: 0.14) with
            {
                When = () => next() is not null, Mark = new JobMark(next, Loc.L("Dunkle Schliere", "Dark streak")), Again = 14,
            },
            .. Air(c),
            Depth(c),
            Jobs.Survey(c),
            Jobs.Sights(c),
        ];

        // Fourteen metres in front of the ship, turned by this angle.
        Func<DVec3?> Thread(double a) => () => AtVenus(c) ? new DVec3(Math.Sin(a) * 14, 2, -Math.Cos(a) * 14).Rotate(s.Quat) + s.Pos : null;
    }

    /// <summary>At the controls: a second sample, then up to see how high the threads live.</summary>
    /// <param name="first">The first sample is complete.</param>
    private static IEnumerable<Job> AtTheControls(CrewCtx c, Collector collector, Func<bool> first)
    {
        var s = c.G.Ship;
        Func<DVec3?> pos = collector.Pos;
        double more = 0, floor = s.Alt;
        return
        [
            new Job
            {
                Id = "zweite", At = JobAt.Pilot, Text = Loc.L("Eine zweite Probe holen: weiter durch die Streifen", "Take a second sample: on through the streaks"),
                Hint = Loc.L("W  Schub", "W  thrust"), Goal = new Goal { Kind = "fly", Pos = pos, R = 120 },
                Mark = new JobMark(pos, Loc.L("Dunkle Schliere", "Dark streak"), "goal"), Bar = Loc.L("Zweite Probe", "Second sample"),
                When = () => first() && AtVenus(c),
                // First LOT says what it is.
                Step = dt => more = Math.Min(Known(c) ? 1 : 0.98, more + (collector.Density() > 0.22 ? dt * collector.Rate : 0) / 25),
                Word = () => Loc.L("Die zweite Probe ist an Bord. Dieselben Fäden. Es war also kein Zufall.", "The second sample is on board. The same threads. So it wasn't chance."),
            },
            new Job
            {
                Id = "hoeher", At = JobAt.Pilot, Text = Loc.L("Nachsehen, ob sie auch weiter oben leben", "See if they live higher up as well"),
                Hint = Loc.L("LEER  steigen", "LEER  climb"), Goal = new Goal { Kind = "alt", LiveMin = () => floor + 1000 }, Bar = Loc.L("Höhe", "Altitude"),
                When = () => Known(c) && AtVenus(c), Begin = () => floor = s.Alt, Step = _ => (s.Alt - floor) / 1000,
                Word = () => Loc.L("Hier oben sind es weniger. Sie bleiben, wo es warm ist.", "There are fewer of them up here. They stay where it is warm."),
            },
        ];
    }
}
