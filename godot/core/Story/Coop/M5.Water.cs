using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

// Below the ice: grazers, singers, Nereus.
internal static partial class M5
{
    private static async GameTask Water(CrewCtx c)
    {
        var d = c.Dive;
        await Under(c);
        Func<DVec3?> singer = () => Place("singer"), nereus = () => Place("nereus"), graze = () => Place("graze");
        var leg = new Leg();
        OnTheWay(c, leg, singer, Far);
        var keys = Loc.L("W  Schub   ·   SHIFT  schneller", "W  thrust   ·   SHIFT  faster");
        c.Cue("m5_water");
        Jobs.Start(c,
        [
            Jobs.Key(c, "sonar", "rollRight", Loc.L("Das Sonar ausprobieren", "Try out the sonar"), Loc.L("E  Ping", "E  ping")) with
            {
                At = JobAt.Dive,
                Word = () => Loc.L("Ein Echo vom Eis, ein Echo vom Grund. Dazwischen ist sehr viel Platz.",
                    "One echo from the ice, one from the bottom. There is a lot of room in between."),
            },
        ]);
        await c.Say("m5_05");
        await c.ReceiverOn();
        var source = new SoundSource { Pos = nereus, Voices = 1, Strength = 1, Range = 1400 };
        c.Source(source);

        // The grazers on the ice.
        _ = c.Talk("m5_06");
        c.Goal(new Goal { Kind = "dive", Pos = graze, R = 28 });
        c.Marker("goal", graze, Loc.L("Bewegung am Eis", "Movement by the ice"), "goal", 10);
        c.Objective(Loc.L("Der Marke zur Eisdecke folgen", "Follow the marker to the ceiling of ice"), keys);
        leg.At = "decke";
        await c.Once("bei_weidern", () => Far("graze") < 38 || Far("singer") < 60, timeout: 420);
        leg.At = "";
        c.Marker("goal", null);
        _ = c.Talk("m5_07");
        var herd = Jobs.Start(c, [.. AtTheGrazers(c, graze, () => Far("graze") < 60)]);
        await c.Scan(new ScanTask("eisweider", graze, 5, 45, Loc.L("Etwas an der Eisdecke", "Something on the ceiling of ice"), "leben_weider")
        {
            Life = true, Text = Loc.L("Die Eisdecke absuchen und vermessen", "Search the ceiling of ice and scan"),
        }, 150);
        await c.Spoken();
        herd.Stop();

        // The singers in the deep.
        c.Goal(new Goal { Kind = "dive", Pos = singer, R = 24 });
        c.Marker("goal", singer, Loc.L("Rhythmus", "Rhythm"), "goal", 10);
        c.Objective(Loc.L("Dem Rhythmus in die Tiefe folgen", "Follow the rhythm into the deep"),
            Txt.Live(() => Far("singer") < 170 ? Loc.L("E  Ping: Sie antworten mit Licht", "E  ping: they answer with light") : keys));
        leg.At = "tiefe";
        await c.Once("bei_saenger", () => Far("singer") < 40, timeout: 420);
        leg.At = "";
        // Whoever is still on the way gets a moment.
        await c.Once("beisammen", () => Far("singer") < 60, By.All, timeout: 20);
        c.Marker("goal", null);
        Api("approach");
        c.Goal(new Goal { Kind = "still" });
        c.Objective(Loc.L("Alle halten still", "Everyone, hold still"), Loc.L("Nichts drücken", "Don't press anything"));
        _ = c.Talk("m5_08");
        if (d is { Active: true, Lamp: false }) d.Lamp = true;
        await c.Cine(singer, async () =>
        {
            await c.Keep("still", () => d is not { Active: true } || d.Vel.Length < 0.45, 7, Loc.L("Stillhalten", "Holding still"), By.All, timeout: 25, decay: 0);
            await c.Spoken();
            c.Cue("m5_singers");
            await c.Delay(4);
        }, 0.4);
        _ = c.Talk("m5_09");
        await c.Scan(new ScanTask("saenger", singer, 8, 70, Loc.L("Sänger", "Singer"), "leben_saenger")
        {
            Life = true, Text = Loc.L("Den Sänger vermessen", "Scan the singer"),
        }, 90);
        await c.Spoken();

        // With them to the source.
        Api("procession");
        _ = c.Talk("m5_10");
        c.Goal(new Goal { Kind = "dive", Pos = nereus, R = 14 });
        c.Marker("goal", nereus, Loc.L("Quelle des Signals", "Source of the signal"), "goal", 14);
        c.Objective(Loc.L("Den Sängern zur Quelle folgen", "Follow the singers to the source"), keys);
        leg.At = "zug";
        // The turning point is quiet: nobody shall wait for their connection there.
        c.S.Radio.Ready(["m5_12", "m5_13", "m5_14", "m5_15"]);
        c.S.Radio.Ready(["m5_16", "m5_17", "m5_18"]);
        foreach (var m in new[] { 360, 190 })
        {
            await c.Once($"tasten_{m}", () => Far("nereus") < m, timeout: 200);
            if (c.Fast) continue;
            d?.Ping();
            c.Cue("m5_ping");
        }
        await c.Once("bei_nereus", () => Far("nereus") < 26, timeout: 600);
        leg.At = "";
        await c.Once("alle_da", () => Far("nereus") < 40, By.All, timeout: 25);
        c.Marker("goal", null);
        c.Cue("m5_wreck");
        Api("lightNereus", true);
        _ = c.Talk("m5_11");
        await c.Spoken();
        await c.Scan(new ScanTask("nereus", nereus, 3, 40, Loc.L("Sonde Nereus", "Nereus probe"), "tech_nereus_fund")
        {
            Text = Loc.L("Den Speicher von Nereus auslesen", "Read Nereus's memory"), Time = 3,
        }, 200);

        c.Goal(new Goal { Kind = "wait" });
        source.Strength = 1.4;
        await c.Quiet(() => TurningPoint(c, nereus, () => Api("reveal")));
        c.Unlock("wis_herz");
        await c.Delay(2);
        Jobs.Start(c, [Sterne.Missing(c, JobAt.Dive, "auftauchen")]);
        if (d is not null)
        {
            await c.Each("auftauchen", Loc.L("Auftauchen", "Surface"), after: 25, hold: 1.4, modes: ["dive"],
                text: Loc.L("Auftauchen, wenn alle so weit sind", "Surface when everyone is ready"));
        }
        c.Source(null);
        if (d is { Active: true }) await c.Ext(d.End(), 90);

        DVec3? Place(string name) => d is { Active: true } ? d.Anchor(name) : null;
        double Far(string name) => d is null ? 0 : Place(name) is { } p ? p.DistanceTo(d.Pos) : double.PositiveInfinity;

        void Api(string name, params object?[] args)
        {
            try
            {
                d?.Call(name, args);
            }
            catch (Exception e)
            {
                c.G.Warn($"Tauchszene {name}", e);
            }
        }
    }

    /// <summary>One measures, one brings out the colours with the lamp, one stops the motor and listens. After that everybody can do what the others did.</summary>
    private static IEnumerable<Job> AtTheGrazers(CrewCtx c, Func<DVec3?> graze, Func<bool> close)
    {
        var d = c.Dive;
        double still = 0;
        return
        [
            Jobs.Look(c, "licht", graze, Loc.L("Die Weidenden anleuchten: Dann sieht man ihre Farben", "Shine a light on the grazers: then you can see their colours"), sec: 5, r: 0.2,
                label: Loc.L("Anleuchten", "Light them up")) with
            {
                At = JobAt.Dive, Nr = [1, 3], Over = true, Bar = Loc.L("Licht", "Light"), When = () => close() && d?.Lamp != false,
                Hint = Loc.L("MAUS  Lampe ausrichten", "MOUSE  aim the lamp"),
                Word = () => Loc.L("Rot und violett. Hier unten hat das noch nie jemand gesehen, auch sie selbst nicht.",
                    "Red and violet. Nobody down here has ever seen that, not even them."),
            },
            new Job
            {
                Id = "horchen", At = JobAt.Dive, Nr = [2], Over = true, Text = Loc.L("Motor aus und horchen", "Motor off and listen"),
                Hint = Loc.L("Nichts drücken", "Don't press anything"), Goal = new Goal { Kind = "still" }, Bar = Loc.L("Horchen", "Listening"), When = close,
                Step = dt => still = MathX.Clamp(still + ((d?.Vel.Length ?? 0) < 0.45 ? dt : -dt) / 6, 0, 1),
                Word = () => Loc.L("Mit stehendem Motor hörst du dreimal so weit. Sie schaben. Hunderte, wie Regen auf einem Dach.",
                    "With the motor off you can hear three times as far. They are scraping. Hundreds of them, like rain on a roof."),
            },
        ];
    }

    /// <summary>
    /// The turning point: first silence, then insight, then the mother alone with the heartbeat. All capsules in an arc, no name
    /// plates. Fixed moments for all: whoever was late only gets shorter pauses.
    /// </summary>
    private static async GameTask TurningPoint(CrewCtx c, Func<DVec3?> nereus, Action reveal)
    {
        var d = c.Dive;
        var g = c.G;
        var crew = c.Crew;
        crew.Capsules.Arc(nereus(), 6);
        if (!c.Fast) await c.Until(() => crew.Capsules.Settled, 12);
        Member? mika = null;
        double since = 0;
        var at = await c.Stamp("wende");
        var t13 = at + 4.6 + Spoken("m5_12");
        var t14 = t13 + 5.5 + Spoken("m5_13");
        var t16 = t14 + 5.2 + Spoken("m5_14", "m5_15", "m5_16");
        var t17 = t16 + 3.5;
        await c.Cine(Look, async () =>
        {
            c.Cue("m5_reveal");
            await c.Delay(3);
            await c.Say("m5_12");
            await c.EndAt(t13, 0.6);
            if (!c.Fast) _ = c.Bg(ToMika());
            await c.Say("m5_13");
            await c.EndAt(t14, 2);
            c.Cue("m5_johanna");
            await c.Say("m5_14");
            await c.Delay(0.8);
            await c.Say("m5_15");
            await c.Delay(1.2);
            await c.Say("m5_16");
            await c.EndAt(t16, 1.2);
            c.Cue("m5_answer");
            reveal();
            await c.EndAt(t17, 2);
            await c.Say("m5_17");
            await c.EndAt(t17 + 6 + Spoken("m5_17"), 2);
        }, 0.55, 0.76);
        await c.Say("m5_18");
        crew.Capsules.Arc(null);

        double Spoken(params string[] ids)
        {
            double sum = 0;
            foreach (var id in ids) sum += crew.Radio.Length(id) + 0.35;
            return sum;
        }

        // At the word "Mika" the others look over: their headlights turn along, and at the capsule of Mika it gets light for a moment.
        async GameTask ToMika()
        {
            await c.Delay(Math.Max(0, crew.Radio.Length("m5_13") - 0.9));
            foreach (var m in crew.Members)
            {
                if (m.Who != Who.Mika || m.Lost || m.Me || m.Body?.Dive != true) continue;
                since = g.Time;
                mika = m;
                crew.Capsules.Lift(m.Slot, 3.4);
                return;
            }
        }

        // Slowly over and back, never a jump in the picture.
        DVec3? Look()
        {
            if (nereus() is not { } n) return null;
            if (d is null || mika is not { Lost: false, Body: { Dive: true } body }) return n;
            var k = g.Time - since;
            var w = MathX.Smoothstep(0, 1.6, k) * MathX.Smoothstep(4.8, 3.2, k);
            if (w <= 0) return n;
            var to = n - d.Pos;
            var l = to.Length;
            return (to / l).Lerp((body.Pos - d.Pos).Normalized(), w).Normalized() * l + d.Pos;
        }
    }
}
