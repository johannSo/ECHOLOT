using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>
/// Draws what the story carries and leaves behind (props/horchposten.glb): the thing in the left hand, things put down
/// (src/story/carry.ts), single pieces of a stage (src/story/prop.ts), and the listening posts near the camera
/// (<see cref="Posts.Views"/>). Obstacles and places without rocks belong to those systems; only a single piece of a stage
/// keeps its rocks away here.
/// </summary>
/// <remarks>
/// Phase D8: preview of a post (<see cref="Posts.Session"/>), how it is folded while it is set up (<see cref="PostView.Shape"/>),
/// and the cables between posts and things put down (Carry.Standing.WireTo).
/// </remarks>
public sealed class Things : IRenderPart
{
    private const string Model = "props/horchposten.glb";
    /// <summary>Time in s the antenna takes to fold when it is picked up.</summary>
    private const double FoldTime = 0.8;
    private const double Near = 700;
    private static readonly StringName Fold = "uFold";

    /// <summary>Something that stands in the terrain.</summary>
    private sealed class Standing
    {
        public required object Key;
        public required Node3D Node;
        public required DVec3 Pos;
        public required DQuat Quat;
        public RockCircle? Circle;
        public Glow? Lamp;
        public bool Seen;
    }

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Astronaut _astronaut;
    private readonly AstronautPose _pose;
    private readonly List<Standing> _standing = [];
    private Node3D? _source, _held;
    private ShaderMaterial? _folding;
    private string? _heldKind;
    private double _fold;
    private bool _loading;

    public Things(GameCore game, RenderHost host, Astronaut astronaut, AstronautPose pose) => (g, _host, _astronaut, _pose) = (game, host, astronaut, pose);

    private StorySystem? Story => g.Get<StorySystem>("story");

    void IRenderPart.FrameDone(double real)
    {
        if (Story is not { } story) return;
        var posts = g.Get<Posts>("posts");
        if (_source is null)
        {
            if (story.Carry.Held is not null || story.Carry.Shown.Count > 0 || story.Props.Count > 0 || posts is { Views.Count: > 0 }) Load();
            return;
        }
        var dt = g.Paused ? 0 : real;
        Hold(story.Carry.Held, dt);
        foreach (var s in _standing) s.Seen = false;
        for (var i = 0; i < story.Carry.Shown.Count; i++)
        {
            var s = story.Carry.Shown[i];
            Show(s, s.Kind, s.Pos, s.Quat);
        }
        foreach (var p in story.Props)
        {
            if (!p.Visible) continue;
            if (Show(p, p.Node, p.Pos, p.Quat) is { } made) made.Circle ??= g.Get<IRocks>("rocks")?.Exclude(p.Foot, p.Pose.Clear > 0 ? p.Pose.Clear : 0.2);
        }
        if (posts is not null) ShowPosts(posts);
        for (var i = _standing.Count - 1; i >= 0; i--)
        {
            var s = _standing[i];
            if (s.Seen) _host.Place(s.Node, s.Pos, s.Quat);
            else Remove(i);
        }
    }

    private async void Load()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            _source = await ModelMaterials.Load(Model);
        }
        catch (Exception e)
        {
            g.Warn("things to carry", e);   // stays without a picture
        }
    }

    private Node3D? Copy(string node)
    {
        if (_source!.FindChild(node, true, false) is not Node3D from) return null;
        var copy = (Node3D)from.Duplicate();
        copy.Position = Vector3.Zero;
        return copy;
    }

    // ---------- In the hand ----------

    private void Hold(string? kind, double dt)
    {
        if (kind != _heldKind) Take(kind);
        if (_folding is null || _fold >= FoldTime) return;
        _fold += dt;
        _folding.SetShaderParameter(Fold, (float)MathX.Smoothstep(0, 1, _fold / FoldTime));
    }

    private void Take(string? kind)
    {
        _heldKind = kind;
        _astronaut.Cargo = null;
        _pose.Cargo = null;
        _held?.QueueFree();
        _held = null;
        _folding = null;
        if (kind is null || !Carry.Holds.TryGetValue(kind, out var hold) || Copy(kind) is not { } thing) return;
        // The handle becomes the origin; the antenna hangs at its bow, head forward and a little lower.
        var turned = new Node3D { Quaternion = DQuat.FromEuler(hold.PitchX, hold.TurnY, 0).ToGodot() };
        thing.Position = (-hold.Grip).ToGodot();
        turned.AddChild(thing);
        _held = new Node3D { Name = "Held_" + kind };
        _held.AddChild(turned);
        if (kind == "antenne" && thing is MeshInstance3D mesh)
        {
            _folding = (ShaderMaterial)mesh.GetActiveMaterial(0).Duplicate();
            _folding.Shader = ModelMaterials.Shader("antenna_fold");
            _folding.SetShaderParameter(Fold, 0f);
            mesh.MaterialOverride = _folding;
            _fold = 0;
        }
        _astronaut.Cargo = _held;
        _pose.Cargo = new Cargo(kind switch { "quelle" => 0.24, "antenne" => 0.14, _ => 0.13 });
    }

    // ---------- In the terrain ----------

    private Standing? Show(object key, string node, in DVec3 pos, in DQuat quat)
    {
        foreach (var known in _standing)
        {
            if (known.Key != key) continue;
            known.Seen = true;
            (known.Pos, known.Quat) = (pos, quat);
            return known;
        }
        if (Copy(node) is not { } copy) return null;
        _host.AddChild(copy);
        var made = new Standing { Key = key, Node = copy, Pos = pos, Quat = quat, Seen = true };
        _standing.Add(made);
        return made;
    }

    private void Remove(int i)
    {
        var s = _standing[i];
        _standing.RemoveAt(i);
        s.Node.QueueFree();
        if (s.Circle is not null) g.Get<IRocks>("rocks")?.Include(s.Circle);
    }

    // ---------- Posts ----------

    private void ShowPosts(Posts posts)
    {
        // As bright to the eye as the displays of the cockpit
        var bright = Math.Min(1 / Math.Max(1e-9, g.Pipeline.Exposure), g.Pipeline.RefLum * 3);
        for (var i = 0; i < posts.Views.Count; i++)
        {
            var v = posts.Views[i];
            if (Show(v, v.Kind, v.Foot, v.Turn) is not { } made) continue;
            var added = PostShape.LampAt(v.Kind);
            made.Lamp ??= Lamp(made.Node, added?.ToGodot() ?? Vector3.Zero);
            // The lamps that are added shine only once the post is up.
            made.Lamp.Set(v.Build < 1 && added is not null ? 0 : bright * (0.04 + v.Lamp(g.Time)));
        }
    }

    /// <summary>The green lamp that beats: part of the model at a post, added at antenna and mast.</summary>
    private static Glow Lamp(Node3D post, Vector3 at)
    {
        var material = ModelMaterials.Plain(0x0a0806, 0, 0.25);
        if (post.FindChild("led", true, false) is MeshInstance3D own) own.MaterialOverride = material;
        else
        {
            post.AddChild(new MeshInstance3D
            {
                Name = "led", Position = at, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = new SphereMesh { Radius = 0.015f, Height = 0.015f, IsHemisphere = true, RadialSegments = 10, Rings = 4 },
            });
        }
        return new Glow(material, new Vector3(0.42f, 1, 0.55f));
    }
}
