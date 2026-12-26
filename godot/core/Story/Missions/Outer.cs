using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Missions;

/// <summary>Port of src/story/missions/aussen.ts: Uranus, Neptune, Triton and the way home.</summary>
public static class Outer
{
    /// <summary>Uranus: switching everything off and letting the echo pass by. Johanna's letter.</summary>
    public static readonly Mission M8 = new("m8", new LText("Stille", "Silence"),
        new Stage("anflug", Uranus), new Stage("horchen", Listening) { At = new TravelTarget("uranus") }, new Stage("brief", Letter));

    /// <summary>Triton: the last echo and the decision.</summary>
    public static readonly Mission M9 = new("m9", new LText("Das letzte Echo", "The Last Echo"),
        new Stage("neptun", Neptune), new Stage("landung", Landing), new Stage("eis", Ice), new Stage("wahl", Decision), new Stage("folge", Consequence))
    {
        Place = "triton_feld",
    };

    /// <summary>The flight home and the end.</summary>
    public static readonly Mission M10 = new("m10", new LText("Heimkehr", "Homecoming"), new Stage("aufbruch", Departure), new Stage("erde", Earth));

    // ---------- m8 ----------

    private static async GameTask Uranus(Ctx c)
    {
        await c.Travel("uranus", null, Loc.L("Dem Echo nach: Kurs auf den Uranus", "Follow the echo: course for Uranus"));
        c.Title(Loc.L("Stille", "Silence"), Loc.L("Uranus · 19,8 Astronomische Einheiten", "Uranus · 19.8 astronomical units"));
        await c.Delay(2.5);
        await c.Say("m8_01");
        await c.Delay(2);
    }

    private static async GameTask Listening(Ctx c)
    {
        var g = c.G;
        var s = g.Ship;
        await c.Travel("uranus");
        _ = c.Talk("m8_02");
        c.Cue("m8_silence");
        c.Goal(new Goal { Kind = "quiet" });
        Func<string?> hint = () => s.Throttle > 0.05 ? Loc.L("X  Triebwerke aus", "X  engines off")
            : s.Lights ? Loc.L("L  Scheinwerfer aus", "L  floodlights off")
            : Loc.L("Nichts anfassen", "Don't touch anything");
        c.Objective(Loc.L("Alles abschalten, was brummt", "Switch off everything that hums"), hint);
        await c.Hold(() => s.Throttle < 0.05 && !s.Lights && Math.Abs(s.Rate.X) + Math.Abs(s.Rate.Y) < 0.5, 4, Loc.L("Stille", "Silence"), 60);
        await c.Spoken();

        // The echo wanders from the side of the sun outwards across the sky, gets louder and quieter again.
        var from = new DVec3(0, 0.12, -1).Rotate(s.Quat).Normalized();
        var side = from.Cross(DVec3.UnitY.Rotate(s.Quat)).Normalized();
        double t = 0;
        var source = new SoundSource
        {
            Voices = 4, Strength = 0.3,
            Pos = () =>
            {
                var angle = -0.75 + 1.5 * MathX.Smoothstep(0, 85, t);
                return (from * Math.Cos(angle)).AddScaled(side, Math.Sin(angle)) * 1e11 + g.View.Pos;
            },
        };
        _ = c.Until(() =>
        {
            t = Math.Min(80, t + c.S.Dt);
            source.Strength = 0.35 + 0.6 * MathX.Smoothstep(0, 40, t);
            return false;
        });
        await c.Listen(source, 16, Loc.L("Den Horcher auf dem Signal halten", "Keep the Listener on the signal"),
            cone: 0.22, label: Loc.L("Vier Stimmen", "Four voices"), timeout: 130,
            hint: Loc.L("Es bewegt sich. Folge dem stärksten Ausschlag.", "It's moving. Follow the strongest reading."));
        c.Cue("m8_echo");
        await c.Say("m8_03");
        await c.Delay(4);
        source.Strength = 0;
        c.S.Flags["voices"] = 4;
    }

    private static async GameTask Letter(Ctx c)
    {
        await c.Delay(3);
        c.Cue("m8_johanna");
        await c.Cine(null, async () =>
        {
            await c.Say("m8_04");
            await c.Delay(1.2);
            await c.Say("m8_05");
            await c.Delay(3);
        });
        c.Unlock("pers_johanna_brief");
        await c.Say("m8_06");
        await c.Delay(1.5);
        c.Notify(Loc.L("Freiwillig: Der Mond Miranda ist landbar. Die Klippe Verona Rupes ist markiert.",
            "Optional: you can land on the moon Miranda. The cliff Verona Rupes is marked."));
    }

    // ---------- m9 ----------

    private static async GameTask Neptune(Ctx c)
    {
        await c.Travel("neptune", null, Loc.L("Das Echo einholen: Kurs auf den Neptun", "Catch up with the echo: course for Neptune"));
        c.Title(Loc.L("Das letzte Echo", "The Last Echo"), Loc.L("Neptun · 30 Astronomische Einheiten", "Neptune · 30 astronomical units"));
        await c.Delay(3);
        await c.Say("m9_01");
        await c.Delay(3);
    }

    private static async GameTask Landing(Ctx c)
    {
        await c.Travel("triton", "triton_feld", Loc.L("Weiter zum Mond Triton", "On to the moon Triton"));
        c.Cue("m9_arrival");
        _ = c.Talk("m9_02");
        await c.Land("triton_feld", text: Loc.L("Am Klareis-Feld landen", "Land at the Clear Ice Field"));
        c.Unlock("ort_klareis");
    }

    private static async GameTask Ice(Ctx c)
    {
        var g = c.G;
        var site = c.Site("triton_feld");
        var ice = site.At("klareis", 20, 40, 0.1);
        site.Api("mood", "calm");
        await c.OnFoot("triton_feld");
        _ = c.Talk("m9_03");
        await c.GoTo("triton_feld", ice, 5, Loc.L("Hinaus auf das klare Eis gehen", "Walk out onto the clear ice"), Loc.L("Klares Eis", "Clear ice"));
        c.Goal(new Goal { Kind = "lampOff" });
        if (c.Eva is { } eva)
        {
            c.Objective(Loc.L("Die Lampe ausmachen", "Turn off the lamp"), Loc.L("L  Helmlampe", "L  helmet lamp"));
            await c.Until(() => !eva.Lamp, 90);
            if (eva.Lamp) eva.Lamp = false;
        }
        c.Objective();
        c.Cue("m9_dark");
        await c.Spoken();
        await c.Delay(2.5);
        await c.Say("m9_04");
        c.Goal(new Goal { Kind = "lookDown" });
        c.Objective(Loc.L("Nach unten sehen", "Look down"));
        await c.Until(() => new DVec3(0, 0, -1).Rotate(g.View.Quat).Dot(g.View.Pos.Normalized()) < -0.5, 60);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        c.Cue("m9_choir");
        await c.Delay(5);
        await c.Say("m9_05");
        c.Unlock("leben_lichtchor");
        await c.Delay(9);

        // The echo arrives: a front of light up to the horizon, all voices.
        await c.ReceiverOn();
        var source = new SoundSource { Pos = () => DVec3.Zero, Voices = 5, Strength = 1, Omni = true };
        c.Source(source);
        c.Cue("m9_echo");
        await c.Cine(() => Horizon(g, ice()), async () =>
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
        }, 0.9, 0.95);
        await c.Say("m9_07");
        await c.Delay(2.5);
    }

    /// <summary>The view rises to the horizon between Neptune and the large colony, otherwise the front would only be seen below the feet.</summary>
    internal static DVec3 Horizon(GameCore g, DVec3? ice)
    {
        var eye = g.View.Pos;
        var up = eye.Normalized();
        var f = (g.World.BodyPos("neptune") - eye).Normalized();
        f = f.AddScaled(up, -f.Dot(up)).Normalized();
        if (ice is { } k)
        {
            var q = k.AddScaled(f, 11) - eye;
            q = q.AddScaled(up, -q.Dot(up));
            if (q.Dot(f) > 3) f = (f + q.Normalized()).Normalized();
        }
        return f.AddScaled(up, -0.12) * 1e4 + eye;
    }

    private static async GameTask Decision(Ctx c)
    {
        var site = c.Site("triton_feld");
        var knocker = site.At("klopfer", 26, 46, 1);
        var name = Loc.L("Klopfer", "Knocker");
        site.Api("mood", "silent");
        await c.OnFoot("triton_feld");
        await c.GoTo("triton_feld", knocker, 6, Loc.L("Zum Klopfer gehen", "Walk to the knocker"), name);
        await c.Say("m9_08");
        await c.Use("triton_feld", "klopfer", knocker, Loc.L("Entscheiden", "Decide"), hold: 0.8, radius: 3.5,
            text: Loc.L("Am Klopfer entscheiden", "Decide at the knocker"), mark: name);
        // A crew decides with its feet instead (Coop/M9.cs).
        c.Goal(new Goal { Kind = "choice" });
        c.S.Choosing = true;
        var pick = "answer";
        try
        {
            if (c.Ui is { } ui)
            {
                var choice = ui.Choice(Loc.L("Der Klopfer ist bereit.", "The knocker is ready."),
                [
                    new ChoiceOption("answer", Loc.L("Antworten", "Answer"), Loc.L("Deinen eigenen Puls ins Eis senden.", "Send your own pulse into the ice.")),
                    new ChoiceOption("listen", Loc.L("Lauschen", "Listen"), Loc.L("Den Klopfer einpacken. Hören, was ohne uns geschieht.", "Pack up the knocker. Hear what happens without us.")),
                ]);
                choice.Finally(() =>
                {
                    if (choice.IsFailed) return;
                    pick = choice.Value;
                    c.S.Choosing = false;
                });
                await c.Until(() => !c.S.Choosing);
            }
        }
        finally
        {
            c.S.Choosing = false;
        }
        var branch = pick == "listen" ? "listen" : "answer";
        c.S.Flags["branch"] = branch;
        if (c.Ui is null) c.G.Events.Emit("choice", new IdEvent(branch));
        c.S.Save("folge");
    }

    private static bool Listened(Ctx c) => c.S.Flags["branch"].Text() == "listen";

    private static async GameTask Consequence(Ctx c)
    {
        var site = c.Site("triton_feld");
        await c.OnFoot("triton_feld");
        if (c.Listener is { On: false } listener) listener.Toggle(true);
        var source = new SoundSource { Pos = () => DVec3.Zero, Voices = 1, Strength = 0, Omni = true };
        c.Source(source);
        c.Goal(new Goal { Kind = "wait" });
        if (!Listened(c))
        {
            _ = c.Eva?.PlayClip("kneel_scan");
            await c.Delay(2.5);
            site.Api("knocker", true);
            source.Strength = 0.8;
            c.Cue("m9_answer");
            await c.Delay(3);
            await c.Say("m9_a1");
            await c.Delay(3);
            await c.Cine(null, async () =>
            {
                site.Api("mood", "answer");
                site.Api("wave");
                source.Voices = 5;
                source.Strength = 1;
                await c.Delay(3);
                await c.Say("m9_a2");
                await c.Delay(16);
            }, fov: 0.96);
        }
        else
        {
            site.Api("packKnocker");
            await c.Delay(1.5);
            await c.Say("m9_b1");
            c.Cue("m9_listen");
            await c.Delay(13);
            site.Api("mood", "calm");
            source.Voices = 5;
            source.Strength = 0.4;
            await c.Delay(2.5);
            await c.Cine(null, async () =>
            {
                await c.Say("m9_b2");
                site.Api("wave");
                source.Strength = 0.8;
                await c.Delay(15);
            }, fov: 0.96);
        }
        c.S.Flags["voices"] = 5;
        Chorus(c, true);
    }

    /// <summary>On the way back across the ice the Listener goes on hearing the chorus.</summary>
    internal static void Chorus(Ctx c, bool on)
    {
        if (c.Listener is { } listener) listener.Ambient = on ? new SoundSource { Pos = () => DVec3.Zero, Voices = 5, Strength = 0.35, Omni = true } : null;
    }

    // ---------- m10 ----------

    private static async GameTask Departure(Ctx c)
    {
        Chorus(c, true);
        await c.Aboard(Loc.L("Zurück an Bord", "Back on board"));
        Chorus(c, false);
        await c.Delay(1);
        await c.Later(Loc.L("Acht Stunden später", "Eight hours later"), 8.4);
        c.Cue("m10_home");
        await c.Say("m10_01");
        await c.Travel("earth", null, Loc.L("Nach Hause: Kurs auf die Erde", "Home: course for Earth"), ["m10_02"], ["m10_03"]);
    }

    private static async GameTask Earth(Ctx c)
    {
        await c.Travel("earth");
        c.Cue("m10_earth");
        c.Title(Loc.L("Heimkehr", "Homecoming"), Loc.L("Erde", "Earth"));
        await c.Spoken();
        await c.Cine(() => c.G.World.Ref.Id == "earth" ? DVec3.Zero : null, async () =>
        {
            await c.Delay(4);
            await c.Say(Listened(c) ? "m10_b" : "m10_a");
            await c.Delay(4);
            await c.Say("m10_04");
            await c.Delay(5);
            await c.Say("m10_05");
            c.Cue("m10_end");
            await c.Delay(3);
            // The wide picture stays until it is black.
            await c.Ext(c.S.Fade(0, 3), 6);
        }, 0.4, 0.9);
        if (c.Ui is { } ui) await c.Ext(ui.Credits(), 400);
        await c.Ext(c.S.Fade(1, 2), 5);
        c.Unlock("wis_danach");
        c.Notify(Loc.L("Freies Erkunden: Alle Welten stehen offen.", "Free exploration: all worlds are open."));
    }
}
