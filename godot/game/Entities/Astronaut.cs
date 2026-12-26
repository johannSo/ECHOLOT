using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Entities.Crew;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>
/// Port of src/entities/astronaut.ts, the part that draws: the suit with its skeleton, moved only by <see cref="AstronautPose"/>
/// (system "astronaut"), visor, scanner and the soft shadow below the feet.
/// </summary>
public sealed class Astronaut : IRenderPart
{
    /// <summary>In first person nothing above this height of the rest pose is drawn.</summary>
    private const float NeckCut = 1.45f, NoCut = 99;
    private static readonly StringName CutHeight = "uCutHeight";

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly AstronautPose _pose;
    private readonly Node3D _root = new() { Name = "Astronaut", Visible = false };
    private readonly ContactShadow _spots = new();
    private readonly List<(MeshInstance3D Node, int Shape)> _lids = [];
    /// <summary>Face, eyes and pane: not drawn in first person.</summary>
    private readonly List<Node3D> _head = [];
    private readonly List<ShaderMaterial> _suit = [];
    private Node3D? _model, _gold, _scanner, _emitter, _cargo;
    private Skeleton3D _rig = null!;
    /// <summary>Bone of every node of the pose, −1 for the others.</summary>
    private int[] _bones = [];
    private Glow? _display, _screen, _lamps;
    private bool _loading, _first;
    private double _blink = -1, _line = -1;
    private string _path = "";
    // Marks of the crew
    private static readonly StringName Line = "crLine";
    private GameTask<(ArrayMesh Soft, ArrayMesh Hard)>? _marks;
    private bool _marked;
    private Who? _who;

    public Astronaut(GameCore game, RenderHost host, AstronautPose pose)
    {
        (g, _host, _pose) = (game, host, pose);
        host.AddChild(_root);
        _root.AddChild(_spots.Node);
        // Now and not only after landing, as the browser version does to save downloads: the large textures would make the
        // picture stop. If it fails, the next landing tries again.
        Load();
        g.Events.On("touchdown", _ => Load());
        g.Events.On<ModeChange>("mode", e =>
        {
            if (e.To == "eva") Load();
        });
    }

    /// <summary>Reference pictures wait for the figure.</summary>
    public bool Ready => g.Mode != "eva" || _model is not null && _scanner is not null;

    /// <summary>Something in the left hand, with its origin at the handle, or null. The caller keeps the node.</summary>
    public Node3D? Cargo
    {
        get => _cargo;
        set
        {
            if (_cargo is not null) _root.RemoveChild(_cargo);
            _cargo = value;
            if (value is not null) _root.AddChild(value);
        }
    }

    // ---------- Loading ----------

    private sealed record Parts(FigureModel Figure, ArrayMesh Soft, ArrayMesh Hard);

    private static Parts Make(string path)
    {
        var bytes = Assets.Bytes(path);
        using var file = new GlbFile(bytes);
        // The height in the rest pose has to go along with every point; the imported meshes lack it.
        return new Parts(new FigureModel(bytes, Assets.Bytes("astronaut/clips.json")), file.Mesh("suit_soft").ToGodot(tangents: true), file.Mesh("suit_hard").ToGodot(tangents: true));
    }

    private async void Load()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            var path = _path = g.Settings.Quality == "niedrig" ? "astronaut/astronaut_lod1.glb" : "astronaut/astronaut.glb";
            var model = ModelMaterials.Load(path, name => name.StartsWith("suit_soft") || name.StartsWith("suit_hard") ? "suit" : null);
            var scanner = ModelMaterials.Load("astronaut/scanner.glb");
            var parts = await Assets.Run(() => Make(path));
            Take(await model, parts);
            AddScanner(await scanner);
            await Prepare();
        }
        catch (Exception e)
        {
            g.Warn("figure", e);
            _loading = false;
        }
    }

    /// <summary>Draws everything once, so that nothing has to be compiled when the figure first steps out.</summary>
    private GameTask Prepare()
    {
        var model = (Node3D)_model!.Duplicate();
        foreach (var node in model.FindChildren("*", nameof(Node3D), true, false).Cast<Node3D>()) node.Visible = true;
        return WarmUp.Draw(_host, model, (Node3D)_spots.Node.Duplicate());
    }

    private void Take(Node3D model, Parts parts)
    {
        T Node<T>(string name) where T : Node => model.FindChild(name, true, false) as T ?? throw new InvalidDataException("the figure lacks " + name);
        _rig = Node<Skeleton3D>("Skeleton3D");
        Node<AnimationPlayer>("AnimationPlayer").Free();
        foreach (var (name, mesh) in new[] { ("suit_soft", parts.Soft), ("suit_hard", parts.Hard) })
        {
            var node = Node<MeshInstance3D>(name);
            var material = (ShaderMaterial)node.Mesh.SurfaceGetMaterial(0);
            mesh.SurfaceSetMaterial(0, material);
            node.Mesh = mesh;
            _suit.Add(material);
        }
        foreach (var node in model.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>())
        {
            node.CastShadow = node.Name.ToString().StartsWith("suit_") && node.Skin is not null ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            // The box of a skinned mesh does not follow its bones; its points reach from -1 to 1.
            if (node.Skin is not null) node.CustomAabb = new Aabb(-2, -2, -2, 4, 4, 4);
            if (node.FindBlendShapeByName("blink") is var shape and >= 0) _lids.Add((node, shape));
        }
        _gold = Node<Node3D>("visor_gold");
        var pane = Node<MeshInstance3D>("visor_clear");
        ((ShaderMaterial)pane.GetActiveMaterial(0)).RenderPriority = 12;
        _head.AddRange([Node<Node3D>("face"), Node<Node3D>("eyes"), pane, Node<Node3D>("visor_gold_mesh")]);
        _display = new Glow(ModelMaterials.Find(model, "suit_display")[0]);
        _lamps = new Glow(ModelMaterials.Find(model, "suit_hard")[0]);

        _pose.Load(parts.Figure);
        _bones = [.. parts.Figure.Names.Select(name => _rig.FindBone(name))];
        _root.AddChild(model);
        _model = model;
        _first = false;
    }

    private void AddScanner(Node3D scanner)
    {
        foreach (var node in scanner.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>())
        {
            if (node.Name == "scanner_screen") _screen = new Glow((ShaderMaterial)node.GetActiveMaterial(0));
        }
        scanner.Visible = false;
        ((Node3D)_model!.FindChild("tool_R", true, false)).AddChild(scanner);
        _scanner = scanner;
        _emitter = scanner.FindChild("scanner_emitter", true, false) as Node3D;
        _pose.HasScanner = true;
    }

    // ---------- Marks of the crew ----------

    /// <summary>
    /// The same bands and the same line at the helmet as on the others (mine() in src/crew/figures.ts). Only called with a crew: alone the
    /// suit keeps its own meshes and shader.
    /// </summary>
    /// <param name="line">Luminance of the line.</param>
    internal void Wear(Who who, double line)
    {
        if (_model is null) return;
        if (_marks is null) Paint();
        if (!_marked) return;
        if (_who != who)
        {
            _who = who;
            foreach (var m in _suit)
            {
                m.SetShaderParameter("crColor", CrewModels.Linear(CrewTables.ColorOf(who)));
                m.SetShaderParameter("crRings", (float)((int)who + 1));
            }
            foreach (var m in ModelMaterials.Find(_model, "skin")) m.SetShaderParameter(ModelMaterials.Color, CrewModels.SkinOf(who));
        }
        if (line == _line) return;
        _line = line;
        foreach (var m in _suit) RenderingServer.MaterialSetParam(m.GetRid(), Line, (float)line);
    }

    private async void Paint()
    {
        try
        {
            var path = _path;
            var parts = await (_marks = Assets.Run(() => MarkedParts(path)));
            foreach (var (name, mesh, shader) in new[] { ("suit_soft", parts.Soft, "crew_soft"), ("suit_hard", parts.Hard, "crew_hard") })
            {
                var node = (MeshInstance3D)_model!.FindChild(name, true, false);
                var material = (ShaderMaterial)node.Mesh.SurfaceGetMaterial(0);
                mesh.SurfaceSetMaterial(0, material);
                material.Shader = ModelMaterials.Shader(shader);
                node.Mesh = mesh;
            }
            _marked = true;
        }
        catch (Exception e)
        {
            g.Warn("marks on the suit", e);
        }
    }

    private static (ArrayMesh Soft, ArrayMesh Hard) MarkedParts(string path)
    {
        using var file = new GlbFile(Assets.Bytes(path));
        MeshData soft = file.Mesh("suit_soft"), hard = file.Mesh("suit_hard");
        return (soft.ToGodot(tangents: true, custom0: CrewModels.RestPlaces(soft)), hard.ToGodot(tangents: true, custom0: CrewModels.RestPlaces(hard)));
    }

    // ---------- Frame ----------

    /// <summary>Mouth of the scanner relative to the camera, or null without a visible one. Right after this part has had its FrameDone.</summary>
    public DVec3? Muzzle
    {
        get
        {
            if (_emitter is null || !_scanner!.Visible || !_root.Visible) return null;
            var at = _emitter.GlobalPosition;
            return new DVec3(at.X, at.Y, at.Z) - _host.Shift;
        }
    }

    /// <summary>After all Late: the pose of this frame is final.</summary>
    void IRenderPart.FrameDone(double real)
    {
        var visible = _model is not null && _pose.Visible;
        if (_root.Visible != visible) _root.Visible = visible;
        if (!visible) return;
        _host.Place(_root, _pose.RootPos, _pose.RootQuat);
        _model!.Transform = new Transform3D(_pose.ModelQuat.ToGodotBasis(), _pose.ModelPos.ToGodot());
        for (var i = 0; i < _bones.Length; i++)
        {
            if (_bones[i] < 0) continue;
            _rig.SetBonePosePosition(_bones[i], _pose.NodePos[i].ToGodot());
            _rig.SetBonePoseRotation(_bones[i], _pose.NodeQuat[i].ToGodot());
        }
        if (_pose.FirstPerson != _first) Switch(_pose.FirstPerson);
        Visor();
        if (_scanner is not null && _scanner.Visible != _pose.ScannerVisible) _scanner.Visible = _pose.ScannerVisible;
        if (_pose.Blink != _blink)
        {
            _blink = _pose.Blink;
            foreach (var (node, shape) in _lids) node.SetBlendShapeValue(shape, (float)_blink);
        }
        if (_cargo is not null)
        {
            _cargo.Visible = _pose.CargoVisible;
            _cargo.Transform = new Transform3D(_pose.CargoQuat.ToGodotBasis(), _pose.CargoPos.ToGodot());
        }
        var luminance = g.Pipeline.RefLum;
        _display!.Set(luminance * 0.35);
        _screen?.Set(luminance * 0.45);
        _lamps!.Set(g.Get<Eva>("eva")?.Lamp == true ? luminance * 9 : 0);
        _spots.Show(_pose.SpotsVisible, _pose.Spots);
    }

    private void Switch(bool first)
    {
        _first = first;
        foreach (var part in _head) part.Visible = !first;
        foreach (var m in _suit) m.SetShaderParameter(CutHeight, first ? NeckCut : NoCut);
    }

    private void Visor()
    {
        if (_gold!.Visible != _pose.GoldVisible) _gold.Visible = _pose.GoldVisible;
        if (_pose.GoldVisible) _gold.Quaternion = new Quaternion(Vector3.Right, (float)_pose.GoldAngle);
    }
}
