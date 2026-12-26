using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>Cones of the landing lights in haze, see <see cref="LampHaze"/>: beam of the class ShipFx in src/entities/ship/fx.ts.</summary>
public sealed class LampCones(GameCore g)
{
    private readonly GpuPass _pass = new("lamp_haze", PassBlend.Over);
    private readonly float[] _numbers = new float[28];

    public bool Visible { get; private set; }

    /// <param name="place">The ship relative to the camera.</param>
    /// <param name="power">Of the lamps, 0…1.</param>
    public void Late(in DVec3 place, double power)
    {
        var fog = LampHaze.Density(g, power);
        Visible = fog > 0;
        if (!Visible) return;
        Row(0, place, LampHaze.Reach);
        for (var i = 0; i < 2; i++)
        {
            var lamp = g.Lamps[i];
            Row(1 + i, lamp.Position, Math.Cos(lamp.Angle * (1 - lamp.Penumbra)));
            Row(3 + i, (lamp.Target - lamp.Position).Normalized(), Math.Cos(lamp.Angle));
            Row(5 + i, lamp.Color * lamp.Intensity, i == 0 ? fog : 0);
        }
    }

    private void Row(int i, in DVec3 v, double w) =>
        (_numbers[i * 4], _numbers[i * 4 + 1], _numbers[i * 4 + 2], _numbers[i * 4 + 3]) = ((float)v.X, (float)v.Y, (float)v.Z, (float)w);

    public void Draw(PostFrame f, long list, Rid target) => _pass.Uniforms(0, f.Uniforms).Texture(1, Gpu.Nearest, f.Depth).Draw(list, target, _numbers);
}
