using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Story.Coop;

/// <summary>What follows from the decision on Triton. Whoever wanted something else gets a moment of their own in it.</summary>
internal static partial class M9
{
    private static async GameTask Consequence(CrewCtx c)
    {
        var crew = c.Crew;
        var answer = c.S.Flags["branch"].Text() != "listen";
        var hand = crew.Book.Hands.GetValueOrDefault(crew.My.Who);
        await c.OnFoot("triton_feld");
        c.S.Radio.Ready(answer ? ["m9_a1", "m9_a2"] : ["m9_b1", "m9_b2"]);
        if (c.Listener is { On: false } listener) listener.Toggle(true);
        var source = new SoundSource { Pos = () => DVec3.Zero, Voices = 1, Strength = 0, Omni = true };
        c.Source(source);
        c.Goal(new Goal { Kind = "wait" });
        if (answer) await Answer(c, source, hand == "listen");
        else await Listen(c, source, hand == "answer");
        c.S.Flags["voices"] = 5;
        Outer.Chorus(c, true);
    }

    // ---------- Answering ----------

    private static async GameTask Answer(CrewCtx c, SoundSource source, bool other)
    {
        var site = c.Site("triton_feld");
        await LayHands(c, other);
        await c.Delay(1);
        site.Api("knocker", true);
        source.Strength = 0.8;
        c.Cue("m9_answer");
        await c.Delay(3);
        await c.Say("m9_a1");
        await GivePulse(c, source);
        c.Goal(new Goal { Kind = "wait" });
        var end = await c.Stamp("ruhe_bis", 20 + c.S.Radio.Length("m9_a2"));
        await c.Quiet(() => c.Cine(null, async () =>
        {
            site.Api("mood", "answer");
            site.Api("wave");
            source.Voices = 5;
            source.Strength = 1;
            await c.Delay(3);
            await c.Say("m9_a2");
            await c.EndAt(end, 6);
        }, fov: 0.96));
    }

    /// <summary>All at the knocker put their hand on it; whoever wanted to listen goes out onto the clear ice.</summary>
    private static async GameTask LayHands(CrewCtx c, bool other)
    {
        const string key = "hand";
        var crew = c.Crew;
        var interact = c.G.Get<Interact>("interact");
        var knocker = Knocker(c);
        var ice = ClearIce(c);
        var go = other && !Inside(crew.My, knocker, 5);
        var walk = new Goal { Kind = "walk", Id = "hinaus", Pos = ice, R = 3 };
        var put = new Goal { Kind = "use", Id = key, Pos = knocker, R = 3.4, Close = true };
        var still = new Goal { Kind = "wait" };
        double t = 0, first = 0;
        interact?.Add(new Interactable(key, knocker, 3.8, () => Loc.L("Die Hand auf den Klopfer legen", "Put your hand on the knocker"), () =>
        {
            _ = c.Eva?.PlayClip("kneel_scan");
            crew.Claim(key);
        })
        {
            Hold = 0.6, Enabled = () => !go && !Laid(crew.My) && c.Eva?.Locked != true,
        });
        var watch = Jobs.Start(c, Sterne.Missing(c, JobAt.Foot, key));
        try
        {
            Goal? was = null;
            await c.Until(() =>
            {
                if (crew.Rec(key) is not null) return true;
                if (go && !Laid(crew.My) && Inside(crew.My, ice, 4)) crew.Claim(key);
                Count();
                if (crew.Host && (AllLaid() || first > 7 || t > 20)) crew.Settle(key, new Rec(crew.Claims(key) is { Count: > 0 } claims ? claims[0] : crew.Me, []));
                var goal = Laid(crew.My) ? still : go ? walk : put;
                if (goal != was) Show(was = goal);
                return crew.Rec(key) is not null;
            });
        }
        finally
        {
            interact?.Remove(key);
            watch.Stop();
        }
        c.Marker("goal", null);
        c.Objective();
        c.Goal(still);

        bool Laid(Member m) => CrewCtx.Has(crew.Claims(key), m.Slot);

        bool AllLaid()
        {
            foreach (var m in crew.Active) if (!Laid(m)) return false;
            return true;
        }

        // The time runs fully only once all are there, for at most three quarters of a minute. Once the first hand lies there, whoever is still
        // far away is waited for no longer than a quarter of a minute.
        void Count()
        {
            bool here = true, ready = true;
            foreach (var m in crew.Active)
            {
                if (m.Body is null || Inside(m, knocker, 9) || Inside(m, ice, 9)) continue;
                here = false;
                ready &= Laid(m);
            }
            t += c.S.Dt * (here ? 1 : 0.45);
            if (crew.Claims(key).Count > 0) first += c.S.Dt * (ready ? 1 : 0.45);
        }

        void Show(Goal goal)
        {
            c.Goal(goal);
            c.Objective(goal == walk ? Loc.L("Hinaus auf das klare Eis: für alle hinhören", "Out onto the clear ice: listen for everyone")
                : goal == put ? Loc.L("Gemeinsam: die Hand auf den Klopfer legen", "Together: put your hand on the knocker") : null,
                goal == put ? Loc.L("F  halten", "F  hold") : null);
            c.Marker("goal", goal == walk ? ice : goal == put ? knocker : null, goal == walk ? Loc.L("Klares Eis", "Clear ice") : Loc.L("Klopfer", "Knocker"));
        }
    }

    /// <summary>Whoever likes adds their pulse: a beat and a wave for each. Whoever wanted to listen hears the answer first.</summary>
    private static async GameTask GivePulse(CrewCtx c, SoundSource source)
    {
        var crew = c.Crew;
        var interact = c.G.Get<Interact>("interact");
        var site = c.Site("triton_feld");
        var knocker = Knocker(c);
        var at = Inside(crew.My, knocker, 5);
        var others = crew.Active.Any(m => m.Who != Who.Mika && Inside(m, knocker, 5));
        var wide = !at && Inside(crew.My, ClearIce(c), 6);
        var given = false;
        var off = crew.OnEvent((from, kind, _) =>
        {
            if (kind != EventKind.Pulse) return;
            site.Api("wave");
            crew.Sound.Crew("pulse", null, from);
            source.Strength = Math.Min(1, source.Strength + 0.05);
        });
        interact?.Add(new Interactable("puls", knocker, 5, () => Loc.L("Den eigenen Puls dazugeben", "Add your own pulse"), () =>
        {
            given = true;
            _ = c.Eva?.PlayClip("kneel_scan");
            crew.Event(EventKind.Pulse);
        })
        {
            Anywhere = true, Hold = 0.8, Enabled = () => !given && c.Eva?.Locked != true,
        });
        c.Goal(new Goal { Kind = "use", Id = "puls", Pos = knocker, R = 5 });
        try
        {
            var end = await c.Stamp("puls_bis", 14);
            if (at && others) _ = c.S.Radio.Aside(["m9_c3"]);
            else if (wide) _ = c.S.Radio.Aside(["m9_c4"]);
            await c.Until(() => c.Fast || crew.Now() >= end - 3);
            if (wide) source.Voices = 5;
            await c.Until(() => c.Fast || crew.Now() >= end);
        }
        finally
        {
            off();
            interact?.Remove("puls");
        }
    }

    // ---------- Listening ----------

    private static async GameTask Listen(CrewCtx c, SoundSource source, bool other)
    {
        var site = c.Site("triton_feld");
        await c.Each("bein", Loc.L("Den Klopfer zusammenklappen", "Fold up the knocker"), 6, limit: 14, hold: 0.8, modes: ["eva"], pos: Knocker(c), radius: 3.4,
            text: Loc.L("Den Klopfer gemeinsam zusammenklappen", "Fold up the knocker together"));
        site.Api("packKnocker");
        await c.Delay(1.5);
        // Somebody wanted to answer.
        if (c.Crew.Book.Hands.ContainsValue("answer")) await c.Split("aufgehoben", [["m9_c5"]], other ? ["m9_c5"] : []);
        await c.Say("m9_b1");
        var end = await c.Stamp("ruhe_bis", 31.5 + c.S.Radio.Length("m9_b2"));
        await c.Quiet(async () =>
        {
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
                await c.EndAt(end, 6);
            }, fov: 0.96);
        });
    }
}
