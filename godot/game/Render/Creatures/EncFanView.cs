using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render.Creatures;

/// <summary>
/// Port of src/entities/creatures/enc_fan.ts, the part that draws: stems and nets of both kinds of fans, four calls.
/// <see cref="EncFan"/> sorts them from the back to the front, because the nets are transparent.
/// </summary>
public sealed class EncFanView : IDisposable
{
    private static readonly StringName Time = "uFanTime", Beat = "uBeat", Glow = "uGlow", Ring = "uRing";

    /// <summary>Model and pictures.</summary>
    public sealed record Parts(ArrayMesh[] Branches, ArrayMesh[] Nets, ImageTexture Net, ImageTexture Detail, ImageTexture Normal);

    private readonly EncFan _fans;
    private readonly Parts _parts;
    private readonly RowInstances[] _branches, _nets;
    private readonly Rid[] _materials;

    public Node3D Node { get; } = new() { Name = "EncFan" };

    public static async GameTask<Parts> Load()
    {
        var model = CreatureArt.Geometries("creatures/enc_fan.glb");
        var net = Assets.Texture("creatures/enc_fan_net.webp");   // the only picture that the browser version does not turn over
        var detail = CreatureArt.Detail();
        var normal = CreatureArt.Normal();
        var meshes = await model;
        var made = await Assets.Run(() => (Branches: Both("fan"), Nets: Both("net")));
        return new Parts(made.Branches, made.Nets, await net, await detail, await normal);

        ArrayMesh[] Both(string name) => [CreatureArt.Mesh(meshes[name + 0]), CreatureArt.Mesh(meshes[name + 1])];
    }

    /// <param name="fans">Where they are.</param>
    /// <param name="parts">Meshes and the picture of the net belong to the view from now on.</param>
    public EncFanView(EncFan fans, Parts parts)
    {
        (_fans, _parts) = (fans, parts);
        _branches = new RowInstances[2];
        _nets = new RowInstances[2];
        _materials = new Rid[4];
        for (var v = 0; v < 2; v++)
        {
            var count = fans.Fans.Count(f => f.Variant == v);
            var branch = CreatureArt.Material("fan_branch", 0);
            branch.SetShaderParameter("tDetail", parts.Detail);
            branch.SetShaderParameter("tNormal", parts.Normal);
            _branches[v] = new RowInstances("Fan" + v, parts.Branches[v], branch, Math.Max(1, count));
            var net = CreatureArt.Material("fan_net", 1);
            net.SetShaderParameter("tNet", parts.Net);
            net.SetShaderParameter("tNormal", parts.Normal);
            _nets[v] = new RowInstances("Net" + v, parts.Nets[v], net, Math.Max(1, count));
            net.SetShaderParameter(Ring, _branches[v].Rows.Texture);   // the same rows
            _branches[v].Count = _nets[v].Count = count;
            Node.AddChild(_branches[v].Node);
            Node.AddChild(_nets[v].Node);
            _materials[v * 2] = branch.GetRid();
            _materials[v * 2 + 1] = net.GetRid();
        }
        Update();
    }

    /// <summary>For drawing them once behind the loading screen (WarmUp).</summary>
    public IEnumerable<Node3D> Samples() => [_branches[0].Sample(), _nets[0].Sample()];

    /// <summary>Once per frame while they are visible.</summary>
    public void Update()
    {
        Span<int> next = stackalloc int[2];
        foreach (var f in _fans.Fans)
        {
            var row = _branches[f.Variant].Rows.Row(next[f.Variant]++);
            Put(row, f.Turn.X, f.Turn.Y, f.Turn.Z, f.Turn.W);
            Put(row[4..], f.Pos.X, f.Pos.Y, f.Pos.Z, f.Size);
            Put(row[8..], f.Rhythm.X, f.Rhythm.Y, f.Rhythm.Z, 0);
            Put(row[12..], f.Normal.X, f.Normal.Y, f.Normal.Z, 0);
        }
        foreach (var b in _branches) b.Rows.Upload();
        foreach (var material in _materials)
        {
            RenderingServer.MaterialSetParam(material, Time, (float)_fans.Time);
            RenderingServer.MaterialSetParam(material, Beat, (float)_fans.Beat);
            RenderingServer.MaterialSetParam(material, Glow, (float)_fans.Glow);
        }
    }

    private static void Put(Span<float> to, double x, double y, double z, double w) => (to[0], to[1], to[2], to[3]) = ((float)x, (float)y, (float)z, (float)w);

    public void Dispose()
    {
        foreach (var n in _nets) n.Dispose();
        foreach (var b in _branches) b.Dispose();
        if (GodotObject.IsInstanceValid(Node)) Node.Free();
        foreach (var mesh in _parts.Branches) mesh.Dispose();
        foreach (var mesh in _parts.Nets) mesh.Dispose();
        _parts.Net.Dispose();
    }
}
