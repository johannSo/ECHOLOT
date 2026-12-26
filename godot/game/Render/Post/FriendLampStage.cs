using System.Runtime.InteropServices;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// Lamps of the others (class FriendLight in src/crew/lamps.ts): at night, or below the ice, as real light in the picture; by day it does
/// not run. What shines is decided by <see cref="FriendLamps"/>.
/// </summary>
/// <param name="lamps">Null = those of the figures.</param>
public sealed class FriendLampStage(GameCore g, Func<FriendLamps?>? lamps = null) : IPostStage
{
    /// <summary>Before the air. Below the ice it comes after the water, because the surfaces bring their weakening along.</summary>
    public const int Order = -20;
    private const int Rows = FriendLamps.MaxCones * 2 + FriendLamps.MaxGlows * 2 + 4;

    private readonly GpuPass _pass = new("friend_lamps", PassBlend.Add);
    private readonly Vector4[] _rows = new Vector4[Rows];
    private Rid _buffer;
    private double _turn;
    /// <summary>The first pictures with a crew, in the lobby, draw a single pixel: compiling later would stop the picture.</summary>
    private int _warmUp = 2;

    private FriendLamps? Lamps => lamps is null ? (g.Crew?.Figures as Figures)?.Lamps : lamps();

    public bool Enabled => g.Crew is not null && (_warmUp > 0 || Lamps?.On == true);

    public void Render(PostFrame f)
    {
        if (Lamps is not { } l) return;
        Rect2? part = l.On ? null : new Rect2(0, 0, 1, 1);
        if (_warmUp > 0) _warmUp--;
        _turn = (_turn + 0.618) % 1;
        Fill(l);
        var bytes = MemoryMarshal.AsBytes<Vector4>(_rows);
        if (_buffer.IsValid) Gpu.Rd.BufferUpdate(_buffer, 0, (uint)bytes.Length, bytes);
        else _buffer = Gpu.Keep(Gpu.Rd.UniformBufferCreate((uint)bytes.Length, bytes));
        PostProfile.Mark("lamps of the crew");
        _pass.Uniforms(0, f.Uniforms).Texture(1, Gpu.Linear, f.Copy()).Texture(2, Gpu.Nearest, f.Depth).Uniforms(3, _buffer).Draw(f.Target, scissor: part);
    }

    private void Fill(FriendLamps l)
    {
        const int cones = FriendLamps.MaxCones, glows = FriendLamps.MaxGlows;
        for (var i = 0; i < cones; i++)
        {
            Set(i, l.Cones[i].Pos, l.Cones[i].Light);
            Set(cones + i, l.Cones[i].Dir, 0);
        }
        for (var i = 0; i < glows; i++)
        {
            Set(cones * 2 + i, l.Glows[i].Pos, l.Glows[i].Light);
            Set(cones * 2 + glows + i, l.Glows[i].Dir, 0);
        }
        Set(Rows - 4, l.Ground, l.Air);
        Set(Rows - 3, l.Tint, l.Skip);
        Set(Rows - 2, l.Absorb, _turn);
        Set(Rows - 1, new DVec3(l.Spread.Edge, l.Spread.Full, 0), 0);
    }

    private void Set(int row, in DVec3 v, double w) => _rows[row] = new Vector4((float)v.X, (float)v.Y, (float)v.Z, (float)w);
}
