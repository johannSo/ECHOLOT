using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;
using TileData = Echolot.Core.World.TileData;

namespace Echolot.Game.Render;

/// <summary>
/// Port of src/render/terrain.ts, the part that draws. <see cref="TileTree"/> decides everything; here are the textures, one
/// draw call per mesh width for the picture and one per group of casters, and the uniforms of the look.
/// </summary>
public sealed class Terrain : ITerrain, IDisposable
{
    private static readonly StringName Pix = "uPix", Fern = "uFern", Fern2 = "uFern2", FernC = "uFernC", ShTex = "uShTex", SunAng = "uSunAng";
    private static readonly StringName[] ShO = ["uShO0", "uShO1", "uShO2"], ShE = ["uShE0", "uShE1", "uShE2"], ShN = ["uShN0", "uShN1", "uShN2"], ShU = ["uShU0", "uShU1", "uShU2"];
    private static readonly Shader Full = Assets.Keep<Shader>("res://shaders/terrain.gdshader"), Low = Assets.Keep<Shader>("res://shaders/terrain_low.gdshader"),
        Shadow = Assets.Keep<Shader>("res://shaders/terrain_shadow.gdshader"),
        PatchFull = Assets.Keep<Shader>("res://shaders/site_ground.gdshader"), PatchLow = Assets.Keep<Shader>("res://shaders/site_ground_low.gdshader");

    private readonly GroundTextures _textures;
    private readonly RowTexture _rows, _casterRows;
    private readonly List<DrawGroup> _picture = [], _casters = [];
    /// <summary>The material of the tiles, then those of the patches: all get the values that change with the view.</summary>
    private readonly List<Rid> _materialRids = [];
    private readonly List<ShaderMaterial> _patches = [];
    private bool _aerial = true;

    public TileTree Tree { get; }
    public SurfaceLook Look { get; }
    public SurfaceMaps Maps { get; }
    /// <summary>Hidden until the ground around the camera is complete.</summary>
    public Node3D Node { get; } = new() { Name = "Terrain", Visible = false };
    /// <summary>The ground; places take the uniforms of its look from here.</summary>
    public ShaderMaterial Material { get; }
    public GroundTextures Textures => _textures;

    public Terrain(HeightInit init, SurfaceLook look, SurfaceMaps maps, int workers)
    {
        Look = look;
        Maps = maps;
        var layers = GroundTextures.LayersFor(TileTree.DefaultLayers);
        _textures = new GroundTextures(layers);
        Tree = new TileTree(init, workers, layers);
        _rows = new RowTexture(Tree.Rows);
        _casterRows = new RowTexture(Tree.CasterRows);
        Material = new ShaderMaterial { Shader = Full };
        _materialRids.Add(Material.GetRid());
        Material.SetShaderParameter("uPos", _textures.Positions);
        Material.SetShaderParameter("uNrm", _textures.Normals);
        Material.SetShaderParameter("uRows", _rows.Texture);
        Material.SetShaderParameter("uDetA", maps.Albedo);
        Material.SetShaderParameter("uDetN", maps.Normal);
        Material.SetShaderParameter("uRelief", maps.Relief);
        // Grain repeats a whole number of times on the 1024 m after which the coordinates wrap.
        double Fitting(double s) => 1024 / Math.Max(1, Math.Round(1024 / s, MidpointRounding.AwayFromZero));
        Material.SetShaderParameter("uSizes", new Vector3((float)Fitting(maps.Sizes[0]), (float)Fitting(maps.Sizes[1]), (float)Fitting(maps.Sizes[2])));
        Material.SetShaderParameter("uMeans", maps.Means.ToGodot());
        Material.SetShaderParameter("uRange", maps.Ranges.ToGodot());
        Material.SetShaderParameter("uSea", (float)(init.SeaLevel ?? -1e9));
        ApplyLook(Material);
        Material.SetShaderParameter("uL3", new Vector4((float)look.ReliefK, (float)look.Glint, (float)(look.Contrast * 0.55), look.Relief switch { "crater" => 1, "rock" => 1.6f, _ => 2.6f }));
        Material.SetShaderParameter("uTintA", look.TintA.ToGodot());
        Material.SetShaderParameter("uTintB", look.TintB.ToGodot());
        Material.SetShaderParameter("uSkyTint", look.SkyTint.ToGodot());
        Material.SetShaderParameter("uStrata", new Vector2((float)look.Strata[0], (float)look.Strata[1]));
        Material.SetShaderParameter("uSalt", (float)look.Salt);
        Material.SetShaderParameter("uWet", new Vector4((float)look.Wet[0], (float)look.Wet[1], (float)look.ReliefA, (float)look.Far));

        var shadow = new ShaderMaterial { Shader = Shadow };
        shadow.SetShaderParameter("uPos", _textures.Positions);
        shadow.SetShaderParameter("uRows", _casterRows.Texture);
        var meshes = Array.ConvertAll(TileTree.Steps, Grid);
        for (var k = 0; k < meshes.Length; k++) _picture.Add(new DrawGroup(Node, "Ground" + TileTree.Steps[k], Tree.Rows, k, meshes[k], Material, TileTree.MaxDrawn, caster: false));
        for (var group = 0; group < Tree.CasterRows.Count.Length; group++)
        {
            var k = group / TileTree.CasterGroups;
            _casters.Add(new DrawGroup(Node, $"Shadow{TileTree.Steps[k]}_{group % TileTree.CasterGroups}", Tree.CasterRows, group, meshes[k], shadow, TileTree.CastersPerGroup, caster: true));
        }
        RenderingServer.GlobalShaderParameterSet(ShTex, _textures.Shades);
    }

    /// <summary>Uniforms of the look that rocks and places share with the ground.</summary>
    public void ApplyLook(ShaderMaterial material)
    {
        var l = Look;
        material.SetShaderParameter("uMap", Maps.Map);
        material.SetShaderParameter("uMapGain", (float)Maps.Gain);
        material.SetShaderParameter("uL1", new Vector4((float)l.Lunar, (float)l.Rough, (float)l.Spec, (float)l.Bump));
        material.SetShaderParameter("uL2", new Vector4((float)l.SecondBias, (float)l.RockSlope, (float)l.Sss, (float)l.Saturation));
        material.SetShaderParameter("uTint", new Vector4((float)l.Tint[0], (float)l.Tint[1], (float)l.Tint[2], (float)l.TintMix));
        material.SetShaderParameter("uBright", l.Bright.ToGodot());
        material.SetShaderParameter("uDark", l.Dark.ToGodot());
        material.SetShaderParameter("uCast", l.Cast.ToGodot());
    }

    /// <summary>
    /// Material for a piece of ground of a place, with exactly the look of the tiles. Give it back with DropPatch.
    /// </summary>
    /// <param name="face">Side of the cube its ground coordinates belong to.</param>
    public ShaderMaterial MakePatch(int face)
    {
        var made = new ShaderMaterial { Shader = Material.Shader == Full ? PatchFull : PatchLow };
        foreach (var name in SharedByPatches) made.SetShaderParameter(name, Material.GetShaderParameter(name));
        ApplyLook(made);
        made.SetShaderParameter("uFaceU", CubeSphere.FaceU[face].ToGodot());
        _patches.Add(made);
        _materialRids.Add(made.GetRid());
        _aerial = true;
        return made;
    }

    public void DropPatch(ShaderMaterial patch)
    {
        _materialRids.Remove(patch.GetRid());
        _patches.Remove(patch);
        patch.Dispose();
    }

    private static readonly StringName[] SharedByPatches = ["uDetA", "uDetN", "uRelief", "uSizes", "uMeans", "uRange", "uSea", "uL3", "uTintA", "uTintB", "uSkyTint", "uStrata", "uSalt", "uWet"];

    private void SetAll(StringName name, Variant value)
    {
        foreach (var rid in _materialRids) RenderingServer.MaterialSetParam(rid, name, value);
    }

    /// <summary>Grid of point numbers 0…34 with the outermost ring as skirt; coarser meshes leave out lines but keep the skirt.</summary>
    private static ArrayMesh Grid(int step)
    {
        const int last = TileData.PosN - 1;
        var lines = new List<int> { 0 };
        for (var i = 1; i < last; i += step) lines.Add(i);
        lines.Add(last);
        var n = lines.Count;
        var vertices = new Vector3[n * n];
        for (var j = 0; j < n; j++) for (var i = 0; i < n; i++) vertices[j * n + i] = new Vector3(lines[i], lines[j], 0);
        var indices = new List<int>();
        for (var j = 0; j < n - 1; j++)
        {
            for (var i = 0; i < n - 1; i++)
            {
                // Godot's front faces run clockwise.
                int a = j * n + i, b = a + n;
                indices.AddRange([a, b + 1, a + 1, a, b, b + 1]);
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>One frame, after all systems.</summary>
    public void Update(GameCore g, in TileView view, ShadowSplits splits, Vector3 shift, double real)
    {
        var tier = QualityTier.Of(g.Settings);
        (Tree.Lod, Tree.Tol, Tree.CastTol) = (tier.Lod, tier.Tol, tier.CastTol);
        var shader = tier.Micro ? Full : Low;
        if (Material.Shader != shader)
        {
            Material.Shader = shader;
            foreach (var patch in _patches) patch.Shader = tier.Micro ? PatchFull : PatchLow;
        }

        Tree.Update(g.World, view, splits, _textures, real);
        _rows.Upload();
        _casterRows.Upload();
        foreach (var group in _picture) group.Update();
        foreach (var group in _casters) group.Update(shift);

        SetAll(Pix, (float)view.PixelSize);
        ApplyHeight();
        ApplyFarShadows(view.Position);
    }

    /// <summary>The look from a height, if the body has one.</summary>
    private void ApplyHeight()
    {
        var a = Look.Aerial;
        var k = a is null ? 0 : (float)Tree.Aerial;
        if (k == 0 && !_aerial) return;
        _aerial = k > 0;
        if (a is null || k == 0)
        {
            SetAll(Fern, new Vector4(0, 1, 0, 0));
            SetAll(Fern2, Vector3.Zero);
            return;
        }
        SetAll(Fern, new Vector4(k * (float)a.N, 1 + k * (float)(a.Grain - 1), k * (float)(a.Map - 1), k * (float)a.Cav));
        SetAll(Fern2, new Vector3(k * (float)a.Dark, k, (float)(a.Sat - 1)));
        SetAll(FernC, a.Hue.ToGodot());
    }

    private void ApplyFarShadows(in DVec3 camera)
    {
        for (var k = 0; k < FarShadows.Maps; k++)
        {
            var (centre, scale) = Tree.Far.Origin(k, camera);
            var o = centre.ToGodot();
            RenderingServer.GlobalShaderParameterSet(ShO[k], new Vector4(o.X, o.Y, o.Z, (float)scale));
            if (scale == 0) continue;
            var (east, north, up) = Tree.Far.Axes(k);
            RenderingServer.GlobalShaderParameterSet(ShE[k], east.ToGodot());
            RenderingServer.GlobalShaderParameterSet(ShN[k], north.ToGodot());
            RenderingServer.GlobalShaderParameterSet(ShU[k], up.ToGodot());
        }
        RenderingServer.GlobalShaderParameterSet(SunAng, (float)Tree.Far.SunAngle);
    }

    public double HeightAt(in DVec3 dir) => Tree.HeightAt(dir);
    public double Altitude(in DVec3 pos) => Tree.Altitude(pos);
    public DVec3 NormalAt(in DVec3 pos, double eps = 1) => Tree.NormalAt(pos, eps);
    public int Pending => Tree.Pending;
    public int Drawn => Tree.Drawn;
    public bool NearReady => Tree.NearReady;
    public double? SeaLevel => Tree.Field.SeaLevel;

    /// <summary>Stops the threads and frees the textures at once.</summary>
    public void Dispose()
    {
        Tree.Dispose();
        for (var k = 0; k < FarShadows.Maps; k++) RenderingServer.GlobalShaderParameterSet(ShO[k], Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet(ShTex, default);
        foreach (var group in _picture) group.Dispose();
        foreach (var group in _casters) group.Dispose();
        Node.QueueFree();
        Material.Dispose();
        _rows.Dispose();
        _casterRows.Dispose();
        _textures.Dispose();
        Maps.Free();
    }
}
