using Echolot.Core.Game;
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

    public ShadowSplits Splits { get; } = new();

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
            return;
        }
        Splits.Update(ends, tier.Shadow, g.Light.SunDir, g.View.Quat, g.View.Fov, aspect, g.View.Near);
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
