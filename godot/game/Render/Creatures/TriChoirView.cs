using System.Runtime.InteropServices;
using Echolot.Core.Creatures;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render.Creatures;

/// <summary>
/// Port of src/entities/creatures/tri_choir.ts, the part that draws: rosettes under the ice as flat pictures in one call,
/// the nearest ones as true threads in one call per kind. They are projected onto the ice, which is not transparent.
/// </summary>
public sealed class TriChoirView : IDisposable
{
    private static readonly StringName Time = "uChoirTime", Beat = "uBeat", Glow = "uGlow", Answer = "uAnswer", Light = "uInt", LampOn = "uLampOn", Body = "uBody", Lamp = "uLampK",
        Front = "uFront", Player = "uP", LampPos = "uLampP", LampDir = "uLampD", Eye = "uCam";

    /// <summary>What can be made on a thread.</summary>
    public sealed record Parts(ArrayMesh Quad, ArrayMesh[] Threads, ImageTexture Atlas)
    {
        public static Parts Of(TriChoir choir)
        {
            using var image = Image.CreateFromData(ChoirAtlas.Side * TriChoir.Variants, ChoirAtlas.Side, false, Image.Format.Rgb8, ChoirAtlas.Draw(choir.Threads));
            image.GenerateMipmaps();
            return new Parts(FlatQuad(), [.. choir.Threads.Select(t => CreatureArt.Mesh(ChoirThread.Ribbons(t)))], ImageTexture.CreateFromImage(image));
        }

        /// <summary>One metre wide, level, front faces as in three.js.</summary>
        private static ArrayMesh FlatQuad()
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { new(-0.5f, 0, -0.5f), new(0.5f, 0, -0.5f), new(-0.5f, 0, 0.5f), new(0.5f, 0, 0.5f) };
            arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 2, 1, 1, 2, 3 };
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }
    }

    private readonly TriChoir _choir;
    private readonly Parts _parts;
    private readonly RowInstances _far;
    private readonly RowInstances[] _near = new RowInstances[TriChoir.Variants];
    /// <summary>All materials with choir.gdshaderinc, also that of the ice above.</summary>
    private readonly List<Rid> _materials = [];
    private readonly Rid[] _threads = new Rid[TriChoir.Variants];

    public Node3D Node { get; } = new() { Name = "TriChoir" };

    /// <param name="choir">What there is to draw.</param>
    /// <param name="parts">From Parts.Of, belong to the view from now on.</param>
    /// <param name="priority">Order of the flat pictures among transparent things; the threads come right after them.</param>
    public TriChoirView(TriChoir choir, Parts parts, int priority)
    {
        (_choir, _parts) = (choir, parts);
        var far = CreatureArt.Material("choir_far", priority);
        far.SetShaderParameter("tRos", parts.Atlas);
        Join(far);
        _far = new RowInstances("Far", parts.Quad, far, choir.Rosettes.Length);
        for (var i = 0; i < choir.Rosettes.Length; i++) Put(_far.Rows.Row(i), choir.Rosettes[i]);
        _far.Rows.Upload();
        _far.Count = choir.Rosettes.Length;
        Node.AddChild(_far.Node);
        for (var v = 0; v < _near.Length; v++)
        {
            var near = CreatureArt.Material("choir_near", priority + 1);
            Join(near);
            _threads[v] = near.GetRid();
            _near[v] = new RowInstances("Near" + v, parts.Threads[v], near, TriChoir.NearMost);
            Node.AddChild(_near[v].Node);
        }
    }

    /// <summary>A material whose shader includes choir.gdshaderinc gets the same light, now and every frame.</summary>
    public void Join(ShaderMaterial material)
    {
        material.SetShaderParameter("uFrostT", (float)_choir.FrostFrom);
        material.SetShaderParameter("uClear", _choir.Clear.ToGodot());
        material.SetShaderParameter("uSpeed", (float)_choir.Options.WaveSpeed);
        material.SetShaderParameter("uSurface", (float)_choir.Options.Surface);
        material.SetShaderParameter("uRad", new Vector2((float)_choir.Options.Radius, (float)_choir.Options.Horizon));
        _materials.Add(material.GetRid());
    }

    private static void Put(Span<float> row, Rosette r)
    {
        (row[0], row[1], row[2], row[3]) = ((float)r.Pos.X, (float)r.Pos.Y, (float)r.Pos.Z, (float)r.Size);
        (row[4], row[5], row[6]) = ((float)r.Turn, r.Variant, (float)r.Brightness);
    }

    /// <summary>Once per frame.</summary>
    /// <param name="eye">The camera in the axes of the choir.</param>
    public void Update(in DVec3 eye)
    {
        Span<int> next = stackalloc int[TriChoir.Variants];
        foreach (var r in _choir.Close) Put(_near[r.Variant].Rows.Row(next[r.Variant]++), r);
        for (var v = 0; v < _near.Length; v++)
        {
            _near[v].Count = next[v];
            if (next[v] == 0) continue;
            _near[v].Rows.Upload();
            RenderingServer.MaterialSetParam(_threads[v], Time, (float)_choir.Time);
        }
        foreach (var material in CollectionsMarshal.AsSpan(_materials))
        {
            RenderingServer.MaterialSetParam(material, Beat, (float)_choir.Beat);
            RenderingServer.MaterialSetParam(material, Glow, (float)_choir.Glow);
            RenderingServer.MaterialSetParam(material, Answer, (float)_choir.Answer);
            RenderingServer.MaterialSetParam(material, Light, (float)_choir.Light);
            RenderingServer.MaterialSetParam(material, LampOn, _choir.LampOn ? 1f : 0f);
            RenderingServer.MaterialSetParam(material, Body, (float)_choir.Body);
            RenderingServer.MaterialSetParam(material, Lamp, (float)_choir.Lamp);
            RenderingServer.MaterialSetParam(material, Front, _choir.Front.ToGodot());
            RenderingServer.MaterialSetParam(material, Player, _choir.Player.ToGodot());
            RenderingServer.MaterialSetParam(material, LampPos, _choir.LampPos.ToGodot());
            RenderingServer.MaterialSetParam(material, LampDir, _choir.LampDir.ToGodot());
            RenderingServer.MaterialSetParam(material, Eye, eye.ToGodot());
        }
    }

    public void Dispose()
    {
        _far.Dispose();
        foreach (var near in _near) near.Dispose();
        if (GodotObject.IsInstanceValid(Node)) Node.Free();
        _parts.Quad.Dispose();
        foreach (var mesh in _parts.Threads) mesh.Dispose();
        _parts.Atlas.Dispose();
    }
}
