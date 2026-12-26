using Echolot.Core.Game;
using Echolot.Core.World.Lake;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>
/// What all parts of the picture of a dive share: the numbers of the frame for the shaders, materials that know them, and a
/// list of everything that has to be freed when the dive is over.
/// </summary>
public sealed class LakeKit : IDisposable
{
    /// <summary>The dive has a layer of its own, as in the browser version: its camera sees nothing else.</summary>
    public const uint Layer = 1 << 3;

    public static readonly StringName Water = "uWater";

    private readonly RenderHost _host;
    private readonly List<IDisposable> _own = [];
    private readonly List<Node> _nodes = [];
    private readonly FloatPicture _water;

    public LakeRows Rows { get; } = new();

    public LakeKit(RenderHost host)
    {
        _host = host;
        _water = new FloatPicture(LakeRows.Count, 1, Rows.Values);
    }

    /// <summary>Call after Rows is filled.</summary>
    public void Upload() => _water.Upload();

    /// <summary>Freed together with the kit, the last one first.</summary>
    public T Keep<T>(T thing) where T : IDisposable
    {
        _own.Add(thing);
        return thing;
    }

    /// <summary>A node directly below the host, hidden at first.</summary>
    public T Root<T>(T node) where T : Node3D
    {
        node.Visible = false;
        _host.AddChild(node);
        _nodes.Add(node);
        return node;
    }

    /// <param name="shader">File without folder and extension.</param>
    /// <param name="priority">renderOrder of the browser version; only counts among transparent things.</param>
    public ShaderMaterial Material(string shader, int priority = 0) => Wet(new ShaderMaterial { Shader = ModelMaterials.Shader(shader) }, priority);

    /// <summary>A material that hangs on the numbers of the frame from now on and is freed with the kit.</summary>
    public ShaderMaterial Wet(ShaderMaterial material, int priority = 0)
    {
        material.RenderPriority = priority;
        material.SetShaderParameter(Water, _water.Texture);
        return Keep(material);
    }

    /// <summary>With the pictures of a model.</summary>
    public ShaderMaterial Material(string shader, RockPictures pictures)
    {
        var made = Material(shader);
        made.SetShaderParameter(ModelMaterials.AlbedoMap, pictures.Color);
        made.SetShaderParameter(ModelMaterials.NormalMap, pictures.Normal);
        if (pictures.Orm is null) return made;
        made.SetShaderParameter(ModelMaterials.OrmMap, pictures.Orm);
        // The factor of glTF is 1 where nothing else is said: metal comes from the picture.
        made.SetShaderParameter(ModelMaterials.Metalness, 1f);
        return made;
    }

    /// <summary>A mesh of the dive: in its layer, without shadows, because there is no sun.</summary>
    public static MeshInstance3D Show(Node3D parent, string name, Mesh? mesh, Material? material)
    {
        var node = Settle(new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = material });
        parent.AddChild(node);
        return node;
    }

    /// <summary>A box larger than the lake.</summary>
    public static readonly Aabb Around = new(-Vector3.One * 1e4f, Vector3.One * 2e4f);

    /// <summary>
    /// For things that stand around the camera wherever it looks. Their box is large enough; were they never culled, the lamps
    /// would draw them into their shadow pictures.
    /// </summary>
    public static void Surround(GeometryInstance3D node)
    {
        node.RemoveFromGroup(FarMesh.Unculled);
        RenderingServer.InstanceSetIgnoreCulling(node.GetInstance(), false);
        node.CustomAabb = Around;
    }

    public static T Settle<T>(T node) where T : GeometryInstance3D
    {
        node.Layers = Layer;
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        node.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        return node;
    }

    /// <summary>A picture of a surface that repeats, for a mesh of our own (see <see cref="Upright"/>).</summary>
    public async GameTask<ImageTexture> Surface(string name, bool srgb) => Keep(await Assets.Texture($"surface/{name}.webp", srgb: srgb));

    /// <summary>
    /// The browser version turns its own pictures upside down when it loads them. These repeat, so it is the same to turn v;
    /// then the shaders treat all meshes like those of models.
    /// </summary>
    public static MeshData Upright(MeshData mesh)
    {
        for (var i = 1; i < mesh.Uvs.Count; i += 2) mesh.Uvs[i] = -mesh.Uvs[i];
        return mesh;
    }

    public void Dispose()
    {
        for (var i = _nodes.Count - 1; i >= 0; i--) if (GodotObject.IsInstanceValid(_nodes[i])) _nodes[i].Free();
        _nodes.Clear();
        for (var i = _own.Count - 1; i >= 0; i--) _own[i].Dispose();
        _own.Clear();
        _water.Dispose();
    }
}
