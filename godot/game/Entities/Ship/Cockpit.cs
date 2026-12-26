using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// Port of src/entities/ship/cockpit.ts: the cabin with displays that show real values, stick, lamps and panes. Only visible
/// in the cockpit view.
/// </summary>
public sealed class Cockpit
{
    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly ShipSystems _systems;
    private readonly ShipTelemetry _telemetry;
    private CockpitRig _rig = null!;
    private CockpitScreens _screens = null!;
    private string _objective = "", _hint = "", _radioWho = "", _radioText = "";
    private double _blink;
    private int _lastShown = -99;

    // After a cut the exposure is worthless until the meter has seen the new place.
    private bool _dark, _wasReset;
    private int _seen, _waited;

    public Node3D Root { get; } = new() { Name = "cockpit", Visible = false };
    public bool Ready { get; private set; }
    /// <summary>Power on board, 0…1.</summary>
    public double Power { get; set; } = 1;
    /// <summary>Acceleration the pilot feels, in ship axes, m/s².</summary>
    public DVec3 Felt { get; private set; }
    public ShipTelemetry Telemetry => _telemetry;
    public CockpitScreens Screens => _screens;
    /// <summary>Light and moving parts; null while loading.</summary>
    internal CockpitRig? Rig => Ready ? _rig : null;
    /// <summary>Displays and exposure have settled after a cut.</summary>
    public bool Settled => !_dark && _screens.Settled;

    public Cockpit(GameCore game, RenderHost host, ShipSystems systems)
    {
        g = game;
        _host = host;
        _systems = systems;
        _telemetry = new ShipTelemetry(g, systems);
        g.Events.On("objective", (ObjectiveChange? o) =>
        {
            (_objective, _hint) = (Plain(o?.Text), Plain(o?.Hint));
            if (Ready) _screens.SetObjective(_objective, _hint);
        });
        g.Events.On("say", (SayStart? said) =>
        {
            if (said is null || Lines.Find(said.Id) is not { } line) return;
            _radioWho = line.Who switch { "lot" => "LOT", "falk" => "FALK · DARMSTADT", "mika" => "MIKA", _ => line.Who.ToUpperInvariant() };
            _radioText = line.Text;
            if (Ready) _screens.SetRadio(_radioWho, _radioText);
        });
    }

    /// <summary>Without the marks for emphasis; LEER is the space bar.</summary>
    private static string Plain(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var plain = text.Replace("*", "").Replace("_", "");
        if (Loc.En) plain = plain.Replace("LEER  ", "SPACE  ");
        return string.Join(' ', plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public async GameTask Load()
    {
        var model = await ModelMaterials.Load("ship/cockpit.glb", CockpitRig.ShaderFor);
        _screens = new CockpitScreens(Root, g.Settings.Quality switch { "hoch" => 1.2, "niedrig" => 0.8, _ => 1 });
        _screens.SetObjective(_objective, _hint);
        if (_radioText.Length > 0) _screens.SetRadio(_radioWho, _radioText);
        _rig = new CockpitRig(model, _screens);
        Root.AddChild(model);
        Ready = true;
    }

    /// <summary>Takes everything of canvas out of the cabin that lies inside this box, in axes of the cabin. The mesh of the model stays whole.</summary>
    internal void Clear(Aabb box)
    {
        if (Root.FindChild("cabin_canvas", true, false) is not MeshInstance3D { Mesh: ArrayMesh whole } node) return;
        var left = new ArrayMesh();
        for (var i = 0; i < whole.GetSurfaceCount(); i++)
        {
            var arrays = whole.SurfaceGetArrays(i);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var kept = new List<int>(indices.Length);
            for (var t = 0; t + 2 < indices.Length; t += 3)
            {
                if (Inside(indices[t]) && Inside(indices[t + 1]) && Inside(indices[t + 2])) continue;
                kept.AddRange([indices[t], indices[t + 1], indices[t + 2]]);
            }
            arrays[(int)Mesh.ArrayType.Index] = kept.ToArray();
            left.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            left.SurfaceSetMaterial(i, whole.SurfaceGetMaterial(i));
            GC.KeepAlive(arrays);   // see MeshArrays

            bool Inside(int p) => box.HasPoint(node.Transform * points[p]);
        }
        node.Mesh = left;
    }

    /// <summary>Simulation: displays only while they are seen.</summary>
    /// <param name="dt">Seconds.</param>
    /// <param name="show">The camera sits in the cockpit.</param>
    /// <param name="accel">Acceleration of the flight model in ship axes.</param>
    public void Update(double dt, bool show, in DVec3 accel)
    {
        var s = g.Ship;
        Root.Visible = show && Ready;
        Feel(dt, accel);
        if (!Root.Visible) return;
        _telemetry.Update(dt, Felt.Length);
        _screens.Power = Power;
        // After a longer look from outside all displays are out of date.
        if (g.FrameNo - _lastShown > 30) _screens.Refresh();
        _lastShown = g.FrameNo;
        _screens.Update(dt, _telemetry);

        _blink += dt;
        var lamps = _rig.Lamp;
        var on = MathX.Saturate(Power * 3);
        lamps[0] = on * (s.Gear > 0.99 ? 1 : s.Gear > 0.01 ? (_blink % 0.5 < 0.25 ? 1 : 0.1) : 0);
        lamps[1] = on * (s.Lights ? 1 : 0);
        lamps[2] = on * (g.Mode == "cruise" ? 1 : 0);
        lamps[3] = on * (s.Warnings.Count > 0 || s.Fuel < 0.25 ? 1 : 0);
        lamps[4] = on * ((s.HullHeat > 0.6 || s.Warnings.Contains("SINKRATE")) && _blink % 0.6 < 0.3 ? 1 : 0);
        // Lamp test while the power comes up
        if (Power is > 0.02 and < 0.9) Array.Fill(lamps, MathX.Saturate((Power - 0.3) * 6));
    }

    /// <summary>Catches up with the present state without drawing.</summary>
    public void Settle(double dt)
    {
        Feel(dt, DVec3.Zero);
        _telemetry.Update(dt, Felt.Length);
        _rig.Settle(dt, Felt);
    }

    /// <summary>Acceleration of the path minus gravity: nothing in free fall. The computer hovers against gravity.</summary>
    private void Feel(double dt, in DVec3 accel)
    {
        var s = g.Ship;
        if (g.Mode == "cruise")
        {
            Felt = new DVec3(0, 0, -9.81 * 0.35 * s.ThrMain);
            return;
        }
        var gravity = g.World.Ref.Mu / s.Pos.LengthSq;
        var carried = s.Landed ? 1 : MathX.Saturate((_systems.Lift + _systems.Thrust[1]) * 13 / Math.Max(0.3, gravity)) * MathX.Smoothstep(6e4, 3e4, s.Alt);
        var want = s.Pos.Normalized().Rotate(s.Quat.Inverse()) * (gravity * carried);
        if (!s.Landed) want += accel.ClampLength(0, 30);
        Felt = Felt.Lerp(want, 1 - Math.Exp(-dt * 9));
    }

    /// <summary>Light and moving parts, when the ship has its place.</summary>
    /// <param name="dt">Seconds.</param>
    /// <param name="eye">True position of the eye point, where the origin of the cabin lies.</param>
    /// <param name="heat">Glow of the air outside, 0…1.</param>
    public void Late(double dt, in DVec3 eye, double heat)
    {
        if (!Root.Visible) return;
        var s = g.Ship;
        _host.Place(Root, eye, s.Quat);
        _rig.FloodLevel = 1.2 + 6.8 * MathX.Saturate(Power * 1.6 - 0.4);
        _rig.LegendLevel = 0.55 * MathX.Saturate(Power * 2);
        var stick = s.Landed ? DVec3.Zero : new DVec3(-s.Rate.X * 0.9, -s.Rate.Y * 0.9, -s.Rate.Z * 1.2);
        var throttle = Math.Max(Math.Max(s.Throttle, g.Mode == "cruise" ? s.ThrMain : 0), _systems.Thrust[1]);
        _rig.Update(g, dt, eye - g.World.Camera, MatchEye(), Power, heat, Felt, stick, throttle);
    }

    /// <summary>
    /// Exposure of the last picture. After a cut it means nothing: the displays stay dark until the meter has seen the new
    /// place, then it measures afresh with them.
    /// </summary>
    private EyeMatch MatchEye()
    {
        var p = g.Pipeline;
        var results = _host.Post.Measured.Results;
        var reset = p.ResetExposure;
        if (reset && !_wasReset && !_dark)
        {
            _dark = true;
            _seen = results;
            _waited = 0;
        }
        _wasReset = reset;
        // One answer may still belong to the picture before the cut. Without a meter (tests) time ends the wait.
        if (_dark)
        {
            p.ResetExposure = true;
            _wasReset = true; // our own wish is not another cut, also if the game steps several times before the next picture
            if (results >= _seen + 2 || ++_waited > 12) _dark = false;
        }
        return new EyeMatch(p.Exposure * p.ExposureBias * p.SceneGain * (_dark ? 1e3 : 1), p.RefLum);
    }
}
