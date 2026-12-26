using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Lake;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// Water of the lake below the ice (class WaterPass of src/entities/dive/water.ts): the light it scatters, at half size, added
/// to the scene along its outlines. What the water takes away stands in the materials.
/// </summary>
/// <remarks>
/// Order 5 in the browser version; here it comes after the transparent things, because there it also lies over them. Nobody
/// else draws a stage meanwhile (<see cref="EcholotPost.Only"/>).
/// </remarks>
public sealed class WaterStage(GameCore g) : IPostStage
{
    public const int Order = EcholotPost.AfterTransparent;

    private enum Row { Lake, LampPos = LakeRows.Count, LampDir = LampPos + 2, LampColor = LampDir + 2, Ambient = LampColor + 2, Water, Run, Count }

    private readonly GpuPass[] _march = EcholotPost.Both("lake_march"), _add = EcholotPost.Both("lake_add", PassBlend.Add);
    private readonly Vector4[] _rows = new Vector4[(int)Row.Count];
    private Rid _buffer;
    /// <summary>The first pictures, behind the loading screen, draw a single pixel: compiling later would stop the picture.</summary>
    private int _warmUp = 2;

    /// <summary>The dive that is shown, or null.</summary>
    public Dive? Dive { get; set; }
    /// <summary>Its numbers of this frame.</summary>
    public LakeRows? Lake { get; set; }

    public bool Enabled => _warmUp > 0 || Dive is not null;

    /// <summary>Samples per lamp and ray.</summary>
    private int Steps => g.Settings.Quality switch { "hoch" => 9, "mittel" => 7, _ => 5 };

    public void Render(PostFrame f)
    {
        var shown = Dive is not null && Lake is not null;
        Rect2? part = shown ? null : new Rect2(0, 0, 1, 1);
        if (_warmUp > 0) _warmUp--;
        if (shown) Fill(Dive!, Lake!);
        var bytes = MemoryMarshal.AsBytes<Vector4>(_rows);
        if (_buffer.IsValid) Gpu.Rd.BufferUpdate(_buffer, 0, (uint)bytes.Length, bytes);
        else _buffer = Gpu.Keep(Gpu.Rd.UniformBufferCreate((uint)bytes.Length, bytes));

        var version = f.DepthMultisampled ? 1 : 0;
        var low = f.Texture("lake", PostFrame.Half, new Vector2I(Math.Max(1, f.Size.X >> 1), Math.Max(1, f.Size.Y >> 1)));
        if (!shown) Gpu.Rd.TextureClear(low, Colors.Black, 0, 1, 0, 1);
        PostProfile.Mark("water");
        _march[version].Uniforms(0, f.Uniforms).Texture(1, Gpu.Nearest, f.RawDepth).Uniforms(2, _buffer).Draw(f.Framebuffer(low), scissor: part);
        PostProfile.Mark("water over");
        _add[version].Uniforms(0, f.Uniforms).Texture(1, Gpu.Nearest, low).Texture(2, Gpu.Nearest, f.RawDepth).Draw(f.Target, scissor: part);
    }

    private void Fill(Dive dive, LakeRows lake)
    {
        MemoryMarshal.Cast<float, Vector4>(lake.Values).CopyTo(_rows);
        for (var i = 0; i < g.Lamps.Length; i++)
        {
            var l = g.Lamps[i];
            Set(Row.LampPos + i, l.Position, Math.Cos(l.Angle * (1 - l.Penumbra)));
            Set(Row.LampDir + i, (l.Target - l.Position).Normalized(), Math.Cos(l.Angle));
            Set(Row.LampColor + i, l.Color * l.Intensity, 0);
        }
        Set(Row.Ambient, dive.Water.Ambient, Steps);
        Set(Row.Water, DiveWater.Extinction, DiveWater.Scattering);
        Set(Row.Run, new DVec3(dive.View == "inside" ? 1.08 : 0, dive.Phase == DivePhase.Water ? 1 : 2.2, 0), 0);
    }

    private void Set(Row row, in DVec3 v, double w) => _rows[(int)row] = new Vector4((float)v.X, (float)v.Y, (float)v.Z, (float)w);
}
