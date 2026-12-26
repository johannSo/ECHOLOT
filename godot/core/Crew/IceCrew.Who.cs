using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

// Who takes what, and what the player reads about it.
public sealed partial class IceCrew
{
    /// <summary>Finished texts of the directions, German and English: they are asked for in every frame.</summary>
    private readonly string?[] _where = new string?[24];
    private (Head Free, string Name, Lang Lang) _skyOf;
    private string? _sky;

    private DVec3 InShip(IcePiece p) => p.Offset.Rotate(g.Ship.Quat.Inverse()).Normalized();

    /// <summary>Surcharge in s on a piece that somebody else is more likely to take.</summary>
    private double Far(IcePiece p, int k)
    {
        double w = 0;
        var d = InShip(p);
        if (Heads.Head is { } head)
        {
            if (!Heads.Sees(g.Ship.Pos + p.Offset, head)) w += 7;
            if (head == Head.Mast ? d.Y < 0.05 : head == Head.Belly ? d.Y > 0.05 : -d.Z > 0.6) w += 2.5;
        }
        else if (d.Z > -0.6)
        {
            w += 6;
        }
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (m.Me || m.Lost || m.Beam != k + 1) continue;
            w += p.Big ? 0.5 : 2;
            break;
        }
        return w;
    }

    /// <summary>Direction as seen from the ship, the same for everybody: so one can call it out to the others.</summary>
    public string Where(IcePiece piece)
    {
        var d = InShip(piece);
        var yaw = Math.Atan2(d.X, -d.Z);
        var off = Math.Abs(yaw);
        var side = off < 0.35 ? 0 : off > 2.7 ? 1 : yaw > 0 ? 2 : 3;
        var height = d.Y > 0.22 ? 1 : d.Y < -0.22 ? 2 : 0;
        return _where[(Loc.En ? 12 : 0) + side * 3 + height] ??= WhereText(side, height);
    }

    private static string WhereText(int side, int height)
    {
        var v = height == 1 ? Loc.L("oben", "high") : height == 2 ? Loc.L("unten", "low") : "";
        var s = side switch
        {
            0 => Loc.L("Voraus", "Ahead"),
            1 => Loc.L("Achtern", "Astern"),
            2 => Loc.L("Steuerbord", "Starboard"),
            _ => Loc.L("Backbord", "Port"),
        };
        return v.Length > 0 ? $"{s}, {v}" : s;
    }

    public Head? Free
    {
        get
        {
            if (Heads.Head is not { } mine || Mate(mine) is null) return null;
            for (var x = Head.Mast; x <= Head.Stern; x++) if (x != mine && !Taken(x)) return x;
            return null;
        }
    }

    private bool Taken(Head head)
    {
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (!m.Me && !m.Lost && CrewTables.HeadOf(m.Station) == head) return true;
        }
        return false;
    }

    /// <summary>Who sits at the same head before me: they stay, the other one changes.</summary>
    private Member? Mate(Head head)
    {
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (!m.Me && !m.Lost && !m.Away && CrewTables.HeadOf(m.Station) == head && m.Slot < Crew.Me) return m;
        }
        return null;
    }

    public string? Sky()
    {
        if (Heads.Head is not { } head) return null;
        if (Free is not { } free)
        {
            return head switch
            {
                Head.Mast => Loc.L("Dein Himmel: alles oben", "Your sky: everything above"),
                Head.Belly => Loc.L("Dein Himmel: alles unten", "Your sky: everything below"),
                _ => Loc.L("Dein Himmel: alles hinten", "Your sky: everything behind"),
            };
        }
        // Asked in every frame: a new text only when something has changed.
        var now = (free, Mate(head)!.Name, Loc.Lang);
        if (_sky is null || now != _skyOf) (_sky, _skyOf) = (FreeText(free, now.Name), now);
        return _sky;
    }

    private static string FreeText(Head free, string n)
    {
        var k = 2 + (int)free;
        return free switch
        {
            Head.Mast => Loc.L($"{n} sitzt schon hier. Oben ist noch frei: {k}", $"{n} is already here. The top is still free: {k}"),
            Head.Belly => Loc.L($"{n} sitzt schon hier. Unten ist noch frei: {k}", $"{n} is already here. The belly is still free: {k}"),
            _ => Loc.L($"{n} sitzt schon hier. Hinten ist noch frei: {k}", $"{n} is already here. The stern is still free: {k}"),
        };
    }

    /// <summary>Line of keys at a head, the sky for it stands below (<see cref="Sky"/>); null = as alone.</summary>
    public string? Hint(IceFight fight)
    {
        if (Crew.Pilot || Heads.Head is null || fight.State != "läuft") return null;
        return g.Input.OnPad ? Loc.L("X  auf das Eis halten", "X  hold on the ice") : Loc.L("R  auf das Eis halten", "R  hold on the ice");
    }
}
