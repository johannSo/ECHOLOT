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

    private readonly double[] _ends = new double[ShadowSplits.Max], _wanted = new double[ShadowSplits.Max];
    private int _count = -1, _size;

    public ShadowSplits Splits { get; } = new();

    void IRenderPart.CameraFixed(double real)
    {
        var tier = QualityTier.Of(g.Settings);
        var ends = SurfaceRules.SplitEnds(g, tier);
        if (ends.Length == 0)
        {
            Splits.Clear();
            host.Sun.ShadowEnabled = false;
            _count = 0;
            return;
        }
        var projection = host.Projection;
        if (host.FineShadow is { } extent)
        {
            // Godot puts a ball around the part of the view up to a split, centred in the mean of its corners.
            double up = Math.Tan(g.View.Fov * Math.PI / 360), side = up * projection.Y.Y / projection.X.X;
            ends.CopyTo(_wanted);
            _wanted[0] = Math.Min(ends[0], extent / Math.Sqrt(up * up + side * side + 0.25));
            ends = _wanted.AsSpan(0, ends.Length);
        }
        if (ends.Length == 2 && g.View.FocusOn && g.Mode is ("flight" or "cruise"))
        {
            // Away from the ground the shadows end soon, but the ship seen from outside has to be inside.
            var reach = (g.View.Focus - g.View.Pos).Length + 15;
            if (reach > ends[1])
            {
                ends.CopyTo(_wanted);
                _wanted[1] = reach;
                ends = _wanted.AsSpan(0, 2);
            }
        }
        Splits.Update(ends, tier.Shadow, g.Light.SunDir, g.View.Quat, g.View.Fov, projection.Y.Y / projection.X.X, g.View.Near);
        if (tier.Shadow != _size)
        {
            _size = tier.Shadow;
            RenderingServer.DirectionalShadowAtlasSetSize(_size * 2, false);
        }
        if (_count == ends.Length && ends.SequenceEqual(_ends.AsSpan(0, _count))) return;
        _count = ends.Length;
        ends.CopyTo(_ends);
        Configure(ends);
    }

    private void Configure(ReadOnlySpan<double> ends)
    {
        var sun = host.Sun;
        var far = ends[^1];
        sun.ShadowEnabled = true;
        sun.DirectionalShadowMode = ends.Length > 2 ? DirectionalLight3D.ShadowMode.Parallel4Splits : DirectionalLight3D.ShadowMode.Parallel2Splits;
        sun.DirectionalShadowMaxDistance = (float)far;
        sun.DirectionalShadowSplit1 = (float)(ends[0] / far);
        if (ends.Length > 2)
        {
            sun.DirectionalShadowSplit2 = (float)(ends[1] / far);
            sun.DirectionalShadowSplit3 = (float)(ends[2] / far);
        }
        sun.DirectionalShadowFadeStart = 0.9f;
        sun.DirectionalShadowPancakeSize = Pancake;
        // 0.6 texels towards the light, as in the browser version; the engine counts in hundredths of the depth of the map.
        sun.ShadowBias = 0.03f;
        sun.ShadowNormalBias = 2;
    }
}
