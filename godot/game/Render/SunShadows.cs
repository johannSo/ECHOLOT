using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Takes the place of SunShadows in src/render/csm.ts: length and resolution of the four splits of Godot's sun by quality
/// level and situation, and the same splits as numbers for the choice of casters.
/// </summary>
public sealed class SunShadows(GameCore g, RenderHost host) : IRenderPart
{
    /// <summary>Kept for depth in front of the slice towards the sun in m; casters beyond are flattened onto it, which does no harm.</summary>
    private const float Pancake = 1;

    private readonly double[] _ends = new double[ShadowSplits.Max];
    private int _count = -1, _size;
    private QualityTier? _tier;

    private readonly ShadowGrid _grid = new();

    public ShadowSplits Splits { get; } = new();
    /// <summary>Edges stand still while the camera moves. Off only to show the difference (check ShadowsStandStill).</summary>
    public bool Still { get; set; } = true;

    void IRenderPart.CameraFixed(double real)
    {
        var tier = QualityTier.Of(g.Settings);
        var projection = host.Projection;
        var aspect = projection.Y.Y / projection.X.X;
        Span<double> room = stackalloc double[ShadowSplits.Max];
        ReadOnlySpan<double> ends = room[..SurfaceRules.SplitEnds(g, tier, aspect, room)];
        if (ends.Length == 0)
        {
            Splits.Clear();
            host.Sun.ShadowEnabled = false;
            _count = 0;
            _grid.Move(g.World.Camera, DVec3.UnitX, DVec3.UnitY, 0);
            host.Shift = _grid.Shift;
            return;
        }
        Splits.Update(ends, tier.Shadow, g.Light.SunDir, g.View.Quat, g.View.Fov, aspect, g.View.Near);
        var k2 = (1 + aspect * aspect) / (projection.Y.Y * projection.Y.Y);
        var radius = SurfaceRules.SliceRadius(ends[^2], ends[^1], k2);
        var (across, along) = (DVec3.UnitX.Rotate(host.SunTurn), DVec3.UnitY.Rotate(host.SunTurn));
        _grid.Move(g.World.Camera, across, along, Still ? ShadowGrid.Unit(radius, MapEdge(tier, ends.Length)) : 0);
        host.Shift = _grid.Shift;
        if (tier != _tier)
        {
            _tier = tier;
            RenderingServer.DirectionalSoftShadowFilterSetQuality(tier.Splits < 4 ? RenderingServer.ShadowQuality.SoftVeryLow
                : tier.Msaa < 4 ? RenderingServer.ShadowQuality.SoftLow : RenderingServer.ShadowQuality.SoftMedium);
        }
        if (tier.Shadow != _size)
        {
            _size = tier.Shadow;
            RenderingServer.DirectionalShadowAtlasSetSize(_size * 2, false);
        }
        if (_count == ends.Length && ends.SequenceEqual(_ends.AsSpan(0, _count))) return;
        _count = ends.Length;
        ends.CopyTo(_ends);
        Configure(host.Sun, ends, g.View.Near);
    }

    /// <summary>
    /// Longer edge of a split's map in texels, as the engine draws it: it rounds the atlas up to a power of two (3072 to 4096
    /// at "mittel"), and with two splits each map takes the whole width.
    /// </summary>
    internal static int MapEdge(QualityTier tier, int splits)
    {
        var atlas = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)tier.Shadow * 2);
        return splits > 2 ? atlas / 2 : atlas;
    }

    internal static void Configure(DirectionalLight3D sun, ReadOnlySpan<double> ends, double near)
    {
        var far = ends[^1];
        sun.ShadowEnabled = true;
        sun.DirectionalShadowMode = ends.Length > 2 ? DirectionalLight3D.ShadowMode.Parallel4Splits : DirectionalLight3D.ShadowMode.Parallel2Splits;
        sun.DirectionalShadowMaxDistance = (float)far;
        // The engine counts the splits from the near plane to the farthest shadow.
        float Share(double end) => (float)((end - near) / (far - near));
        sun.DirectionalShadowSplit1 = Share(ends[0]);
        if (ends.Length > 2)
        {
            sun.DirectionalShadowSplit2 = Share(ends[1]);
            sun.DirectionalShadowSplit3 = Share(ends[2]);
        }
        sun.DirectionalShadowFadeStart = 0.9f;
        sun.DirectionalShadowPancakeSize = Pancake;
        // 0.6 texels towards the light, as in the browser version; the engine counts in hundredths of the depth of the map.
        sun.ShadowBias = 0.03f;
        sun.ShadowNormalBias = 2;
        // Radius of the filter about 1.4 texels (1.3 to 1.8 there). At 1 the ground speckles in low sun (check WhitePlaneIs3183).
        sun.ShadowBlur = 0.7f;
    }
}
