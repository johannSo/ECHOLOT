using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>What <see cref="Jobs.Tapping"/> counts: strokes of all together.</summary>
public sealed class Taps
{
    public int N { get; internal set; }
}

/// <summary>Somebody calls from the landing place (<see cref="Jobs.Landing"/>).</summary>
public sealed record LandingCall(string Text, string Label, string Word);

// What helps the others: power, the line to Earth, the cross bearing, finds, the landing.
public static partial class Jobs
{
    /// <summary>Offers jobs until the stage ends or somebody stops them (jobs). Looking for stars and sounding the depth are always there.</summary>
    public static JobList Start(CrewCtx c, params IEnumerable<Job?> jobs) => new(c, jobs);

    /// <summary>Giving power (power): SPACE at the head, when the pilot can use it.</summary>
    public static Job Power(CrewCtx c, string id, Txt text)
    {
        var crew = c.Crew;
        bool gave = false, on = false;
        Action? off = null;
        return new Job
        {
            Id = id, Text = text, Hint = Loc.L("LEER  halten", "LEER  hold"),
            Goal = new Goal { Kind = "key", Id = "up", Min = 0.6 },
            Gate = () => on || Turn(),
            OnBegin = () =>
            {
                gave = false;
                on = true;
                off = crew.OnEvent((from, kind, _) => gave |= kind == EventKind.Power && from == crew.Me);
            },
            OnEnd = () =>
            {
                on = false;
                off?.Invoke();
                off = null;
            },
            Step = _ => gave ? 1 : 0,
        };

        // In turn: a second gift at the same time hardly helps.
        bool Turn()
        {
            var n = 0;
            foreach (var m in crew.Active) if (m.Station != Station.Pilot && m.Body is null) n++;
            return n < 2 || Math.Floor(crew.Now() / 6) % n == Math.Max(0, c.Job - 1) % n;
        }
    }

    /// <summary>
    /// Holding the line (line): while somebody on Earth speaks, a head keeps it in the middle; beside it there is only
    /// noise. If the Earth is below the horizon, it goes by the relay satellite high above us.
    /// </summary>
    public static Job HoldLine(CrewCtx c)
    {
        var w = c.G.World;
        var crew = c.Crew;
        double good = 0, hum = 0;
        bool? clear = null;
        Func<bool> relay = () => w.Ref.Id != "earth" && Hidden(c, w.BodyPos("earth"));
        Func<DVec3?> pos = () => relay() ? c.G.Ship.Pos * 4 : Body(c, "earth");
        var label = Loc.L("Leitung", "Line");
        return new Job
        {
            Id = "leitung", Nr = [0], First = true,
            Text = Txt.Live(() => relay()
                ? Loc.L("Leitung halten: Relaissatellit in der Mitte", "Hold the line: keep the relay satellite centred")
                : Loc.L("Leitung halten: Erde in der Mitte", "Hold the line: keep Earth centred")),
            Hint = Txt.Live(() => clear == true ? Loc.L("Klar und deutlich", "Loud and clear") : Loc.L("Es rauscht, solange niemand hinsieht", "It crackles while nobody is looking that way")),
            Goal = new Goal { Kind = "aim", Id = "leitung", Pos = pos, R = 0.1 },
            Mark = new JobMark(pos, label), Bar = label,
            When = () => c.S.Radio.Current?.Who == "falk",
            Begin = () =>
            {
                clear = null;
                hum = 0;
                crew.Heads.Target(pos, label);
            },
            End = () => crew.Heads.Target(null),
            Step = dt =>
            {
                var on = Off(c, pos()) < 0.12;
                good = MathX.Clamp(good + (on ? dt : -dt) / 1.2, 0, 0.99);
                hum -= dt;
                if (on != clear)
                {
                    if (on || clear is not null) crew.Sound.Crew(on ? "line_clear" : "line_noise");
                    clear = on;
                    hum = 2.5;
                }
                else if (!on && hum <= 0)
                {
                    hum = 2.5;
                    crew.Sound.Crew("line_noise");
                }
                return good;
            },
        };
    }

    /// <summary>Something to find on the way (Finds): the Listener leads there, the beam pins it down.</summary>
    private static Job Signal(CrewCtx c)
    {
        var finds = c.Crew.Finds;
        Func<DVec3?> pos = () => finds.Current is { } find ? Body(c, FoundAt(find)) : null;
        return new Job
        {
            Id = "fund", First = true, Again = 0,
            Text = Loc.L("Da ist etwas im Rauschen: finden und vermessen", "There is something in the noise: find it and scan it"),
            Hint = Loc.L("Zum stärksten Ausschlag drehen   ·   R  halten", "Turn towards the strongest reading   ·   R  hold"),
            Goal = new Goal { Kind = "scan", Id = "fund", Pos = pos, R = 1e14 },
            When = () => finds.Current is not null && Sees(c, pos()),
            Step = _ => finds.Current is null ? 1 : 0,
        };
    }

    private static readonly string[] Known = ["sun", "venus", "jupiter", "mars", "earth", "saturn"];

    /// <summary>
    /// On the way (voyage): line, common bearing, measuring what is in reach, lookout; the controls roll the ship. In free
    /// exploration everybody takes bearings alone, and only on the way: without a course there is nothing to check.
    /// </summary>
    public static IEnumerable<Job> Voyage(CrewCtx c, IReadOnlyList<string>? by = null, bool free = false)
    {
        by ??= Known;
        Func<bool> alone = () => c.G.Mode == "cruise" && (free || c.Crew.Active.Count < 2);
        return
        [
            Signal(c), HoldLine(c), Survey(c), .. free ? [] : Cross(c, by), Fix(c, by) with { Nr = [0, 1], When = alone }, Sights(c),
            Fix(c, [.. by.Reverse()]) with { Id = "kurs_b", Nr = [2], When = alone }, Roll(c),
            Fix(c, ["sun", "earth", "venus", "jupiter", "mars"]) with { Id = "kurs_p", At = JobAt.Pilot, When = alone },
            Sights(c) with { Id = "ausschau_p", At = JobAt.Pilot, When = () => c.G.Mode == "cruise" || !c.G.Ship.Landed },
            Survey(c) with { Id = "messen_p", At = JobAt.Pilot, When = () => c.G.Mode == "flight" && !c.G.Ship.Landed },
        ];
    }

    /// <summary>The find of a long cruise (find): as soon as nobody speaks any more.</summary>
    public static void Find(CrewCtx c, FindId id, Func<bool>? talked = null)
    {
        c.Bg(Run());

        async GameTask Run()
        {
            var finds = c.Crew.Finds;
            var cruise = c.G.Get<Cruise>("cruise");
            double calm = 0;
            await c.Until(() =>
            {
                calm = c.G.Mode == "cruise" && cruise?.Active == true && !c.S.Radio.Busy && talked?.Invoke() != false ? calm + c.S.Dt : 0;
                return calm > 1 || finds.Found.Contains(id);
            });
            if (finds.Found.Contains(id) || c.Fast || cruise is null) return;
            var left = cruise.Duration * (1 - cruise.Progress) - 2;
            if (left > 4) await finds.Start(id, Math.Min(12, left));
        }
    }

    /// <summary>
    /// Tapping in time with F (tapping): every stroke that sits goes to all. No condition, no counting of mistakes. Returns
    /// the number of common strokes.
    /// </summary>
    /// <param name="busy">Something of one's own is going on: the display waits, tapping works all the same.</param>
    public static Taps Tapping(CrewCtx c, Func<bool> until, Func<bool>? busy = null)
    {
        const double window = 0.22;
        var crew = c.Crew;
        var g = c.G;
        var taps = new Taps();
        // In the film scene F belongs to the beat: whoever still stands beside the ladder would otherwise climb into the ship in the middle of it.
        var interact = c.S.Cine ? g.Get<Interact>("interact") : null;
        if (interact is not null) interact.Locked = true;
        var mine = 0;
        double last = -1, flash = 0, shown = -1;
        string? shownText = null;
        var off = crew.OnEvent((from, kind, _) =>
        {
            if (kind != EventKind.Pulse) return;
            taps.N++;
            if (from != crew.Me) crew.Sound.Crew("tap", null, from);
        });
        c.Bg(Run());
        return taps;

        async GameTask Run()
        {
            try
            {
                c.Goal(new Goal { Kind = "tap", Id = "interact" });
                await c.Until(() =>
                {
                    flash -= c.S.Dt;
                    if (g.Input.Pressed("interact") && c.Ui?.MenuOpen != true) Tap();
                    var text = busy?.Invoke() == true ? null
                        : c.S.Radio.Heard.Contains("m1_08") ? Loc.L("F  Den Takt mitklopfen: zwei Schläge, eine Pause", "F  tap along: two beats, a pause")
                        : Loc.L("F  Mitklopfen", "F  tap along");
                    Prompt(text, flash > 0 ? 1 : Math.Min(1, mine / 8.0) * 0.999);
                    return until();
                });
            }
            finally
            {
                if (interact is not null) interact.Locked = false;
                off();
                c.Ui?.Prompt("tap", null);
                if (!c.Ended) c.Goal(new Goal { Kind = "wait" });
            }
        }

        void Tap()
        {
            var beat = Rhythm.BeatCount(g.Time);
            var f = beat - Math.Floor(beat);
            double lub = Math.Abs(f) * Rhythm.Period, dub = Math.Abs(f - Rhythm.Dub / Rhythm.Period) * Rhythm.Period, next = Math.Abs(f - 1) * Rhythm.Period;
            var i = lub <= dub && lub <= next ? 0 : dub <= next ? 1 : 2;
            var stroke = Math.Floor(beat) * 2 + i;
            if (Math.Min(lub, Math.Min(dub, next)) >= window || stroke == last) return;
            last = stroke;
            mine++;
            flash = 0.35;
            crew.Event(EventKind.Pulse, 1);
            crew.Sound.Crew("pulse");
        }

        void Prompt(string? text, double p)
        {
            // As few new objects as possible: this runs per frame.
            if (text == shownText && p == shown) return;
            shownText = text;
            shown = p;
            c.Ui?.Prompt("tap", text, text is null ? null : new PromptOpts(null, p) { Film = true });
        }
    }

    /// <summary>Approach and landing (landing): one head looks for the place, one measures the ground, all give power on the last metres.</summary>
    public static IEnumerable<Job> Landing(CrewCtx c, string place, LandingCall? call = null)
    {
        var g = c.G;
        var s = g.Ship;
        var crew = c.Crew;
        var body = Places.Get(place).Body;
        var pad = c.Pad(place);
        var told = false;
        Func<bool> near = () => g.Terrain is not null && g.World.Ref.Id == body && !s.Landed && s.Alt < 15000;
        Func<DVec3?> target = () => crew.Mark.Landing()?.Invoke() ?? pad();
        c.Aside("boden", () => told, _ =>
        {
            if (target() is not { } p || g.Terrain is not { } terrain) return;
            var a = terrain.NormalAt(p, 4).AngleTo(p) * 180 / Math.PI;
            var degrees = MathX.Round(a);
            c.Notify(a < 7
                ? Loc.L($"Boden gemessen: {degrees} Grad geneigt. Da kann man stehen.", $"Ground measured: {degrees} degrees of slope. We can stand on that.")
                : Loc.L($"Boden gemessen: {degrees} Grad geneigt. Besser etwas daneben.", $"Ground measured: {degrees} degrees of slope. Better a little to the side."));
        });
        return
        [
            .. call is null ? (Job[])[] :
            [
                Look(c, "ruf", pad, call.Text, sec: 3, r: 0.12, label: call.Label) with
                {
                    Nr = [1], Bar = Loc.L("Leitstrahl", "Beacon"), When = () => g.World.Ref.Id == body && !s.Landed && !Hidden(c, pad()), Word = () => call.Word,
                },
            ],
            new Job
            {
                Id = "platz", Nr = [0], Text = Loc.L("Einen flachen Landeplatz suchen", "Find a flat landing spot"),
                Hint = Loc.L("3  Bauchkopf   ·   K  markieren", "3  belly head   ·   K  mark"),
                Goal = new Goal { Kind = "land", Place = place, Pos = target },
                When = () => near() && crew.Mark.Landing() is null,
                Step = _ => crew.Mark.Landing() is null ? 0 : 1,
                Again = 20,
            },
            Key(c, "boden", "scan", Loc.L("Den Boden am Landeplatz messen", "Measure the ground at the landing spot"),
                Loc.L("R  auf den Landeplatz halten", "R  hold on the landing spot"), held: 1.5, pos: target, r: 0.1) with
            {
                Nr = [1, 2], When = () => near() && crew.Rec("boden") is null, Done = () => told = true,
            },
            Power(c, "kraft", Loc.L("Dem Piloten beim Landen Kraft geben", "Give the pilot power for the landing")) with
            {
                When = () => near() && s.RadarAlt < 1500, Again = 13,
            },
        ];
    }
}
