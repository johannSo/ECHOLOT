using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

// What there is to see: planets, bodies to measure, the edge of the night, the sun, the course.
public static partial class Jobs
{
    private sealed record Sight(string Id, LText Word);

    /// <summary>What can be found as a bright dot from space; a sentence about it that is true everywhere.</summary>
    private static readonly Sight[] Bright =
    [
        new("jupiter", new LText("Jupiter. Von dort kommt der Rhythmus.", "Jupiter. That is where the rhythm comes from.")),
        new("venus", new LText("Venus. Ihre Wolken werfen drei Viertel des Lichts zurück, darum ist sie so hell.",
            "Venus. Its clouds throw back three quarters of the light, that's why it is so bright.")),
        new("mars", new LText("Mars. Das Rot ist Rost.", "Mars. The red is rust.")),
        new("saturn", new LText("Saturn. Von hier aus nur ein Punkt. Die Ringe kommen später.", "Saturn. Just a dot from here. The rings come later.")),
        new("earth", new LText("Die Erde. Alle, die wir kennen, leben auf diesem Punkt.", "Earth. Everyone we know lives on that dot.")),
        new("mercury", new LText("Merkur. Er entfernt sich nie weit von der Sonne, darum sieht man ihn von zu Hause so selten.",
            "Mercury. It never strays far from the Sun, that's why you so rarely see it from home.")),
        new("uranus", new LText("Uranus. Mit bloßem Auge gerade noch zu sehen. Die wenigsten wissen das.",
            "Uranus. Only just visible to the naked eye. Hardly anyone knows that.")),
        new("phobos", new LText("Phobos. Er steht so tief, dass er dreimal am Tag um den Mars läuft.", "Phobos. It is so low that it circles Mars three times a day.")),
        new("deimos", new LText("Deimos. Nur fünfzehn Kilometer groß.", "Deimos. Only fifteen kilometres across.")),
        new("io", new LText("Io. Rund vierhundert Vulkane auf einem Mond, kaum größer als unserer.", "Io. Around four hundred volcanoes on a moon hardly bigger than ours.")),
        new("europa", new LText("Europa. Hell und glatt, fast ohne Krater. Das Eis ist jung.", "Europa. Bright and smooth, hardly a crater. The ice is young.")),
        new("ganymede", new LText("Ganymed. Der größte Mond von allen, größer als der Planet Merkur.", "Ganymede. The biggest moon of all, bigger than the planet Mercury.")),
        new("callisto", new LText("Kallisto. Krater neben Krater. Dort ist seit Milliarden Jahren fast nichts passiert.",
            "Callisto. Crater next to crater. Almost nothing has happened there for billions of years.")),
    ];

    private static readonly HashSet<string> Moons = ["phobos", "deimos", "io", "europa", "ganymede", "callisto"];

    /// <summary>Lookout (sights): the next body above the horizon that has not been found yet, with its distance.</summary>
    public static Job Sights(CrewCtx c)
    {
        var w = c.G.World;
        var seen = c.S.JobMemory.Seen;
        var fits = new List<Sight>();
        Sight? t = null;
        double p = 0;
        Func<DVec3?> pos = () => t is null ? null : w.BodyPos(t.Id);
        return new Job
        {
            Id = "ausschau",
            Text = Txt.Live(() => t is null ? null : Loc.L($"Ausschau halten: {Bodies.Get(t.Id).Name}", $"Keep a lookout: {Bodies.Get(t.Id).Name}")),
            Hint = Loc.L("MAUS  umsehen   ·   Mausrad  näher", "MOUSE  look around   ·   Mouse wheel  closer"),
            Goal = new Goal { Kind = "aim", Id = "ausschau", Pos = pos, R = 0.08 },
            Bar = Loc.L("In der Mitte halten", "Keep it centred"),
            Mark = new JobMark(pos, Loc.L("Heller Punkt", "Bright dot")),
            Gate = () => Sky(c) && ((t is not null && !seen.Contains(t.Id) && Sees(c, pos())) || (t = Open()) is not null),
            OnBegin = () => p = 0,
            Step = dt => p = Fill(p, Off(c, pos()) < 0.08, dt, 1.6),
            OnDone = () =>
            {
                if (t is not null) seen.Add(t.Id);
            },
            Word = () =>
            {
                var x = t;
                t = null;
                return x is null ? null : $"{x.Word} {HowFar((w.BodyPos(x.Id) - c.G.View.Pos).Length / 1e9)}";
            },
            Again = 6,
        };

        Sight? Open()
        {
            fits.Clear();
            foreach (var x in Bright)
            {
                if (seen.Contains(x.Id) || x.Id == w.Ref.Id || w.Ref.Parent == x.Id || (x.Id == "jupiter" && !c.S.Radio.Heard.Contains("m0_04"))) continue;
                if (Moons.Contains(x.Id) && Bodies.Get(x.Id).Parent is var parent && parent != w.Ref.Id && parent != w.Ref.Parent) continue;
                if (Sees(c, w.BodyPos(x.Id))) fits.Add(x);
            }
            return fits.Count > 0 ? fits[Math.Max(0, c.Job - 1) % fits.Count] : null;
        }
    }

    private static string HowFar(double millions) =>
        millions < 3 ? Loc.L($"Gerade {MathX.Round(millions * 1000)} Tausend Kilometer entfernt.", $"{MathX.Round(millions * 1000)} thousand kilometres away right now.")
        : millions > 999 ? Loc.L($"Gerade {Loc.Dec(millions / 1000)} Milliarden Kilometer entfernt.", $"{Loc.Dec(millions / 1000)} billion kilometres away right now.")
        : Loc.L($"Gerade {MathX.Round(millions)} Millionen Kilometer entfernt.", $"{MathX.Round(millions)} million kilometres away right now.");

    /// <summary>Measuring what is in reach and not in the logbook yet (survey): bodies and places, counts for all.</summary>
    public static Job Survey(CrewCtx c)
    {
        var scan = c.G.Get<Scan>("scan");
        ScanPoint? q = null;
        var t = 0;
        double single = 0;
        Func<DVec3?> pos = () => q?.Pos();
        return new Job
        {
            Id = "messen",
            Text = Txt.Live(() => q is null ? null : Loc.L($"Vermessen: {q.Label()}", $"Scan: {q.Label()}")),
            Hint = Loc.L("R  halten und Ziel in der Bildmitte behalten", "R  hold and keep the target centred"),
            Goal = new Goal { Kind = "scan", Id = "messen", Pos = pos, R = 1e13 },
            Mark = new JobMark(pos, Loc.L("Noch nicht vermessen", "Not scanned yet")),
            Gate = () =>
            {
                if (q is not null && Good(q)) return true;
                q = null;
                if (++t % 4 != 1) return false;
                q = Find();
                return q is not null;
            },
            Step = _ => q is not null && scan?.Has(q.Id) == true ? 1 : 0,
            Again = 0,
        };

        bool Good(ScanPoint p)
        {
            if (scan!.Has(p.Id) || p.Enabled?.Invoke() == false || p.Pos() is not { } at) return false;
            return at.DistanceTo(c.G.View.Pos) < p.Range() && (at.LengthSq < 1 || !Hidden(c, at * 1.001));
        }

        ScanPoint? Find()
        {
            if (scan is null) return null;
            var n = Math.Max(0, c.Job - 1);
            ScanPoint? first = null;
            foreach (var p in scan.Points)
            {
                if (!(p.Id.StartsWith("body_", StringComparison.Ordinal) || p.Id.StartsWith("ort_", StringComparison.Ordinal)) || !Good(p)) continue;
                first ??= p;
                if (n-- == 0) return p;
            }
            // Only one target for all: leave it to the first one, the others help only after a while.
            if (first is null)
            {
                single = 0;
                return null;
            }
            if (single == 0) single = c.G.Time;
            return c.G.Time - single > 12 ? first : null;
        }
    }

    /// <summary>Above the Earth: the edge of the night (dawn).</summary>
    public static Job Dawn(CrewCtx c)
    {
        var w = c.G.World;
        return Look(c, "nacht", () =>
        {
            if (w.Ref.Id != "earth") return null;
            var up = c.G.Ship.Pos.Normalized();
            return up.AddScaled(w.SunDir, -w.SunDir.Dot(up)).WithLength(w.Ref.R);
        }, Loc.L("Die Grenze zwischen Nacht und Tag suchen", "Find the edge between night and day"), r: 0.16, once: true, label: Loc.L("Tagesanbruch", "Daybreak")) with
        {
            When = () => w.Ref.Id == "earth",
            Word = () => Loc.L("Dort unten wird es gerade hell. Am Äquator läuft der Morgen mit 1670 Kilometern pro Stunde nach Westen.",
                "Down there it is just getting light. At the equator, morning moves west at 1,670 kilometres an hour."),
        };
    }

    /// <summary>The sun, and how old its light is.</summary>
    public static Job Sun(CrewCtx c)
    {
        var w = c.G.World;
        return Look(c, "sonne", () => w.BodyPos("sun"), Loc.L("Die Sonne suchen", "Find the Sun"), once: true, label: Loc.L("Sonne", "Sun")) with
        {
            When = () => !Hidden(c, w.BodyPos("sun")),
            Word = () =>
            {
                var s = (int)MathX.Round((w.BodyPos("sun") - c.G.View.Pos).Length / 2.998e8);
                return Loc.L($"Die Sonne. Dieses Licht ist {s / 60} Minuten und {s % 60} Sekunden alt.", $"The Sun. This light is {s / 60} minutes and {s % 60} seconds old.");
            },
        };
    }

    /// <summary>Checking the course as with a sextant (fix): up to three known bodies into the middle, one after the other.</summary>
    public static Job Fix(CrewCtx c, IReadOnlyList<string> ids)
    {
        var w = c.G.World;
        var q = new List<string>();
        var k = 0;
        double p = 0, sum = 0, n = 0;
        Func<DVec3?> pos = () => k < q.Count ? w.BodyPos(q[k]) : null;
        return new Job
        {
            Id = "kurs",
            Text = Txt.Live(() => k >= q.Count ? null : Loc.L(
                $"Kurs prüfen: {Bodies.Get(q[k]).Name} anpeilen ({k + 1} von {q.Count})", $"Check the course: sight {Bodies.Get(q[k]).Name} ({k + 1} of {q.Count})")),
            Hint = Loc.L("MAUS  genau in die Mitte", "MOUSE  right in the middle"),
            Goal = new Goal { Kind = "aim", Id = "kurs", Pos = pos, R = 0.05 },
            Bar = Loc.L("Peilen", "Sighting"),
            Mark = new JobMark(pos, Loc.L("Anpeilen", "Sight this")),
            Gate = () =>
            {
                if (!Sky(c)) return false;
                if (q.Count < 2) Open();
                return q.Count > 1;
            },
            OnBegin = () =>
            {
                k = 0;
                p = sum = n = 0;
                Open();
            },
            Again = 40,
            Step = dt =>
            {
                if (k < q.Count && !Sees(c, pos()))
                {
                    p = 0;
                    k++;
                    return k >= q.Count ? 1 : (double)k / q.Count;
                }
                var a = Off(c, pos());
                if (a < 0.08)
                {
                    p += dt / 1.4;
                    sum += a * dt;
                    n += dt;
                }
                else
                {
                    p = Math.Max(0, p - dt * 0.5);
                }
                if (p >= 1)
                {
                    p = 0;
                    k++;
                }
                return k >= q.Count ? 1 : Math.Min(0.99, (k + p) / q.Count);
            },
            Word = () =>
            {
                var d = Loc.Dec(sum / Math.Max(0.1, n) * 180 / Math.PI);
                return Loc.L($"Kurs bestätigt. Abweichung {d} Grad.", $"Course confirmed. Off by {d} degrees.");
            },
        };

        // Everybody begins with another one.
        void Open()
        {
            q.Clear();
            foreach (var id in ids) if (id != w.Ref.Id && Sees(c, w.BodyPos(id))) q.Add(id);
            var from = q.Count > 0 ? c.Job % q.Count : 0;
            for (var i = 0; i < from; i++) q.Add(q[i]);
            q.RemoveRange(0, from);
            if (q.Count > 3) q.RemoveRange(3, q.Count - 3);
        }
    }

    /// <summary>True position of something to find on a cruise.</summary>
    internal static DVec3 PlaceOf(GameCore g, FindId find) => g.World.Ref.Id == FoundAt(find) ? DVec3.Zero : g.World.BodyPos(FoundAt(find));

    private static string FoundAt(FindId find) => find switch
    {
        FindId.FindSonne => "sun",
        FindId.FindJupiter => "jupiter",
        FindId.FindSaturn => "saturn",
        FindId.FindUranus => "uranus",
        FindId.FindNeptun => "neptune",
        _ => "earth",
    };

    /// <summary>Rolling the hull so that the heads can see (roll): the mast shall point to the Earth or to the find.</summary>
    public static Job Roll(CrewCtx c)
    {
        var crew = c.Crew;
        var s = c.G.Ship;
        double p = 0;
        // Begun: shortly before the end little is left, and the work would already count as needless.
        var rolling = false;
        return new Job
        {
            Id = "rollen", At = JobAt.Pilot,
            Text = Loc.L("Das Schiff rollen: freie Sicht für die Köpfe", "Roll the ship: a clear view for the sensor heads"),
            Hint = Loc.L("Q  oder E  halten", "Q  or E  hold"),
            Goal = new Goal { Kind = "key", Id = "rollRight", Min = 1 },
            Bar = Loc.L("Freie Sicht", "Clear view"),
            When = () => c.G.Mode == "cruise" && crew.Active.Count > 1 && (rolling || Miss() > 0.8),
            Step = dt => p = MathX.Clamp(p + (Miss() < 0.5 ? dt : -dt) / 1.5, 0, 1),
            OnBegin = () =>
            {
                p = 0;
                rolling = true;
            },
            OnEnd = () =>
            {
                p = 0;
                rolling = false;
            },
            Word = () => Loc.L("Freie Sicht. Danke vom Mast.", "Clear view. The mast says thanks."),
            Again = 20,
        };

        double Miss()
        {
            var to = Body(c, c.S.Radio.Current?.Who != "falk" && crew.Finds.Current is { } find ? FoundAt(find) : "earth");
            var d = (to - s.Pos).Normalized();
            var f = new DVec3(0, 0, -1).Rotate(s.Quat);
            d = d.AddScaled(f, -d.Dot(f));
            return d.LengthSq < 0.02 ? 0 : d.Normalized().AngleTo(DVec3.UnitY.Rotate(s.Quat));
        }
    }

    /// <summary>Arrival (show): the pilot turns the planet into the window so that all can see it.</summary>
    public static Job Show(CrewCtx c, string body)
    {
        var w = c.G.World;
        var name = Bodies.Get(body).Name;
        return Look(c, "fenster", () => Body(c, body), Loc.L($"{name} ins Fenster drehen, damit ihn alle sehen", $"Turn {name} into the window so everyone can see it"), sec: 3, r: 0.35) with
        {
            At = JobAt.Pilot, Hint = Loc.L("MAUS  Nicken und Gieren", "MOUSE  pitch and yaw"),
            When = () => w.Ref.Id == body && c.G.Mode == "flight" && !c.G.Ship.Landed,
        };
    }
}
