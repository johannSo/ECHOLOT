using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m7.ts: Titan with several players (CREW.md 6.2).</summary>
internal static partial class M7
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
        [("anflug", Approach), ("ufer", Shore), ("mast", Mast), ("nachricht", Message)];

    private static async GameTask Approach(CrewCtx c)
    {
        var ship = c.G.Ship;
        var own = Jobs.Start(c,
        [
            .. Neben.ListenTo(c, "dritter", "enceladus", new Listening(
                Loc.L("Dem dritten Schlag nachhören, solange er reicht", "Listen after the third beat for as long as it carries"), "Enceladus",
                () => Loc.L("Der dritte Schlag trägt weit hinaus.", "The third beat carries a long way out."), -2, k => 0.6 - 0.35 * k) { Nr = [1], Sec = 9 },
                c.Site("damascus").At("fans", 70, 60, 1.4)),
            .. Neben.Send(c, Loc.L("die Analyse der Eisprobe", "the analysis of the ice sample")), .. Neben.Net(c, 2),
            .. Jobs.Voyage(c, ["saturn", "sun", "titan", "jupiter"]),
        ]);
        await c.Travel("titan", "ligeia", Loc.L("Kurs auf Titan", "Course for Titan"));
        own.Stop();
        c.Title(Loc.L("Elf Stunden", "Eleven Hours"), "Titan · Ligeia Mare");
        _ = c.Talk("m7_01");
        if (c.S.Flags["probe"].Number() is { } ice) _ = c.Bg(Analysed(ice));

        // In the haze the pilot sees nothing: the belly head sees the ground first.
        Jobs.Start(c, [.. Jobs.Landing(c, "ligeia"), Jobs.Survey(c)]);
        _ = c.Until(() =>
        {
            if (c.G.World.Ref.Id != "titan" || ship.Alt >= 160000) return false;
            _ = c.Talk("m7_02");
            return true;
        });
        await c.Land("ligeia", text: Loc.L("Am Ufer des Ligeia Mare landen", "Land on the shore of Ligeia Mare"), stop: c.Crew.AnyOut);
        c.Unlock("ort_ligeia");

        // What has become of the sample they have all fetched together.
        async GameTask Analysed(double full)
        {
            await c.Spoken();
            await c.Delay(1.5);
            c.Notify(full >= 80
                ? Loc.L("Die Eisprobe ist ausgewertet: Salz, Kieselsäure und Phosphat. Alles, was Leben braucht.",
                    "The ice sample is in: salt, silica and phosphate. Everything life needs.")
                : Loc.L("Die Eisprobe reicht für Salz und Wasser. Für mehr war zu wenig im Fänger.",
                    "The ice sample is enough for salt and water. There was too little in the collector for more."));
        }
    }

    private static async GameTask Shore(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var site = c.Site("ligeia");
        var film = site.At("film", 85, 60, 0.3);
        var shore = site.At("shore", 60, 40);
        var dry = new Saturn.DryGround(c);
        var todo = !c.S.Carry.Has("quelle");
        c.Dark(() => dry.Put());
        c.Aside("draussen", crew.AnyOut, rec =>
        {
            _ = c.Talk("m7_03");
            c.Cue("m7_shore");
        });
        // The power source stands outside already, beside the ship.
        Func<DVec3?> box = () =>
        {
            var s = g.Ship;
            if (g.World.Ref.Id != "titan" || g.Terrain is not { } terrain || !s.Landed) return null;
            var p = new DVec3(-7.4, -2.95, 1).Rotate(s.Quat) + s.Pos;
            return p.WithLength(g.World.Ref.R + terrain.HeightAt(p));
        };
        // With three, one goes ahead to look for the dry ground: two of the three places give way. If nobody finds it, LOT shows it to the carrier.
        var look = todo && c.N > 2;
        Func<bool> found = () => c.Due("klopf_1") is not null || crew.Rec("use_quelle_ab") is not null;
        List<(string, Func<CrewCtx, GameTask>)> tasks = [];
        if (todo) tasks.Add(("quelle", Source));
        if (look) tasks.Add(("grund", async t => await TapGround(t, await t.Place("grund", () => dry.Put() ?? box()), shore, found)));
        tasks.Add(("ufer", Walk));
        await c.Par([.. tasks]);

        async GameTask Source(CrewCtx t)
        {
            // The place counts for all: the host looks for it.
            double waited = 0;
            var spot = await t.Place("grund", () => dry.Put() ?? ((waited += c.S.Dt) > 20 ? box() : null));
            var load = new PickUp("quelle", box, Loc.L("Stromquelle aufnehmen", "Pick up the power source"))
            {
                Hold = 0.6, Radius = 2.8, Text = Loc.L("Die Stromquelle für die Langzeitmessung aufnehmen", "Pick up the power source for the long recording"),
                Mark = Loc.L("Stromquelle", "Power source"), Lay = () => c.Prop("quelle", box, new PropPose(2.4)),
            };
            await t.Haul("ligeia", "quelle", load, "use_quelle_ab", async up =>
            {
                if (look && !found())
                {
                    await Ahead(t, up);
                    if (crew.Rec(up) is null) return;
                }
                await t.Use("ligeia", "quelle_ab", spot, Loc.L("Stromquelle abstellen", "Set down the power source"), hold: 0.6, radius: 3, only: up,
                    text: t.Mine(up) ? Loc.L("Die Stromquelle bis kurz vor das Ufer tragen", "Carry the power source to just short of the shore")
                        : Loc.L("Den Träger zum trockenen Grund begleiten", "Walk with the carrier to dry ground"),
                    mark: Loc.L("Trockener Grund", "Dry ground"));
            });
            Stand(c, spot, dry.Best);
        }

        // Towards the shore already, while the others are still looking for dry ground.
        async GameTask Ahead(CrewCtx t, string up)
        {
            double waited = 0;
            var way = new Goal { Kind = "walk", Id = "hin", Pos = shore, R = 12 };
            await t.Track(() => found() || crew.Rec(up) is null || (waited += c.S.Dt) > 45, "ligeia", () => way,
                Txt.Live(() => t.Mine(up) ? Loc.L("Die Stromquelle Richtung Ufer tragen", "Carry the power source towards the shore")
                    : Loc.L("Dem Träger den trockenen Grund suchen", "Find dry ground for the carrier")),
                Txt.Live(() => t.Mine(up) ? Loc.L("Die anderen suchen trockenen Grund", "The others are looking for dry ground") : null),
                new TrackMark(shore, Loc.L("Ufer", "Shore")));
        }

        async GameTask Walk(CrewCtx t)
        {
            await t.Go("go_ufer", "ligeia", shore, 6, Loc.L("Zum Methanufer gehen", "Walk to the methane shore"), Loc.L("Ufer", "Shore"));
            await t.Scan(new ScanTask("filmtreiber", film, 4, 60, Loc.L("Schimmernde Haut", "Shimmering skin"), "leben_filmtreiber")
            {
                Life = true, Text = Loc.L("Die Haut auf dem Methan vermessen", "Scan the skin on the methane"),
            }, place: "ligeia");
            await t.Say("m7_04");
        }
    }

    private static async GameTask Mast(CrewCtx c)
    {
        var g = c.G;
        var site = c.Site("ligeia");
        var film = site.At("film", 85, 60, 0.3);
        var dry = new Saturn.DryGround(c);
        var posts = g.Get<IPosts>("posts");
        c.Dark(() => dry.Best());
        await c.OnFoot("ligeia");
        if (!c.S.Carry.Has("quelle")) Stand(c, await c.Place("grund", dry.Put), dry.Best);
        if (posts?.Has("titan") == false)
        {
            _ = c.Talk("m7_b1");
            await c.PlaceByEar("ligeia", new PostOrder("titan", "titan", "mast", dry.Best, new PostSound(2)),
                Loc.L("Den Mast für die Langzeitmessung aufstellen", "Set up the mast for the long recording"), Loc.L("Mast", "Mast"));
        }
        var survived = (c.S.Flags["storm"] as JsonObject)?["o"].Number() == 1;
        if (posts is not null && !survived && g.Get<IStorm>("storm") is { } storm) await Storm(c, storm, () => posts.At("titan"));
        await c.Spoken();
        await c.Later(Loc.L("Nach einer Nacht an Bord, zweiundzwanzig Stunden später", "After a night on board, twenty-two hours later"), 22);
        if (c.Eva is Eva eva) eva.O2 = 1;
        await c.ReceiverOn();
        site.Api("measure", true);
        if (c.N > 1) await HummingRopes(c, () => posts?.At("titan") ?? dry.Best());
        c.Source(new SoundSource { Pos = film, Voices = 3, Strength = 0.95, Omni = true });
        await c.Quiet(async () =>
        {
            await c.Delay(2);
            await c.Say("m7_05");
            await c.Delay(6);
        });
        site.Api("measure", false);
        c.S.Flags["voices"] = 3;
    }

    private static async GameTask Message(CrewCtx c)
    {
        await c.Delay(4);
        c.Cue("m7_silence");
        await c.Quiet(() => c.Cine(null, async () =>
        {
            await c.Say("m7_06");
            await c.Delay(4.5);
            await c.Say("m7_07");
            await c.Delay(1.5);
        }));
        c.S.Flags["silent"] = 1;
        c.Notify(Loc.L("Uranus ist freigegeben.", "You are cleared for Uranus."));
        // Whoever is sitting already listens for themselves.
        Jobs.Start(c,
        [
            .. Neben.ListenTo(c, "europa", "europa", new Listening(Loc.L("Nach Europa hören", "Listen to Europa"), "Europa",
                () => Loc.L("Nichts. Von Europa kommt kein Ton mehr.", "Nothing. There's no sound from Europa any more."), 1, _ => 0) { Over = true, Sec = 8 }),
            .. Neben.Net(c, 2), .. Sterne.LookOut(c), Jobs.Survey(c), Jobs.Sights(c),
        ]);
        await c.Aboard(most: CrewCtx.Back);
    }

    /// <summary>The power source stands, for all at the same place.</summary>
    private static void Stand(CrewCtx c, Func<DVec3?> at, Func<DVec3?> face)
    {
        // Whoever has only just come back has no ground yet: as soon as it is there.
        if (!Put()) _ = c.Bg(c.Until(Put));

        bool Put()
        {
            if (at() is not { } p) return false;
            if (!c.S.Carry.Has("quelle")) c.S.Carry.Stand("quelle", "quelle", p, face(), "titan");
            return true;
        }
    }
}
