using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Crew;

/// <summary>
/// One of the others as it is drawn (class Fig in src/crew/figure.ts, everything that touches the picture): a copy of the shared model
/// with materials of its own, which carry the marks of the crew, moved only by a <see cref="FigurePose"/>.
/// </summary>
public sealed class CrewFigure
{
    private static readonly StringName Colour = "crColor", Rings = "crRings", Line = "crLine", Face = "crFace", Seen = "crSeen", HeadTurn = "crHeadTurn", HeadPlace = "crHeadPlace", CutHeight = "uCutHeight";
    /// <summary>Half the edge of the largest cascade the shadow is drawn into, m (cascades 0 and 1 of the browser version).</summary>
    private static readonly Vector2 Cast = new(0, 100);
    /// <summary>Order among the transparent things: the pane comes after marks on the ground.</summary>
    private const int PanePriority = 12;

    private readonly Node3D _model;
    private readonly Skeleton3D _rig;
    private readonly int[] _bones;
    private readonly int _head;
    private readonly Transform3D _headRest;
    private readonly List<ShaderMaterial> _materials = [], _faces = [];
    private readonly List<(MeshInstance3D Node, int Shape)> _lids = [];
    private readonly List<Node3D> _front = [];
    private readonly Node3D _gold;
    private readonly MeshInstance3D _display;
    private readonly Node3D? _scanner;
    private readonly Glow _displayLight, _lamps;
    private readonly Glow? _screen;
    private double _blink = -1, _seen = -1, _line = -1, _faceLight = -1;

    /// <summary>Origin = feet, axes of the figure.</summary>
    public Node3D Root { get; }
    public ContactShadow? Spots { get; }
    public Who Who { get; }
    /// <summary>All materials that are lit, for the light of the cabin.</summary>
    public IReadOnlyList<ShaderMaterial> Materials => _materials;

    /// <param name="cabin">Lit by the cabin instead of the world, and without a shadow.</param>
    /// <param name="badge">Picture of the display on the chest.</param>
    public CrewFigure(CrewModels models, FigureModel model, Who who, bool cabin, Texture2D badge)
    {
        Who = who;
        Root = new Node3D { Name = (cabin ? "mate_" : "friend_") + who.Id(), Visible = false };
        _model = (Node3D)models.Template.Duplicate();
        Root.AddChild(_model);
        _rig = CrewModels.Find<Skeleton3D>(_model, "Skeleton3D");
        _bones = [.. model.Names.Select(name => _rig.FindBone(name))];
        _head = _rig.FindBone("head");
        _headRest = _rig.GetBoneGlobalRest(_head);

        var kind = cabin ? "crew_cabin_" : "crew_";
        var colour = CrewModels.Linear(CrewTables.ColorOf(who));
        var copies = new Dictionary<Material, ShaderMaterial>();
        ShaderMaterial? hard = null, display = null;
        foreach (var node in _model.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>())
        {
            var source = (ShaderMaterial)node.Mesh.SurfaceGetMaterial(0);
            var name = source.ResourceName;
            var part = name.StartsWith("suit_hard") ? "hard" : name.StartsWith("suit_soft") ? "soft" : name.StartsWith("skin") || name.StartsWith("eyes") ? "face" : name.StartsWith("visor_clear") ? "glass" : "plain";
            if (!copies.TryGetValue(source, out var own))
            {
                copies[source] = own = ModelMaterials.Copy(source, kind + part);
                own.SetShaderParameter(Colour, colour);
                own.SetShaderParameter(Rings, (float)((int)who + 1));
                own.SetShaderParameter(CutHeight, 99f);
                _materials.Add(own);
            }
            if (part == "hard") hard = own;
            if (part == "face") _faces.Add(own);
            if (part == "glass") own.RenderPriority = PanePriority;
            if (name.StartsWith("skin")) own.SetShaderParameter(ModelMaterials.Color, CrewModels.SkinOf(who));
            if (name.Contains("display"))
            {
                display = own;
                own.SetShaderParameter(ModelMaterials.EmissiveMap, badge);
            }
            var suit = part is "hard" or "soft";
            if (part == "soft") node.Mesh = models.Soft;
            if (part == "hard") (node.Mesh, node.Skin) = cabin && models.HardSeated is { } fine ? (fine.Mesh, fine.Skin) : (models.Hard, node.Skin);
            node.MaterialOverride = own;
            node.CastShadow = suit && !cabin && models.Caster is null ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            // The box of a skinned mesh does not follow its bones; its points reach from -1 to 1.
            if (node.Skin is not null) node.CustomAabb = new Aabb(-2, -2, -2, 4, 4, 4);
            if (node.FindBlendShapeByName("blink") is var shape and >= 0) _lids.Add((node, shape));
        }
        if (!cabin && models.Caster is { } caster) _rig.AddChild(Shadow(caster));
        _lamps = new Glow(hard ?? throw new InvalidDataException("the figure lacks suit_hard"));
        _displayLight = new Glow(display ?? throw new InvalidDataException("the figure lacks suit_display"));
        _gold = CrewModels.Find<Node3D>(_model, "visor_gold");
        _display = CrewModels.Find<MeshInstance3D>(_model, "suit_display");
        _front.AddRange([CrewModels.Find<Node3D>(_model, "face"), CrewModels.Find<Node3D>(_model, "eyes"), CrewModels.Find<Node3D>(_model, "visor_clear")]);
        if (models.Scanner is { } device && _model.FindChild("tool_R", true, false) is Node3D hand)
        {
            _scanner = (Node3D)device.Duplicate();
            _scanner.Visible = false;
            foreach (var node in _scanner.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>())
            {
                node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                if (!node.Name.ToString().Contains("screen")) continue;
                var own = (ShaderMaterial)node.GetActiveMaterial(0).Duplicate();
                node.MaterialOverride = own;
                _screen = new Glow(own);
            }
            hand.AddChild(_scanner);
        }
        if (cabin) return;
        Spots = new ContactShadow();
        Root.AddChild(Spots.Node);
    }

    private static MeshInstance3D Shadow(SkinnedPart caster)
    {
        var material = new ShaderMaterial { Shader = ModelMaterials.Shader("shadow_caster") };
        material.SetShaderParameter("uCast", Cast);
        return new MeshInstance3D
        {
            Name = "shadow", Mesh = caster.Mesh, Skin = caster.Skin, Skeleton = "..", MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
            CustomAabb = new Aabb(-2, -2, -2, 4, 4, 4),
        };
    }

    /// <summary>Takes over the pose of this frame. The caller places <see cref="Root"/>.</summary>
    /// <param name="seen">Faded in, 0…1.</param>
    /// <param name="screens">Factor for what glows on the suit by itself, see <see cref="EyeMatch"/>.</param>
    public void Show(FigurePose pose, double seen, double screens = 1)
    {
        _model.Transform = new Transform3D(pose.ModelQuat.ToGodotBasis(), pose.ModelPos.ToGodot());
        for (var i = 0; i < _bones.Length; i++)
        {
            if (_bones[i] < 0) continue;
            _rig.SetBonePosePosition(_bones[i], pose.NodePos[i].ToGodot());
            _rig.SetBonePoseRotation(_bones[i], pose.NodeQuat[i].ToGodot());
        }
        if (_gold.Visible != pose.GoldVisible) _gold.Visible = pose.GoldVisible;
        if (pose.GoldVisible) _gold.Quaternion = new Quaternion(Vector3.Right, (float)pose.GoldAngle);
        foreach (var part in _front) if (part.Visible != pose.FaceVisible) part.Visible = pose.FaceVisible;
        if (_display.Visible != pose.DisplayVisible) _display.Visible = pose.DisplayVisible;
        if (_scanner is not null && _scanner.Visible != pose.ScannerVisible) _scanner.Visible = pose.ScannerVisible;
        if (pose.FaceVisible)
        {
            HeadBack();
            if (pose.Blink != _blink)
            {
                _blink = pose.Blink;
                foreach (var (node, shape) in _lids) node.SetBlendShapeValue(shape, (float)_blink);
            }
        }
        _displayLight.Set(pose.DisplayLight * screens);
        _screen?.Set(pose.ScreenLight);
        _lamps.Set(pose.LampLight * screens);
        Spread(Seen, seen, ref _seen);
        Spread(Line, pose.LineLight, ref _line);
        Spread(Face, pose.FaceLight, ref _faceLight);
        Spots?.Show(pose.SpotsVisible, pose.Spots);
    }

    private void Spread(StringName name, double value, ref double last)
    {
        if (value == last) return;
        last = value;
        foreach (var m in _materials) RenderingServer.MaterialSetParam(m.GetRid(), name, (float)value);
    }

    /// <summary>The light in the ring of the visor lies in the rest pose: how the head gets back there.</summary>
    private void HeadBack()
    {
        var back = _headRest * _rig.GetBoneGlobalPose(_head).AffineInverse();
        var turn = back.Basis.GetRotationQuaternion();
        foreach (var m in _faces)
        {
            RenderingServer.MaterialSetParam(m.GetRid(), HeadTurn, new Vector4(turn.X, turn.Y, turn.Z, turn.W));
            RenderingServer.MaterialSetParam(m.GetRid(), HeadPlace, back.Origin);
        }
    }

    /// <summary>Something in the left hand, or null; the figure keeps the node.</summary>
    public Node3D? Cargo
    {
        get => _cargo;
        set
        {
            _cargo?.QueueFree();
            _cargo = value;
            if (value is not null) Root.AddChild(value);
        }
    }
    private Node3D? _cargo;

    public void PlaceCargo(FigurePose pose)
    {
        if (_cargo is null) return;
        if (_cargo.Visible != pose.CargoVisible) _cargo.Visible = pose.CargoVisible;
        _cargo.Transform = new Transform3D(pose.CargoQuat.ToGodotBasis(), pose.CargoPos.ToGodot());
    }
}
