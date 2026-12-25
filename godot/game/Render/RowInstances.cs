using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// One draw call of many small things of the same mesh. What distinguishes them stands in the rows of a <see cref="RingTexture"/>,
/// which the vertex shader reads with INSTANCE_ID (shaders/ring.gdshaderinc). Never left out of the picture by its box.
/// </summary>
public sealed class RowInstances : IDisposable
{
    private readonly MultiMesh _multi;
    private readonly ShaderMaterial _material;
    private int _count;

    public RingTexture Rows { get; }
    public MultiMeshInstance3D Node { get; }

    /// <param name="material">Its uRing is set here; belongs to this object from now on.</param>
    public RowInstances(string name, Mesh mesh, ShaderMaterial material, int capacity)
    {
        _material = material;
        Rows = new RingTexture(capacity);
        material.SetShaderParameter("uRing", Rows.Texture);
        _multi = Instances(mesh, capacity);
        _multi.VisibleInstanceCount = 0;
        Node = Wrap(name, _multi);
        Node.Visible = false;
    }

    private static MultiMesh Instances(Mesh mesh, int capacity)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = capacity };
        // The transforms are never looked at, but have to be valid.
        var transforms = new float[capacity * 12];
        for (var i = 0; i < capacity; i++) transforms[i * 12] = transforms[i * 12 + 5] = transforms[i * 12 + 10] = 1;
        multi.Buffer = transforms;
        return multi;
    }

    private MultiMeshInstance3D Wrap(string name, MultiMesh multi)
    {
        var node = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multi,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        };
        RenderingServer.InstanceSetIgnoreCulling(node.GetInstance(), true);
        return node;
    }

    /// <summary>Two triangles from −size to size.</summary>
    public static ArrayMesh Quad(float size)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { new(-size, -size, 0), new(size, -size, 0), new(size, size, 0), new(-size, size, 0) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>How many of the rows are drawn; none hides the node.</summary>
    public int Count
    {
        get => _count;
        set
        {
            if (_count == value) return;
            _count = value;
            _multi.VisibleInstanceCount = value;
            Node.Visible = value > 0;
        }
    }

    /// <summary>A single one, for drawing it behind the loading screen (see WarmUp).</summary>
    public MultiMeshInstance3D Sample() => Wrap("sample", Instances(_multi.Mesh, 1));

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(Node)) Node.Free();
        _multi.Dispose();
        _material.Dispose();
        Rows.Dispose();
    }
}
