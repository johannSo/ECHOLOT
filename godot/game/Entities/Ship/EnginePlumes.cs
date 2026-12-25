using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// Exhaust of main engines, lift engines and attitude jets: port of thrusters() in src/entities/shipView.ts and of the
/// plumes in src/entities/ship/fx.ts. One draw call; only nozzles that burn are in it.
/// </summary>
public sealed class EnginePlumes
{
    private const int Stride = 16;   // rows of a 3 x 4 matrix and four numbers of our own
    private enum Kind { Main, Lift, Jet }

    private sealed class Nozzle(Port port, Kind kind, int index)
    {
        public readonly Port Port = port;
        public readonly Kind Kind = kind;
        public readonly double Radius = kind switch { Kind.Main => 0.76, Kind.Lift => 0.335, _ => 0.055 };
        public readonly double Random = index * 0.618 % 1, Phase = index * 0.377 % 1;
        /// <summary>Lever for turning: position × thrust, in units of 7 m.</summary>
        public readonly DVec3 Lever = port.Pos.Cross(-port.Dir) * (1 / 7.0);
        public double Level;
    }

    private static readonly StringName Near = "uNear", Air = "uAir", Bright = "uBright", Steps = "uSteps";

    private readonly GameCore g;
    private readonly ShipSystems _systems;
    private readonly List<Nozzle> _nozzles = [];
    private readonly MultiMesh _mesh;
    private readonly ShaderMaterial _material = new() { Shader = ModelMaterials.Shader("ship_plume") };
    private readonly float[] _rows;
    private int _steps;

    /// <summary>Child of the ship's node.</summary>
    public MultiMeshInstance3D Node { get; }
    /// <summary>Something burns.</summary>
    public bool Burning { get; private set; }

    public EnginePlumes(GameCore game, ShipSystems systems, IEnumerable<Port> ports)
    {
        g = game;
        _systems = systems;
        foreach (var port in ports)
        {
            var kind = port.Name.StartsWith("eng_main") ? Kind.Main : port.Name.StartsWith("eng_lift") ? Kind.Lift : Kind.Jet;
            if (kind == Kind.Jet && !port.Name.StartsWith("rcs_")) continue;
            _nozzles.Add(new Nozzle(port, kind, _nozzles.Count));
        }
        _mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = new BoxMesh { Size = Vector3.One }, InstanceCount = _nozzles.Count, VisibleInstanceCount = 0 };
        _rows = new float[_nozzles.Count * Stride];
        Node = new MultiMeshInstance3D
        {
            Name = "plumes", Multimesh = _mesh, MaterialOverride = _material, Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(-30, -30, -20, 60, 60, 60),
        };
        // In front of the dust and the marks on the ground
        _material.RenderPriority = 20;
    }

    /// <summary>Thrust of every nozzle.</summary>
    public void Update(double dt)
    {
        var s = g.Ship;
        var flying = g.Mode == "flight" && !s.Landed;
        int main = 0, any = 0;
        foreach (var n in _nozzles)
        {
            switch (n.Kind)
            {
                case Kind.Main:
                    n.Level = _systems.Thrust[main++];
                    break;
                case Kind.Lift:
                    var trim = _systems.Lift > 0.02 ? (s.RcsRot.X * -Math.Sign(n.Port.Pos.Z) - s.RcsRot.Z * -Math.Sign(n.Port.Pos.X)) * 0.12 : 0;
                    n.Level = MathX.Clamp(_systems.Lift * (1 + trim), 0, 1);
                    break;
                default:
                    Jet(n, s, flying, dt);
                    break;
            }
            if (n.Level >= 0.004) any++;
        }
        Burning = any > 0;
    }

    /// <summary>A jet fires as far as its force or its lever helps; small needs come as single pulses.</summary>
    private void Jet(Nozzle n, ShipState s, bool flying, double dt)
    {
        double want = 0;
        if (flying)
        {
            var d = n.Port.Dir;
            var force = -(d.X * s.Rcs.X - d.Y * s.Rcs.Y + d.Z * s.Rcs.Z);
            var turn = n.Lever.Dot(s.RcsRot);
            want = Math.Max(0, force) * 0.9 + Math.Max(0, turn) * 1.1;
            if (want < 0.07) want = 0;
            else if (want > 0.55) want = Math.Min(1, want);
            else want = (g.Time * 5.5 + n.Phase) % 1 < want * 1.7 ? 0.75 : 0;
        }
        if (dt > 0) n.Level = MathX.Damp(n.Level, want, want > n.Level ? 45 : 22, dt);
        if (n.Level < 0.01) n.Level = 0;
    }

    /// <summary>Hands the burning nozzles over.</summary>
    /// <param name="day">Daylight at the ship, 0…1.</param>
    public void Late(double day)
    {
        Node.Visible = Burning;
        if (!Burning) return;
        var count = 0;
        foreach (var n in _nozzles)
        {
            if (n.Level < 0.004) continue;
            var z = n.Port.Dir;
            var x = z.Cross(Math.Abs(z.Y) < 0.9 ? DVec3.UnitY : DVec3.UnitX).Normalized();
            var y = z.Cross(x);
            var p = n.Port.Pos;
            Span<double> row = [x.X, y.X, z.X, p.X, x.Y, y.Y, z.Y, p.Y, x.Z, y.Z, z.Z, p.Z, n.Radius, n.Level, (double)n.Kind, n.Random];
            for (var i = 0; i < Stride; i++) _rows[count * Stride + i] = (float)row[i];
            count++;
        }
        RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), _rows);
        _mesh.VisibleInstanceCount = count;

        var pressure = g.Ship.Pressure;
        var steps = g.Settings.Quality switch { "hoch" => 18, "niedrig" => 9, _ => 13 };
        if (steps != _steps) _material.SetShaderParameter(Steps, _steps = steps);
        _material.SetShaderParameter(Near, (float)g.View.Near);
        _material.SetShaderParameter(Air, pressure > 1 ? (float)MathX.Smoothstep(1.7, 4.6, Math.Log10(pressure)) : 0f);
        _material.SetShaderParameter(Bright, (float)(g.Pipeline.RefLum * (0.35 + 0.65 * day)));
    }
}
