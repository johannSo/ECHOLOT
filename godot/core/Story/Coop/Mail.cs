using Echolot.Core.Crew;
using Echolot.Core.Game;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/mail.ts: the mail (CREW.md 6.3). Everybody hears their letter, then everybody decides for themselves
/// what the others hear. Without an answer all hear Johanna's letter and nothing of the others.
/// </summary>
public static class Mail
{
    /// <summary>Whose letter can be passed on; Mika's is heard by all unless Mika keeps it.</summary>
    private static readonly Who[] Givers = [Who.Robin, Who.Kim, Who.Sascha];

    /// <summary>Name of the people in texts.</summary>
    private static string First(Who who) => who switch { Who.Mika => "Mika", Who.Robin => "Robin", Who.Kim => "Kim", _ => "Sascha" };

    /// <summary>The second part of their letter: "m8_r2", "m8_k2", "m8_s2".</summary>
    private static string Letter(Who who) => $"m8_{who.Id()[0]}2";

    /// <summary>(mail in the browser version)</summary>
    public static async GameTask Run(CrewCtx c)
    {
        var crew = c.Crew;
        var cabin = crew.Heads.Cabin;
        Action free = () =>
        {
            crew.Heads.Locked = false;
            crew.Heads.Seat(cabin);
        };
        // To listen all sit in the cabin together, nobody hangs on the picture of a head.
        crew.Heads.Locked = true;
        crew.Heads.Seat(true);
        c.After(free);
        var on = await c.Cast();
        if (CrewTables.Everybody.Count(on) > 1)
        {
            await c.Say("m8_c1");
            await Letters(c);
            await Together(c, on);
        }
        else
        {
            await Letters(c);
            await Johanna(c);
            c.Unlock("pers_johanna_brief");
            await c.Say("m8_06");
            await c.Delay(1.5);
        }
        free();
    }

    private static GameTask Letters(CrewCtx c) => c.Quiet(() => c.Window(
    [
        new Letter(Who.Mika, "m8_04"), new Letter(Who.Robin, "m8_r1", "m8_r2"), new Letter(Who.Kim, "m8_k1", "m8_k2"), new Letter(Who.Sascha, "m8_s1", "m8_s2"),
    ]));

    /// <summary>Johanna's letter for all.</summary>
    private static GameTask Johanna(CrewCtx c) => c.Cine(null, async () =>
    {
        await c.Say("m8_05");
        await c.Delay(3);
    });

    private static async GameTask Together(CrewCtx c, Func<Who, bool> on)
    {
        var crew = c.Crew;
        var who = crew.My.Who;
        var (held, share) = await Choose(c, on);
        if (!held)
        {
            await c.Quiet(() => Johanna(c));
            Lay(crew, "m8_05");
        }
        if (!held || who == Who.Mika) c.Unlock("pers_johanna_brief");
        // At most two after each other; the third stands in the book of the crew.
        foreach (var w in share) Lay(crew, Letter(w));
        await c.Quiet(async () =>
        {
            foreach (var w in share.Take(2))
            {
                await c.Delay(0.8);
                await c.Say(Letter(w));
            }
        });
        foreach (var w in share.Skip(2)) c.Notify(Loc.L($"{First(w)}s Post liegt im Heft der Mannschaft.", $"{First(w)}'s letter is in the crew logbook."));
        if (on(Who.Kim) && (who == Who.Kim || share.Contains(Who.Kim)))
        {
            c.Notify(Loc.L("Gesendet an alle Schürfer: Auftrag beendet.", "Sent to every Prospector: assignment complete."));
        }
        foreach (var w in CrewTables.Everybody)
        {
            if (!on(w) || w == who || !(w == Who.Mika ? held : !share.Contains(w))) continue;
            c.Notify(w == Who.Kim
                ? Loc.L("Kim hat etwas gesendet und sagt nicht, was.", "Kim has sent something and isn't saying what.")
                : Loc.L($"{First(w)} behält es für sich.", $"{First(w)} is keeping it private."));
        }
        await c.Delay(1.5);
    }

    /// <summary>What has been passed on stands in the book of all.</summary>
    private static void Lay(ICrew crew, string id)
    {
        if (!crew.Book.Shared.Contains(id)) crew.Book.Shared.Add(id);
    }

    private static string Hold(Who who) => who switch
    {
        Who.Mika => Loc.L("Halten: nur für mich", "Hold: keep it to myself"),
        Who.Kim => Loc.L("Halten: die anderen mithören lassen", "Hold: let the others listen in"),
        _ => Loc.L("Halten: allen vorspielen", "Hold: play it for everyone"),
    };

    /// <summary>
    /// Hold F: Mika keeps the letter to themselves, the others pass theirs on. At the end the host counts who has done it.
    /// </summary>
    /// <returns>Mika keeps the letter; whose letters all may hear.</returns>
    private static async GameTask<(bool Held, Who[] Share)> Choose(CrewCtx c, Func<Who, bool> on)
    {
        var crew = c.Crew;
        var who = crew.My.Who;
        var key = "post_" + who.Id();
        var interact = c.G.Get<Interact>("interact");
        interact?.Add(new Interactable("post", () => c.G.View.Pos, 1e9, () => Hold(who), () =>
        {
            crew.Sound.Crew("private");
            crew.Claim(key);
            // Whoever has decided sits quietly with the others.
            crew.Quiet = true;
        })
        {
            Anywhere = true, Hold = 1.2, Modes = ["flight", "cruise", "eva"], Enabled = () => !CrewCtx.Has(crew.Claims(key), crew.Me),
        });
        try
        {
            var mika = who == Who.Mika;
            await c.Split("mika_hoert", on(Who.Mika) ? [["m8_06", "m8_c2"]] : [], mika ? ["m8_06", "m8_c2"] : [], on(Who.Mika) ? 3.5 : 12);
            c.S.Radio.Heard.Add("m8_06");
            c.S.Radio.Heard.Add("m8_c2");
            var kept = await c.Decide("behalten", () => [Mask(crew, [Who.Mika])], v => v is [0 or 1]);
            var held = kept.Length > 0 && kept[0] != 0;
            if (mika)
            {
                interact?.Remove("post");
                crew.Quiet = true;
            }
            if (held)
            {
                if (!mika) c.Role(Loc.L("Mika behält den Brief für sich.", "Mika is keeping the letter private."));
                await c.Split("mika_allein", [["m8_05"]], mika ? ["m8_05"] : []);
                c.S.Radio.Heard.Add("m8_05");
                c.Role(null);
            }
            var shared = await c.Decide("geteilt", () => [Mask(crew, Givers)], v => v.Length == 1 && double.IsInteger(v[0]) && v[0] >= 0 && v[0] < 16);
            var mask = shared.Length > 0 ? (int)shared[0] : 0;
            return (held, [.. Givers.Where(w => (mask & (1 << (int)w)) != 0)]);
        }
        finally
        {
            interact?.Remove("post");
            crew.Quiet = false;
        }
    }

    /// <summary>Who of these has held, as bits.</summary>
    private static double Mask(ICrew crew, Who[] list)
    {
        var mask = 0;
        foreach (var w in list)
        {
            foreach (var m in crew.Members) if (m.Who == w && !m.Lost && CrewCtx.Has(crew.Claims("post_" + w.Id()), m.Slot)) mask |= 1 << (int)w;
        }
        return mask;
    }
}
