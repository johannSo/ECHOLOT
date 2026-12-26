using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Echolot.Game.Entities.Gear;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>
/// Draws what the story carries and leaves behind (props/horchposten.glb): the thing in the left hand, things put down
/// (src/story/carry.ts) with their cables, single pieces of a stage (src/story/prop.ts), and the listening posts
/// (<see cref="PostsView"/>). Obstacles and places without rocks belong to those systems; only a single piece of a stage
/// keeps its rocks away here.
/// </summary>
public sealed class Things : IRenderPart, IDisposable
{
    private const string Model = "props/horchposten.glb";
    /// <summary>Time in s the antenna takes to fold when it is picked up.</summary>
    private const double FoldTime = 0.8;
    private const double Near = 700;
    /// <summary>uFold of the antenna: 0 = open, 1 = folded.</summary>
    public static readonly StringName Fold = "uFold";

    /// <summary>Something that stands in the terrain.</summary>
    private sealed class Standing
    {
        public required object Key;
        public required Node3D Node;
        public required DVec3 Pos;
        public required DQuat Quat;
        public RockCircle? Circle;
        public bool Seen;
    }

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Astronaut _astronaut;
    private readonly AstronautPose _pose;
    private readonly List<Standing> _standing = [];
    private readonly PostsView _posts;
    private readonly CableView _cables;
    private readonly Func<string, Node3D?> _copy;
    private Node3D? _source, _held;
    private ShaderMaterial? _folding;
    private string? _heldKind;
    private double _fold;
    private bool _loading;

    public Things(GameCore game, RenderHost host, Astronaut astronaut, AstronautPose pose)
    {
        (g, _host, _astronaut, _pose) = (game, host, astronaut, pose);
        (_posts, _cables, _copy) = (new PostsView(game, host), new CableView(game, host), Copy);
    }

    /// <summary>For checks.</summary>
    public PostsView Posts => _posts;
    public CableView Cables => _cables;

    private StorySystem? Story => g.Get<StorySystem>("story");

    void IRenderPart.FrameDone(double real)
    {
        if (Story is not { } story) return;
        if (_source is null)
        {
            if (story.Carry.Held is not null || story.Carry.Shown.Count > 0 || story.Props.Count > 0 || PostsView.Needed(g)) Load();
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
        _posts.Update(_copy);
        _cables.Update(story.Carry);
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
        if (kind is null || InHand(kind, out _folding) is not { } held) return;
        _held = held;
        _fold = 0;
        _astronaut.Cargo = held;
        _pose.Cargo = new Cargo(Carry.HalfWidth(kind));
    }

    /// <summary>A thing as it hangs in a hand, with its handle at the origin; null = there is none, or the model is not loaded.</summary>
    /// <param name="folding">Material of the antenna, which folds with uFold from 0 to 1.</param>
    public Node3D? InHand(string kind, out ShaderMaterial? folding)
    {
        folding = null;
        if (_source is null || !Carry.Holds.TryGetValue(kind, out var hold) || Copy(kind) is not { } thing) return null;
        // The handle becomes the origin; the antenna hangs at its bow, head forward and a little lower.
        var turned = new Node3D { Quaternion = DQuat.FromEuler(hold.PitchX, hold.TurnY, 0).ToGodot() };
        thing.Position = (-hold.Grip).ToGodot();
        turned.AddChild(thing);
        var held = new Node3D { Name = "Held_" + kind };
        held.AddChild(turned);
        if (kind == "antenne" && thing is MeshInstance3D mesh) mesh.MaterialOverride = folding = Folding(mesh);
        return held;
    }

    private static ShaderMaterial Folding(MeshInstance3D antenna)
    {
        var made = (ShaderMaterial)antenna.GetActiveMaterial(0).Duplicate();
        made.Shader = ModelMaterials.Shader("antenna_fold");
        made.SetShaderParameter(Fold, 0f);
        return made;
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

    // ---------- Warm-up ----------

    /// <summary>Loads the model behind the loading screen and compiles what posts, cables and folding need.</summary>
    public async GameTask<IEnumerable<Node3D>> Samples()
    {
        _loading = true;
        _source ??= await ModelMaterials.Load(Model);
        List<Node3D> samples = [.. _posts.Samples(_copy)];
        if (Copy("antenne") is MeshInstance3D antenna)
        {
            antenna.MaterialOverride = Folding(antenna);
            samples.Add(antenna);
        }
        return samples;
    }

    public void Dispose()
    {
        for (var i = _standing.Count - 1; i >= 0; i--) Remove(i);
        _posts.Dispose();
        _cables.Dispose();
        if (GodotObject.IsInstanceValid(_source)) _source?.Free();
        _source = null;
    }
}
