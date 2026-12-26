using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Story.Coop;

// The herd: one recording is enough for the story, all together show that they breathe in step.
internal static partial class M4
{
    private static async GameTask Floaters(CrewCtx c)
    {
        var crew = c.Crew;
        var site = c.Site("jupiter_wolken");
        Herd(c);
        var pos = InnerSystem.Drifting(c, site.At("schweber", 0, 0, 0, true), "jupiter", 6500, 500);
        var aim = InnerSystem.Drifting(c, site.At("schweber_ziel", 0, 0, 0, true), "jupiter", 6500, 280);
        Func<double> d = () => c.Dist(pos);
        var ready = false;
        var own = Jobs.Start(c, [.. AmongThem(c, pos, () => ready)]);

        await c.ReceiverOn();
        c.Source(new SoundSource { Pos = pos, Voices = 1, Strength = 0.9, Range = 9000 });
        c.Goal(new Goal { Kind = "fly", Pos = aim, R = 650 });
        c.Marker("goal", aim, Loc.L("Unbekannt", "Unknown"));
        c.Objective(Loc.L("Zum Ursprung des Rhythmus fliegen", "Fly to the source of the rhythm"),
            Txt.Live(() => crew.Pilot ? Loc.L("W  Schub   ·   X  Bremse", "W  thrust   ·   X  brake") : null));
        await c.Once("nah_1", () => d() < 5200);
        _ = c.Talk("m4_04");
        await c.Once("nah_2", () => d() < 1500);
        c.Cue("life_jupiter");
        c.Marker("goal", null);
        _ = c.Talk("m4_05");
        await c.Scan(new ScanTask("schweber", pos, 120, 2200, Loc.L("Schwebendes Wesen", "Floating creature"), "leben_schweber")
        {
            Life = true, Text = Loc.L("Eines der Wesen vermessen", "Scan one of the creatures"),
        });

        ready = true;
        site.Api("sync", true);
        c.Goal(new Goal { Kind = "fly", Pos = aim, R = 700 });
        c.Marker("goal", aim, Loc.L("Schwebendes Wesen", "Floating creature"), "goal", 350);
        c.Objective(Loc.L("In der Nähe bleiben und zuhören", "Stay close and listen"), Txt.Live(() => crew.Pilot ? Loc.L("X  Bremse", "X  brake") : null));
        await c.Keep("aufnahme", () => d() < 1900, 9, Loc.L("Aufnahme", "Recording"), timeout: 120, decay: 0.1);
        c.Marker("goal", null);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        // All hear them breathe now: whoever wants to taps along.
        var end = false;
        if (!c.Fast) Jobs.Tapping(c, () => end, () => own.Current?.Bar is { Length: > 0 });
        await c.Spoken();

        // Whoever is in the middle of their recording gets the time for it. One decides, otherwise those stay behind whose
        // radio takes a little longer.
        var want = Math.Clamp(crew.Active.Count(m => m.Station != Station.Pilot), 1, 3);
        if (!c.Fast) await c.Once("band_fertig", () => Tapes(c) >= want, timeout: 8);
        await c.Say("m4_06");
        var n = Tapes(c);
        if (!c.Fast && n > 1)
        {
            c.Notify(Loc.L($"{n} Tiere, {n} Aufnahmen, ein Takt. Man kann sie übereinanderlegen.", $"{n} animals, {n} recordings, one beat. You can lay them on top of each other."));
        }
        await c.Delay(4);
        end = true;
    }

    /// <summary>How many recordings there are already.</summary>
    private static int Tapes(CrewCtx c)
    {
        var n = 0;
        for (var i = 0; i < 3; i++) if (c.Crew.Rec(TapeKeys[i]) is not null) n++;
        return n;
    }

    private static readonly string[] TapeKeys = ["band_0", "band_1", "band_2"];

    /// <summary>At the heads: first looking for the echo, then everybody records an animal of their own.</summary>
    /// <param name="ready">They breathe in step and may be recorded.</param>
    private static IEnumerable<Job> AmongThem(CrewCtx c, Func<DVec3?> pos, Func<bool> ready)
    {
        var crew = c.Crew;
        var site = c.Site("jupiter_wolken");
        Func<DVec3?>[] others = [Or(pos, 0), Or(site.At("schweber_2", 0, 0, 0, true), 1), Or(site.At("schweber_klein", 0, 0, 0, true), 2)];
        string[] names = [Loc.L("das große Tier", "the big one"), Loc.L("das Tier dahinter", "the one behind it"), Loc.L("das junge Tier", "the young one")];
        var took = new bool[3];
        for (var n = 0; n < 3; n++)
        {
            var i = n;
            c.Aside(TapeKeys[i], () => took[i], _ => { });
        }
        Func<bool> near = () => c.Dist(pos) < 5200;
        return
        [
            Jobs.Look(c, "echo", pos, Loc.L("Suchen, woher das Echo kommt", "Find where the echo comes from"), sec: 3, r: 0.12, label: Loc.L("Unbekannt", "Unknown")) with
            {
                Nr = [0], When = () => !near(),
                Word = () => Loc.L("Da. Ein Schatten zwischen den Wolken, größer als unser Schiff.", "There. A shadow between the clouds, bigger than our ship."),
            },
            Jobs.Power(c, "kraft", Loc.L("Dem Piloten Kraft geben", "Give the pilot power")) with { Nr = [1], When = () => c.Dist(pos) > 2500, Again = 14 },
            Tape(0),
            Tape(1),
            Tape(2),
            Jobs.Look(c, "zaehlen_2", others[1], Loc.L("Nachsehen, wie viele es sind", "See how many there are"), sec: 3, r: 0.14) with
            {
                Nr = [1], When = near,
                Word = () => Loc.L("Sechzehn, soweit man sehen kann. Ganz hinten eines, das länger ist als sechs Fußballfelder.",
                    "Sixteen, as far as we can see. Far at the back there is one longer than six football pitches."),
            },
            Jobs.Look(c, "jung", others[2], Loc.L("Das Junge suchen: Es hält sich dicht am großen Tier", "Find the young one: it stays close to the big one"), sec: 3, r: 0.12,
                label: Loc.L("Klein", "Small")) with
            {
                Nr = [2, 0], When = near,
            },
            Jobs.Survey(c),
            Jobs.Sights(c),
        ];

        // Without the scene: beside the first one.
        Func<DVec3?> Or(Func<DVec3?> one, int i) => () => one() ?? (pos() is { } p ? p + new DVec3(i * 180, 0, 0) : null);

        Job Tape(int i) =>
            Jobs.Look(c, TapeKeys[i], others[i], Loc.L($"Den Rhythmus aufnehmen: {names[i]}", $"Record the rhythm: {names[i]}"), sec: 9, r: 0.14,
                label: Loc.L("Aufnehmen", "Record this")) with
            {
                Nr = [i], Over = true, Bar = Loc.L("Eigene Aufnahme", "Your recording"),
                When = () => ready() && c.Dist(pos) < 2600 && crew.Rec(TapeKeys[i]) is null, Done = () => took[i] = true,
            };
    }
}
