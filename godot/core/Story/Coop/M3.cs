using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m3.ts: Mars with several players (docs/CREW.md 6.2).</summary>
internal static partial class M3
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
    [
        ("anflug", Approach), ("hoehle", Cave), ("schuerfer", Prospector), ("posten", Post), ("peilung", Bearing),
    ];

    private static IMachine? Machine(CrewCtx c, Func<DVec3?> stand) => Schuerfer.Order(c.G, "mars", stand, need: Scales.Of(c.N).Mars);

    private static async GameTask Approach(CrewCtx c)
    {
        var g = c.G;
        var on = await c.Cast();
        var patches = c.Site("candor").At("overhang", -70, 60);
        Jobs.Start(c,
        [
            Jobs.Look(c, "flecken", patches, Loc.L("Die dunklen Flecken am Hang suchen", "Find the dark patches on the slope"), sec: 2.5,
                label: Loc.L("Dunkle Flecken", "Dark patches")) with
            {
                Nr = [1], When = () => Low() && c.S.Radio.Heard.Contains("m3_01") && !Jobs.Hidden(c, patches()),
                Word = () => Loc.L("Da sind sie. Gleich daneben ist ein Überhang, immer im Schatten.", "There they are. Right next to them is an overhang, always in shadow."),
            },
            .. Jobs.Landing(c, "candor"),
            .. Jobs.Voyage(c),
        ]);
        string[] depart = on(Who.Sascha) ? ["m2_06", "m2_s"] : ["m2_06"];
        await c.Travel("mars", "candor", Loc.L("Vergleichsmessung 2: Kurs auf den Mars", "Comparison reading 2: course for Mars"), depart: depart, find: FindId.FindLuecke);
        c.Title(Loc.L("Rost", "Rust"), "Mars · Candor Chasma", 5);
        _ = c.Talk("m3_01");
        await c.Land("candor", low: "m3_02", text: Loc.L("Im Candor Chasma landen", "Land in Candor Chasma"));
        c.Unlock("ort_candor");

        bool Low() => g.World.Ref.Id == "mars" && !g.Ship.Landed && g.Ship.Alt < 60000;
    }

    private static async GameTask Prospector(CrewCtx c)
    {
        var g = c.G;
        var heard = c.S.Radio.Heard;
        var (stand, best) = InnerSystem.Mars(c);
        var m = Machine(c, stand);
        c.Dark(() => best());
        if (m is null) return;
        c.On<IdEvent>("say:end", p =>
        {
            if (p.Id == "m3_f1") c.Unlock("tech_schuerfer");
        });
        if (!m.Off)
        {
            await c.OnFoot("candor");
            if (!heard.Contains("m3_f1"))
            {
                await c.Once("steht", () => m.Placed, timeout: 5);
                await c.Delay(1.4);
                if (!c.Fast) g.Get<ISound>("sound")?.Knocks(m.Pos);
                await c.Delay(1.6);
                if (c.Out)
                {
                    Func<DVec3?> there = () => m.Placed ? m.Pos : null;
                    c.Goal(new Goal { Kind = "walk", Id = m.Id, Pos = there, R = 9 });
                    c.Objective(Loc.L("Dem Klopfen nachgehen", "Follow the knocking"));
                    c.Marker("goal", there, Loc.L("Klopfen", "Knocking"));
                }
                await c.Say("m3_f1");
                c.Marker("goal", null);
                _ = c.Talk("m3_f2");
            }
            if (c.N > 1)
            {
                c.Role(Loc.L("Er geht auf das lauteste Geräusch los.", "It goes for the loudest noise."),
                    Loc.L("Einer hüpft, einer zielt auf den Trichter", "One hops, one aims for the horn"));
            }
            await c.Fight("candor", m);
            c.Role(null);
            c.Unlock("tech_schuerfer");
            await c.Delay(0.8);
        }
        if (!m.Battery) return;
        if (!heard.Contains("m3_f3"))
        {
            _ = c.Talk("m3_f3");
            if ((await c.Cast())(Who.Kim)) _ = c.Talk("m3_k");
        }
        // It sits at the back of the hull.
        await c.Use("candor", "batterie", () => m.Placed ? m.Pos.AddScaled(m.Nrm, 0.6).AddScaled(m.Fwd, -0.8) : null, Loc.L("Batterie entnehmen", "Take out the battery"),
            hold: 1.2, radius: 2.4, text: Loc.L("Die Batterie des Schürfers entnehmen", "Take out the prospector's battery"), mark: Loc.L("Batterie", "Battery"), clip: "interact",
            only: null);
        m.Battery = false;
        if (c.Mine("use_batterie")) c.S.Carry.Take("batterie");
    }

    private static async GameTask Post(CrewCtx c)
    {
        var (stand, best) = InnerSystem.Mars(c);
        Machine(c, stand);
        c.Dark(() => best());
        await c.Bear("candor", "batterie", "traeger", "post_mars",
            carrier => c.PlaceByEar("candor", new PostOrder("mars", "mars", "posten", best, new PostSound(1)),
                Loc.L("Den Horchposten aufstellen", "Set up the listening post"), Loc.L("Klarer Empfang", "Clear reception"), carrier: carrier));
        c.Unlock("tech_horchposten");
        _ = c.Talk("m3_b1");
    }

    private static async GameTask Bearing(CrewCtx c)
    {
        var g = c.G;
        var w = g.World;
        var crew = c.Crew;
        var found = false;
        c.Aside("gesehen", () => found, _ => c.Notify(Loc.L("Jupiter ist gefunden. Die Peilung geht jetzt schneller.", "Jupiter is found. The bearing will go faster now.")));
        Jobs.Start(c, [.. AboveTheDust(c, () => found = true)]);
        await c.Aboard();
        await c.Climb("hoch", () => g.Ship.Alt > 40000 || w.Ref.Id != "mars", 42000,
            Loc.L("Für die Peilung über den Staub steigen", "Climb above the dust to take the bearing"), "40 km");

        // Jupiter has to stand above the horizon: the host works out how long that will take.
        var wait = await c.Decide("warten", () => [w.Ref.Id != "mars" || Elevation() >= 0.2 ? 0 : Hours()], v => v.Length == 1 && v[0] >= 0 && v[0] < 25);
        if (wait.Length > 0 && wait[0] > 0)
        {
            var h = wait[0];
            var n = Math.Max(1, MathX.Round(h));
            await c.Later(Loc.L($"{n} {(h < 1.5 ? "Stunde" : "Stunden")} später: Jupiter geht auf", $"{n} {(h < 1.5 ? "hour" : "hours")} later: Jupiter rises"), h);
        }
        c.Cue("bearing");
        await c.Listen("peilung", new SoundSource { Pos = () => w.BodyPos("jupiter"), Voices = 1, Strength = 0.7 }, 4,
            Loc.L("Den Horcher auf Jupiter richten", "Point the Listener at Jupiter"), cone: 0.16, label: Loc.L("Peilung", "Bearing"), timeout: 240, mark: "Jupiter",
            rate: () => crew.Rec("gesehen") is not null ? 1.5 : 1);
        await c.Say("m3_07");
        c.S.Flags["bearing"] = 1;

        double Elevation()
        {
            w.Update(0);
            var p = g.Ship.Pos;
            return Math.Asin((w.BodyPos("jupiter") - p).Normalized().Dot(p.Normalized()));
        }

        double Hours()
        {
            var start = w.Jd;
            double hours = 0, last = Elevation();
            for (; hours < 25; hours += 0.25)
            {
                w.Jd = start + hours / 24;
                var e = Elevation();
                if (e > 0.3 && e >= last) break;
                last = e;
            }
            w.Jd = start;
            w.Update(0);
            return hours < 25 ? hours : 0;
        }
    }

    /// <summary>Own work on the way back, while climbing, and while one takes the bearing.</summary>
    private static IEnumerable<Job> AboveTheDust(CrewCtx c, Action found)
    {
        var g = c.G;
        var w = g.World;
        var s = g.Ship;
        var crew = c.Crew;
        Func<DVec3?> jupiter = () => w.BodyPos("jupiter"), phobos = () => w.BodyPos("phobos"), earth = () => w.BodyPos("earth");
        Func<DVec3?> post = () => g.Get<IPosts>("posts")?.At("mars");
        return
        [
            Jobs.Look(c, "suche", jupiter, Loc.L("Beim Steigen schon Jupiter suchen", "Look for Jupiter while we climb"), sec: 3, label: "Jupiter") with
            {
                Nr = c.N > 2 ? [1] : [0], When = () => Up() && crew.Rec("gesehen") is null && crew.Rec("peilung") is null, Done = found,
            },
            Jobs.Power(c, "kraft", Loc.L("Dem Piloten beim Steigen Kraft geben", "Give the pilot power for the climb")) with
            {
                Nr = [2], When = () => !s.Landed && crew.Rec("hoch") is null, Again = 12,
            },
            .. Sterne.LookOut(c),
            Jobs.Look(c, "staub", Sterne.Ahead(c, 0.12), Loc.L("Zum Horizont sehen: Wo hört der Staub auf?", "Look at the horizon: where does the dust end?"), sec: 3, r: 0.2) with
            {
                Nr = [0, 2], When = () => !s.Landed && w.Ref.Id == "mars" && s.Alt > 6000,
                Word = () => Loc.L("Der Staub reicht weit hinauf. Darüber ist der Himmel schwarz, auch am Tag.", "The dust reaches high up. Above it the sky is black, even by day."),
            },
            Jobs.Look(c, "unten", post, Loc.L("Zum Horchposten hinuntersehen", "Look back down at the listening post"), sec: 3, r: 0.12, label: Loc.L("Horchposten", "Listening post")) with
            {
                Nr = [1, 0], When = () => Up() && s.Alt > 500 && post() is not null,
                Word = () => Loc.L("Da unten steht er. Ab jetzt hört dort immer jemand zu.", "There it stands. From now on, someone is always listening down there."),
            },
            Jobs.Look(c, "phobos", phobos, Loc.L("Den Mond Phobos anpeilen: zur Kontrolle", "Take a bearing on the moon Phobos: as a check"), sec: 3, label: "Phobos") with
            {
                Nr = [1], Over = true, When = () => Listens() && !Jobs.Hidden(c, phobos()),
                Word = () => Loc.L("Phobos steht, wo er stehen soll. Die Uhr stimmt also.", "Phobos is where it should be. So our clock is right."),
            },
            Jobs.Look(c, "leitung_p", earth, Loc.L("Die Leitung zur Erde vorbereiten", "Get the line to Earth ready"), sec: 3, label: Loc.L("Erde", "Earth")) with
            {
                Nr = [2, 1], Over = true, When = () => Listens() && !Jobs.Hidden(c, earth()),
            },
            Jobs.HoldLine(c),
            Jobs.Survey(c),
            Jobs.Sights(c),
            Jobs.Survey(c) with { Id = "messen_p", At = JobAt.Pilot, When = () => !s.Landed },
        ];

        bool Up() => !s.Landed && !Jobs.Hidden(c, jupiter());
        bool Listens() => crew.Rec("horcher") is not null && crew.Rec("peilung") is null;
    }
}
