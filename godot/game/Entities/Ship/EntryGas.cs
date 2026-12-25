using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>Shock wave and wake of the entry, drawn from <see cref="EntryGlow"/>: heat of the class ShipFx in src/entities/ship/fx.ts.</summary>
public sealed class EntryGas(GameCore g, EntryGlow entry, Rid noise, Rid repeat)
{
    private readonly GpuPass _pass = new("ship_heat", PassBlend.Over);
    private readonly float[] _numbers = new float[32];

    public bool Visible => entry.Gas;

    /// <param name="place">The ship relative to the camera.</param>
    public void Late(in DVec3 place)
    {
        if (!Visible) return;
        var (x, y, z) = g.Ship.Quat.ToBasis();
        var (shock, wake) = g.Settings.Quality switch { "hoch" => (34, 14), "niedrig" => (18, 7), _ => (26, 10) };
        Row(0, place, entry.Strength * entry.Light);
        Row(1, x, entry.Gap);
        Row(2, y, entry.Wake);
        Row(3, z, entry.Width);
        Row(4, entry.LocalFlow, shock);
        Row(5, entry.Hot, wake);
        Row(6, entry.Middle, 0);
        Row(7, entry.Cool, 0);
    }

    private void Row(int i, in DVec3 v, double w) =>
        (_numbers[i * 4], _numbers[i * 4 + 1], _numbers[i * 4 + 2], _numbers[i * 4 + 3]) = ((float)v.X, (float)v.Y, (float)v.Z, (float)w);

    public void Draw(PostFrame f, long list, Rid target) =>
        _pass.Uniforms(0, f.Uniforms).Texture(1, Gpu.Nearest, f.Depth).Texture(2, repeat, noise).Draw(list, target, _numbers);
}
