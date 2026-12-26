using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/m1.ts: the Moon with several players (docs/CREW.md 6.2). Antenna and cabinet at the same time, in any order;
/// on the way back the machine, for whoever wants it.
/// </summary>
internal static class M1
{
    private const double LightMinute = 299792458.0 * 60;

    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
    [
        ("anflug", Approach), ("station", Station), ("signal", Signal), ("bericht", Report),
    ];

    private static async GameTask Approach(CrewCtx c)
    {
        await c.Travel("moon", "daedalus");
        c.Title(Loc.L("Rückseite", "The Far Side"), Loc.L("Mond · Krater Daedalus", "Moon · Daedalus crater"), 5);
        _ = c.Talk("m1_01", "m1_02");
        var call = new LandingCall(Loc.L("Die Station rufen: ihren Leitstrahl suchen", "Call the station: find its beacon"), Loc.L("Leitstrahl", "Beacon"),
            Loc.L("Station Daedalus antwortet. Dreiundneunzig Kilometer Krater, und die Tür ist nicht abgeschlossen.",
                "Daedalus station answers. Ninety-three kilometres of crater, and the door is not locked."));
        Jobs.Start(c, [.. Jobs.Landing(c, "daedalus", call), Jobs.Survey(c), Jobs.Sights(c)]);
        await c.Land("daedalus", low: "m1_03", text: Loc.L("Bei der Station Daedalus landen", "Land at Daedalus station"));
        await c.Say("m1_04");
    }

    private static async GameTask Station(CrewCtx c)
    {
        var g = c.G;
        Moon.LampOff(c.S);
        var site = c.Site("daedalus");
        var posts = g.Get<IPosts>("posts");
        var field = site.At("antenne_feld", 9, 2, 0);
        Func<DVec3?> best = () => field() is { } m ? posts?.Spot(m, 3) : null;
        var todo = posts?.Has("moon") == false;
        Schuerfer.Order(g, "moon", Moon.Beside(c), asleep: true, need: Scales.Of(c.N).Moon);
        if (todo) c.Dark(() => best());
        c.Aside("draussen", () => c.Crew.AnyOut(), r =>
        {
            c.Unlock("tech_anzug");
            _ = c.Talk("m1_05");
            c.Cue("m1_station");
            if (todo) _ = c.Talk("m1_b1");
        });
        (string, Func<CrewCtx, GameTask>) cabinet = ("schrank", t => Cabinet(c, t));
        if (todo) await c.Par(("antenne", t => Antenna(c, t, best)), cabinet);
        else await c.Par(cabinet);
    }

    private static async GameTask Antenna(CrewCtx c, CrewCtx t, Func<DVec3?> best)
    {
        var site = c.Site("daedalus");
        var flat = site.At("antenne_boden", 9, 2, 0);
        var lies = site.At("antenne", 9, 2, 0.5);
        var pick = new PickUp("post_antenne", lies, Loc.L("Antenne aufnehmen", "Pick up the antenna"))
        {
            Hold = 0.9, Radius = 3, Text = Loc.L("Die umgefallene Antenne aufnehmen", "Pick up the fallen antenna"),
            Mark = Loc.L("Umgefallene Antenne", "Fallen antenna"), Lay = () => c.Prop("antenne", flat, Moon.Fallen),
        };
        await t.Haul("daedalus", "antenne", pick, "post_moon",
            carrier => t.PlaceByEar("daedalus", new PostOrder("moon", "moon", "antenne", best, new PostSound(1, true)),
                Loc.L("Den besten Platz für die Antenne finden", "Find the best spot for the antenna"), Loc.L("Klarer Empfang", "Clear reception"), carrier: carrier),
            () =>
            {
                if (c.N > 1) c.Bg(Remark());
            });
        _ = t.Talk("m1_b2");

        async GameTask Remark()
        {
            await c.Delay(2);
            await c.Talk("m1_c1");
        }
    }

    private static async GameTask Cabinet(CrewCtx c, CrewCtx t)
    {
        var site = c.Site("daedalus");
        var rack = site.At("rack", 22, 14);
        await t.Go("go_rack", "daedalus", rack, 7, Loc.L("Zum Empfängerschrank gehen", "Walk to the receiver cabinet"), Loc.L("Empfängerschrank", "Receiver cabinet"),
            Loc.L("WASD  gehen   ·   LEER  springen   ·   L  Lampe", "WASD  walk   ·   LEER  jump   ·   L  lamp"));
        c.Unlock("tech_daedalus");
        _ = c.Talk("m1_06");
        await t.Use("daedalus", "rack_door", rack, Loc.L("Klappe öffnen", "Open the hatch"), hold: 0.9, text: Loc.L("Klappe öffnen", "Open the hatch"),
            mark: Loc.L("Empfängerschrank", "Receiver cabinet"), only: null);
        site.Api("openRack");
        if (t.Mine("use_rack_door")) Moon.LampOn(c.S);
        await t.Delay(1.6);
        await t.Use("daedalus", "rack_core", rack, Loc.L("Speicherkern ziehen", "Pull the memory core"), hold: 1.6,
            text: Loc.L("Speicherkern entnehmen", "Remove the memory core"), mark: Loc.L("Speicherkern", "Memory core"), clip: "interact", only: null);
        site.Api("takeCore");
    }

    private static async GameTask Signal(CrewCtx c)
    {
        var w = c.G.World;
        var radio = c.S.Radio;
        var sky = Moon.Skyward(c);
        c.Site("daedalus").Api("state", 2);
        Moon.LampOn(c.S);
        Func<bool> ears = () => c.Listener?.On == true;
        var dark = Jobs.Start(c,
        [
            Jobs.Key(c, "dunkel", "lights", Loc.L("Lampe aus: Dann sieht man die Sterne", "Lamp off: then you can see the stars"), Loc.L("L  Lampe", "L  lamp"),
                ok: () => c.Eva?.Lamp != true) with
            {
                At = JobAt.Foot, When = () => ears() && c.Eva?.Lamp == true,
                Word = () => Loc.L("Hier hinten leuchtet nichts, was Menschen gebaut haben. Nur wir.", "Nothing people have built shines back here. Only us."),
            },
            Jobs.Sights(c) with { At = JobAt.Foot, When = ears },
            Jobs.Look(c, "nacht_erde", sky, Loc.L("In den dunklen Himmel sehen", "Look into the dark sky"), sec: 6, r: 0.3) with { At = JobAt.Foot, When = ears },
        ]);
        radio.Ready(["m1_07", "m1_08", "m1_09", "m1_10"]);
        var told = c.Bg(c.Say("m1_07"));
        await c.ReceiverOn();
        await told;
        dark.Stop();
        c.Cue("signal_first");
        c.Source(new SoundSource { Pos = () => w.BodyPos("jupiter"), Voices = 1, Strength = 0.95, Omni = true });

        // First all just listen, then everybody can tap along. Fixed moments for all: the pauses make up for a slow connection.
        var end = false;
        Taps? taps = null;
        double first = radio.Length("m1_08"), second = radio.Length("m1_09");
        var at = await c.Stamp("klopfen", 9.5);
        await c.Cine(sky, async () =>
        {
            await c.Delay(3);
            if (!c.Fast) taps = Jobs.Tapping(c, () => end);
            await c.EndAt(at, 4);
            await c.Say("m1_08");
            await c.EndAt(at + first + 3.35, 1);
            await c.Say("m1_09");
            c.Unlock("wis_signal");
            await c.EndAt(at + first + second + 4.5, 0.2);
        }, 0.9);
        end = true;

        // How many have listened, LOT says as a text.
        var text = c.N switch
        {
            2 => Loc.L("Zwei Paar Ohren. Das ist die beste Antenne, die ich je hatte.", "Two pairs of ears. That's the best antenna I've ever had."),
            3 => Loc.L("Drei Paar Ohren. Das ist die beste Antenne, die ich je hatte.", "Three pairs of ears. That's the best antenna I've ever had."),
            4 => Loc.L("Vier Paar Ohren. Das ist die beste Antenne, die ich je hatte.", "Four pairs of ears. That's the best antenna I've ever had."),
            _ => null,
        };
        var n = taps?.N ?? 0;
        if (text is not null) c.Notify(n > 3 ? $"{text} {Loc.L($"{n} Schläge im Takt.", $"{n} beats in time.")}" : text);
    }

    private static async GameTask Report(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var s = g.Ship;
        Moon.LampOff(c.S);
        var machine = Schuerfer.Order(g, "moon", Moon.Beside(c), need: Scales.Of(c.N).Moon);
        if (machine is { Off: false })
        {
            c.Aside("wach", () => machine.Awake, r =>
            {
                if (!c.S.Radio.Heard.Contains("m1_f1")) _ = c.Talk("m1_f1");
            });
            c.Shared(machine, () =>
            {
                c.Unlock("tech_schuerfer");
                _ = c.Talk("m1_f2");
            });
            c.On<IdEvent>("say:end", p =>
            {
                if (p.Id == "m1_f1") c.Unlock("tech_schuerfer");
            });
        }

        // Whoever finds the satellite by hand saves the pilot ten kilometres.
        var got = false;
        c.Aside("relais", () => got,
            _ => c.Notify(Loc.L("Relaissatellit gefunden. Zwanzig Kilometer Höhe genügen.", "Relay satellite found. Twenty kilometres of altitude will do.")));
        // Whoever sits already need not wait for the others with empty hands.
        Jobs.Start(c, [.. Way(c, () => got = true)]);

        await c.Aboard(null, () => machine is { Awake: true, Placed: true } && c.Eva is { } eva && machine.Pos.DistanceTo(eva.Pos) < 14 ? Schuerfer.Hint(g, machine) : null);
        await c.Delay(1);
        await c.Climb("hoch", () => g.World.Ref.Id != "moon" || s.Alt > (crew.Rec("relais") is not null ? 20000 : 30000), 32000,
            Loc.L("Aufsteigen, bis der Relaissatellit uns hört", "Climb until the relay satellite can hear us"),
            Txt.Live(() => crew.Rec("relais") is not null ? "20 km" : "30 km"));
        await c.Say("m1_10", "m1_11");
        c.Unlock("tech_nereus", "pers_johanna");
        await c.Delay(1.2);
        await c.Say("m1_12");
        c.Unlock("tech_horcher");
        c.Notify(Loc.L("Das innere Sonnensystem ist freigegeben. Umwege sind erlaubt.", "You are cleared for the inner solar system. Detours are allowed."));
    }

    /// <summary>Own work of the last stage: standing, climbing, and while Darmstadt speaks.</summary>
    private static IEnumerable<Job> Way(CrewCtx c, Action found)
    {
        var g = c.G;
        var crew = c.Crew;
        var s = g.Ship;
        string[] sky = ["sun", "mercury", "venus", "mars", "jupiter", "saturn"];
        Func<bool> stands = () => s.Landed;
        Func<DVec3?> relay = () => g.World.Ref.Id == "moon" ? s.Pos * 4 : null;
        return
        [
            Jobs.HoldLine(c),
            .. Far(c),
            Jobs.Key(c, "licht", "lights", Loc.L("Scheinwerfer an: Die anderen sind noch draußen", "Lights on: the others are still outside"), Loc.L("L  Scheinwerfer", "L  lights"),
                ok: () => s.Lights) with
            {
                At = JobAt.Pilot, When = () => crew.AnyOut() && s.Landed && !s.Lights,
            },
            .. Sterne.LookOut(c),
            Jobs.Sights(c) with { Id = "ausschau_p", At = JobAt.Pilot, When = stands },
            Jobs.Fix(c, sky) with { Id = "kurs_p", At = JobAt.Pilot, When = stands },
            Jobs.Fix(c, sky) with { When = stands },
            Jobs.Look(c, "relais", relay, Loc.L("Den Relaissatelliten suchen, hoch über uns", "Find the relay satellite, high above us"), sec: 4, r: 0.12,
                label: Loc.L("Relaissatellit", "Relay satellite")) with
            {
                Nr = [0, 1], When = () => !s.Landed && crew.Rec("relais") is null && crew.Rec("hoch") is null, Done = found,
            },
            Jobs.Power(c, "kraft", Loc.L("Dem Piloten beim Steigen Kraft geben", "Give the pilot power for the climb")) with
            {
                Nr = [2], When = () => !s.Landed && crew.Rec("hoch") is null, Again = 12,
            },
            Jobs.Survey(c),
            Jobs.Sights(c),
            Jobs.HoldLine(c) with
            {
                Id = "leitung_p", At = JobAt.Pilot, Text = Loc.L("Leitung halten: Nase zum Relaissatelliten", "Hold the line: nose towards the relay satellite"),
                Hint = Loc.L("MAUS  Nicken und Gieren", "MOUSE  pitch and yaw"),
            },
        ];
    }

    /// <summary>While Darmstadt speaks one holds the line, and the others look to where it is about.</summary>
    private static IEnumerable<Job> Far(CrewCtx c)
    {
        var g = c.G;
        var w = g.World;
        var s = g.Ship;
        var view = Loc.L("Im Blick behalten", "Keep in view");
        Func<bool> talk = () => c.S.Radio.Current?.Who == "falk" && w.Ref.Id == "moon" && !s.Landed;
        return
        [
            Jobs.Look(c, "quelle", () => w.BodyPos("jupiter"), Loc.L("Nach Jupiter sehen: Von dort kommt der Rhythmus", "Look towards Jupiter: that is where the rhythm comes from"),
                sec: 6, r: 0.12, label: "Jupiter") with
            {
                Nr = [1], Bar = view, When = talk,
                Word = () =>
                {
                    var m = MathX.Round(w.BodyPos("jupiter").DistanceTo(s.Pos) / LightMinute);
                    return Loc.L($"Was wir gehört haben, war von dort {m} Minuten unterwegs.", $"What we heard took {m} minutes to get here from there.");
                },
            },
            Jobs.Look(c, "mondrand", Edge, Loc.L("Den Rand des Mondes absuchen: Dahinter steht die Erde", "Search the edge of the Moon: Earth is behind it"),
                sec: 6, r: 0.15, label: Loc.L("Mondrand", "Edge of the Moon")) with
            {
                Nr = [2, 3], Bar = view, When = talk,
                Word = () => Loc.L("Noch nichts. Sobald wir losfliegen, geht sie dort auf.", "Nothing yet. As soon as we leave, it will rise there."),
            },
        ];

        // The horizon in the direction of the Earth.
        DVec3? Edge()
        {
            if (w.Ref.Id != "moon") return null;
            var up = s.Pos.Normalized();
            var rim = (w.BodyPos("earth") - s.Pos).Normalized();
            rim = rim.AddScaled(up, -rim.Dot(up));
            if (rim.LengthSq < 1e-3) return null;
            var r = w.Ref.R;
            var a = Math.Acos(Math.Min(1, r / s.Pos.Length));
            var l = Math.Sqrt(s.Pos.LengthSq - r * r);
            return (rim.Normalized() * Math.Cos(a)).AddScaled(up, -Math.Sin(a)) * l + s.Pos;
        }
    }
}
