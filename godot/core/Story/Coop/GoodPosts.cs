using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/posts.ts: places of listening posts that come from another player.</summary>
public static class GoodPosts
{
    /// <summary>Worlds on which a listening post can stand in free exploration.</summary>
    public static readonly IReadOnlyList<string> Worlds =
        ["moon", "mercury", "mars", "io", "europa", "ganymede", "callisto", "enceladus", "titan", "miranda", "triton"];

    /// <summary>Can a post stand there? Latitude, longitude, course, height above the terrain.</summary>
    public static bool Ok(IReadOnlyList<double> v, string body)
    {
        if (v.Count != 4 || Bodies.Find(body) is null) return false;
        for (var i = 0; i < 4; i++) if (!double.IsFinite(v[i])) return false;
        return Math.Abs(v[0]) <= 90 && Math.Abs(v[1]) <= 180.000001 && Math.Abs(v[2]) <= 7 && Math.Abs(v[3]) <= 500;
    }

    /// <summary>The same, and less than r metres away from a place (from the middle of the body; any length).</summary>
    public static bool Ok(IReadOnlyList<double> v, string body, DVec3 at, double r) =>
        Ok(v, body) && MathX.LatLonToDir(v[0], v[1]).AngleTo(at.Normalized()) * Bodies.Get(body).R < r;

    /// <summary>The same, and less than r metres away from a place in degrees.</summary>
    public static bool Ok(IReadOnlyList<double> v, string body, double lat, double lon, double r) => Ok(v, body, MathX.LatLonToDir(lat, lon), r);
}
