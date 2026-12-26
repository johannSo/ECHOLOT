using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/posts.ts: whether a place another player names can hold a listening post.</summary>
public static class FreePosts
{
    /// <summary>Worlds on which a listening post can stand in free exploration (as in the system "posts").</summary>
    public static readonly IReadOnlyList<string> Worlds =
        ["moon", "mercury", "mars", "io", "europa", "ganymede", "callisto", "enceladus", "titan", "miranda", "triton"];

    /// <summary>Can a post stand there? v: latitude, longitude, heading, height above the terrain. The numbers come from another player.</summary>
    /// <param name="at">True position of which it may be at most r metres away.</param>
    public static bool Good(IReadOnlyList<double> v, string body, DVec3? at = null, double r = double.PositiveInfinity)
    {
        if (v.Count != 4 || Bodies.Find(body) is not { } b) return false;
        for (var i = 0; i < 4; i++) if (!double.IsFinite(v[i])) return false;
        if (Math.Abs(v[0]) > 90 || Math.Abs(v[1]) > 180.000001 || Math.Abs(v[2]) > 7 || Math.Abs(v[3]) > 500) return false;
        return at is not { } p || MathX.LatLonToDir(v[0], v[1]).AngleTo(p) * b.R < r;
    }

    /// <summary>The same around a place on the map.</summary>
    public static bool Good(IReadOnlyList<double> v, Place at, double r) => Good(v, at.Body, MathX.LatLonToDir(at.Lat, at.Lon), r);
}
