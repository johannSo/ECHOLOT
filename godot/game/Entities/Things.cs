using System.Text.Json.Nodes;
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
/// (src/story/carry.ts), single pieces of a stage (src/story/prop.ts), and the listening posts that stand.
/// </summary>
/// <remarks>
/// Posts are only a picture of the save game (flags.posts). Phase C: setting them up with preview and movement
/// (src/game/posts.ts), then also the cables between them and things put down.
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
        public Collider? Solid;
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
    private double _fold, _wait;
    private bool _loading;

    public Things(GameCore game, RenderHost host, Astronaut astronaut, AstronautPose pose) => (g, _host, _astronaut, _pose) = (game, host, astronaut, pose);

    private StorySystem? Story => g.Get<StorySystem>("story");

    void IRenderPart.FrameDone(double real)
    {
        if (Story is not { } story) return;
        if (_source is null)
        {
            if (story.Carry.Held is not null || story.Carry.Shown.Count > 0 || story.Props.Count > 0 || story.Flags["posts"] is JsonObject { Count: > 0 }) Load();
            return;
        }
        var dt = g.Paused ? 0 : real;
        Hold(story.Carry.Held, dt);
        foreach (var s in _standing) s.Seen = false;
        for (var i = 0; i < story.Carry.Shown.Count; i++)
        {
            var s = story.Carry.Shown[i];
            Show(s, s.Kind, s.Pos, s.Quat, Carry.Holds[s.Kind].Radius, Carry.Holds[s.Kind].Height);
        }
        foreach (var p in story.Props)
        {
            if (!p.Visible) continue;
            Show(p, p.Node, p.Pos, p.Quat, 0, 0, p.Pose.Clear, p.Foot);
        }
        Posts(story, dt);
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

    private Standing? Show(object key, string node, in DVec3 pos, in DQuat quat, double radius, double height, double clear = 0, DVec3? foot = null)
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
        if (radius > 0)
        {
            var body = new MeshParts().Cylinder(new DVec3(0, height / 2, 0), DQuat.Identity, radius, radius, height, 8).Build();
            made.Solid = new Collider(body, pos, quat);
            g.Get<Eva>("eva")?.Colliders.Add(made.Solid);
        }
        made.Circle = g.Get<IRocks>("rocks")?.Exclude(foot ?? pos, clear > 0 ? clear : radius + 0.2);
        _standing.Add(made);
        return made;
    }

    private void Remove(int i)
    {
        var s = _standing[i];
        _standing.RemoveAt(i);
        s.Node.QueueFree();
        if (s.Solid is not null) g.Get<Eva>("eva")?.Colliders.Remove(s.Solid);
        if (s.Circle is not null) g.Get<IRocks>("rocks")?.Include(s.Circle);
    }

    // ---------- Posts ----------

    private void Posts(StorySystem story, double dt)
    {
        if (story.Flags["posts"] is not JsonObject { Count: > 0 } posts || g.Ground is null) return;
        // Known ones only have to be marked; the save game is searched twice a second.
        var search = (_wait -= dt) <= 0;
        if (search) _wait = 0.5;
        foreach (var s in _standing)
        {
            if (s.Key is not JsonObject record || !search && record.Parent != posts || search && !IsHere(record, posts)) continue;
            s.Seen = true;
            var beat = Rhythm.Pulse(g.Time);
            // As bright to the eye as the displays of the cockpit
            var bright = Math.Min(1 / Math.Max(1e-9, g.Pipeline.Exposure), g.Pipeline.RefLum * 3);
            s.Lamp?.Set(bright * (0.04 + beat * beat * 1.6));
        }
        if (!search) return;
        foreach (var (_, node) in posts)
        {
            if (node is not JsonObject record || !IsHere(record, posts) || _standing.Exists(s => s.Key == record)) continue;
            var kind = Text(record, "k") ?? "posten";
            var (foot, radius, height, lamp) = kind switch
            {
                "antenne" => (0.4, 0.3, 2.0, new Vector3(0, 1.87f, 0)),
                "mast" => (0.5, 0.36, 5.5, new Vector3(0.045f, 1.638f, -0.125f)),
                _ => (0.62, 0.42, 2.2, Vector3.Zero),
            };
            var (pos, quat) = Feet(Place(record), Number(record, "h") ?? 0, foot);
            if (Show(record, kind, pos, quat, radius, height) is not { } made) continue;
            made.Lamp = Lamp(made.Node, lamp);
        }
    }

    private static string? Text(JsonObject r, string key) => r[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    private static double? Number(JsonObject r, string key) => r[key] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;

    private bool IsHere(JsonObject record, JsonObject posts) =>
        record.Parent == posts && Text(record, "body") == g.World.Ref.Id && Number(record, "lat") is not null && Number(record, "lon") is not null && Place(record).DistanceTo(g.View.Pos) < Near;

    private DVec3 Place(JsonObject r)
    {
        var dir = MathX.LatLonToDir(Number(r, "lat")!.Value, Number(r, "lon")!.Value);
        return dir * (g.World.Ref.R + g.Ground!.HeightAt(dir) + (Number(r, "y") ?? 0));
    }

    /// <summary>Stands on three legs: mean plane through six points at the distance of the feet (ground() in src/game/posts.ts).</summary>
    private (DVec3 Pos, DQuat Quat) Feet(in DVec3 pos, double heading, double foot)
    {
        var up = pos.Normalized();
        var (east, north) = MathX.EastNorth(up);
        double here = g.Ground!.HeightAt(up), gx = 0, gy = 0, sum = 0;
        for (var i = 0; i < 6; i++)
        {
            double c = Math.Cos(i * Math.PI / 3), s = Math.Sin(i * Math.PI / 3), h = g.Ground.HeightAt(pos.AddScaled(east, c * foot).AddScaled(north, s * foot));
            gx += h * c;
            gy += h * s;
            sum += h;
        }
        var mean = sum / 6;
        var normal = up.AddScaled(east, -gx / (3 * foot)).AddScaled(north, -gy / (3 * foot)).Normalized();
        var front = (north * Math.Cos(heading)).AddScaled(east, Math.Sin(heading));
        return (up * (g.World.Ref.R + mean * 0.7 + Math.Min(here, mean) * 0.3), MathX.LookQuat(front, normal));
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
