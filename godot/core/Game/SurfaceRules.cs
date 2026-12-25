using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// The decisions of surfaceLogic, loadSurface and focusGround in src/core/game.ts, and the tone near the ground from
/// src/render/rocks.ts. Render/Surface carries them out.
/// </summary>
public sealed class SurfaceRules
{
    /// <summary>Terrain is loaded and shown below this distance from the centre, in radii.</summary>
    public const double Reach = 9;

    private string _failedId = "";
    private int _failures, _waited;
    private double _nextTry;

    /// <summary>Does the terrain of the reference body have to be loaded? During a cruise already from half way on.</summary>
    public static bool IsNeeded(GameCore g)
    {
        var body = g.World.Ref;
        return body.Landable && (IsNear(g) || g.Mode == "cruise" && g.Get<Cruise>("cruise")?.Target?.Body == body.Id);
    }

    public static bool IsNear(GameCore g) => g.World.Camera.Length / g.World.Ref.R < Reach;

    public static bool CanLoad(BodyDef body) => body.Kind == "rocky" && body.Landable;

    /// <summary>After a failure the next attempt has to wait 3 to 30 s of real time.</summary>
    public bool MayTry(string id, double seconds)
    {
        if (_failedId != id) (_failedId, _failures, _nextTry) = (id, 0, 0);
        return seconds >= _nextTry;
    }

    /// <summary>Notes a failure; true at the second one in a row, when the player should be told.</summary>
    public bool Failed(string id, double seconds)
    {
        if (_failedId != id) return false;
        _nextTry = seconds + Math.Min(30, 3 * Math.Pow(2, _failures++));
        return _failures == 2;
    }

    /// <summary>New terrain is there: failures are forgotten, waiting for the ground begins.</summary>
    public void Loaded()
    {
        _failures = _waited = 0;
        _nextTry = 0;
    }

    /// <summary>
    /// Once per frame until it returns true: the ground around the camera is complete, or after 600 frames at least
    /// something is there.
    /// </summary>
    public bool IsReady(bool nearReady, int pending, int drawn) => ++_waited > 600 && drawn > 0 || nearReady && pending < 40;

    /// <summary>Places whose ground is loaded first: below the ship, and where it will be in a few seconds.</summary>
    public static void FocusGround(GameCore g, double radius, List<DVec3> focus)
    {
        focus.Clear();
        if (g.Mode is not ("flight" or "eva")) return;
        var ship = g.Ship;
        var height = ship.Pos.Length - radius;
        if (height > 60000) return;
        if (ship.Pos.DistanceToSq(g.View.Pos) > 400) focus.Add(ship.Pos);
        var speed = ship.Vel.Length;
        if (!ship.Landed && speed > 3) focus.Add(ship.Pos.AddScaled(ship.Vel, Math.Min(6, 0.8 * height / speed + 1.5)));
    }

    /// <summary>Tone of the picture near the ground; fades out with the height up to 2.5 radii.</summary>
    public static void ApplyTone(GameCore g, SurfaceLook? look)
    {
        var body = g.World.Ref;
        var height = look is not null && g.Mode != "dive" && g.SurfaceId == body.Id ? (g.World.Camera.Length - body.R) / body.R : 9;
        var weight = height < 0.4 ? 1 : height > 2.5 ? 0 : (2.5 - height) / 2.1;
        g.Pipeline.SceneGain = 1 + ((look?.Tone[0] ?? 1) - 1) * weight;
        g.Pipeline.Contrast = 1.09 + ((look?.Tone[1] ?? 1.09) - 1.09) * weight;
        g.Pipeline.KeepGrain = 0.45 * weight;
    }

    /// <summary>Height above the ground from which on the far shadow splits have nothing to receive them.</summary>
    private const double HighAbove = 2200;

    /// <summary>Half extent of the middle map and reach of the last two splits in m; with few splits the ground around only.</summary>
    private const double MiddleExtent = 70, MiddleReach = 400, FarReach = 1400, ShortExtent = 150;

    /// <summary>
    /// Far end of a split that begins at a, so that the ball Godot fits around this slice of the view has the radius r.
    /// k2: square of the tangent of the angle between the view and a corner of the picture.
    /// </summary>
    public static double SliceEnd(double a, double r, double k2)
    {
        var q = 0.25 + k2;
        return (a / 2 + Math.Sqrt(Math.Max(0, a * a / 4 - 4 * q * (a * a / 4 - r * r)))) / (2 * q);
    }

    /// <summary>Radius of the ball around the slice from a to b, the inverse of <see cref="SliceEnd"/>.</summary>
    public static double SliceRadius(double a, double b, double k2) => Math.Sqrt((b - a) * (b - a) / 4 + b * b * k2);

    /// <summary>The next multiple of the radius before, so that the grids of all splits fit into each other (ShadowGrid).</summary>
    private static double Fitting(double before, double wanted, double from, double leastEnd, double k2)
    {
        var n = Math.Max(1, Math.Round(wanted / before));
        while (SliceEnd(from, n * before, k2) < leastEnd) n++;
        return n * before;
    }

    /// <summary>
    /// Ends of the shadow splits in m, sized like the cascades of the browser version (<see cref="ViewState.FineShadows"/>, 70
    /// and 900 m to each side). Returns their number: 0 if no sun shines, 2 high above the ground, where only the ship and its
    /// surroundings cast shadows, and at the level "niedrig", because the engine draws every split again in every frame.
    /// </summary>
    /// <param name="aspect">Width of the picture by its height.</param>
    /// <param name="ends">Room for <see cref="World.ShadowSplits.Max"/> values.</param>
    public static int SplitEnds(GameCore g, QualityTier tier, double aspect, Span<double> ends)
    {
        if (g.Mode == "dive" || !SunShines(g.Light)) return 0;
        var v = g.View;
        double tan = Math.Tan(v.Fov * Math.PI / 360), k2 = tan * tan * (1 + aspect * aspect);
        // Figure or ship seen from outside have to lie inside the finest split.
        var focus = v.FocusOn ? (v.Focus - v.Pos).Length + v.FineShadows * 0.5 : 0;
        // In steps of a quarter octave: a radius that follows the distance of the camera would let all edges crawl.
        var radius = v.FineShadows;
        if (focus > SliceEnd(v.Near, radius, k2)) radius *= Math.Pow(2, Math.Ceiling(4 * Math.Log2(SliceRadius(v.Near, focus, k2) / radius) - 1e-9) / 4);
        var first = SliceEnd(v.Near, radius, k2);
        var high = g.Ground is null || g.Altitude(v.Pos) > HighAbove;
        var simple = tier.Splits < 4;
        ends[0] = first;
        radius = Fitting(radius, simple && !high ? ShortExtent : MiddleExtent * tier.Reach, first, first * 1.5, k2);
        ends[1] = SliceEnd(first, radius, k2);
        if (high || simple) return 2;
        radius = Fitting(radius, SliceRadius(ends[1], Math.Max(MiddleReach, ends[1] * 2), k2), ends[1], ends[1] * 1.5, k2);
        ends[2] = SliceEnd(ends[1], radius, k2);
        radius = Fitting(radius, SliceRadius(ends[2], Math.Max(FarReach, ends[2] * 2), k2), ends[2], ends[2] * 1.5, k2);
        ends[3] = SliceEnd(ends[2], radius, k2);
        return 4;
    }

    public static bool SunShines(SceneLight light) => Highest(light.Sun) > 2e-4 * Highest(light.SunRaw);

    private static double Highest(in DVec3 c) => Math.Max(c.X, Math.Max(c.Y, c.Z));
}
