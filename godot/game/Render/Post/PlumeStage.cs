using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// Plumes of Enceladus, Io and Triton, order 8 (the shaders of src/render/plumes.ts): integrated at a half, a third or a
/// quarter of the size, then laid over the scene along its outlines. Only the part of the picture is computed that a ball
/// around the plumes covers: from afar that is a small one.
/// </summary>
public sealed class PlumeStage(GameCore g, Plumes plumes) : IPostStage
{
    public const int Order = 8;
    private const double Density = 5e-6;
    /// <summary>Small pixels around the ball: the overlay reads up to two beside its own.</summary>
    private const int Margin = 3;

    private enum Row
    {
        Camera, Sun, Light, Turn, SourceK = Turn + 3, Source, Wind = Source + 4, JetFoot = Wind + 4,
        JetAxis = JetFoot + PlumeSources.JetCount, Count = JetAxis + PlumeSources.JetCount,
    }

    private static readonly string[] Names = ["enceladus", "io", "triton"];
    private readonly GpuPass[][] _passes = [.. Names.Select(n => new GpuPass[] { new("plumes", PassBlend.Replace, n + "_single"), new("plumes", PassBlend.Replace, n + "_multisampled") })];
    private readonly GpuPass[] _over = EcholotPost.Both("plumes_over", PassBlend.Veil);
    private readonly Vector4[] _rows = new Vector4[(int)Row.Count];
    private Rid _buffer;
    private int _frame;
    /// <summary>The first pictures, behind the loading screen, draw all three: compiling them later would stop the picture.</summary>
    private int _warmUp = 2;

    public bool Enabled => _warmUp > 0 || plumes.Body is not null;

    public void Render(PostFrame f)
    {
        var divisor = g.Settings.Quality switch { "niedrig" => 4, "mittel" => 3, _ => 2 };
        var size = new Vector2I(Math.Max(1, f.Size.X / divisor), Math.Max(1, f.Size.Y / divisor));
        if (_warmUp > 0) Compile(f, size);
        if (plumes.Body is not { } body) return;
        var region = Region(body, size, f.Size.X / (double)f.Size.Y);
        if (region.HasArea()) Draw(f, body, size, region);
    }

    /// <summary>Draws a single pixel with every shader, and lays it over the scene as clear air.</summary>
    private void Compile(PostFrame f, Vector2I size)
    {
        _warmUp--;
        var pixel = new Rect2(0, 0, 1, 1);
        foreach (var name in Names) Integrate(f, name, size, pixel);
        var low = f.Texture("plumes", PostFrame.Half, size);
        Gpu.Rd.TextureClear(low, Colors.Black, 0, 1, 0, 1);
        Overlay(f, low, pixel);
    }

    /// <summary>The part of the small picture in which there can be a plume.</summary>
    private Rect2I Region(string body, Vector2I low, double aspect)
    {
        // Io: the umbrella of Tvashtar reaches (0.2 + 2.25) · 360 km beyond the ground at most.
        var r = plumes.R + body switch { "enceladus" => 320e3, "io" => 2.45 * 360e3, _ => 11e3 };
        var centre = (g.World.BodyPos(body) - g.World.Camera).Rotate(g.View.Quat.Inverse());
        if (centre.Length <= r * 1.001) return new Rect2I(Vector2I.Zero, low);
        if (-centre.Z + r <= 0) return default;
        var tan = Math.Tan(g.View.Fov * Math.PI / 360);
        var (left, right) = AirStage.Extent(centre.X, -centre.Z, r, tan * aspect);
        var (bottom, top) = AirStage.Extent(centre.Y, -centre.Z, r, tan);
        if (left >= 1 || right <= -1 || bottom >= 1 || top <= -1) return default;
        int x0 = Math.Max(0, (int)((left * 0.5 + 0.5) * low.X) - Margin), x1 = Math.Min(low.X, (int)((right * 0.5 + 0.5) * low.X) + 1 + Margin);
        int y0 = Math.Max(0, (int)((0.5 - top * 0.5) * low.Y) - Margin), y1 = Math.Min(low.Y, (int)((0.5 - bottom * 0.5) * low.Y) + 1 + Margin);
        return new Rect2I(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    private void Draw(PostFrame f, string body, Vector2I size, Rect2I region)
    {
        var low = Integrate(f, body, size, new Rect2(region.Position, region.Size));
        // Where the ball ends inside the picture, the outermost small pixels are only there to be read by their neighbours.
        int x0 = region.Position.X > 0 ? region.Position.X + 2 : 0, x1 = region.End.X < size.X ? region.End.X - 2 : size.X;
        int y0 = region.Position.Y > 0 ? region.Position.Y + 2 : 0, y1 = region.End.Y < size.Y ? region.End.Y - 2 : size.Y;
        if (x1 <= x0 || y1 <= y0) return;
        var scale = (Vector2)f.Size / size;
        Overlay(f, low, new Rect2(new Vector2(x0, y0) * scale, new Vector2(x1 - x0, y1 - y0) * scale));
    }

    private Rid Integrate(PostFrame f, string body, Vector2I size, Rect2 part)
    {
        Fill(body);
        var bytes = MemoryMarshal.AsBytes<Vector4>(_rows);
        if (_buffer.IsValid) Gpu.Rd.BufferUpdate(_buffer, 0, (uint)bytes.Length, bytes);
        else _buffer = Gpu.Keep(Gpu.Rd.UniformBufferCreate((uint)bytes.Length, bytes));
        var low = f.Texture("plumes", PostFrame.Half, size);
        PostProfile.Mark("plumes");
        _passes[Array.IndexOf(Names, body)][f.DepthMultisampled ? 1 : 0].Uniforms(0, f.Uniforms).Texture(1, Gpu.Nearest, f.RawDepth).Uniforms(2, _buffer)
            .Draw(f.Framebuffer(low), scissor: part);
        return low;
    }

    private void Overlay(PostFrame f, Rid low, Rect2 part)
    {
        PostProfile.Mark("plumes over");
        _over[f.DepthMultisampled ? 1 : 0].Uniforms(0, f.Uniforms).Texture(1, Gpu.Nearest, low).Texture(2, Gpu.Nearest, f.RawDepth).Draw(f.Target, scissor: part);
    }

    private void Fill(string body)
    {
        _frame = (_frame + 1) % 64;
        // Eight, seven or five samples per curtain; Io and Triton have fixed numbers.
        var steps = g.Settings.Quality switch { "hoch" => 8, "mittel" => 7, _ => 5 };
        Set((int)Row.Camera, plumes.Camera, plumes.R);
        Set((int)Row.Sun, plumes.Sun, _frame);
        Set((int)Row.Light, plumes.Light, plumes.Haze);
        Set((int)Row.Turn, DVec3.UnitX.Rotate(plumes.Turn), steps);
        Set((int)Row.Turn + 1, DVec3.UnitY.Rotate(plumes.Turn), Density);
        Set((int)Row.Turn + 2, DVec3.UnitZ.Rotate(plumes.Turn), 0);
        if (body == "enceladus")
        {
            for (var i = 0; i < 4; i++)
            {
                var s = PlumeSources.Stripes[i];
                Set((int)Row.Source + i, new DVec3(s.Off, s.S0, s.S1), 0);
            }
            var camera = plumes.Camera / 1e3;
            for (var i = 0; i < PlumeSources.JetCount; i++)
            {
                var jet = PlumeSources.Jets[i];
                Set((int)Row.JetFoot + i, jet.Foot - camera, jet.K);
                Set((int)Row.JetAxis + i, jet.Axis, jet.H);
            }
            return;
        }
        var k = plumes.SourceK;
        _rows[(int)Row.SourceK] = new Vector4((float)k[0], (float)k[1], (float)k[2], (float)k[3]);
        for (var i = 0; i < 4; i++)
        {
            Set((int)Row.Source + i, plumes.SourceDir[i], plumes.SourceHeight[i]);
            Set((int)Row.Wind + i, plumes.Winds[i], 0);
        }
    }

    private void Set(int row, in DVec3 v, double w) => _rows[row] = new Vector4((float)v.X, (float)v.Y, (float)v.Z, (float)w);
}
