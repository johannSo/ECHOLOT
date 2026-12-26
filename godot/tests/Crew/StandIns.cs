using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;
using Echolot.Core.Story.Missions;

namespace Echolot.Tests.Crew;

/// <summary>
/// Stages for the rounds about fights and repairs, for as long as <see cref="CrewStages.All"/> does not have them: the real one always
/// goes first. The fight and the post follow src/story/crew/m3.ts; on the way to Jupiter only what a repair needs happens.
/// </summary>
internal static class StandIns
{
    public static Func<CrewCtx, GameTask>? Of(string stage) => stage switch
    {
        "m3/schuerfer" => Prospector,
        "m3/posten" => Post,
        "m4/anflug" => ToJupiter,
        "m4/wolken" => Clouds,
        "m4/schweber" => c => c.Delay(1),
        "m5/anflug" => c => c.Delay(90),
        _ => null,
    };

    private static async GameTask Prospector(CrewCtx c)
    {
        var (stand, best) = InnerSystem.Mars(c);
        var m = Schuerfer.Order(c.G, "mars", stand, need: Scales.Of(c.N).Mars);
        c.Dark(() => best());
        if (m is null) return;
        c.On<IdEvent>("say:end", p =>
        {
            if (p.Id == "m3_f1") c.Unlock("tech_schuerfer");
        });
        if (!m.Off) await Fight(c, m);
        if (!m.Battery) return;
        if (!c.S.Radio.Heard.Contains("m3_f3"))
        {
            _ = c.Talk("m3_f3");
            if ((await c.Cast())(Who.Kim)) _ = c.Talk("m3_k");
        }
        // It sits at the back of the hull.
        await c.Use("candor", "batterie", () => m.Placed ? m.Pos.AddScaled(m.Nrm, 0.6).AddScaled(m.Fwd, -0.8) : null, "Batterie entnehmen",
            hold: 1.2, radius: 2.4, text: "Die Batterie des Schürfers entnehmen", mark: "Batterie", clip: "interact");
        m.Battery = false;
        if (c.Mine("use_batterie")) c.S.Carry.Take("batterie");
    }

    private static async GameTask Fight(CrewCtx c, IMachine m)
    {
        await c.OnFoot("candor");
        if (!c.S.Radio.Heard.Contains("m3_f1"))
        {
            await c.Once("steht", () => m.Placed, timeout: 5);
            await c.Delay(1.4);
            if (!c.Fast) c.G.Get<ISound>("sound")?.Knocks(m.Pos);
            await c.Delay(1.6);
            Func<DVec3?> there = () => m.Placed ? m.Pos : null;
            if (c.Out)
            {
                c.Goal(new Goal { Kind = "walk", Id = m.Id, Pos = there, R = 9 });
                c.Objective("Dem Klopfen nachgehen");
                c.Marker("goal", there, "Klopfen");
            }
            await c.Say("m3_f1");
            c.Marker("goal", null);
            _ = c.Talk("m3_f2");
        }
        if (c.N > 1) c.Role("Er geht auf das lauteste Geräusch los.", "Einer hüpft, einer zielt auf den Trichter");
        await c.Fight("candor", m);
        c.Role(null);
        c.Unlock("tech_schuerfer");
        await c.Delay(0.8);
    }

    private static async GameTask Post(CrewCtx c)
    {
        var (stand, best) = InnerSystem.Mars(c);
        Schuerfer.Order(c.G, "mars", stand, need: Scales.Of(c.N).Mars);
        c.Dark(() => best());
        await c.Bear("candor", "batterie", "traeger", "post_mars", async carrier => await c.PlaceByEar("candor",
            new PostOrder("mars", "mars", "posten", best, new PostSound(1)), "Den Horchposten aufstellen", "Klarer Empfang", carrier: carrier));
        c.Unlock("tech_horchposten");
        _ = c.Talk("m3_b1");
    }

    private static async GameTask ToJupiter(CrewCtx c)
    {
        Jobs.Start(c, [Jobs.Show(c, "jupiter"), .. Jobs.Voyage(c)]);
        await c.Travel("jupiter", null, "Kurs auf Jupiter", depart: ["m3_06", "m3_08"], find: FindId.FindJupiter);
        await c.Delay(2);
        await c.Say("m4_01");
        await c.Delay(5);
        await c.Say("m4_02");
        c.Unlock("wis_magnetschweif");
    }

    /// <summary>High above the clouds, long enough for a crash and a hard landing.</summary>
    private static async GameTask Clouds(CrewCtx c)
    {
        await c.Travel("jupiter");
        await c.Delay(75);
    }
}
