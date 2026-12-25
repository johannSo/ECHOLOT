using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// The part of src/game/posts.ts that judges the ground: obstacles of the places nearby, height, slope and evenness under
/// the feet, and whether something stands there.
/// </summary>
internal sealed class PostGround(GameCore g, Posts posts)
{
    private static readonly double[] Cos = [.. Enumerable.Range(0, 6).Select(i => Math.Cos(i * Math.PI / 3))];
    private static readonly double[] Sin = [.. Enumerable.Range(0, 6).Select(i => Math.Sin(i * Math.PI / 3))];

    private readonly List<Collider> _near = [];
    private readonly double[] _heights = new double[6];

    /// <summary>Colliders of the own posts: those count by their distance.</summary>
    public readonly HashSet<Collider> Mine = [];
    /// <summary>Result of the last <see cref="Check"/>: 0 level … 1 limit.</summary>
    public double Bad { get; private set; }
    /// <summary>Result of the last <see cref="Check"/>: normal of the circle of feet.</summary>
    public DVec3 Normal { get; private set; } = DVec3.UnitY;
    public bool Crowded => _near.Count > 0;

    private ITerrain Terrain => g.Ground!;

    /// <summary>Obstacles of the places within r around c.</summary>
    public void Gather(in DVec3 c, double r)
    {
        _near.Clear();
        if (g.Get<Eva>("eva") is not { } eva) return;
        foreach (var k in eva.Colliders)
        {
            if (!Mine.Contains(k) && k.Center.DistanceTo(c) < k.Radius + r) _near.Add(k);
        }
    }

    public void Clear() => _near.Clear();

    /// <summary>Height of the ground above the reference radius: terrain or, from "top" downwards, a mesh above it.</summary>
    public double Floor(in DVec3 p, double top)
    {
        var h = Terrain.HeightAt(p);
        if (_near.Count == 0) return h;
        var l = p.Length;
        var from = p * ((g.World.Ref.R + top) / l);
        var down = p * (-1 / l);
        var y = h;
        foreach (var c in _near) if (c.RaycastFirst(from, down, top - h + 1, out var hit)) y = Math.Max(y, top - hit.Distance);
        return y;
    }

    /// <summary>
    /// Is the ground around p good? Sets <see cref="Normal"/> and <see cref="Bad"/>; p is put on the ground. Returns the
    /// reason why not, or null.
    /// </summary>
    public string? Check(ref DVec3 p, string kind, double top)
    {
        var r = g.World.Ref.R;
        var size = PostRules.Size(kind);
        var up = p.Normalized();
        var (east, north) = MathX.EastNorth(up);
        var middle = Floor(p, top);
        p = up * (r + middle);
        double gx = 0, gy = 0, sum = 0, low = middle;
        for (var i = 0; i < 6; i++)
        {
            var h = _heights[i] = Floor(p.AddScaled(east, Cos[i] * size.Foot).AddScaled(north, Sin[i] * size.Foot), top);
            gx += h * Cos[i];
            gy += h * Sin[i];
            sum += h;
            low = Math.Min(low, h);
        }
        gx /= 3 * size.Foot;
        gy /= 3 * size.Foot;
        var mean = sum / 6;
        var rough = Math.Abs(middle - mean) * 0.8;
        for (var i = 0; i < 6; i++) rough = Math.Max(rough, Math.Abs(_heights[i] - mean - (gx * Cos[i] + gy * Sin[i]) * size.Foot));
        var slope = MathX.Hypot(gx, gy);
        Bad = Math.Max(slope / size.Slope, rough / PostRules.Rough);
        Normal = up.AddScaled(east, -gx).AddScaled(north, -gy).Normalized();
        p = up * (r + mean * 0.7 + Math.Min(middle, mean) * 0.3);
        if (Terrain.SeaLevel is { } sea && low < sea + 0.35)
        {
            Bad = 9;
            return Loc.L("Im Methan", "In methane");
        }
        if (slope > size.Slope) return Loc.L("Zu steil", "Too steep");
        return rough > PostRules.Rough ? Loc.L("Zu uneben", "Too uneven") : null;
    }

    public string? KeepOff(in DVec3 p) =>
        g.Ship.Landed && PostRules.Flat(p, g.Ship.Pos) < PostRules.Ship ? Loc.L("Zu nah am Schiff", "Too close to the ship") : null;

    /// <summary>Does something stand there? id: the post it is about, null = none.</summary>
    public string? Blocked(in DVec3 p, string kind, string? id, bool rocks = true)
    {
        var size = PostRules.Size(kind);
        var up = p.Normalized();
        var way = Loc.L("Im Weg", "Blocked");
        foreach (var c in _near)
        {
            var r = (size.Radius + 0.12) / c.Scale;
            for (var y = size.Radius + 0.35; y < size.High; y += 0.75)
            {
                if (c.Mesh.ClosestPoint(c.PointToLocal(p.AddScaled(up, y)), r, out var hit) && hit.Distance < r) return way;
            }
        }
        if (_near.Count > 0 && Hit(p.AddScaled(up, 0.5), up, 60)) return Loc.L("Kein Himmel", "No open sky");
        if (posts.AnyWithin(p, 3, id)) return way;
        if (g.Get<IMachines>("machines")?.Active is { } machine && PostRules.Flat(machine.Pos, p) < 2.5) return way;
        if (!rocks || g.Get<IRocks>("rocks")?.Nearest(p, size.Foot) is not { } stones) return null;
        for (var i = 0; i < stones.Count; i++) if (stones[i].Top > 0.3) return way;
        return null;
    }

    /// <summary>Does a ray (true coordinates) meet an obstacle?</summary>
    public bool Hit(in DVec3 from, in DVec3 direction, double far)
    {
        foreach (var c in _near) if (c.RaycastFirst(from, direction, far, out _)) return true;
        return false;
    }

    /// <summary>Is p, whose ground is at this height, in methane or within 13 m of it?</summary>
    public bool Wet(in DVec3 p, double height, in DVec3 east, in DVec3 north, double sea)
    {
        if (height < sea + 0.6) return true;
        for (var j = 0; j < 6; j++) if (Terrain.HeightAt(p.AddScaled(east, Cos[j] * 13).AddScaled(north, Sin[j] * 13)) < sea + 0.1) return true;
        return false;
    }
}
