using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/m0.ts: orbit around the Earth with several players (docs/CREW.md 6.2). Powering up together,
/// everybody looks for something else, igniting together, course.
/// </summary>
internal static class M0
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
    [
        ("boot", Boot), ("lage", Attitude), ("schub", Thrust), ("kurs", Course),
    ];

    /// <summary>What there is to do while powering up: first the controls, then the heads one after the other.</summary>
    private static string Part(int job) => job switch
    {
        0 => Loc.L("Hauptschiene einschalten", "Switch on the main bus"),
        1 => Loc.L("Sensorköpfe einschalten", "Switch on the sensor heads"),
        2 => Loc.L("Pumpen einschalten", "Switch on the pumps"),
        _ => Loc.L("Licht und Luken einschalten", "Switch on lights and hatches"),
    };

    /// <summary>Who flies just now, for the line of the others.</summary>
    private static string? Pilot(CrewCtx c)
    {
        foreach (var m in c.Crew.Members) if (m.Station == Station.Pilot && !m.Lost) return m.Name;
        return null;
    }

    private static async GameTask Boot(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var flight = g.Get<Flight>("flight");
        if (flight is not null) flight.Locked = true;
        crew.Heads.Locked = true;
        if (!c.Fast)
        {
            g.Pipeline.Fade = 0;
            Power(0);
            c.Cue("cockpit_off");
        }
        try
        {
            await c.Delay(2.2);
            c.Title("ECHOLOT", Loc.L("1. März 2080 · 412 km über dem Pazifik", "1 March 2080 · 412 km above the Pacific"), 6);
            // For whoever joins or loads anew as well: nobody else fades in here.
            _ = c.S.Fade(1, c.Fast ? 1 : 5);
            await c.Delay(3.2);
            _ = c.Talk("m0_01");
            await c.Delay(1.5);
            await SwitchOn(c, Power);
            c.Objective();
            c.Goal(new Goal { Kind = "wait" });
            await c.Spoken();
        }
        finally
        {
            if (flight is not null) flight.Locked = false;
            crew.Heads.Locked = false;
            Power(1);
        }

        Checks(c);
        await c.Say("m0_c1");
        c.Unlock("tech_kormoran", "pers_lot");
        foreach (var m in crew.Members) if (!m.Lost) c.Unlock("pers_" + m.Who.Id());
        await c.Say("m0_02");
        c.Unlock("pers_falk");
        await c.Delay(0.6);
        await c.Say("m0_03", "m0_04");

        void Power(double k) => g.Get<IShipView>("shipView")?.Power(k);
    }

    /// <summary>Everybody switches on an own part, and each brings its share of the light.</summary>
    private static async GameTask SwitchOn(CrewCtx c, Action<double> power)
    {
        var g = c.G;
        var crew = c.Crew;
        var n = c.N;
        string[] keys = [.. Enumerable.Range(0, n).Select(i => $"press_boot_{i}")];
        var job = Math.Min(c.Job, n - 1);
        var mine = keys[job];
        var text = Part(job);
        var interact = g.Get<Interact>("interact");
        interact?.Add(new Interactable("boot", () => g.View.Pos, 1e9, () => text, () => crew.Claim(mine))
        {
            Anywhere = true, Hold = 1.3, Modes = ["flight", "cruise"], Enabled = () => !Claimed(),
        });
        double t = 0, k = 0;
        var cue = false;
        try
        {
            c.Goal(new Goal { Kind = "use", Id = "boot" });
            c.Objective(Txt.Live(() => Claimed() || On() == n ? Loc.L("Die anderen schalten noch", "The others are still switching") : text),
                Txt.Live(() => Claimed() ? null : Loc.L("F  gedrückt halten", "F  hold")));
            await c.Until(() =>
            {
                var d = On();
                if (d > 0)
                {
                    t += c.S.Dt;
                    if (!cue)
                    {
                        cue = true;
                        c.Cue("cockpit_boot");
                    }
                    // What is missing 20 s after the first, LOT does.
                    if (t > 20 && crew.Host) foreach (var x in keys) if (crew.Rec(x) is null) crew.Settle(x, new Rec(crew.Me, [1]));
                }
                k = Math.Min((double)d / n, k + c.S.Dt / 3.2);
                power(MathX.Saturate(k));
                return d == n && (k >= 1 || c.Fast);
            });
        }
        finally
        {
            interact?.Remove("boot");
        }

        bool Claimed() => CrewCtx.Has(crew.Claims(mine), crew.Me);

        int On()
        {
            var d = 0;
            foreach (var key in keys) if (c.Due(key) is not null) d++;
            return d;
        }
    }

    /// <summary>Launch check while Darmstadt speaks: the controls try the ship, the heads try themselves.</summary>
    private static void Checks(CrewCtx c)
    {
        var s = c.G.Ship;
        var radio = c.S.Radio;
        var lit = false;
        var gear = Loc.L("G  Fahrwerk", "G  landing gear");
        Jobs.Start(c,
        [
            Jobs.Key(c, "beine_aus", "gear", Loc.L("Startprüfung: Fahrwerk ausfahren", "Launch check: landing gear down"), gear, ok: () => s.Gear > 0.97) with { At = JobAt.Pilot },
            Jobs.Key(c, "beine_ein", "gear", Loc.L("Startprüfung: Fahrwerk einfahren", "Launch check: landing gear up"), gear,
                ok: () => s.Gear < 0.03 && s.GearTarget < 0.5) with { At = JobAt.Pilot },
            Jobs.Key(c, "rollen", "rollRight", Loc.L("Startprüfung: das Schiff rollen", "Launch check: roll the ship"), Loc.L("E  halten", "E  hold"), held: 1.6) with
            {
                At = JobAt.Pilot, When = () => radio.Heard.Contains("m0_03"),
            },
            Jobs.Key(c, "licht", "lights", Loc.L("Startprüfung: Scheinwerfer", "Launch check: landing lights"), Loc.L("L  Licht", "L  lights"), ok: () => s.Lights != lit) with
            {
                At = JobAt.Pilot, When = () => radio.Heard.Contains("m0_04") || radio.Current?.Id == "m0_04_c", Begin = () => lit = s.Lights,
            },
            Jobs.Dawn(c) with { Nr = [0] },
            Jobs.Sun(c) with { Nr = [1] },
            Jobs.Key(c, "strahl", "scan", Loc.L("Kopfprüfung: Messstrahl einschalten", "Head check: switch on the measuring beam"), Loc.L("R  halten", "R  hold"), held: 1),
            Jobs.Key(c, "marke", "mark", Loc.L("Kopfprüfung: eine Marke setzen, die anderen sehen sie", "Head check: set a mark, the others can see it"), Loc.L("K  markieren", "K  mark")),
            Jobs.Sights(c),
            Sterne.Stars(c) with { Id = "stern_s", At = JobAt.Pilot },
        ]);
    }

    private static async GameTask Attitude(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var w = g.World;
        var talk = c.Bg(c.Window([new Letter(null, "m0_05"), new Letter(Who.Robin, "m0_r"), new Letter(Who.Kim, "m0_k"), new Letter(Who.Sascha, "m0_s")]));

        // The controls turn the Earth into the window, the heads search the sky meanwhile. The Moon stands behind the Earth.
        // Marker and bar of the Earth are seen only by whoever flies.
        Jobs.Start(c, [Jobs.Sun(c) with { Nr = [0, 2] }, Jobs.Dawn(c) with { Nr = [1] }, Jobs.Sights(c)]);
        c.Goal(new Goal { Kind = "align", Pos = () => DVec3.Zero });
        c.Marker("goal", () => Here() && crew.Pilot ? DVec3.Zero : null, Loc.L("Erde", "Earth"));
        c.Objective(
            Txt.Live(() => crew.Pilot || Pilot(c) is not { Length: > 0 } name
                ? Loc.L("Die Erde ins Fenster drehen", "Turn until Earth is in the window")
                : Loc.L($"{name} dreht das Schiff zur Erde", $"{name} is turning the ship towards Earth")),
            Txt.Live(() => crew.Pilot ? Loc.L("MAUS  Nicken und Gieren   ·   Q  oder E  Rollen", "MOUSE  pitch and yaw   ·   Q  or E  roll") : null));
        await c.Keep("erde", () => crew.Pilot && Facing(), 1.4, Loc.L("Erde im Fenster", "Earth in the window"), timeout: 150, see: () => crew.Pilot);
        c.Marker("goal", null);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        c.Cue("m0_free");
        await talk;
        await c.Spoken();

        bool Here() => w.Ref.Id == "earth";
        bool Facing() => Here() && new DVec3(0, 0, -1).Rotate(g.Ship.Quat).Dot(g.Ship.Pos.Normalized()) < -0.8;
    }

    private static async GameTask Thrust(CrewCtx c)
    {
        var s = c.G.Ship;
        var crew = c.Crew;
        // Together: all hold while LOT counts; for whoever is missing LOT holds.
        c.Objective(Loc.L("Gemeinsam zünden", "Ignite together"), Loc.L("F  halten, bis gezündet ist", "F  hold until ignition"));
        var said = c.Bg(c.Say("m0_c3"));
        // Shorter than the count of LOT: ignition is at "one".
        await c.Together("ignite", Loc.L("Zündung halten", "Hold for ignition"), 3, timeout: 8.6);
        await said;
        if (!c.Fast)
        {
            crew.Sound.Ignition(c.N);
            c.G.Get<Flight>("flight")?.AddShake(0.8);
        }
        c.Objective();

        var talk = c.Bg(c.Window([new Letter(null, "m0_06")], "fenster_schub"));
        Jobs.Start(c, [Jobs.Power(c, "kraft", Loc.L("Dem Piloten Kraft geben", "Give the pilot power")), Jobs.Fix(c, ["sun", "venus", "jupiter"]), Jobs.Sights(c)]);
        c.Goal(new Goal { Kind = "thrust" });
        c.Objective(
            Txt.Live(() => crew.Pilot || Pilot(c) is not { Length: > 0 } name
                ? Loc.L("Schub geben", "Apply thrust")
                : Loc.L($"{name} gibt Schub", $"{name} is applying thrust")),
            Txt.Live(() => crew.Pilot ? Loc.L("W  vorwärts   ·   S  zurück   ·   X  Bremse", "W  forward   ·   S  back   ·   X  brake") : null));
        var before = s.Speed;
        await c.Keep("schub", () => s.Throttle > 0.3 && s.Speed > before + 20, 2.2, Loc.L("Schub", "Thrust"), timeout: 120, decay: 0, see: () => crew.Pilot);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        await talk;
        await c.Spoken();
    }

    private static async GameTask Course(CrewCtx c)
    {
        _ = c.Talk("m0_07");
        Jobs.Start(c, Jobs.Voyage(c));
        await c.Travel("moon", "daedalus", Loc.L("Kurs auf den Mond setzen", "Set course for the Moon"), depart: ["m0_08"], find: FindId.FindErde);
    }
}
