using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m8.ts: Uranus with several players (CREW.md 6.2).</summary>
internal static class M8
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages = [("anflug", Approach), ("horchen", Listen), ("brief", Letters)];

    /// <summary>In which order the first, second, … person looks for the four voices.</summary>
    private static readonly int[][] Orders = [[1, 4, 2, 3], [4, 1, 3, 2], [2, 3, 1, 4], [3, 2, 4, 1]];

    /// <summary>Names of the four voices: 1 heart, 2 Enceladus, 3 Titan, 4 the unknown one.</summary>
    private static string Voice(int v) => v switch
    {
        1 => Loc.L("das Herz", "the heart"),
        2 => Loc.L("die Stimme von Enceladus", "the voice from Enceladus"),
        3 => Loc.L("die tiefe Stimme von Titan", "the deep voice from Titan"),
        _ => Loc.L("eine Stimme, die keiner kennt", "a voice nobody knows"),
    };

    private static async GameTask Approach(CrewCtx c)
    {
        var g = c.G;
        Func<DVec3?> moon = () => InFlight(c) ? g.World.BodyPos("miranda") : null;
        var own = Jobs.Start(c,
        [
            .. Neben.ListenTo(c, "echo", "neptune", new Listening(Loc.L("Voraus hören: das letzte Echo finden", "Listen ahead: find the last echo"), Loc.L("Das Echo", "The echo"),
                () => Loc.L("Es ist vor uns. Wir holen auf.", "It's ahead of us. We're catching up."), 3, k => 0.12 + 0.4 * k) { Nr = [0], Sec = 11 }),
            .. Neben.Send(c, Loc.L("die Messung vom Mast", "the recording from the mast")), .. Neben.Net(c),
            .. Jobs.Voyage(c, ["sun", "saturn", "uranus", "jupiter", "neptune"]),
        ]);
        await c.Travel("uranus", text: Loc.L("Dem Echo nach: Kurs auf den Uranus", "Follow the echo: course for Uranus"), find: FindId.FindUranus);
        own.Stop();

        // First Uranus for all while LOT is telling about it, then the nose to where they will listen in a moment.
        Func<DVec3?> far = () => InFlight(c) ? g.World.BodyPos("neptune") : null;
        var around = Jobs.Start(c, Jobs.Show(c, "uranus"),
            Jobs.Look(c, "bug", far, Loc.L("Den Bug auf Neptun drehen: Dorthin läuft das Echo", "Turn the nose to Neptune: that is where the echo is heading"),
                sec: 3, r: 0.12, label: Loc.L("Neptun", "Neptune")) with
            {
                At = JobAt.Pilot, Hint = Loc.L("MAUS  Nicken und Gieren", "MOUSE  pitch and yaw"), When = () => far() is not null && !g.Ship.Landed,
            },
            Jobs.Look(c, "miranda", moon, Loc.L("Den Mond Miranda suchen: einen Landeplatz", "Look for the moon Miranda: a place to land"), sec: 5, label: "Miranda") with
            {
                Word = () => Loc.L("Miranda ist eingetragen. Dort steht wohl die höchste Klippe des Sonnensystems.",
                    "Miranda is on the map. It has what may be the highest cliff in the solar system."),
            },
            Jobs.Survey(c), Jobs.Survey(c) with { Id = "messen_p", At = JobAt.Pilot }, Jobs.Sights(c));
        c.Title(Loc.L("Stille", "Silence"), Loc.L("Uranus · 19,8 Astronomische Einheiten", "Uranus · 19.8 astronomical units"));
        await c.Delay(2.5);
        await c.Say("m8_01");
        await c.Delay(1);
        around.Stop();
        await Rings(c);
    }

    private static bool InFlight(CrewCtx c) => c.G.World.Ref.Id == "uranus" && c.G.Mode == "flight";

    /// <summary>
    /// Chunks from the rings: just under half a minute of defence, so that something is at stake once more after Titan. It costs
    /// nothing but pride: hits are counted.
    /// </summary>
    private static async GameTask Rings(CrewCtx c)
    {
        const string key = "ringe";
        var g = c.G;
        if (g.Get<IIce>("ice") is not { } ice) return;
        double[]? v = null;
        var over = c.Bg(c.Decide(key, () => ice.State == "fertig" ? [ice.Hits] : null, v => v.Length == 1 && v[0] >= 0 && v[0] < 60));
        over.Finally(() =>
        {
            if (!over.IsFailed) v = over.Value;
        });
        if (!c.Fast || c.Crew.Rec(key) is null)
        {
            c.Notify(Loc.L("Brocken aus den Ringen des Uranus kreuzen unsere Bahn.", "Chunks from the rings of Uranus are crossing our path."));
            ice.Begin(() => g.Ship.Pos, 24);
        }
        var part = "";
        c.Goal(new Goal { Kind = "scan", Id = "eis", Pos = () => ice.Target, R = 1e5 });
        c.Objective(Loc.L("Den Rumpf schützen: Brocken zersprengen", "Protect the hull: break up the chunks"), Txt.Live(() => ice.Hint));
        var front = Loc.L("Dein Himmel: vorn", "Your sky: ahead");
        try
        {
            await c.Until(() =>
            {
                var sky = M6.Sector(c, front);
                if (sky != part) c.Role(part = sky);
                return v is not null;
            });
        }
        finally
        {
            ice.End();
            if (!c.Ended) c.Role(null);
        }
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        var hits = (await over) is { Length: > 0 } counted ? counted[0] : 0;
        c.Notify(hits != 0 ? Loc.L($"Durch. Treffer am Rumpf: {hits}.", $"We are through. Hits on the hull: {hits}.")
            : Loc.L("Durch, ohne einen Kratzer.", "Through without a scratch."));
        await c.Delay(2.5);
    }

    private static async GameTask Listen(CrewCtx c)
    {
        var g = c.G;
        var s = g.Ship;
        var crew = c.Crew;
        var on = await c.Cast();
        await c.Travel("uranus");
        _ = c.Talk("m8_02");
        c.Cue("m8_silence");

        // Everybody switches off what hums at their own place.
        var what = c.Job switch
        {
            0 => Loc.L("Triebwerke und Scheinwerfer aus", "Engines and floodlights off"),
            1 => Loc.L("Motor im Sensorkopf aus", "Sensor head motor off"),
            2 => Loc.L("Pumpen aus", "Pumps off"),
            _ => Loc.L("Licht in der Kabine aus", "Cabin light off"),
        };
        _ = c.Until(() =>
        {
            if (!CrewCtx.Has(crew.Claims("aus"), crew.Me)) return crew.Rec("aus") is not null;
            if (crew.Pilot)
            {
                s.Throttle = 0;
                s.Lights = false;
            }
            return true;
        });
        await c.Each("aus", what, 12, limit: 25, hold: 0.8, text: Loc.L("Alles abschalten, was brummt", "Switch off everything that hums"),
            hint: Loc.L($"F  halten: {what}", $"F  hold: {what}"));
        c.Goal(new Goal { Kind = "quiet" });
        c.Objective(Loc.L("Still werden", "Go quiet"), Txt.Live(() => crew.Pilot && s.Throttle > 0.05 ? Loc.L("X  Triebwerke aus", "X  engines off")
            : crew.Pilot && s.Lights ? Loc.L("L  Scheinwerfer aus", "L  floodlights off")
            : Loc.L("Nichts anfassen", "Don't touch anything")));
        await c.Hush(() => c.Keep("stille", () => s.Throttle < 0.05 && !s.Lights && Math.Abs(s.Rate.X) + Math.Abs(s.Rate.Y) < 0.5, 4, Loc.L("Stille", "Silence"), timeout: 25));
        await c.Spoken();

        // The echo wanders by itself from the side of the sun outwards. Path and time come from the host, so that all look at the same
        // part of the sky. Its voices lie a little apart: everybody holds one, and what is held sounds for all.
        var way = await c.Decide("bahn", () =>
        {
            var from = new DVec3(0, 0.12, -1).Rotate(s.Quat).Normalized();
            var to = from.Cross(DVec3.UnitY.Rotate(s.Quat)).Normalized();
            return [from.X, from.Y, from.Z, to.X, to.Y, to.Z];
        }, v => v.Length == 6 && Math.Abs(MathX.Hypot(v[0], v[1], v[2]) - 1) < 0.01 && Math.Abs(MathX.Hypot(v[3], v[4], v[5]) - 1) < 0.01);
        var echo = new Echo(c, way, await c.Stamp("ab"));
        await c.ReceiverOn();
        c.Source(echo.Source);
        await echo.Collect(on);
        c.Role(null);
        crew.Heads.Target(null);
        c.Ui?.Prompt("mission", null);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        c.Cue("m8_echo");
        await c.Quiet(async () =>
        {
            await c.Say("m8_03");
            await c.Delay(4);
        });
        echo.Over = true;
        c.S.Flags["voices"] = 4;
    }

    /// <summary>The echo on its way across the sky, with four voices that have to be found.</summary>
    private sealed class Echo
    {
        private static readonly string[] Keys = ["", "stimme_1", "stimme_2", "stimme_3", "stimme_4"];

        private readonly CrewCtx c;
        private readonly DVec3 _a, _b, _up;
        private readonly double _t0;
        private readonly bool[] _held = new bool[5], _said = new bool[5];
        /// <summary>The voice I hold now, 0 = none.</summary>
        private int _now;
        private int _mask = 1;

        public Echo(CrewCtx ctx, double[] v, double t0)
        {
            c = ctx;
            _t0 = t0;
            _a = v.Length == 6 ? new DVec3(v[0], v[1], v[2]) : new DVec3(0, 0, -1);
            _b = v.Length == 6 ? new DVec3(v[3], v[4], v[5]) : DVec3.UnitX;
            _up = _a.Cross(_b).Normalized();
            Source = new SoundSource { Voices = -_mask, Strength = Level, Pos = () => At(_now) };
            _ = c.Until(() =>
            {
                Source.Voices = -_mask;
                Source.Strength = Level;
                return false;
            });
        }

        public SoundSource Source { get; }
        public bool Over { get; set; }

        private double T => Math.Min(80, Math.Max(0, c.Crew.Now() - _t0));
        private double Level => Over ? 0 : 0.35 + 0.6 * MathX.Smoothstep(0, 40, T);

        /// <summary>Place of voice n, 0 = the middle.</summary>
        private DVec3 At(int n)
        {
            var w = -0.75 + 1.5 * MathX.Smoothstep(0, 85, T);
            var p = (_a * Math.Cos(w)).AddScaled(_b, Math.Sin(w));
            if (n != 0)
            {
                var side = (_b * Math.Cos(w)).AddScaled(_a, -Math.Sin(w));
                var f = (n - 0.5) * (Math.PI / 2);
                p = p.AddScaled(side, 0.3 * Math.Cos(f)).AddScaled(_up, 0.3 * Math.Sin(f));
            }
            return p * 1e11 + c.G.View.Pos;
        }

        private bool Left(int n) => !_held[n] && !_said[n];

        /// <summary>Until all four voices are held.</summary>
        /// <param name="on">Who is on board.</param>
        public async GameTask Collect(Func<Who, bool> on)
        {
            var crew = c.Crew;
            var people = CrewTables.Everybody.Where(on).ToList();
            var order = Orders[Math.Max(0, people.IndexOf(crew.My.Who))];
            double q = 0, wait = 0, shown = -1;
            await c.Until(() =>
            {
                int held = 0, sounding = 0;
                for (var n = 1; n <= 4; n++)
                {
                    if (!(_held[n] = c.Due(Keys[n]) is not null)) continue;
                    held++;
                    sounding |= 1 << (n - 1);
                }
                if (_now != 0) sounding |= 1 << (_now - 1);
                _mask = sounding == 0 ? 15 : sounding;
                if (held == 4) return true;
                if ((wait += c.S.Dt) > 100 && crew.Host)
                {
                    for (var n = 1; n <= 4; n++) if (crew.Rec(Keys[n]) is null) crew.Settle(Keys[n], new Rec(crew.Me, []));
                }
                if (_now == 0 || !Left(_now))
                {
                    int next = 0, left = 0;
                    foreach (var n in order)
                    {
                        if (!Left(n)) continue;
                        if (left++ == 0) next = n;
                    }
                    if (next != _now)
                    {
                        _now = next;
                        q = 0;
                        shown = -1;
                        // All help with the last one.
                        Show(left < 2 && crew.Active.Count > 1);
                    }
                }
                if (_now == 0) return false;
                q = Math.Min(1, Math.Max(0, q + (Jobs.Off(c, At(_now)) < 0.22 ? c.S.Dt : -0.15 * c.S.Dt) / 16));
                var step = MathX.Round(q * 50);
                if (step != shown)
                {
                    shown = step;
                    c.Ui?.Prompt("mission", Loc.L($"{held} von 4 Stimmen", $"{held} of 4 voices"), new PromptOpts(null, q));
                }
                if (q >= 1)
                {
                    _said[_now] = true;
                    crew.Claim(Keys[_now]);
                }
                return false;
            });
            _now = 0;
            _mask = 15;
        }

        /// <summary>My task: the voice I hold now.</summary>
        private void Show(bool last)
        {
            if (_now == 0)
            {
                c.Goal(new Goal { Kind = "wait" });
                c.Objective(Loc.L("Die Stimmen klingen zusammen", "The voices sound together"));
                c.Role(null);
                c.Crew.Heads.Target(null);
                return;
            }
            c.Goal(new Goal { Kind = "aim", Pos = () => At(_now), R = 0.11 });
            c.Objective(last ? Loc.L("Den Horcher auf der letzten Stimme halten", "Keep the Listener on the last voice")
                : Loc.L("Den Horcher auf deiner Stimme halten", "Keep the Listener on your voice"),
                Loc.L("Es bewegt sich. Folge dem stärksten Ausschlag.", "It's moving. Follow the strongest reading."));
            c.Role(last ? Loc.L($"Es fehlt noch {Voice(_now)}.", $"Still missing: {Voice(_now)}.") : Loc.L($"Du hast {Voice(_now)}.", $"You have {Voice(_now)}."));
            c.Crew.Heads.Target(() => At(_now));
        }
    }

    private static async GameTask Letters(CrewCtx c)
    {
        await c.Delay(3);
        c.Cue("m8_johanna");
        await Mail.Run(c);
        c.Notify(Loc.L("Freiwillig: Der Mond Miranda ist landbar. Die Klippe Verona Rupes ist markiert.",
            "Optional: you can land on the moon Miranda. The cliff Verona Rupes is marked."));
    }
}
