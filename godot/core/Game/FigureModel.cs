using System.Buffers.Binary;
using System.Text.Json;
using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>Keys of one node: a position (three numbers per key) or a rotation (four).</summary>
public sealed record FigureTrack(int Node, bool Rotation, float[] Times, float[] Values);

/// <summary>A clip with its entry in clips.json.</summary>
public sealed class FigureClip
{
    public required string Name { get; init; }
    public required FigureTrack[] Tracks { get; init; }
    /// <summary>Time of the last key.</summary>
    public double End { get; init; }
    /// <summary>From clips.json: length, played in a loop, moment of the jump.</summary>
    public double Duration { get; init; } = 1;
    public bool Loop { get; init; }
    public double? LaunchTime { get; init; }
}

/// <summary>When which foot is on the ground, as a share of the cycle, and the way per cycle in m (from clips.json).</summary>
public sealed record FigureContacts(double WalkOn = 0.43, double LopeLeftUp = 0.245, double LopeRightDown = 0.136, double LopeRightUp = 0.423, double WalkStride = 1.82, double LopeStride = 2.27);

/// <summary>
/// Skeleton and clips of the figure as plain arrays, read from the unpacked astronaut.glb and clips.json. Nodes are
/// sorted so that everything below node i lies in i + 1 … Last[i].
/// </summary>
public sealed class FigureModel
{
    public string[] Names { get; }
    public int[] Parents { get; }
    public int[] Last { get; }
    /// <summary>Rest pose relative to the parent node.</summary>
    public DVec3[] RestPos { get; }
    public DQuat[] RestQuat { get; }
    public DVec3[] RestScale { get; }
    public FigureClip[] Clips { get; }
    public FigureContacts Contacts { get; }

    public int Count => Names.Length;
    /// <summary>Number of the node, −1 if there is none.</summary>
    public int Node(string name) => Array.IndexOf(Names, name);

    public FigureModel(ReadOnlyMemory<byte> glb, ReadOnlyMemory<byte> clipsJson)
    {
        var file = glb.Span;
        if (file.Length < 20 || BinaryPrimitives.ReadUInt32LittleEndian(file) != 0x46546c67) throw new InvalidDataException("Not a GLB file");
        var jsonLength = BinaryPrimitives.ReadInt32LittleEndian(file[12..]);
        using var document = JsonDocument.Parse(glb.Slice(20, jsonLength));
        var gltf = document.RootElement;
        if (gltf.TryGetProperty("extensionsRequired", out var required))
            foreach (var e in required.EnumerateArray())
                if (e.GetString() is "EXT_meshopt_compression" or "KHR_draco_mesh_compression") throw new InvalidDataException($"The model is still packed ({e})");
        var binary = glb[(20 + jsonLength + 8)..];

        var nodes = gltf.GetProperty("nodes");
        List<int> order = [], parents = [], last = [];
        var place = new int[nodes.GetArrayLength()];
        foreach (var root in gltf.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray()) Visit(root.GetInt32(), -1);
        Parents = [.. parents];
        Last = [.. last];
        Names = [.. order.Select(i => nodes[i].TryGetProperty("name", out var n) ? n.GetString()! : "")];
        RestPos = [.. order.Select(i => Vector(nodes[i], "translation", 0))];
        RestScale = [.. order.Select(i => Vector(nodes[i], "scale", 1))];
        RestQuat = [.. order.Select(i => nodes[i].TryGetProperty("rotation", out var q) ? new DQuat(q[0].GetDouble(), q[1].GetDouble(), q[2].GetDouble(), q[3].GetDouble()) : DQuat.Identity)];

        using var clipsDocument = JsonDocument.Parse(clipsJson);
        var infos = clipsDocument.RootElement.GetProperty("clips");
        Clips = [.. gltf.GetProperty("animations").EnumerateArray().Select(a => ReadClip(a, infos))];
        Contacts = ReadContacts(infos);

        void Visit(int node, int parent)
        {
            var at = order.Count;
            place[node] = at;
            order.Add(node);
            parents.Add(parent);
            last.Add(at);
            if (nodes[node].TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray()) Visit(child.GetInt32(), at);
            last[at] = order.Count - 1;
        }

        FigureClip ReadClip(JsonElement animation, JsonElement infos)
        {
            var name = animation.GetProperty("name").GetString()!;
            var samplers = animation.GetProperty("samplers");
            List<FigureTrack> tracks = [];
            foreach (var channel in animation.GetProperty("channels").EnumerateArray())
            {
                var target = channel.GetProperty("target");
                var path = target.GetProperty("path").GetString();
                if (path is not ("rotation" or "translation")) continue;
                var sampler = samplers[channel.GetProperty("sampler").GetInt32()];
                tracks.Add(new FigureTrack(place[target.GetProperty("node").GetInt32()], path == "rotation", Floats(sampler, "input", 1), Floats(sampler, "output", path == "rotation" ? 4 : 3)));
            }
            var known = infos.TryGetProperty(name, out var info);
            return new FigureClip
            {
                Name = name,
                Tracks = [.. tracks],
                End = tracks.Max(t => t.Times[^1]),
                Duration = known ? info.GetProperty("duration").GetDouble() : 1,
                Loop = known && info.GetProperty("loop").GetBoolean(),
                LaunchTime = known && info.TryGetProperty("launch_time", out var launch) ? launch.GetDouble() : null,
            };
        }

        float[] Floats(JsonElement sampler, string key, int size)
        {
            var accessor = gltf.GetProperty("accessors")[sampler.GetProperty(key).GetInt32()];
            if (accessor.GetProperty("componentType").GetInt32() != 5126) throw new InvalidDataException("Animation keys have to be floats");
            var view = gltf.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
            var start = Number(view, "byteOffset", 0) + Number(accessor, "byteOffset", 0);
            var stride = Number(view, "byteStride", size * 4);
            var values = new float[accessor.GetProperty("count").GetInt32() * size];
            for (var i = 0; i < values.Length; i++) values[i] = BinaryPrimitives.ReadSingleLittleEndian(binary.Span[(start + i / size * stride + i % size * 4)..]);
            return values;
        }
    }

    private static int Number(JsonElement e, string key, int fallback) => e.TryGetProperty(key, out var v) ? v.GetInt32() : fallback;

    private static DVec3 Vector(JsonElement node, string key, double fallback) =>
        node.TryGetProperty(key, out var v) ? new DVec3(v[0].GetDouble(), v[1].GetDouble(), v[2].GetDouble()) : new DVec3(fallback, fallback, fallback);

    private static FigureContacts ReadContacts(JsonElement infos)
    {
        var contacts = new FigureContacts();
        if (infos.TryGetProperty("walk_mars", out var walk) && walk.TryGetProperty("contacts", out _))
            contacts = contacts with { WalkOn = Share(walk, "left", "up"), WalkStride = walk.GetProperty("stride").GetDouble() };
        if (infos.TryGetProperty("lope_moon", out var lope) && lope.TryGetProperty("contacts", out _))
        {
            contacts = contacts with
            {
                LopeLeftUp = Share(lope, "left", "up"), LopeRightDown = Share(lope, "right", "down"), LopeRightUp = Share(lope, "right", "up"),
                LopeStride = lope.GetProperty("stride").GetDouble(),
            };
        }
        return contacts;

        static double Share(JsonElement clip, string foot, string moment) =>
            clip.GetProperty("contacts").GetProperty(foot).GetProperty(moment).GetDouble() / clip.GetProperty("duration").GetDouble();
    }
}
