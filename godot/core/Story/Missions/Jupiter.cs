using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Missions;

/// <summary>Port of src/story/missions/jupiter.ts: Jupiter and Europa.</summary>
public static class Jupiter
{
    /// <summary>Jupiter: arriving above the clouds, diving in, floaters in step with the rhythm.</summary>
    public static readonly Mission M4 = new("m4", new LText("Atem", "Breath"),
        new Stage("anflug", Arrival),
        new Stage("wolken", Clouds) { At = new TravelTarget("jupiter") },
        new Stage("schweber", Floaters) { At = new TravelTarget("jupiter"), Save = "wolken" });

    /// <summary>Europa: ice, descent, singers, Nereus. The turning point.</summary>
    public static readonly Mission M5 = new("m5", new LText("Nereus", "Nereus"),
        new Stage("anflug", Landing), new Stage("kapsel", Capsule), new Stage("wasser", Water) { Save = "kapsel" }, new Stage("oben", Above))
    {
        Place = "conamara",
    };

    // ---------- m4 ----------

    private static async GameTask Arrival(Ctx c)
    {
        await c.Travel("jupiter", depart: ["m3_06", "m3_08"]);
        c.Title(Loc.L("Atem", "Breath"), Loc.L("Jupiter · 5,1 Astronomische Einheiten", "Jupiter · 5.1 astronomical units"));
        await c.Delay(2);
        await c.Say("m4_01");
        await c.Delay(5);
        await c.Say("m4_02");
        c.Unlock("wis_magnetschweif");
    }

    private static async GameTask Clouds(Ctx c)
    {
        var g = c.G;
        var s = g.Ship;
        await c.Travel("jupiter");
        c.Site("jupiter_wolken").Api("begin");
        c.Goal(new Goal { Kind = "alt", Min = -3000, Max = 5000 });
        Func<string?> keys = () =>
        {
            var height = MathX.FormatDistance(s.Alt);
            return Loc.L($"Höhe {height} über 1 bar   ·   Nase nach unten, W  Schub", $"Altitude {height} above 1 bar   ·   Nose down, W  thrust");
        };
        c.Objective(Loc.L("Unter die obersten Wolken sinken: 1 bar", "Descend below the highest clouds: 1 bar"), keys);
        await c.Until(() => Here() && s.Alt < 120000);
        c.Cue("m4_descent");
        // Two close strokes on the way down. LOT speaks as soon as the power is back after the second one, and always
        // before the sentence about the pressure.
        var jolts = g.Get<IJolts>("jolts");
        double hit = -1;
        c.On<object?>("jolt", _ => hit = g.Time);
        jolts?.Arm();
        await c.Until(() => Here() && (s.Alt < 14000 || jolts?.Count >= 2));
        if (jolts is { Armed: true, Count: < 2 })
        {
            await c.Until(() => hit < 0 || g.Time - hit > 2.8);
            jolts.Disarm();
        }
        if (hit >= 0)
        {
            await c.Until(() => g.Time - hit > 3.1);
            await c.Say("m4_l1");
        }
        await c.Until(() => Here() && s.Alt < 14000);
        _ = c.Talk("m4_03");
        await c.Until(() => Here() && s.Alt < 6500);
        await c.Spoken();

        bool Here() => g.World.Ref.Id == "jupiter";
    }

    private static async GameTask Floaters(Ctx c)
    {
        var site = c.Site("jupiter_wolken");
        var pos = InnerSystem.Drifting(c, site.At("schweber", 0, 0, 0, true), "jupiter", 6500, 500);
        // The ship flies to a point below the animal: that way it stands above the console.
        var aim = InnerSystem.Drifting(c, site.At("schweber_ziel", 0, 0, 0, true), "jupiter", 6500, 280);
        await c.ReceiverOn();
        c.Source(new SoundSource { Pos = pos, Voices = 1, Strength = 0.9, Range = 9000 });
        c.Goal(new Goal { Kind = "fly", Pos = aim, R = 650 });
        c.Marker("goal", aim, Loc.L("Unbekannt", "Unknown"));
        c.Objective(Loc.L("Zum Ursprung des Rhythmus fliegen", "Fly to the source of the rhythm"), Loc.L("W  Schub   ·   X  Bremse", "W  thrust   ·   X  brake"));
        await c.Until(() => c.Dist(pos) < 5200);
        _ = c.Talk("m4_04");
        await c.Until(() => c.Dist(pos) < 1500);
        c.Cue("life_jupiter");
        c.Marker("goal", null);
        _ = c.Talk("m4_05");
        await c.Scan(new ScanTask("schweber", pos, 120, 2200, Loc.L("Schwebendes Wesen", "Floating creature"), "leben_schweber")
        {
            Life = true, Text = Loc.L("Eines der Wesen vermessen", "Scan one of the creatures"),
        });
        site.Api("sync", true);
        c.Goal(new Goal { Kind = "fly", Pos = aim, R = 700 });
        c.Marker("goal", aim, Loc.L("Schwebendes Wesen", "Floating creature"), "goal", 350);
        c.Objective(Loc.L("In der Nähe bleiben und zuhören", "Stay close and listen"), Loc.L("X  Bremse", "X  brake"));
        await c.Hold(() => c.Dist(pos) < 1900, 9, Loc.L("Aufnahme", "Recording"), 120, 0.1);
        c.Marker("goal", null);
        c.Objective();
        await c.Spoken();
        await c.Say("m4_06");
        await c.Delay(4);
    }

    // ---------- m5 ----------

    private static async GameTask Landing(Ctx c)
    {
        await c.Travel("europa", "conamara", depart: ["m4_07"]);
        c.Title("Nereus", "Europa · Conamara Chaos");
        _ = c.Talk("m5_01");
        await c.Land("conamara", low: "m5_02", text: Loc.L("Im Conamara Chaos landen", "Land in Conamara Chaos"));
        c.Unlock("ort_conamara");
    }

    private static async GameTask Capsule(Ctx c)
    {
        var site = c.Site("conamara");
        var capsule = site.At("capsule", 55, 25);
        site.Api("capsuleGone", false);
        await c.OnFoot("conamara");
        _ = c.Talk("m5_03");
        await c.GoTo("conamara", capsule, 6, Loc.L("Zur Tauchkapsel am Spalt gehen", "Walk to the diving capsule by the crack"), Loc.L("Tauchkapsel", "Diving capsule"));
        c.Unlock("tech_lot_kapsel");
        site.Api("openCapsule");
        await c.Use("conamara", "capsule", capsule, Loc.L("In die Kapsel steigen", "Climb into the capsule"), hold: 1, radius: 3.5,
            text: Loc.L("In die Tauchkapsel steigen", "Climb into the diving capsule"), mark: Loc.L("Luke", "Hatch"));
        c.Cue("m5_descent");
        c.Goal(new Goal { Kind = "wait" });
        if (c.Dive is { } dive)
        {
            var descent = dive.Begin();
            _ = c.Talk("m5_04");
            await c.Ext(descent, 150);
            site.Api("capsuleGone", true);
        }
        else
        {
            await c.Say("m5_04");
        }
        await c.Spoken();
    }

    private static async GameTask Water(Ctx c)
    {
        var dive = c.Dive;
        if (dive is { Active: false }) await c.Until(() => dive.Active, 8);
        Func<DVec3?> singer = Anchor("singer"), nereus = Anchor("nereus"), graze = Anchor("graze");
        var swim = Loc.L("W  Schub   ·   SHIFT  schneller", "W  thrust   ·   SHIFT  faster");
        c.Cue("m5_water");
        await c.Say("m5_05");
        await c.ReceiverOn();
        var source = new SoundSource { Pos = nereus, Voices = 1, Strength = 1, Range = 1400 };
        c.Source(source);
        _ = c.Talk("m5_06");
        c.Goal(new Goal { Kind = "dive", Pos = graze, R = 28 });
        c.Marker("goal", graze, Loc.L("Bewegung am Eis", "Movement by the ice"), "goal", 10);
        c.Objective(Loc.L("Der Marke zur Eisdecke folgen", "Follow the marker to the ceiling of ice"), swim);
        await c.Until(() => Far(graze) < 38 || Far(singer) < 60, 420);
        c.Marker("goal", null);
        _ = c.Talk("m5_07");
        await c.Scan(new ScanTask("eisweider", graze, 5, 45, Loc.L("Etwas an der Eisdecke", "Something on the ceiling of ice"), "leben_weider")
        {
            Life = true, Text = Loc.L("Die Eisdecke absuchen und vermessen", "Search the ceiling of ice and scan"),
        }, 150);
        await c.Spoken();

        c.Goal(new Goal { Kind = "dive", Pos = singer, R = 24 });
        c.Marker("goal", singer, Loc.L("Rhythmus", "Rhythm"), "goal", 10);
        c.Objective(Loc.L("Dem Rhythmus in die Tiefe folgen", "Follow the rhythm into the deep"), swim);
        await c.Until(() => Far(singer) < 40, 420);
        c.Marker("goal", null);
        Api("approach");
        c.Goal(new Goal { Kind = "still" });
        c.Objective(Loc.L("Halt still", "Hold still"), Loc.L("Nichts drücken", "Don't press anything"));
        _ = c.Talk("m5_08");
        await c.Cine(singer, async () =>
        {
            await c.Hold(() => dive is null || dive.Vel.Length < 0.45, 7, Loc.L("Stillhalten", "Holding still"), 45, 0.5);
            await c.Spoken();
            c.Cue("m5_singers");
            await c.Delay(4);
            await c.Say("m5_09");
        }, 0.4);

        await c.Scan(new ScanTask("saenger", singer, 8, 70, Loc.L("Sänger", "Singer"), "leben_saenger")
        {
            Life = true, Text = Loc.L("Den Sänger vermessen", "Scan the singer"),
        }, 90);
        Api("procession");
        _ = c.Talk("m5_10");
        c.Goal(new Goal { Kind = "dive", Pos = nereus, R = 14 });
        c.Marker("goal", nereus, Loc.L("Quelle des Signals", "Source of the signal"), "goal", 14);
        c.Objective(Loc.L("Den Sängern zur Quelle folgen", "Follow the singers to the source"), swim);
        // On the way LOT feels ahead, the singers answer with light.
        foreach (var metres in new[] { 360, 190 })
        {
            if (!await c.Until(() => Far(nereus) < metres, 200)) continue;
            try
            {
                dive?.Ping();
            }
            catch (Exception e)
            {
                c.G.Warn("Sonar", e);
            }
            c.Cue("m5_ping");
        }
        await c.Until(() => Far(nereus) < 26, 600);
        c.Marker("goal", null);
        c.Cue("m5_wreck");
        Api("lightNereus", true);
        _ = c.Talk("m5_11");
        await c.Spoken();
        await c.Scan(new ScanTask("nereus", nereus, 3, 40, Loc.L("Sonde Nereus", "Nereus probe"), "tech_nereus_fund")
        {
            Text = Loc.L("Den Speicher von Nereus auslesen", "Read Nereus's memory"), Time = 3,
        }, 200);

        // The turning point: first silence, then the insight, then the mother alone with the heartbeat.
        c.Goal(new Goal { Kind = "wait" });
        source.Strength = 1.4;
        await c.Cine(nereus, async () =>
        {
            c.Cue("m5_reveal");
            await c.Delay(3);
            await c.Say("m5_12");
            await c.Delay(1.6);
            await c.Say("m5_13");
            await c.Delay(5.5);
            c.Cue("m5_johanna");
            await c.Say("m5_14");
            await c.Delay(0.8);
            await c.Say("m5_15");
            await c.Delay(1.2);
            await c.Say("m5_16");
            await c.Delay(3.2);
            c.Cue("m5_answer");
            Api("reveal");
            await c.Delay(3.5);
            await c.Say("m5_17");
            await c.Delay(6);
        }, 0.55, 0.76);

        await c.Say("m5_18");
        c.Unlock("wis_herz");
        await c.Delay(2);
        if (dive is { Active: true })
        {
            await c.Press("dive_end", Loc.L("Auftauchen", "Surface"), 1.4, ["dive"], Loc.L("Auftauchen, wenn du so weit bist", "Surface when you're ready"));
        }
        c.Source(null);
        if (dive is not null) await c.Ext(dive.End(), 90);

        Func<DVec3?> Anchor(string name) => () => dive is { Active: true } ? dive.Anchor(name) : null;

        // 0 without a place: then nobody has to swim there.
        double Far(Func<DVec3?> place) => place() is { } p ? p.DistanceTo(dive!.Pos) : 0;

        void Api(string name, params object?[] args)
        {
            try
            {
                dive?.Call(name, args);
            }
            catch (Exception e)
            {
                c.G.Warn($"Tauchszene {name}", e);
            }
        }
    }

    private static async GameTask Above(Ctx c)
    {
        c.Site("conamara").Api("capsuleGone", false);
        c.Cue("m5_surface");
        if (c.Eva is { Active: true }) await c.Delay(3);
        await c.Aboard();
        await c.Delay(1.5);
        await c.Later(Loc.L("Zwei Stunden später", "Two hours later"), 2);
        await c.Say("m5_19");
        await c.Delay(1.2);
        await c.Say("m5_20");
        c.Unlock("wis_konjunktion");
        c.Notify(Loc.L("Saturn ist freigegeben.", "You are cleared for Saturn."));
    }
}
