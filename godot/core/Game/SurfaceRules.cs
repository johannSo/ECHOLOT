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

    /// <summary>
    /// Ends of the shadow splits in m, sized like the cascades of the browser version (9, 70 and 900 m to each side).
    /// Without ground in reach only the ship and its surroundings cast shadows. The span is empty if no sun shines.
    /// </summary>
    public static ReadOnlySpan<double> SplitEnds(GameCore g, QualityTier tier)
    {
        if (g.Mode == "dive" || !SunShines(g.Light)) return [];
        var high = g.Ground is null || g.Altitude(g.View.Pos) > HighAbove;
        return tier.Reach < 1 ? high ? ShortHigh : ShortReach : high ? FullHigh : FullReach;
    }

    public static bool SunShines(SceneLight light) => Highest(light.Sun) > 2e-4 * Highest(light.SunRaw);

    private static double Highest(in DVec3 c) => Math.Max(c.X, Math.Max(c.Y, c.Z));

    private static readonly double[] FullReach = [7, 53, 400, 1400], ShortReach = [7, 38, 400, 1400], FullHigh = [7, 53], ShortHigh = [7, 38];
}
