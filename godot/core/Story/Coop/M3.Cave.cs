using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Story.Coop;

// The overhang: whoever does not measure lights the wall from the side or takes one of the other spots.
internal static partial class M3
{
    /// <summary>Point at the wall: so far to the side, so far in front of it (m); the wall stands across the way from the overhang.</summary>
    private static Func<DVec3?> Wall(CrewCtx c, Func<DVec3?> film, double along, double outwards)
    {
        var from = c.Site("candor").At("overhang", -70, 60);
        return () =>
        {
            if (film() is not { } f || from() is not { } o) return null;
            var up = f.Normalized();
            var d = o - f;
            d = d.AddScaled(up, -d.Dot(up)).Normalized();
            return f.AddScaled(d, outwards).AddScaled(d.Cross(up), along);
        };
    }

    /// <summary>Distance of the own figure to a place; infinite while one of the two is not there.</summary>
    private static double FromMe(CrewCtx c, Func<DVec3?> pos) => c.Eva is { } eva && pos() is { } p ? p.DistanceTo(eva.Pos) : double.PositiveInfinity;

    private static async GameTask Cave(CrewCtx c)
    {
        var site = c.Site("candor");
        var film = site.At("biofilm", -85, 70, 1.5);
        var overhang = site.At("overhang", -70, 60);
        var (stand, best) = InnerSystem.Mars(c);
        Machine(c, stand);
        c.Dark(() => best());
        Jobs.Start(c, [.. OnTheWay(c, overhang)]);
        await c.OnFoot("candor");
        _ = c.Talk("m3_03");
        c.Cue("m3_cave");
        await c.Go("go_ueberhang", "candor", overhang, 8, Loc.L("Zum Überhang im Schatten gehen", "Walk to the overhang in the shadow"), Loc.L("Überhang", "Overhang"));

        // One lamp is enough.
        if (c.Out && c.Eva?.Lamp != true)
        {
            c.Objective(Loc.L("Lampe einschalten", "Switch on the lamp"), Loc.L("L  Helmlampe", "L  helmet lamp"));
            c.Goal(new Goal { Kind = "lampOff", Min = 1 });
        }
        await c.Once("lampe", () => c.Out && c.Eva?.Lamp == true, timeout: 40);
        c.Objective();
        await c.Go("go_film", "candor", film, 5, Loc.L("Die Wand im Lampenlicht ansehen", "Look at the wall by lamplight"), Loc.L("Dunkle Schicht", "Dark layer"));

        // All three spots together give a picture.
        var have = new HashSet<string>();
        Jobs.Start(c, [.. AtTheWall(c, film, Found)]);
        await c.Gather("beisammen", film);
        site.Api("react");
        c.Cue("life_mars");
        await c.Say("m3_04");
        await c.Scan(new ScanTask("rostschleier", film, 1.6, 9, Loc.L("Belag an der Wand", "Coating on the wall"), "leben_rostschleier")
        {
            Life = true, Text = Loc.L("Den Belag vermessen", "Scan the coating"),
        }, place: "candor");
        Found("mitte");
        await c.Say("m3_05");
        c.Unlock("wis_perchlorat");

        void Found(string spot)
        {
            have.Add(spot);
            if (have.Count == 3) c.Notify(Loc.L("Drei Stellen, dreimal derselbe Belag. Er bedeckt die ganze Wand.", "Three spots, the same coating three times. It covers the whole wall."));
        }
    }

    /// <summary>The way to the overhang: everybody looks at something else.</summary>
    private static IEnumerable<Job> OnTheWay(CrewCtx c, Func<DVec3?> overhang)
    {
        var g = c.G;
        var s = g.Ship;
        Func<DVec3?> sun = () => g.World.BodyPos("sun");
        return
        [
            Jobs.Look(c, "sonne_mars", sun, Loc.L("Zur Sonne sehen", "Look at the Sun"), sec: 2.5, r: 0.2) with
            {
                At = JobAt.Foot, Nr = [0, 3], Over = true, When = () => Walks() && !Jobs.Hidden(c, sun()),
                Word = () => Loc.L("Sie ist nur zwei Drittel so breit wie zu Hause. Und wenn sie untergeht, wird der Himmel um sie herum blau.",
                    "It is only two thirds as wide as at home. And when it sets, the sky around it turns blue."),
            },
            Jobs.Look(c, "schiff_mars", () => s.Landed ? s.Pos : null, Loc.L("Zur Kormoran zurücksehen", "Look back at the Kormoran"), sec: 2, r: 0.25) with
            {
                At = JobAt.Foot, Nr = [1], Over = true, When = () => Walks() && FromMe(c, () => s.Pos) > 22,
                Word = () => Loc.L("Deine Spur führt von ihr bis hierher. Der Wind braucht Monate, um sie zuzudecken.",
                    "Your tracks lead from her to here. The wind will need months to cover them."),
            },
            Sterne.Neighbour(c, JobAt.Foot, [2], Walks,
                (name, m) => Loc.L($"{name} ist {MathX.Round(m)} Meter neben dir und kommt gut voran.", $"{name} is {MathX.Round(m)} metres from you and getting along fine.")),
        ];

        bool Walks() => c.Eva is not null && c.Out && c.Crew.Rec("go_ueberhang") is null && FromMe(c, overhang) > 22;
    }

    private static IEnumerable<Job> AtTheWall(CrewCtx c, Func<DVec3?> film, Action<string> found)
    {
        var crew = c.Crew;
        Func<DVec3?> side = Wall(c, film, 3.4, 1.6), left = Wall(c, film, -1.9, 0), right = Wall(c, film, 1.9, 0);
        var told = new HashSet<string>();
        foreach (var spot in new[] { "links", "rechts" }) c.Aside("fleck_" + spot, () => told.Contains(spot), _ => found(spot));
        double lit = 0;
        // Once is enough: whoever comes there later does something new.
        c.Aside("streif", () => lit >= 1, _ => lit = 1);
        return
        [
            Jobs.Key(c, "lampe_an", "lights", Loc.L("Lampe einschalten", "Switch on the lamp"), Loc.L("L  Helmlampe", "L  helmet lamp"), ok: () => c.Eva?.Lamp == true) with
            {
                At = JobAt.Foot, Nr = [1], Over = true, Again = 0, When = () => Flank() && c.Eva?.Lamp != true && lit < 1,
            },
            new Job
            {
                Id = "streiflicht", At = JobAt.Foot, Nr = [1], Over = true, Text = Loc.L("Von der Seite leuchten", "Light it from the side"),
                Goal = new Goal { Kind = "walk", Id = "streiflicht", Pos = side, R = 1.6, Close = true },
                Mark = new JobMark(side, Loc.L("Hier stehen", "Stand here")), Bar = Loc.L("Streiflicht", "Side light"),
                When = () => Flank() && c.Eva?.Lamp == true && lit < 1,
                Step = dt => lit = Math.Min(1, lit + (FromMe(c, side) < 2.4 && c.Eva?.Lamp == true ? dt : 0) / 4),
                Word = () => Loc.L("Von der Seite sieht man die Schichten. Und dass sie dem Licht ausweichen.", "From the side you can see the layers. And that they shy away from the light."),
            },
            Spot("links", left, 2),
            Spot("rechts", right, 3),
        ];

        bool Flank() => FromMe(c, side) < 40;

        Job Spot(string id, Func<DVec3?> pos, int nr) =>
            Jobs.Key(c, id, "scan", Loc.L("Eine zweite Stelle an der Wand vermessen", "Scan another spot on the wall"), Loc.L("R  halten", "R  hold"), held: 2.4, pos: pos, r: 0.16) with
            {
                At = JobAt.Foot, Nr = [nr], Over = true, When = () => !told.Contains(id) && crew.Rec("fleck_" + id) is null && FromMe(c, pos) < 14,
                Mark = new JobMark(pos, Loc.L("Noch eine Stelle", "Another spot"), "life"), Done = () => told.Add(id),
            };
    }
}
