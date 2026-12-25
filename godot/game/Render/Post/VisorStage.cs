using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// The view out of the helmet, order 90 (VisorPass in src/entities/visor.ts). At "niedrig" it only dims the picture and adds
/// light, without the distortion at the rim and the blur in the mist: that saves a copy of the picture.
/// </summary>
public sealed class VisorStage(GameCore g) : IPostStage
{
    public const int Order = 90;

    private readonly GpuPass _full = new("visor", PassBlend.Replace, "full"), _veil = new("visor", PassBlend.Veil, "veil");

    /// <summary>The first pictures, behind the loading screen, are drawn with it: compiling it later would stop the picture.</summary>
    private int _warmUp = 2;

    public bool Enabled => g.Get<Eva>("eva") is { } e && (_warmUp > 0 || g.Mode == "eva" && e.VisorOn);

    public void Render(PostFrame f)
    {
        var e = g.Get<Eva>("eva")!;
        if (_warmUp > 0) _warmUp--;
        var light = g.Light;
        Span<float> v = stackalloc float[24];
        // The rim sinks out of the view when looking down, and rises when looking up.
        var down = 0.5 * Math.Pow(Math.Max(0, (-e.Pitch - 0.55) / 0.8), 1.3) - 0.16 * Math.Max(0, (e.Pitch - 0.5) / 0.8);
        Put(v, 0, e.HeadLagX, e.HeadLagY, down, e.VisorFog);
        Put(v, 1, e.VisorGold, g.Pipeline.SunVisible, Math.Tan(g.View.Fov * Math.PI / 360), 0);
        Put(v, 2, light.SunDir.Rotate(g.View.Quat.Inverse()));
        Put(v, 3, light.Sun);
        Put(v, 4, light.AmbientSky);
        Put(v, 5, light.AmbientGround);
        PostProfile.Mark("visor");
        if (g.Settings.Quality == "niedrig")
        {
            _veil.Uniforms(0, f.Uniforms).Texture(2, Gpu.Nearest, f.Depth).Draw(f.Target, v);
            return;
        }
        _full.Uniforms(0, f.Uniforms).Texture(1, Gpu.Linear, f.Copy()).Texture(2, Gpu.Nearest, f.Depth).Draw(f.Target, v);
    }

    private static void Put(Span<float> v, int row, in DVec3 a) => Put(v, row, a.X, a.Y, a.Z, 0);
    private static void Put(Span<float> v, int row, double x, double y, double z, double w) =>
        (v[row * 4], v[row * 4 + 1], v[row * 4 + 2], v[row * 4 + 3]) = ((float)x, (float)y, (float)z, (float)w);
}
