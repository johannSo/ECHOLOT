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
    private static readonly StringName ShTex = "uShTex", SunAng = "uSunAng";
    private static readonly StringName[] ShO = ["uShO0", "uShO1", "uShO2"], ShE = ["uShE0", "uShE1", "uShE2"], ShN = ["uShN0", "uShN1", "uShN2"], ShU = ["uShU0", "uShU1", "uShU2"];
    private static readonly Shader Shadow = Assets.Keep<Shader>("res://shaders/terrain_shadow.gdshader");

    private readonly GroundTextures _textures;
    private readonly RowTexture _rows, _casterRows;
    private readonly List<DrawGroup> _picture = [], _casters = [];

    public TileTree Tree { get; }
    public SurfaceLook Look => Materials.Look;
    public SurfaceMaps Maps => Materials.Maps;
    /// <summary>Hidden until the ground around the camera is complete.</summary>
    public Node3D Node { get; } = new() { Name = "Terrain", Visible = false };
    /// <summary>The material of the tiles and all others made of the ground; places take theirs from here.</summary>
    public GroundMaterials Materials { get; }
    public GroundTextures Textures => _textures;

    public Terrain(HeightInit init, SurfaceLook look, SurfaceMaps maps, int workers)
    {
        var layers = GroundTextures.LayersFor(TileTree.DefaultLayers);
        _textures = new GroundTextures(layers);
        Tree = new TileTree(init, workers, layers);
        _rows = new RowTexture(Tree.Rows);
        _casterRows = new RowTexture(Tree.CasterRows);
        Materials = new GroundMaterials(look, maps, init.SeaLevel);
        var tiles = Materials.Tiles;
        tiles.SetShaderParameter("uPos", _textures.Positions);
        tiles.SetShaderParameter("uNrm", _textures.Normals);
        tiles.SetShaderParameter("uRows", _rows.Texture);

        var shadow = new ShaderMaterial { Shader = Shadow };
        shadow.SetShaderParameter("uPos", _textures.Positions);
        shadow.SetShaderParameter("uRows", _casterRows.Texture);
        var meshes = Array.ConvertAll(TileTree.Steps, Grid);
        for (var k = 0; k < meshes.Length; k++) _picture.Add(new DrawGroup(Node, "Ground" + TileTree.Steps[k], Tree.Rows, k, meshes[k], tiles, TileTree.MaxDrawn, caster: false));
        for (var group = 0; group < Tree.CasterRows.Count.Length; group++)
        {
            var k = group / TileTree.CasterGroups;
            _casters.Add(new DrawGroup(Node, $"Shadow{TileTree.Steps[k]}_{group % TileTree.CasterGroups}", Tree.CasterRows, group, meshes[k], shadow, TileTree.CastersPerGroup, caster: true));
        }
        RenderingServer.GlobalShaderParameterSet(ShTex, _textures.Shades);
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
        Tree.Update(g.World, view, splits, _textures, real);
        _rows.Upload();
        _casterRows.Upload();
        foreach (var group in _picture) group.Update();
        foreach (var group in _casters) group.Update(shift);

        Materials.Update(tier.Micro, view.PixelSize, Tree.Aerial, splits);
        ApplyFarShadows(view.Position);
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
    public double SunLit(in DVec3 pos) => Tree.Far.SunLit(pos);

    /// <summary>Stops the threads and frees the textures at once.</summary>
    public void Dispose()
    {
        Tree.Dispose();
        for (var k = 0; k < FarShadows.Maps; k++) RenderingServer.GlobalShaderParameterSet(ShO[k], Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet(ShTex, default);
        foreach (var group in _picture) group.Dispose();
        foreach (var group in _casters) group.Dispose();
        Node.QueueFree();
        Materials.Dispose();
        _rows.Dispose();
        _casterRows.Dispose();
        _textures.Dispose();
        Maps.Free();
    }
}
