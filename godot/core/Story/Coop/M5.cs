using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/m5.ts: Europa with several players (docs/CREW.md 6.2). Everybody in their own capsule, what one finds counts for all.
/// </summary>
internal static partial class M5
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
    [
        ("anflug", Approach), ("kapsel", Capsule), ("wasser", Water), ("oben", Above),
    ];

    private static async GameTask Approach(CrewCtx c)
    {
        Jobs.Start(c, [.. Belt(c), .. Jobs.Landing(c, "conamara"), .. Jobs.Voyage(c)]);
        // Room for the radiation belt before the ship swings in.
        await c.Travel("europa", "conamara", Loc.L("Kurs auf Europa", "Course for Europa"), depart: ["m4_07"],
            trip: () => Math.Min(60, 3.2 + (c.Crew.Radio.Length("m4_07") + (c.S.Radio.Busy ? 7 : 0) + 1 + 10 + 2) / 0.86));
        c.Title("Nereus", "Europa · Conamara Chaos", 5);
        _ = c.Talk("m5_01");
        await c.Land("conamara", low: "m5_02", text: Loc.L("Im Conamara Chaos landen", "Land in Conamara Chaos"));
        c.Unlock("ort_conamara");
    }

    /// <summary>
    /// Two hours later in the ship. Falk speaks quietly, one of the heads holds the line; up in the sky stands Jupiter.
    /// </summary>
    private static async GameTask Above(CrewCtx c)
    {
        var g = c.G;
        var w = g.World;
        var s = g.Ship;
        var heard = c.S.Radio.Heard;
        var site = c.Site("conamara");
        var later = false;
        site.Api("capsuleGone", false);
        c.Cue("m5_surface");
        if (c.Eva?.Active == true) await c.Delay(3);

        Func<bool> stands = () => s.Landed;
        Func<DVec3?> saturn = () => w.BodyPos("saturn");
        Jobs.Start(c,
        [
            Jobs.HoldLine(c),
            .. Sterne.LookOut(c),
            Jobs.Look(c, "jupiter_nah", () => w.Ref.Id == "europa" ? w.BodyPos("jupiter") : null, Loc.L("Zu Jupiter hinaufsehen", "Look up at Jupiter"), sec: 4, r: 0.25, once: true) with
            {
                When = () => w.Ref.Id == "europa",
                Word = () => Loc.L("Europa dreht ihm immer dieselbe Seite zu. Von hier aus geht er nie unter.", "Europa always turns the same side to it. From here it never sets."),
            },
            Jobs.Look(c, "spalt", site.At("capsule", 55, 25), Loc.L("Zu dem Spalt sehen, durch den wir getaucht sind", "Look at the crack we dived through"), sec: 4, r: 0.16,
                label: Loc.L("Spalt", "Crack")) with
            {
                When = () => later,
                Word = () => Loc.L("Er friert schon wieder zu. In zwei Stunden sind das fast zwanzig Zentimeter.", "It is already freezing over. Nearly twenty centimetres in two hours."),
            },
            Jobs.Look(c, "saturn_hoeren", saturn, Loc.L("Zum Saturn horchen", "Listen towards Saturn"), sec: 6, r: 0.12, label: "Saturn") with
            {
                Bar = Loc.L("Horchen", "Listening"), When = () => heard.Contains("m5_20") && Jobs.Sees(c, saturn()),
                Word = () => Loc.L("Da. Sehr leise, aber derselbe Takt.", "There. Very faint, but the same beat."),
            },
            Jobs.Key(c, "licht", "lights", Loc.L("Scheinwerfer an: Die anderen suchen den Spalt", "Lights on: the others are looking for the crack"),
                Loc.L("L  Scheinwerfer", "L  lights"), ok: () => s.Lights) with
            {
                At = JobAt.Pilot, When = () => later && s.Landed && !s.Lights,
            },
            new Job
            {
                Id = "hoch", At = JobAt.Pilot, Text = Loc.L("Schon einmal abheben und steigen", "Lift off and climb already"), Hint = Loc.L("LEER  steigen", "LEER  climb"),
                Goal = new Goal { Kind = "alt", Min = 4000 }, Bar = Loc.L("Höhe", "Altitude"), When = () => later && heard.Contains("m5_20") && !c.Crew.AnyOut(),
                Step = _ => Math.Min(1, s.Alt / 4000),
            },
            Jobs.Sights(c),
            Jobs.Survey(c),
            Jobs.Fix(c, ["sun", "saturn", "earth", "io", "ganymede", "callisto", "jupiter"]),
            Jobs.Sights(c) with { Id = "ausschau_p", At = JobAt.Pilot, When = stands },
            Jobs.Fix(c, ["saturn", "sun", "earth", "ganymede", "jupiter"]) with { Id = "kurs_p", At = JobAt.Pilot, When = stands },
        ]);

        await c.Aboard();
        await c.Delay(1.5);
        await c.Later(Loc.L("Zwei Stunden später", "Two hours later"), 2);
        later = true;
        await c.Say("m5_19");
        await c.Delay(1.2);
        await c.Say("m5_20");
        c.Unlock("wis_konjunktion");
        c.Notify(Loc.L("Saturn ist freigegeben.", "You are cleared for Saturn."));
    }
}
