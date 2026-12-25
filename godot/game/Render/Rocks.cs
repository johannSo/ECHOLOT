using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of src/render/rocks.ts, the part that draws: scattered rocks around the camera, three meshes with one draw call each
/// for the picture and one per group of casters. <see cref="RockField"/> chooses them. All variants of a mesh lie as loose
/// triangles in one texture; the vertex number and the variant choose the point.
/// </summary>
public sealed class Rocks : IRocks, IRenderPart, IDisposable
{
    private const int TextureWidth = 1024;
    /// <summary>Above this height no rock is large enough to be seen.</summary>
    private const double Ceiling = 25000;
    private static readonly StringName Shift = "uShift";

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Surface _surface;
    private readonly SunShadows _shadows;
    private readonly List<RockCircle> _circles = [];
    private readonly List<ShaderMaterial> _materials = [];
    private readonly List<DrawGroup> _picture = [], _casters = [];
    private readonly List<ImageTexture> _points = [];
    private RockField? _field;
    private RowTexture? _rows, _casterRows;
    private Node3D? _node;
    private QualityTier? _tier;
    private int _load, _version;
    private bool _loading;

    public string Name => "rocks";
    public bool Enabled { get; set; } = true;
    /// <summary>Loaded and kept up to date, but not drawn (measurements).</summary>
    public bool Hidden { get; set; }
    /// <summary>Time the last frame took on the processor.</summary>
    public double Milliseconds { get; private set; }
    public bool Visible => _node is { Visible: true };
    /// <summary>Triangles per rock of each mesh.</summary>
    public IReadOnlyList<int> Triangles => _triangles;
    private readonly int[] _triangles = new int[RockField.Meshes];

    /// <summary>Rocks in the picture.</summary>
    public int Count => _field?.Count ?? 0;
    public int Pending => _field?.Pending ?? 0;
    public RockField? Field => _field;

    public Rocks(GameCore game, RenderHost host, Surface surface, SunShadows shadows)
    {
        (g, _host, _surface, _shadows) = (game, host, surface, shadows);
        g.Events.On("surface", _ => Load());
    }

    private bool IsHere => Enabled && _field is not null && g.Ground is not null && g.SurfaceReady && g.Mode != "dive" && g.World.Camera.Length - g.World.Ref.R < Ceiling;

    /// <summary>Reference pictures wait until all cells are there and stand on ground at its final level.</summary>
    bool IRenderPart.Ready => !_loading && (!IsHere || _field is { Pending: 0, Waiting: false });

    void IGameSystem.OnRef(string from, string to) => Clear();

    private void Clear()
    {
        _load++;
        _loading = false;
        _field = null;
        foreach (var group in _picture) group.Dispose();
        foreach (var group in _casters) group.Dispose();
        _node?.QueueFree();
        _node = null;
        _picture.Clear();
        _casters.Clear();
        _rows?.Dispose();
        _casterRows?.Dispose();
        _rows = _casterRows = null;
        foreach (var m in _materials) m.Dispose();
        _materials.Clear();
        foreach (var t in _points) t.Dispose();
        _points.Clear();
    }

    private async void Load()
    {
        Clear();
        if (_surface.Terrain is not { Look.Rocks: { } look } terrain) return;
        var load = _load;
        _loading = true;
        try
        {
            var body = g.SurfaceId!;
            var model = await Assets.Model(look.Glb);
            if (load != _load || _surface.Terrain != terrain)
            {
                model.Free();
                return;
            }
            Build(model, terrain, look, body);
            model.Free();
            // The pictures live on in our materials; the next body has other rocks.
            Assets.Release(look.Glb);
        }
        catch (Exception e)
        {
            g.Warn("rocks " + look.Glb, e);
        }
        finally
        {
            if (load == _load) _loading = false;
        }
    }

    private void Build(Node3D model, Terrain terrain, RockLook look, string body)
    {
        List<RockMesh> fine = [], coarse = [];
        Material? material = null;
        void Walk(Node node, Transform3D at, string parent)
        {
            if (node is Node3D n) at *= n.Transform;
            string name = node.Name;
            if (node is MeshInstance3D { Mesh: { } mesh } instance)
            {
                material ??= instance.GetActiveMaterial(0);
                (name.Contains("lod1") || parent.Contains("lod1") ? coarse : fine).Add(RockMesh.Read(mesh, at));
            }
            foreach (var child in node.GetChildren()) Walk(child, at, name);
        }
        Walk(model, Transform3D.Identity, "");
        if (fine.Count == 0 || material is not BaseMaterial3D from) throw new InvalidDataException("no rocks in " + look.Glb);
        if (coarse.Count != fine.Count) coarse = fine;

        var field = new RockField(terrain.Tree, look, fine.Count, body, half: g.Settings.Quality == "niedrig");
        field.Excluded.AddRange(_circles);
        _rows = new RowTexture(field.Rows);
        _casterRows = new RowTexture(field.CasterRows);
        _node = new Node3D { Name = "Rocks", Visible = false };
        _host.AddChild(_node);
        float[][][] soups = [[.. fine.Select(m => m.Loose())], [.. coarse.Select(m => m.Loose())], [.. coarse.Select(m => m.Icosahedron())]];
        var meshes = new Mesh[RockField.Meshes];
        var mean = from.HasMeta("mean") ? from.GetMeta("mean").AsSingle() : 0.15f;
        Shader picture = Assets.Keep<Shader>("res://shaders/rocks.gdshader"), shadow = Assets.Keep<Shader>("res://shaders/rocks_shadow.gdshader");
        var shadows = new ShaderMaterial[RockField.Meshes];
        for (var i = 0; i < RockField.Meshes; i++)
        {
            var (points, triangles) = Pack(soups[i]);
            _points.Add(points);
            meshes[i] = Loose(triangles);
            _triangles[i] = triangles;
            ShaderMaterial Make(Shader shader, RowTexture rows)
            {
                var m = new ShaderMaterial { Shader = shader };
                m.SetShaderParameter("uVtx", points);
                m.SetShaderParameter("uTris", triangles);
                m.SetShaderParameter("uRows", rows.Texture);
                _materials.Add(m);
                return m;
            }
            shadows[i] = Make(shadow, _casterRows);
            var own = Make(picture, _rows);
            terrain.Materials.ApplyLook(own);
            own.SetShaderParameter("uCol", from.AlbedoTexture);
            own.SetShaderParameter("uOrm", from.GetTexture(BaseMaterial3D.TextureParam.Roughness) ?? from.GetTexture(BaseMaterial3D.TextureParam.AmbientOcclusion));
            own.SetShaderParameter("uNor", from.NormalTexture);
            own.SetShaderParameter("uMean", mean);
            own.SetShaderParameter("uFlat", i == RockField.Meshes - 1 ? 0.55f : 0);
            var r = GroundLook.Rocks(look).Value;
            own.SetShaderParameter("uR", new Vector4((float)r[0], (float)r[1], (float)r[2], (float)r[3]));
            _picture.Add(new DrawGroup(_node, "Rocks" + i, field.Rows, i, meshes[i], own, field.Most(i), caster: false));
        }
        for (var group = 0; group < field.CasterRows.Count.Length; group++)
        {
            var (low, high) = CasterRange.Splits(group / RockField.Meshes);
            var i = group % RockField.Meshes;
            _casters.Add(new DrawGroup(_node, $"RockShadow{low}{high}_{i}", field.CasterRows, group, meshes[i], shadows[i], field.Most(i), caster: true));
        }
        _version = 0;
        _tier = null;
        _field = field;
    }

    /// <summary>A mesh with this many triangles whose points mean nothing.</summary>
    private static ArrayMesh Loose(int triangles)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[triangles * 3];
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>All variants with the same number of triangles, the missing ones empty.</summary>
    private static (ImageTexture Points, int Triangles) Pack(float[][] variants)
    {
        var length = variants.Max(v => v.Length);
        var data = new float[(variants.Length * length / 4 + TextureWidth - 1) / TextureWidth * TextureWidth * 4];
        for (var i = 0; i < variants.Length; i++) variants[i].CopyTo(data, i * length);
        var bytes = new byte[data.Length * 4];
        Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
        using var image = Image.CreateFromData(TextureWidth, data.Length / 4 / TextureWidth, false, Image.Format.Rgbaf, bytes);
        return (ImageTexture.CreateFromImage(image), length / 24);
    }

    void IGameSystem.Late(double dt)
    {
        SurfaceRules.ApplyTone(g, _surface.Terrain?.Look);
        if (_node is null) return;
        var here = IsHere;
        _node.Visible = here && !Hidden;
        Milliseconds = 0;
        if (!here || _field is not { } field) return;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var tier = QualityTier.Of(g.Settings);
        if (tier != _tier)
        {
            _tier = tier;
            field.Refresh();
        }
        field.Update(_surface.View, _shadows.Splits, new RockDetail(tier.Rocks, tier.RockMin, tier.RockHi, tier.RockLo));
        var shift = (field.Anchor - g.World.Camera).ToGodot();
        foreach (var m in _materials) RenderingServer.MaterialSetParam(m.GetRid(), Shift, shift);
        if (field.Version != _version)
        {
            _version = field.Version;
            _rows!.Upload();
            _casterRows!.Upload();
            foreach (var group in _picture) group.Update();
        }
        foreach (var group in _casters) group.Update(shift + _host.Shift.ToGodot());
        Milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    public IReadOnlyList<RockHit> Nearest(in DVec3 pos, double radius) => _field?.Nearest(pos, radius) ?? [];

    public RockCircle Exclude(in DVec3 center, double radius)
    {
        var circle = new RockCircle(center, radius);
        _circles.Add(circle);
        _field?.Excluded.Add(circle);
        _field?.Refresh();
        return circle;
    }

    public void Include(RockCircle circle)
    {
        _circles.Remove(circle);
        _field?.Excluded.Remove(circle);
        _field?.Refresh();
    }

    public void Push(ref DVec3 pos, ref DVec3 vel, in DVec3 up, double radius)
    {
        if (IsHere) _field!.Push(ref pos, ref vel, up, radius);
    }

    public void Dispose() => Clear();
}

/// <summary>Points of one rock in the axes of the model.</summary>
internal sealed class RockMesh
{
    private Vector3[] _positions = [], _normals = [];
    private Vector2[] _uvs = [];
    private int[] _indices = [];

    public static RockMesh Read(Mesh mesh, Transform3D at)
    {
        var arrays = mesh.SurfaceGetArrays(0);
        var turn = at.Basis.Inverse().Transposed();
        var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = at * positions[i];
            normals[i] = (turn * normals[i]).Normalized();
        }
        return new RockMesh
        {
            _positions = positions,
            _normals = normals,
            _uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array(),
            _indices = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? [.. Enumerable.Range(0, positions.Length)] : arrays[(int)Mesh.ArrayType.Index].AsInt32Array(),
        };
    }

    private static void Put(float[] target, int point, Vector3 p, Vector3 n, Vector2 uv)
    {
        var o = target.AsSpan(point * 8, 8);
        (o[0], o[1], o[2], o[3]) = (p.X, p.Y, p.Z, uv.X);
        (o[4], o[5], o[6], o[7]) = (n.X, n.Y, n.Z, uv.Y);
    }

    /// <summary>Eight numbers per corner: position, u, normal, v.</summary>
    public float[] Loose()
    {
        var result = new float[_indices.Length * 8];
        for (var i = 0; i < _indices.Length; i++)
        {
            var k = _indices[i];
            Put(result, i, _positions[k], _normals[k], _uvs[k]);
        }
        return result;
    }

    /// <summary>For the distance: an icosahedron pulled onto the outline of the rock (20 triangles), without textures.</summary>
    public float[] Icosahedron()
    {
        var g = (1 + MathF.Sqrt(5)) / 2;
        Vector3[] corners = [new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g), new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1)];
        // Clockwise seen from outside, as Godot wants it.
        int[] faces =
        [
            0, 5, 11, 0, 1, 5, 0, 7, 1, 0, 10, 7, 0, 11, 10, 1, 9, 5, 5, 4, 11, 11, 2, 10, 10, 6, 7, 7, 8, 1,
            3, 4, 9, 3, 2, 4, 3, 6, 2, 3, 8, 6, 3, 9, 8, 4, 5, 9, 2, 11, 4, 6, 10, 2, 8, 7, 6, 9, 1, 8,
        ];
        var centre = Vector3.Zero;
        foreach (var p in _positions) centre += p;
        centre /= _positions.Length;
        var pulled = new Vector3[corners.Length];
        for (var i = 0; i < corners.Length; i++)
        {
            corners[i] = corners[i].Normalized();
            var best = -1f;
            foreach (var p in _positions)
            {
                var d = p - centre;
                var s = d.Dot(corners[i]) / MathF.Max(1e-6f, d.Length());
                if (s > best) (best, pulled[i]) = (s, p);
            }
        }
        var result = new float[faces.Length * 8];
        for (var i = 0; i < faces.Length; i++) Put(result, i, pulled[faces[i]], corners[faces[i]], new Vector2(corners[faces[i]].X, corners[faces[i]].Z));
        return result;
    }
}
