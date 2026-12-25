using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>The uniform buffer of shaders/post/common.glslinc: same order, one vec4 each.</summary>
public sealed class PostUniforms
{
    private enum Row
    {
        RayX, RayY, RayZ, CamRg, SunRt, SunE, RayHr, MieHm, MieAbsG, AbsC, GroundW, PoleFlat, Sizes, Air, SunS, SunC, FadeCol, Lift, Gain, Look, Tone, Meter, Region, Meter2,
        Count,
    }

    private readonly Vector4[] _rows = new Vector4[(int)Row.Count];
    private Rid _buffer;

    public Rid Buffer => _buffer;

    private void Set(Row row, double x, double y, double z, double w) => _rows[(int)row] = new Vector4((float)x, (float)y, (float)z, (float)w);
    private void Set(Row row, in DVec3 v, double w) => Set(row, v.X, v.Y, v.Z, w);
    private void Set(Row row, double[] v, double w) => Set(row, v[0], v[1], v[2], w);

    /// <summary>dt: time since the last picture; fixedExposure: 0 = measure.</summary>
    public void Update(GameCore g, double aspect, Vector2I full, Vector2I low, Vector2I region, double airStrength, bool softRim, double seconds, double dt, double fixedExposure)
    {
        Rays(g, aspect);
        var air = g.Atmos;
        if (air is not null) Air(g, air, airStrength, softRim);
        var tier = QualityTier.Of(g.Settings);
        Set(Row.Air, tier.Sky, air?.Body.Id == "titan" ? 1 : 0, softRim ? 1 : 0, 0);
        Set(Row.Sizes, full.X, full.Y, low.X, low.Y);
        Set(Row.Region, region.X, region.Y, 0, 0);
        Look(g, tier, aspect, seconds);
        Meter(g, dt, fixedExposure);
        var bytes = MemoryMarshal.AsBytes<Vector4>(_rows);
        if (_buffer.IsValid) Gpu.Rd.BufferUpdate(_buffer, 0, (uint)bytes.Length, bytes);
        else _buffer = Gpu.Keep(Gpu.Rd.UniformBufferCreate((uint)bytes.Length, bytes));
    }

    private void Rays(GameCore g, double aspect)
    {
        var tan = Math.Tan(g.View.Fov * Math.PI / 360);
        // Rows of a Vulkan picture run downwards. This and Look are the only places that know it.
        Set(Row.RayX, (DVec3.UnitX * (tan * aspect)).Rotate(g.View.Quat), 0);
        Set(Row.RayY, (DVec3.UnitY * -tan).Rotate(g.View.Quat), 0);
        Set(Row.RayZ, (-DVec3.UnitZ).Rotate(g.View.Quat), g.View.Near);
    }

    private void Air(GameCore g, Atmosphere air, double strength, bool softRim)
    {
        var body = air.Body;
        var a = air.Params;
        Set(Row.CamRg, g.World.Camera - g.World.BodyPos(body.Id), body.R + a.Base);
        Set(Row.SunRt, g.Light.SunDir, body.R + a.Top);
        Set(Row.SunE, g.Light.SunRaw, strength);
        Set(Row.RayHr, a.Rayleigh, a.HR);
        Set(Row.MieHm, a.Mie, a.HM);
        Set(Row.MieAbsG, a.MieAbs, a.G);
        Set(Row.AbsC, a.Abs, a.AbsC);
        Set(Row.GroundW, a.Ground, a.AbsW);
        Set(Row.PoleFlat, DVec3.UnitY.Rotate(g.World.BodyQuat(body.Id)), body.Flat);
    }

    private void Look(GameCore g, QualityTier tier, double aspect, double seconds)
    {
        var p = g.Pipeline;
        var s = g.Light.SunDir.Rotate(g.View.Quat.Inverse());
        var tan = Math.Tan(g.View.Fov * Math.PI / 360);
        double x = s.X / (-s.Z * tan * aspect), y = s.Y / (-s.Z * tan);
        var onScreen = s.Z < 0 && Math.Abs(x) < 1.3 && Math.Abs(y) < 1.3;
        if (onScreen) Set(Row.SunS, x * 0.5 + 0.5, 0.5 - y * 0.5, p.SunVisible, p.FlareK);
        else Set(Row.SunS, 0, 0, 0, 0);
        Set(Row.SunC, g.Light.Sun, seconds);
        Set(Row.FadeCol, p.FadeColor, p.Fade);
        Set(Row.Lift, p.Lift, p.Hurt);
        Set(Row.Gain, p.Gain, p.Saturation);
        Set(Row.Look, p.BloomK, g.Settings.Grain ? 0.016 : 0, p.Vignette, p.Aberration);
        Set(Row.Tone, p.ExposureBias * p.SceneGain, p.Contrast, tier.Sharp, p.KeepGrain);
    }

    private void Meter(GameCore g, double dt, double fixedExposure)
    {
        var p = g.Pipeline;
        Set(Row.Meter, p.RefLum, 1 - Math.Exp(-dt * p.AdaptRate), Math.Max(p.ExpMin, 0.1 / p.RefLum), Math.Min(p.ExpMax, 60 / p.RefLum));
        Set(Row.Meter2, p.ResetExposure ? 1 : 0, p.Protect ?? KeptNearGround(g.World), p.SceneGain * p.AutoBias, fixedExposure);
    }

    /// <summary>Near the ground and inside clouds the highlights are protected less, or landscapes at night would turn black.</summary>
    private static double KeptNearGround(WorldModel w)
    {
        var b = w.Ref;
        if (b.Kind == "star") return 1;
        var gas = b.Kind == "gas" || b.Id == "venus";
        if (!b.Landable && !gas) return 0;
        var height = (w.Camera.Length - b.R) / b.R;
        return 0.6 * (1 - (gas ? MathX.Smoothstep(0.012, 0.042, height) : MathX.Smoothstep(0.03, 0.3, height)));
    }
}
