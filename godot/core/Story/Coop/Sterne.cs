using Echolot.Core.Crew;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/sterne.ts: what there always is to do when there is nothing else (CREW.md 6.1): finding real stars,
/// looking after the others.
/// </summary>
public static class Sterne
{
    private const double LightYear = 9.4607e15;

    /// <summary>Is the sky above us black enough? Not in dense air.</summary>
    private static bool Black(CrewCtx c) => Jobs.Sky(c, 1);

    /// <summary>Head of a figure: Body.Pos are the feet, and whoever looks for those sees only ice.</summary>
    private static DVec3? Face(Member? m) => m?.Body is { } b ? b.Pos.AddScaled(b.Pos.Normalized(), b.Dive ? 0 : 1.4) : null;

    /// <summary>
    /// Finding one star after the other (stars); everybody begins somewhere else. Always comes last. Once all in the sky
    /// have had their turn it begins anew, otherwise nobody would have anything to look for after an hour.
    /// </summary>
    public static Job Stars(CrewCtx c)
    {
        var g = c.G;
        var w = g.World;
        var met = c.S.JobMemory;
        int i = -1, said = -1;
        // On a cruise only now and then: there is better to do, and the stars shall last the whole evening.
        double p = 0, quiet = -99;
        Func<DVec3?> pos = () => i < 0 ? null : At(i);
        return new Job
        {
            // Nothing at first: looking out, listening.
            Id = "stern", Last = true, Lull = 5, Again = 7,
            Text = Txt.Live(() => i < 0 ? null : Loc.L($"Einen Stern suchen: {Star.All[i].Name}", $"Find a star: {Star.All[i].Name}")),
            Hint = Txt.Live(() => g.Ship.Landed && c.Crew.AnyOut() && c.AsksHow is { Length: > 0 } how
                ? Loc.L("MAUS  umsehen", "MOUSE  look around") + "   ·   " + how
                : Loc.L("MAUS  umsehen   ·   Mausrad  näher", "MOUSE  look around   ·   Mouse wheel  closer")),
            Goal = new Goal { Kind = "aim", Id = "stern", Pos = pos, R = 0.08 },
            Bar = Loc.L("In der Mitte halten", "Keep it centred"),
            Mark = new JobMark(pos, Loc.L("Stern", "Star")),
            Gate = () => (g.Mode != "cruise" || g.Time - quiet > 20) && Black(c) && ((i >= 0 && Jobs.Sees(c, At(i))) || (i = Open()) >= 0),
            OnBegin = () => p = 0,
            Step = dt => p = Jobs.Fill(p, Jobs.Off(c, pos()) < 0.08, dt, 2),
            OnDone = () =>
            {
                if (i >= 0) met.Stars[i] = met.Stars.GetValueOrDefault(i) + 1;
                said = met.LastStar = i;
                i = -1;
                quiet = g.Time;
            },
            Word = () =>
            {
                var j = said;
                said = -1;
                if (j < 0) return null;
                var star = Star.All[j];
                return met.Stars.GetValueOrDefault(j) < 2 ? star.Word : Loc.L(
                    $"{star.Name}, noch einmal gefunden. Er steht, wo er immer steht. Nur wir sind woanders.",
                    $"{star.Name}, found again. It is where it always is. We are the ones who moved.");
            },
        };

        DVec3 At(int k) => Star.All[k].Dir.Rotate(w.InertialToRef) * (Star.All[k].Ly * LightYear);

        int Open()
        {
            var n = Star.All.Count;
            var from = c.Job * 5 % n;
            int best = -1, few = int.MaxValue;
            for (var k = 0; k < n; k++)
            {
                var j = (from + k) % n;
                var m = met.Stars.GetValueOrDefault(j);
                if (m >= few || j == met.LastStar || !Jobs.Sees(c, At(j))) continue;
                best = j;
                few = m;
            }
            return best;
        }
    }

    /// <summary>
    /// A point ahead (voraus), so far below the horizon (tangent): there one looks when one looks "down" or "to the
    /// horizon". No head likes to turn straight down.
    /// </summary>
    public static Func<DVec3?> Ahead(CrewCtx c, double down)
    {
        var s = c.G.Ship;
        return () =>
        {
            var up = s.Pos.Normalized();
            var ahead = new DVec3(0, 0, -1).Rotate(s.Quat);
            ahead = ahead.AddScaled(up, -ahead.Dot(up)).Normalized();
            return ahead.AddScaled(up, -down) * 3000 + s.Pos;
        };
    }

    /// <summary>Whoever is on board while others are still outside (umsehen): looking after them and knowing how far they still have to go.</summary>
    public static IEnumerable<Job> LookOut(CrewCtx c)
    {
        var g = c.G;
        var n = Math.Max(0, c.Job - 1);
        return [Make(JobAt.Head, "umsehen_head"), Make(JobAt.Pilot, "umsehen_pilot")];

        bool Outside(Member m) => !m.Me && !m.Lost && !m.Away && m.Body is { Dive: false };

        Job Make(JobAt at, string id)
        {
            Member? who = null;
            double p = 0;
            Func<DVec3?> pos = () => Face(who);
            return new Job
            {
                Id = id, At = at, Again = 14,
                Text = Txt.Live(() => who is null ? null : Loc.L($"Nach {who.Name} sehen", $"Look out for {who.Name}")),
                Hint = Txt.Live(() => Loc.L("MAUS  umsehen", "MOUSE  look around") + (c.AsksHow is { Length: > 0 } how ? "   ·   " + how : "")),
                Goal = new Goal { Kind = "aim", Id = "umsehen", Pos = pos, R = 0.12 },
                Bar = Loc.L("Im Blick behalten", "Keep in view"),
                Mark = new JobMark(pos, Loc.L("Noch draußen", "Still outside")),
                Gate = () =>
                {
                    if (!g.Ship.Landed || g.Mode != "flight") return false;
                    if (who?.Body is not null && Contains(c.Crew.Active, who) && Outside(who) && Jobs.Sees(c, pos())) return true;
                    who = Pick(c, n, m => Outside(m) && Jobs.Sees(c, m.Body!.Pos));
                    return who is not null;
                },
                OnBegin = () => p = 0,
                Step = dt => p = Jobs.Fill(p, Jobs.Off(c, pos()) < 0.12, dt, 3),
                OnDone = () => n++,
                Word = () =>
                {
                    var m = who;
                    who = null;
                    return m?.Body is { } body ? StillAway(m, body.Pos.DistanceTo(g.Ship.Pos)) : null;
                },
            };
        }
    }

    /// <summary>On the way side by side, on foot or in the capsules (neighbour): looking once after the nearest one.</summary>
    /// <param name="at">Foot or Dive.</param>
    /// <param name="nr">For which ranks.</param>
    /// <param name="word">Name and distance in m.</param>
    public static Job Neighbour(CrewCtx c, JobAt at, IReadOnlyList<int> nr, Func<bool> when, Func<string, double, string> word, string id = "nachbar")
    {
        Member? who = null;
        double p = 0;
        Func<DVec3?> pos = () => Face(who);
        return new Job
        {
            Id = id, At = at, Nr = nr, Over = true, When = when,
            Text = Txt.Live(() => who is null ? null : Loc.L($"Nach {who.Name} sehen", $"Look over at {who.Name}")),
            Hint = Loc.L("MAUS  umsehen", "MOUSE  look around"),
            Goal = new Goal { Kind = "aim", Id = id, Pos = pos, R = 0.2 },
            Bar = Loc.L("Im Blick behalten", "Keep in view"),
            Gate = () =>
            {
                if (who is not null && Beside(who, at)) return true;
                who = null;
                var least = 150.0;
                foreach (var m in c.Crew.Active)
                {
                    if (!Beside(m, at) || Way(c, at, m) is var d && (d <= 1.5 || d >= least)) continue;
                    least = d;
                    who = m;
                }
                return who is not null;
            },
            Step = dt => p = Jobs.Fill(p, Jobs.Off(c, pos()) < 0.2, dt, 2.5),
            Word = () => who?.Body is null ? null : word(who.Name, Way(c, at, who)),
        };
    }

    /// <summary>All together, one is still missing (fehlt): whoever has done their part looks after them.</summary>
    public static Job Missing(CrewCtx c, JobAt at, string key)
    {
        var crew = c.Crew;
        Member? who = null;
        double p = 0;
        var n = 0;
        Func<DVec3?> pos = () => Face(who);
        // Nobody has to look for somebody who stands right beside them.
        Func<Member, bool> away = m => Beside(m, at) && !CrewCtx.Has(crew.Claims(key), m.Slot) && Way(c, at, m) > (at == JobAt.Foot ? 8 : 0);
        return new Job
        {
            Id = "fehlt_" + key, At = at, Again = 8,
            Text = Txt.Live(() => who is null ? null : Loc.L($"Nach {who.Name} sehen", $"Look out for {who.Name}")),
            Hint = Loc.L("MAUS  umsehen", "MOUSE  look around"),
            Goal = new Goal { Kind = "aim", Id = "fehlt", Pos = pos, R = 0.2 },
            Bar = Loc.L("Im Blick behalten", "Keep in view"),
            Mark = new JobMark(pos, Loc.L("Fehlt noch", "Still missing")),
            Gate = () =>
            {
                if (crew.Rec(key) is not null || !CrewCtx.Has(crew.Claims(key), crew.Me)) return false;
                if (who is not null && away(who)) return true;
                who = Pick(c, n, away);
                return who is not null;
            },
            OnBegin = () => p = 0,
            Step = dt => p = Jobs.Fill(p, Jobs.Off(c, pos()) < 0.2, dt, 3),
            OnDone = () => n++,
            Word = () =>
            {
                var m = who;
                who = null;
                return m?.Body is null ? null : StillAway(m, Way(c, at, m));
            },
        };
    }

    /// <summary>In haze and clouds there are no stars (tiefe): then a head tells the pilot how far it is to the ground. Comes last, like the stars.</summary>
    public static Job Depth(CrewCtx c)
    {
        var g = c.G;
        var s = g.Ship;
        var pos = Ahead(c, 1.1);
        double p = 0;
        return new Job
        {
            Id = "tiefe", Last = true, Again = 12,
            Text = Loc.L("Nach unten sehen: Wie weit ist es bis zum Boden?", "Look down: how far is it to the ground?"),
            Hint = Loc.L("MAUS  umsehen", "MOUSE  look around"),
            Goal = new Goal { Kind = "aim", Id = "tiefe", Pos = pos, R = 0.2 },
            Bar = Loc.L("Lot", "Sounding"),
            Gate = () => g.Mode == "flight" && !s.Landed && g.Terrain is not null && s.RadarAlt > 200 && !Black(c) && Jobs.Sees(c, pos()),
            OnBegin = () => p = 0,
            Step = dt => p = Jobs.Fill(p, Jobs.Off(c, pos()) < 0.2, dt, 3),
            Word = () => s.Landed ? null : Loc.L(
                $"Bis zum Boden: {MathX.FormatDistance(s.RadarAlt)}.", $"Down to the ground: {MathX.FormatDistance(s.RadarAlt)}."),
        };
    }

    private static string StillAway(Member m, double d) =>
        Loc.L($"{m.Name} ist noch {MathX.FormatDistance(d)} entfernt.", $"{m.Name} is still {MathX.FormatDistance(d)} away.");

    /// <summary>Somebody else, on foot or in a capsule like me.</summary>
    private static bool Beside(Member m, JobAt at) => !m.Me && !m.Lost && m.Body is { } body && body.Dive == (at == JobAt.Dive);

    /// <summary>Distance from me to them, m.</summary>
    private static double Way(CrewCtx c, JobAt at, Member m)
    {
        var to = m.Body!.Pos;
        return to.DistanceTo((at == JobAt.Dive ? c.Dive?.Pos : c.Eva?.Pos) ?? to);
    }

    /// <summary>The n-th of the active players that fit, counting on from the beginning; null = none.</summary>
    private static Member? Pick(CrewCtx c, int n, Func<Member, bool> fits)
    {
        var on = c.Crew.Active;
        var count = 0;
        foreach (var m in on) if (fits(m)) count++;
        if (count == 0) return null;
        n %= count;
        foreach (var m in on) if (fits(m) && n-- == 0) return m;
        return null;
    }

    private static bool Contains(IReadOnlyList<Member> list, Member m)
    {
        for (var i = 0; i < list.Count; i++) if (list[i] == m) return true;
        return false;
    }
}
