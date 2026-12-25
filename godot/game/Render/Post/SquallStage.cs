using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// Gust front on Titan with its rain, order 9 (the passes of src/render/squall.ts). Draws <see cref="Storm.Look"/> while it is
/// enabled, and keeps the global uniforms of shaders/squall.gdshaderinc, which the methane sea reads as well. At "niedrig" it
/// only dims the picture and adds light, which saves a copy of the picture.
/// </summary>
public sealed class SquallStage(GameCore g) : IPostStage, IRenderPart, IDisposable
{
    public const int Order = 9;
    /// <summary>Less rain than this is not drawn.</summary>
    private const double LeastRain = 0.004;
    private const double Exposure = 1 / 110.0;

    private enum Row { Wind, Across, Front, Colour, Clock, Sun, Up, DropOffset, DropSpeed, DropBox, Count }

    private static readonly StringName[] Names = ["uSqW", "uSqX", "uSqA", "uSqC", "uSqT", "uSqS"];
    private readonly GpuPass[] _full = [new("squall", PassBlend.Replace, "full_single"), new("squall", PassBlend.Replace, "full_multisampled")];
    private readonly GpuPass[] _veil = [new("squall", PassBlend.Veil, "veil_single"), new("squall", PassBlend.Veil, "veil_multisampled")];
    private readonly GpuPass[] _drops = EcholotPost.Both("squall_drops", PassBlend.Veil);
    private readonly Vector4[] _rows = new Vector4[(int)Row.Count];
    private Rid _buffer, _numbers;
    private bool _set;
    /// <summary>The first pictures, behind the loading screen, are drawn with it: compiling it later would stop the picture.</summary>
    private int _warmUp = 2;

    private Squall? Look => g.Get<Storm>("storm")?.Look;

    public bool Enabled => _warmUp > 0 || Look?.Enabled == true;

    /// <summary>After all Late: the storm has placed its front for this frame.</summary>
    void IRenderPart.FrameDone(double real)
    {
        var look = Look;
        if (look is { Enabled: true }) Fill(look);
        else if (!_set) return;
        else _rows[(int)Row.Front] = _rows[(int)Row.Front] with { Z = 0 }; // the last storm is over
        _set = look is { Enabled: true };
        RenderingServer.GlobalShaderParameterSet(Names[0], Three(Row.Wind));
        RenderingServer.GlobalShaderParameterSet(Names[1], Three(Row.Across));
        RenderingServer.GlobalShaderParameterSet(Names[2], _rows[(int)Row.Front]);
        RenderingServer.GlobalShaderParameterSet(Names[3], Three(Row.Colour));
        RenderingServer.GlobalShaderParameterSet(Names[4], _rows[(int)Row.Clock]);
        RenderingServer.GlobalShaderParameterSet(Names[5], new Vector2(_rows[(int)Row.Sun].X, _rows[(int)Row.Sun].Y));
    }

    /// <summary>The global uniforms outlive the session.</summary>
    public void Dispose() => RenderingServer.GlobalShaderParameterSet(Names[2], new Vector4(1e4f, 2, 0, 264));

    private Vector3 Three(Row row) => new(_rows[(int)row].X, _rows[(int)row].Y, _rows[(int)row].Z);

    private void Fill(Squall s)
    {
        Set(Row.Wind, s.W, 0);
        Set(Row.Across, s.X, 0);
        Set(Row.Front, new DVec3(s.Ahead, s.Height, s.Strength), s.Length);
        Set(Row.Colour, s.Color, 0);
        Set(Row.Clock, new DVec3(s.T.Seconds, s.T.Across, s.T.Spray), s.T.Way);
        Set(Row.Sun, new DVec3(s.Sun.Along, s.Sun.Across, 0), 0);
        Set(Row.Up, g.Light.Up, 0);
        Set(Row.DropOffset, s.DropOffset, 0);
        Set(Row.DropSpeed, s.DropSpeed, 0);
        var pixel = 1.6 * Math.Tan(g.View.Fov * Math.PI / 360) * 2 / g.Pipeline.Height;
        Set(Row.DropBox, new DVec3(Squall.DropBox, s.Rain * s.K, Exposure), pixel);
    }

    private void Set(Row row, in DVec3 v, double w) => _rows[(int)row] = new Vector4((float)v.X, (float)v.Y, (float)v.Z, (float)w);

    public void Render(PostFrame f)
    {
        Upload();
        if (_warmUp > 0)
        {
            _warmUp--;
            Compile(f);
        }
        if (Look is not { Enabled: true } look) return;
        PostProfile.Mark("squall");
        if (g.Settings.Quality == "niedrig") Wall(f, _veil).Draw(f.Target);
        else Wall(f, _full).Texture(3, Gpu.Linear, f.Copy()).Draw(f.Target);
        if (look.Rain * look.K < LeastRain) return;
        PostProfile.Mark("rain");
        Rain(f).Draw(f.Target, vertices: SquallDrops.Count * 6);
    }

    /// <summary>Everything once, on a single pixel; without a storm it changes nothing there.</summary>
    private void Compile(PostFrame f)
    {
        var pixel = new Rect2(0, 0, 1, 1);
        if (g.Settings.Quality == "niedrig") Wall(f, _veil).Draw(f.Target, scissor: pixel);
        else Wall(f, _full).Texture(3, Gpu.Linear, f.Copy()).Draw(f.Target, scissor: pixel);
        Rain(f).Draw(f.Target, vertices: 6, scissor: pixel);
    }

    private GpuPass Wall(PostFrame f, GpuPass[] pass) =>
        pass[f.DepthMultisampled ? 1 : 0].Uniforms(0, f.Uniforms).Uniforms(1, _buffer).Texture(2, Gpu.Nearest, f.RawDepth);

    private GpuPass Rain(PostFrame f) =>
        _drops[f.DepthMultisampled ? 1 : 0].Uniforms(0, f.Uniforms).Uniforms(1, _buffer).Texture(2, Gpu.Nearest, f.RawDepth).Storage(3, _numbers);

    private void Upload()
    {
        var bytes = MemoryMarshal.AsBytes<Vector4>(_rows);
        if (_buffer.IsValid)
        {
            Gpu.Rd.BufferUpdate(_buffer, 0, (uint)bytes.Length, bytes);
            return;
        }
        _buffer = Gpu.Keep(Gpu.Rd.UniformBufferCreate((uint)bytes.Length, bytes));
        var numbers = MemoryMarshal.AsBytes<float>(SquallDrops.Numbers()).ToArray();
        _numbers = Gpu.Keep(Gpu.Rd.StorageBufferCreate((uint)numbers.Length, numbers));
    }
}
