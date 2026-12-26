using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Gear;

/// <summary>
/// One prospector (props/schuerfer.glb) in the scene: port of build and of what animate does with the nodes in
/// src/entities/schuerfer.ts. How the parts stand comes from <see cref="MachineMotion"/>.
/// </summary>
public sealed class ProspectorModel : IDisposable
{
    public const string File = "props/schuerfer.glb";
    /// <summary>Name of the metal in the model, and the shader with the dust for it.</summary>
    private const string Metal = "schuerfer", Lamp = "lampe";
    /// <summary>Order among the transparent marks, see MachineSparksView.</summary>
    private const int ContactPriority = 7;
    /// <summary>Light of the glass of the lamp in shares of RefLum. The picture turns every overexposed colour white, so it stays below.</summary>
    private const double GlassLight = 0.36;

    private static readonly StringName Place = "uRoot", Turn = "uRootTurn", Dust = "uDust", Stands = "uF";
    private static readonly string[] WheelNames = ["rad_L1", "rad_L2", "rad_L3", "rad_R1", "rad_R2", "rad_R3"];
    private static readonly string[] FootNames = ["fuss_1", "fuss_2", "fuss_3", "fuss_4"];

    private readonly Node3D _hull, _hammer, _horn, _battery;
    private readonly Node3D[] _wheels, _feet, _leaves;
    private readonly float[] _wheelY, _feetY;
    private readonly float _hammerY;
    private readonly ShaderMaterial _metal, _glass, _contact;
    private readonly Glow _glow;
    private double _stood = double.NaN;
    private string _style = "";

    public Node3D Root { get; }
    public Prospector Machine { get; }

    /// <summary>Which materials get a shader of their own.</summary>
    public static string? ShaderFor(string material) => material == Metal ? "machine_dust" : null;

    /// <param name="source">The loaded model; it is copied, meshes stay shared.</param>
    /// <param name="machine">What it shows.</param>
    public ProspectorModel(Node3D source, Prospector machine)
    {
        Machine = machine;
        Root = (Node3D)source.Duplicate();
        Root.Name = "Prospector_" + machine.Id;
        Root.Transform = Transform3D.Identity;
        _hull = Part("rumpf");
        (_hammer, _horn, _battery) = (Part("hammer"), Part("trichter"), Part("batterie"));
        _wheels = [.. WheelNames.Select(Part)];
        _feet = [.. FootNames.Select(Part)];
        _leaves = [.. Enumerable.Range(0, MachineMotion.Leaves).Select(i => Part("blatt_" + i))];
        // The feet hang on the hull, so that they move with its springs.
        foreach (var foot in _feet)
        {
            foot.Owner = null;
            foot.Reparent(_hull, false);
        }
        (_wheelY, _feetY, _hammerY) = ([.. _wheels.Select(w => w.Position.Y)], [.. _feet.Select(f => f.Position.Y)], _hammer.Position.Y);

        ShaderMaterial? metal = null, glass = null;
        foreach (var node in Root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = (MeshInstance3D)node;
            var name = mesh.Name.ToString();
            var casts = name is "rumpf" or "trichter" || name.StartsWith("rad", StringComparison.Ordinal) || name.StartsWith("blatt", StringComparison.Ordinal);
            mesh.CastShadow = casts ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            var own = (ShaderMaterial)mesh.GetActiveMaterial(0);
            mesh.MaterialOverride = own.ResourceName == Lamp ? glass ??= (ShaderMaterial)own.Duplicate() : metal ??= (ShaderMaterial)own.Duplicate();
        }
        (_metal, _glass) = (metal!, glass!);
        // Dark glass: in the sun every colour would be pale otherwise.
        _glass.SetShaderParameter(ModelMaterials.Color, new Vector4(0.1f, 0.09f, 0.08f, 1));
        _glow = new Glow(_glass);
        _contact = new ShaderMaterial { Shader = ModelMaterials.Shader("machine_contact"), RenderPriority = ContactPriority };
        Root.AddChild(new MeshInstance3D
        {
            Name = "contact", Mesh = new PlaneMesh { Size = new Vector2(2.2f, 2.8f) }, MaterialOverride = _contact, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private Node3D Part(string name) => Root.FindChild(name, true, false) as Node3D ?? throw new InvalidOperationException($"{File} has no {name}");

    /// <summary>Moves the parts, when the machine has its place in the scene.</summary>
    public void Update(MachineMotion m, in DVec3 lamp, double bright, double refLum, BodyDef body)
    {
        var x = Vector3.Right;
        for (var i = 0; i < _wheels.Length; i++)
        {
            Lift(_wheels[i], _wheelY[i] + m.WheelY[i]);
            _wheels[i].Quaternion = new Quaternion(x, (float)(m.WheelTurn[i] % Math.Tau));
        }
        Lift(_hull, m.Rise);
        _hull.Quaternion = new Quaternion(x, (float)m.Pitch) * new Quaternion(Vector3.Back, (float)m.Roll);
        for (var i = 0; i < _feet.Length; i++) Lift(_feet[i], _feetY[i] + m.FeetY);
        Lift(_hammer, _hammerY + m.HammerY);
        _horn.Quaternion = new Quaternion(Vector3.Up, (float)m.HornYaw) * new Quaternion(x, (float)m.HornPitch);
        for (var i = 0; i < _leaves.Length; i++) _leaves[i].Quaternion = new Quaternion(x, (float)m.LeafTurn[i]);
        if (_battery.Visible != Machine.Battery) _battery.Visible = Machine.Battery;
        _glow.Set(lamp * (bright * GlassLight * refLum));
        if (m.Foot != _stood) _contact.SetShaderParameter(Stands, (float)(_stood = m.Foot));
        _metal.SetShaderParameter(Place, Root.Position);
        _metal.SetShaderParameter(Turn, Root.Quaternion.Inverse());
        if (_style == body.Style) return;
        _style = body.Style ?? "";
        var tint = Looks.Get(body.Style).Tint;
        _metal.SetShaderParameter(Dust, new Vector3((float)tint[0], (float)tint[1], (float)tint[2]) * 1.12f);
    }

    private static void Lift(Node3D node, double y) => node.Position = node.Position with { Y = (float)y };

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(Root)) Root.Free();
        _metal.Dispose();
        _glass.Dispose();
        _contact.Dispose();
    }
}
