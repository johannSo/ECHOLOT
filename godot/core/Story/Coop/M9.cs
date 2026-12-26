using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/m9.ts: Triton with several players (CREW.md 6.2 and 9). The way to the choir under the ice; the
/// decision is in M9.Choice.cs, what follows from it in M9.Consequence.cs.
/// </summary>
internal static partial class M9
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
        [("neptun", Neptune), ("landung", Landing), ("eis", Ice), ("wahl", Decision), ("folge", Consequence)];

    /// <summary>Radius of the two circles, m.</summary>
    private const double Ring = 3;

    /// <summary>Voice of the first, second, … person under the ice: Mika has the heart.</summary>
    private static readonly int[] OwnVoice = [1, 5, 2, 4];

    private static Func<DVec3?> Knocker(CrewCtx c) => c.Site("triton_feld").At("klopfer", 26, 46, 1);
    private static Func<DVec3?> ClearIce(CrewCtx c) => c.Site("triton_feld").At("klareis", 20, 40, 0.1);

    /// <summary>Horizontal distance.</summary>
    private static double Flat(in DVec3 a, in DVec3 b)
    {
        var up = b.Normalized();
        var d = a - b;
        return d.AddScaled(up, -d.Dot(up)).Length;
    }

    private static bool Inside(Member m, Func<DVec3?> at, double r = Ring) => at() is { } p && m.Body is { Dive: false } body && Flat(body.Pos, p) < r;

    // ---------- Stages ----------

    private static async GameTask Neptune(CrewCtx c)
    {
        var g = c.G;
        Func<DVec3?> moon = () => g.World.Ref.Id == "neptune" && g.Mode == "flight" ? g.World.BodyPos("triton") : null;
        var own = Jobs.Start(c,
        [
            .. Neben.ListenTo(c, "einholen", "neptune", new Listening(Loc.L("Das Echo nicht verlieren: Horcher voraus", "Don't lose the echo: Listener ahead"),
                Loc.L("Das Echo", "The echo"),
                () => Loc.L("Vier Stimmen, laut und klar. Wir sind gleich daran vorbei.", "Four voices, loud and clear. We're about to pass them."), 4, k => 0.35 + 0.5 * k)
            {
                Nr = [1], Sec = 11,
            }),
            .. Neben.Send(c, Loc.L("die Aufnahme der vier Stimmen", "the recording of the four voices")), .. Neben.Net(c),
            .. Jobs.Voyage(c, ["sun", "neptune", "uranus", "saturn", "jupiter"]),
        ]);
        await c.Travel("neptune", text: Loc.L("Das Echo einholen: Kurs auf den Neptun", "Catch up with the echo: course for Neptune"), find: FindId.FindNeptun);
        own.Stop();
        Jobs.Start(c,
            Jobs.Look(c, "triton", moon, Loc.L("Den Mond Triton suchen", "Look for the moon Triton"), sec: 5, label: "Triton") with
            {
                Nr = [1], Word = () => Loc.L("Triton gefunden. Er läuft rückwärts um den Neptun.", "Triton found. It goes round Neptune backwards."),
            },
            Jobs.Survey(c), Jobs.Survey(c) with { Id = "messen_p", At = JobAt.Pilot }, Jobs.Sights(c));
        c.Title(Loc.L("Das letzte Echo", "The Last Echo"), Loc.L("Neptun · 30 Astronomische Einheiten", "Neptune · 30 astronomical units"));
        await c.Delay(3);
        await c.Say("m9_01");
        await c.Delay(3);
    }

    private static async GameTask Landing(CrewCtx c)
    {
        var own = Jobs.Start(c,
        [
            .. Neben.ListenTo(c, "hinter_uns", "uranus", new Listening(Loc.L("Zurückhören: Wie weit ist das Echo?", "Listen back: how far off is the echo?"),
                Loc.L("Das Echo", "The echo"),
                () => Loc.L("Es ist jetzt hinter uns. Und es kommt näher.", "It's behind us now. And it's getting closer."), 4, k => 0.3 + 0.3 * k) { Nr = [0], Sec = 7 }),
            .. Jobs.Voyage(c, ["neptune", "sun", "uranus", "saturn"]),
        ]);
        await c.Travel("triton", "triton_feld", Loc.L("Weiter zum Mond Triton", "On to the moon Triton"));
        own.Stop();
        c.Cue("m9_arrival");
        _ = c.Talk("m9_02");
        var call = new LandingCall(Loc.L("Das glatte, dunkle Eis voraus suchen", "Find the smooth dark ice ahead"), Loc.L("Klares Eis", "Clear ice"),
            Loc.L("Klares Eis, kilometerweit. Da vorn hinunter.", "Clear ice, for kilometres. Down there, ahead."));
        Jobs.Start(c, [.. Jobs.Landing(c, "triton_feld", call), Jobs.Survey(c), Jobs.Sights(c)]);
        await c.Land("triton_feld", text: Loc.L("Am Klareis-Feld landen", "Land at the Clear Ice Field"));
        c.Unlock("ort_klareis");
    }

    private static async GameTask Ice(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var site = c.Site("triton_feld");
        var ice = ClearIce(c);
        var eva = c.Eva;
        site.Api("mood", "calm");

        // The way out: everybody sees another sky.
        Func<bool> walk = () => eva is not null && c.Out && crew.Rec("go_eis") is null && Away(ice, eva) > 18;
        Jobs.Start(c,
        [
            .. TapIce(c, ice),
            Jobs.Look(c, "neptun_oben", () => g.World.BodyPos("neptune"), Loc.L("Zum Neptun hinaufsehen", "Look up at Neptune"), sec: 2.5, r: 0.25) with
            {
                At = JobAt.Foot, Nr = [0, 3], Over = true, When = walk,
                Word = () => Loc.L("Er geht hier nie auf und nie unter. Triton zeigt ihm immer dieselbe Seite.",
                    "It never rises or sets here. Triton always turns the same side to it."),
            },
            Jobs.Look(c, "sonne_fern", () => g.World.BodyPos("sun"), Loc.L("Die Sonne suchen", "Find the Sun"), sec: 2.5, r: 0.15, label: Loc.L("Sonne", "Sun")) with
            {
                At = JobAt.Foot, Nr = [1, 0], Over = true, When = () => walk() && !Jobs.Hidden(c, g.World.BodyPos("sun")),
                Word = () => Loc.L("Nur noch ein Punkt. Aber immer noch vierhundertmal so hell wie der Vollmond zu Hause.",
                    "Just a dot now. But still four hundred times as bright as the full moon at home."),
            },
            Sterne.Neighbour(c, JobAt.Foot, [2, 1], walk, (name, m) => Loc.L(
                $"{name} ist {MathX.Round(m)} Meter weiter. Sonst ist hier im Umkreis von Milliarden Kilometern niemand.",
                $"{name} is {MathX.Round(m)} metres off. There is no one else for billions of kilometres.")),
        ]);
        await c.OnFoot("triton_feld");
        _ = c.Talk("m9_03");
        await c.Go("go_eis", "triton_feld", ice, 5, Loc.L("Hinaus auf das klare Eis gehen", "Walk out onto the clear ice"), Loc.L("Klares Eis", "Clear ice"));
        c.Goal(new Goal { Kind = "lampOff" });
        c.Objective(Loc.L("Alle Lampen ausmachen", "Turn off all lamps"), Txt.Live(() => c.Out && eva?.Lamp == true ? Loc.L("L  Helmlampe", "L  helmet lamp") : null));
        await c.Once("dunkel", () => !c.Out || eva?.Lamp != true, By.All, timeout: 90);
        if (eva is { Lamp: true }) eva.Lamp = false;
        c.Objective();
        c.Cue("m9_dark");
        await c.Spoken();
        await c.Delay(2.5);
        await c.Say("m9_04");
        c.Goal(new Goal { Kind = "lookDown" });
        c.Objective(Loc.L("Nach unten sehen", "Look down"));
        await c.Once("unten", () => !c.Out || new DVec3(0, 0, -1).Rotate(g.View.Quat).Dot(g.View.Pos.Normalized()) < -0.5, By.All, timeout: 40);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        c.Cue("m9_choir");
        await c.Quiet(async () =>
        {
            await c.Delay(5);
            await c.Say("m9_05");
        });
        c.Unlock("leben_lichtchor");
        if (c.N > 1) await Voices(c, ice);
        else await c.Delay(9);

        // The echo arrives, for all at the same moment; everybody sees it from their own place.
        await c.ReceiverOn();
        var source = new SoundSource { Pos = () => DVec3.Zero, Voices = 5, Strength = 1, Omni = true };
        c.Source(source);
        c.Cue("m9_echo");
        await c.Quiet(() => c.Cine(() => Outer.Horizon(g, ice()), async () =>
        {
            site.Api("wave");
            site.Api("mood", "answer");
            await c.Delay(5);
            await c.Say("m9_06");
            await c.Delay(12);
            source.Strength = 0;
            c.Cue("m9_last");
            site.Api("mood", "silent");
            await c.Delay(7);
        }, 0.9, 0.95));
        await c.Quiet(async () =>
        {
            await c.Say("m9_07");
            await c.Delay(2.5);
        });
    }

    private static double Away(Func<DVec3?> pos, IEva eva) => pos()?.DistanceTo(eva.Pos) ?? double.PositiveInfinity;

    /// <summary>On the way out: where does the ice get thinner? Three places, everybody taps at theirs; what comes of it, all hear.</summary>
    private static List<Job> TapIce(CrewCtx c, Func<DVec3?> ice)
    {
        var g = c.G;
        var crew = c.Crew;
        var jobs = new List<Job>();
        if (g.Get<Interact>("interact") is not { } interact || c.Eva is not { } eva || c.N < 2) return jobs;
        double[] shares = [0.62, 0.74, 0.86];
        int[][] who = [[0, 3], [1], c.N > 2 ? [2] : [0, 1]];
        for (var i = 0; i < 3; i++) Add(i);
        return jobs;

        void Add(int i)
        {
            var key = "eis_klopf_" + i;
            bool on = false, hit = false;
            Func<DVec3?> pos = () => At(shares[i], (i - 1) * 5);
            interact.Add(new Interactable(key, pos, 2.6, () => Loc.L("Klopfen", "Tap"), () =>
            {
                hit = true;
                _ = eva.PlayClip("kneel_scan");
            })
            {
                Hold = 0.4, Enabled = () => on && !hit && !eva.Locked,
            });
            c.After(() => interact.Remove(key));
            c.Aside(key, () => hit, _ =>
            {
                crew.Sound.Crew("tap");
                c.Notify(i switch
                {
                    0 => Loc.L("Dreißig Meter.", "Thirty metres."),
                    1 => Loc.L("Zwölf Meter.", "Twelve metres."),
                    _ => Loc.L("Vier Meter. Darunter bewegt sich etwas.", "Four metres. Something is moving underneath."),
                });
            });
            jobs.Add(new Job
            {
                Id = key, At = JobAt.Foot, Nr = who[i], Over = true, Text = Loc.L("Das Eis abklopfen: Wo wird es dünner?", "Tap the ice: where does it get thinner?"),
                Hint = Loc.L("F  klopfen", "F  tap"), Goal = new Goal { Kind = "use", Id = key, Pos = pos, R = 2.2, Close = true },
                Mark = new JobMark(pos, Loc.L("Hier klopfen", "Tap here")),
                When = () => c.Out && pos() is { } q && !hit && !c.Fast && crew.Rec("go_eis") is null && crew.Rec(key) is null && q.DistanceTo(eva.Pos) < 60
                    // Never back.
                    && Away(ice, eva) > q.DistanceTo(ice() ?? q) - 3,
                Begin = () => on = true, End = () => on = false, Step = _ => hit ? 1 : 0,
            });
        }

        // From where the ship really stands, not where it should: otherwise the places lie off the way.
        DVec3? At(double share, double aside)
        {
            if (!g.Ship.Landed || ice() is not { } b || g.Terrain is not { } terrain) return null;
            var a = g.Ship.Pos;
            var (east, north) = MathX.EastNorth(b.Normalized());
            var way = b - a;
            var (x, y) = (way.Dot(east), way.Dot(north));
            var l = MathX.Hypot(x, y);
            if (l == 0) l = 1;
            var p = a.Lerp(b, share).AddScaled(east, y / l * aside).AddScaled(north, -x / l * aside);
            return p.WithLength(g.World.Ref.R + terrain.HeightAt(p));
        }
    }

    /// <summary>
    /// Under the ice everybody has their own voice (places): listen, find it, stand on it. Mika has the heart. Whoever is still searching after 25 s
    /// sees it.
    /// </summary>
    private static async GameTask Voices(CrewCtx c, Func<DVec3?> ice)
    {
        const string key = "platz";
        var g = c.G;
        var crew = c.Crew;
        var on = await c.Cast();
        var i = Math.Max(0, CrewTables.Everybody.Where(on).ToList().IndexOf(crew.My.Who));
        c.After(() => crew.Quiet = false);
        if (c.Eva is null || crew.Rec(key) is not null) return;
        Func<DVec3?> place = Place;
        await c.ReceiverOn();
        var over = false;
        var source = new SoundSource { Pos = place, Voices = -(1 << (OwnVoice[i] - 1)), Strength = Strength(), Omni = true };
        _ = c.Until(() =>
        {
            source.Strength = Strength();
            return over;
        });
        c.Source(source);
        c.Cue("m9_choir");
        double t = 0;
        bool was = false, shown = false;
        var walk = new Goal { Kind = "walk", Id = "stimme", Pos = place, R = 1.6, Close = true };
        var rest = new Goal { Kind = "wait" };
        c.Goal(walk);
        c.Objective(Txt.Live(() => Mine() ? Loc.L("Bleib stehen. Diese Stimme ist deine.", "Stay where you are. This voice is yours.")
            : Loc.L("Eine Stimme unter dem Eis ist deine: Finde sie", "One voice under the ice is yours: find it")),
            Txt.Live(() => Mine() ? null : Loc.L("Geh dahin, wo sie am lautesten ist", "Go to where it's loudest")));
        await c.Until(() =>
        {
            if (c.Due(key, By.All) is not null) return true;
            t += c.S.Dt;
            if (!Mine() && (Far() < 1.5 || !c.Out)) crew.Claim(key);
            var mine = Mine();
            if (mine != was)
            {
                was = mine;
                // Whoever stands stands in the dark and listens.
                crew.Quiet = mine;
                c.Goal(mine ? rest : walk);
                c.Marker("stimme", null);
                shown = false;
            }
            if (!mine && t > 25 && !shown)
            {
                shown = true;
                c.Marker("stimme", place, Loc.L("Deine Stimme", "Your voice"), "goal", 1.2);
            }
            if (t > 45 && crew.Host) crew.Settle(key, new Rec(crew.Me, []));
            return crew.Rec(key) is not null;
        });
        crew.Quiet = true;
        c.Marker("stimme", null);
        c.Objective();
        c.Goal(rest);
        // For a moment everybody has only their own.
        await c.Delay(3.5);
        over = true;
        c.Source(null);
        crew.Quiet = false;

        bool Mine() => CrewCtx.Has(crew.Claims(key), crew.Me);

        // Six metres around the middle, evenly spread.
        DVec3? Place()
        {
            if (ice() is not { } p || g.Terrain is not { } terrain) return null;
            var (east, north) = MathX.EastNorth(p.Normalized());
            var a = 0.7 + i * Math.PI / 2;
            var q = p.AddScaled(east, 6 * Math.Sin(a)).AddScaled(north, 6 * Math.Cos(a));
            return q.WithLength(g.World.Ref.R + terrain.HeightAt(q));
        }

        double Far() => Place() is { } p && crew.My.Body is { } body ? Flat(body.Pos, p) : double.PositiveInfinity;

        double Strength() => Math.Min(1, 0.06 + 0.94 * Math.Exp(-Math.Pow(Far() / 4.5, 1.2)));
    }
}
