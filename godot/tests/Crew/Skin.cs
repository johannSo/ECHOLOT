using System.Text.Json;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Frame = Echolot.Core.Game.FigureRig.Frame;

namespace Echolot.Tests.Crew;

/// <summary>
/// Bends the skin of the astronaut as the graphics card does, so that tests can measure what is really to be seen. Port of tests/figur.mjs.
/// </summary>
internal sealed class Skin
{
    private sealed record Part(string Name, float[] Points, float[] Weights, int[] Joints, string[] Bones, Frame[] Inverse);

    private readonly List<Part> _parts = [];
    /// <summary>Every node at rest.</summary>
    private readonly Dictionary<string, Frame> _rest = [];

    public Skin(string name)
    {
        var folder = Golden.PathOf("game", "assets", "astronaut");
        var glb = File.ReadAllBytes(Path.Combine(folder, name + ".glb"));
        using var file = new GlbFile(glb);
        var (nodes, skins, meshes) = (file.Root.GetProperty("nodes"), file.Root.GetProperty("skins"), file.Root.GetProperty("meshes"));
        foreach (var root in file.Root.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray()) Rest(nodes, root.GetInt32(), Frame.From(DVec3.Zero, DQuat.Identity, DVec3.One));
        foreach (var node in nodes.EnumerateArray())
        {
            if (!node.TryGetProperty("skin", out var s)) continue;
            var skin = skins[s.GetInt32()];
            var m = file.Floats(skin.GetProperty("inverseBindMatrices").GetInt32(), 16);
            var inverse = new Frame[m.Length / 16];
            for (var i = 0; i < inverse.Length; i++) inverse[i] = new Frame { X = Column(m, i, 0), Y = Column(m, i, 1), Z = Column(m, i, 2), P = Column(m, i, 3) };
            foreach (var surface in meshes[node.GetProperty("mesh").GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                var a = surface.GetProperty("attributes");
                _parts.Add(new Part(
                    node.GetProperty("name").GetString()!,
                    file.Floats(a.GetProperty("POSITION").GetInt32(), 3),
                    file.Floats(a.GetProperty("WEIGHTS_0").GetInt32(), 4),
                    file.Indices(a.GetProperty("JOINTS_0").GetInt32(), 4),
                    [.. skin.GetProperty("joints").EnumerateArray().Select(j => nodes[j.GetInt32()].GetProperty("name").GetString()!)],
                    inverse));
            }
        }

        static DVec3 Column(float[] m, int i, int c) => new(m[i * 16 + c * 4], m[i * 16 + c * 4 + 1], m[i * 16 + c * 4 + 2]);
    }

    private void Rest(JsonElement nodes, int at, in Frame parent)
    {
        var node = nodes[at];
        var q = Numbers("rotation", 4);
        var here = parent.Times(Frame.From(Vector("translation", 0), q is null ? DQuat.Identity : new DQuat(q[0], q[1], q[2], q[3]), Vector("scale", 1)));
        if (node.TryGetProperty("name", out var name)) _rest[name.GetString()!] = here;
        if (!node.TryGetProperty("children", out var children)) return;
        foreach (var child in children.EnumerateArray()) Rest(nodes, child.GetInt32(), here);

        double[]? Numbers(string key, int count) => node.TryGetProperty(key, out var v) ? [.. v.EnumerateArray().Take(count).Select(x => x.GetDouble())] : null;
        DVec3 Vector(string key, double other) => Numbers(key, 3) is { } v ? new DVec3(v[0], v[1], v[2]) : new DVec3(other, other, other);
    }

    /// <summary>Every node of the figure, relative to its true place but in true axes.</summary>
    public static Frame[] World(FigurePose f)
    {
        var root = Frame.From(DVec3.Zero, f.Quat, DVec3.One).Times(Frame.From(f.ModelPos, f.ModelQuat, DVec3.One));
        var all = new Frame[f.Model.Count];
        for (var i = 0; i < all.Length; i++) all[i] = (f.Model.Parents[i] < 0 ? root : all[f.Model.Parents[i]]).Times(Frame.From(f.NodePos[i], f.NodeQuat[i], f.Model.RestScale[i]));
        return all;
    }

    /// <summary>True places of one in "every" points of the suit.</summary>
    public IEnumerable<DVec3> Points(FigurePose f, int every)
    {
        var world = World(f);
        return Bend(name => world[f.Model.Node(name)], every, "suit_soft", "suit_hard").Select(p => p + f.Pos);
    }

    /// <summary>Box around these parts at rest, without what is above 1.95 m.</summary>
    public (DVec3 Min, DVec3 Max) Box(params string[] parts)
    {
        var (min, max) = (new DVec3(9, 9, 9), new DVec3(-9, -9, -9));
        foreach (var p in Bend(name => _rest[name], 1, parts))
        {
            if (p.Y >= 1.95) continue;
            min = new DVec3(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
            max = new DVec3(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
        }
        return (min, max);
    }

    private IEnumerable<DVec3> Bend(Func<string, Frame> node, int every, params string[] parts)
    {
        foreach (var part in _parts.Where(p => parts.Contains(p.Name)))
        {
            var bones = part.Bones.Select((name, i) => node(name).Times(part.Inverse[i])).ToArray();
            for (var i = 0; i < part.Points.Length / 3; i += every)
            {
                var p = new DVec3(part.Points[i * 3], part.Points[i * 3 + 1], part.Points[i * 3 + 2]);
                var sum = DVec3.Zero;
                for (var k = i * 4; k < i * 4 + 4; k++)
                {
                    if (part.Weights[k] == 0) continue;
                    var bone = bones[part.Joints[k]];
                    sum = sum.AddScaled(bone.Turn(p) + bone.P, part.Weights[k]);
                }
                yield return sum;
            }
        }
    }
}
