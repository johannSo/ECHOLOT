using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Godot;

namespace Echolot.Game.Render;

/// <summary>What is made of the ground; each kind has its shaders (variants of shaders/terrain.gdshaderinc).</summary>
public enum GroundKind
{
    /// <summary>The tiles of the terrain.</summary>
    Tiles,
    /// <summary>A piece of ground of a place. Points carry CUSTOM0 and CUSTOM1 as in SitePlan.Patch.</summary>
    Patch,
    /// <summary>The same inside of a cave, lit by an <see cref="OccVolume"/>.</summary>
    Cave,
    /// <summary>A wall of broken ice. Points also carry the cover of dust 0…1 in UV.x.</summary>
    Cliff,
    /// <summary>A cover of snow that ends in patches; points as those of a cliff.</summary>
    CliffEdge,
}

/// <summary>CliffLook of src/entities/sites/icekit.ts.</summary>
/// <param name="Tint">Colour of the break relative to the dust, linear.</param>
/// <param name="Bump">Strength of the relief finer than the mesh.</param>
/// <param name="Layers">Brightness 0…1 of the layers, and their mean thickness in m.</param>
/// <param name="Scatter">Light scattered in the ice; null = as in the ground.</param>
public sealed record CliffLook(Vector3? Tint = null, double Bump = 1, (double Brightness, double Thickness)? Layers = null, double? Scatter = null);

/// <summary>
/// All materials that show the ground of a body: that of the tiles, and those of the pieces of ground, walls and covers
/// that places add. They share pictures and look, get the same values each frame and change their shaders together with the
/// quality level. Needs no graphics card, so checks can build it anywhere.
/// </summary>
public sealed class GroundMaterials : IDisposable
{
    private static readonly StringName Pix = "uPix", Fern = "uFern", Fern2 = "uFern2", FernC = "uFernC", Splits = "uSplits";

    /// <summary>Per kind the names of the shaders with small shadows (medium quality and above) and without.</summary>
    private static readonly (string Full, string Low)[] Names =
        [("terrain", "terrain_low"), ("site_ground", "site_ground_low"), ("site_cave", "site_cave_low"), ("site_cliff", "site_cliff_low"), ("site_cliff_edge", "site_cliff_edge_low")];

    private readonly Dictionary<ShaderMaterial, GroundKind> _made = [];
    /// <summary>Every material that gets the values that change with the view.</summary>
    private readonly List<Rid> _rids = [];
    private readonly GroundUniform[] _shared, _ground;
    private bool _aerial = true;

    public SurfaceLook Look { get; }
    public SurfaceMaps Maps { get; }
    /// <summary>The material of the tiles.</summary>
    public ShaderMaterial Tiles { get; }
    /// <summary>With the small shadows of crumbs and pebbles.</summary>
    public bool Micro { get; private set; } = true;

    public GroundMaterials(SurfaceLook look, SurfaceMaps maps, double? seaLevel)
    {
        (Look, Maps) = (look, maps);
        var p = maps.Pictures;
        _shared = GroundLook.Shared(look, p.Gain);
        _ground = GroundLook.Ground(look, p.Sizes, p.Means, p.Ranges, seaLevel);
        Tiles = Make(GroundKind.Tiles);
    }

    /// <summary>The shader of a kind at a quality level; places draw those they need once behind the loading screen.</summary>
    public static Shader ShaderOf(GroundKind kind, bool micro)
    {
        var (full, low) = Names[(int)kind];
        return ModelMaterials.Shader(micro ? full : low);
    }

    /// <summary>A material with exactly the look of the ground. Give it back with Drop.</summary>
    /// <param name="kind">What it is for.</param>
    /// <param name="face">Side of the cube its ground coordinates belong to (not for tiles).</param>
    public ShaderMaterial Make(GroundKind kind, int face = 0)
    {
        var made = new ShaderMaterial { Shader = ShaderOf(kind, Micro) };
        ApplyLook(made);
        ApplyGrain(made);
        Set(made, _ground);
        if (kind != GroundKind.Tiles) made.SetShaderParameter("uFaceU", CubeSphere.FaceU[face].ToGodot());
        _made.Add(made, kind);
        Follow(made);
        return made;
    }

    /// <summary>A wall (cliffMaterial in src/entities/sites/icekit.ts), or with edge = true a cover of snow on it.</summary>
    /// <param name="face">Side of the cube its ground coordinates belong to.</param>
    /// <param name="place">Turn from the axes of the place to those of the scene.</param>
    /// <param name="cliff">How the ice looks.</param>
    /// <param name="edge">Only the cover of snow, which ends in patches.</param>
    public ShaderMaterial MakeCliff(int face, Basis place, CliffLook cliff, bool edge = false)
    {
        var made = Make(edge ? GroundKind.CliffEdge : GroundKind.Cliff, face);
        var (brightness, thickness) = cliff.Layers ?? (0.18, 6);
        made.SetShaderParameter("uStrata", new Vector2(0, 8));   // it has layers of its own
        made.SetShaderParameter("uRotL", place);
        made.SetShaderParameter("uCl", new Vector4((float)cliff.Bump, (float)brightness, (float)thickness, 0));
        made.SetShaderParameter("uCt", cliff.Tint ?? new Vector3(1.12f, 1.14f, 1.18f));
        if (cliff.Scatter is { } scatter) made.SetShaderParameter("uL2", new Vector4((float)Look.SecondBias, (float)Look.RockSlope, (float)scatter, (float)Look.Saturation));
        return made;
    }

    /// <summary>A baked volume for the light inside of a cave: for GroundKind.Cave and every material with site_volume.gdshaderinc.</summary>
    /// <param name="material">Gets the uniforms.</param>
    /// <param name="volume">Where the volume lies.</param>
    /// <param name="sky">Its first picture, from <see cref="Picture"/>.</param>
    /// <param name="ground">Its second one.</param>
    public static void SetVolume(ShaderMaterial material, OccVolume volume, Texture3D sky, Texture3D ground)
    {
        material.SetShaderParameter("uOs", sky);
        material.SetShaderParameter("uOg", ground);
        var m = volume.FromPlace;
        Basis Turn(double[] t) => new(new Vector3((float)t[0], (float)t[1], (float)t[2]), new Vector3((float)t[3], (float)t[4], (float)t[5]), new Vector3((float)t[6], (float)t[7], (float)t[8]));
        material.SetShaderParameter("uOv", new Projection(new Transform3D(Turn([m[0], m[1], m[2], m[4], m[5], m[6], m[8], m[9], m[10]]), new Vector3((float)m[12], (float)m[13], (float)m[14]))));
        material.SetShaderParameter("uOn", Turn(volume.FromScene));
        material.SetShaderParameter("uO0", volume.Min.ToGodot());
        material.SetShaderParameter("uO1", volume.Size.ToGodot());
    }

    /// <summary>One of the two pictures of a volume: 0 = sky, 1 = ground. Works on every thread; free it with the place.</summary>
    public static ImageTexture3D Picture(OccVolume volume, int which)
    {
        var slices = new Godot.Collections.Array<Image>();
        var bytes = volume.Picture(which);
        var slice = volume.X * volume.Y * 4;
        for (var z = 0; z < volume.Z; z++) slices.Add(Image.CreateFromData(volume.X, volume.Y, false, Image.Format.Rgba8, bytes.AsSpan(z * slice, slice).ToArray()));
        var made = new ImageTexture3D();
        made.Create(Image.Format.Rgba8, volume.X, volume.Y, volume.Z, false, slices);
        GC.KeepAlive(slices);   // see MeshArrays
        return made;
    }

    /// <summary>Map and look that rocks and everything else of the same stuff share with the ground: uMap, uMapGain, uL1, uL2, uTint, uBright, uDark, uCast.</summary>
    public void ApplyLook(ShaderMaterial material)
    {
        material.SetShaderParameter("uMap", Maps.Map);
        Set(material, _shared);
    }

    /// <summary>The grain, for materials of places with shaders of their own (ice, snow on walls): uDetA, uDetN, uRelief, uSizes, uMeans, uRange, uSea and the rest of <see cref="GroundLook.Ground"/>.</summary>
    public void ApplyGrain(ShaderMaterial material)
    {
        material.SetShaderParameter("uDetA", Maps.Albedo);
        material.SetShaderParameter("uDetN", Maps.Normal);
        material.SetShaderParameter("uRelief", Maps.Relief);
        Set(material, _ground);
    }

    /// <summary>The material gets the size of a pixel (uPix) and the look from a height every frame, until Unfollow.</summary>
    public void Follow(ShaderMaterial material)
    {
        _rids.Add(material.GetRid());
        _aerial = true;
    }

    public void Unfollow(ShaderMaterial material) => _rids.Remove(material.GetRid());

    /// <summary>Takes back what Make or MakeCliff gave. Does nothing for a material that has gone already.</summary>
    public void Drop(ShaderMaterial material)
    {
        if (!_made.Remove(material)) return;
        Unfollow(material);
        material.Dispose();
    }

    internal static void Set(ShaderMaterial material, GroundUniform[] uniforms)
    {
        foreach (var (name, v) in uniforms)
        {
            material.SetShaderParameter(name, v.Length switch
            {
                1 => (float)v[0],
                2 => new Vector2((float)v[0], (float)v[1]),
                3 => v.ToGodot(),
                _ => new Vector4((float)v[0], (float)v[1], (float)v[2], (float)v[3]),
            });
        }
    }

    private void SetAll(StringName name, Variant value)
    {
        foreach (var rid in _rids) RenderingServer.MaterialSetParam(rid, name, value);
    }

    /// <summary>Once per frame.</summary>
    /// <param name="micro">Small shadows, from the quality level.</param>
    /// <param name="pixel">Size of a pixel at a distance of 1 m.</param>
    /// <param name="aerial">Share of the look from a height.</param>
    /// <param name="splits">Shadow splits of this frame.</param>
    public void Update(bool micro, double pixel, double aerial, ShadowSplits splits)
    {
        if (micro != Micro)
        {
            Micro = micro;
            foreach (var (material, kind) in _made) material.Shader = ShaderOf(kind, micro);
        }
        SetAll(Pix, (float)pixel);
        if (_made.Count > 1) SetAll(Splits, new Vector2((float)splits.Ends[0], (float)splits.Ends[1]));

        var a = AerialUniforms.Of(Look.Aerial, aerial);
        var on = a.Weight > 0;
        if (!on && !_aerial) return;
        _aerial = on;
        SetAll(Fern, new Vector4((float)a.Slope, (float)a.Grain, (float)a.Map, (float)a.Cavity));
        SetAll(Fern2, new Vector3((float)a.Dark, (float)a.Weight, (float)a.Saturation));
        if (on) SetAll(FernC, Look.Aerial!.Hue.ToGodot());
    }

    /// <summary>Frees all materials. The maps belong to the terrain.</summary>
    public void Dispose()
    {
        foreach (var material in _made.Keys) material.Dispose();
        _made.Clear();
        _rids.Clear();
    }
}
