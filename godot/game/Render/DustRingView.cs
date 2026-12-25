using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Draws a <see cref="DustRing"/> (src/render/ring.ts): the rolling wall with its strips on the ground, and the grains. Two
/// draw calls, only while something flies. Whoever draws the prospectors makes one and calls Update after DustRing.Late.
/// </summary>
public sealed class DustRingView
{
    private static readonly StringName Radius = "uR", Fall = "uFall", K = "uK", Col = "uCol", Lit = "uLit", Since = "uSince", Blows = "uBlows", Grav = "uGrav", Air = "uAir";

    private readonly RenderHost _host;
    private readonly DustRing _ring;
    private readonly ShaderMaterial _wall = FarMesh.Material("dust_ring"), _grains = FarMesh.Material("dust_grains");
    private readonly MeshInstance3D _wallNode, _grainNode;
    private readonly ImageTexture _heights;
    private readonly Image _image;
    private int _version;

    public DustRingView(RenderHost host, DustRing ring)
    {
        (_host, _ring) = (host, ring);
        _image = Image.CreateEmpty(DustRing.Around, DustRing.Out, false, Image.Format.Rf);
        _heights = ImageTexture.CreateFromImage(_image);
        foreach (var material in (ReadOnlySpan<ShaderMaterial>)[_wall, _grains]) material.SetShaderParameter("uH", _heights);
        _grains.SetShaderParameter("uV", (float)ring.Speed);
        _wall.RenderPriority = 28;
        _grains.RenderPriority = 30;
        _wallNode = FarMesh.Create("dust_ring", WallMesh(), _wall);
        _grainNode = FarMesh.Create("dust_grains", GrainMesh(), _grains);
        host.AddChild(_wallNode);
        host.AddChild(_grainNode);
    }

    /// <summary>A mesh with four numbers per point in CUSTOM0.</summary>
    internal static ArrayMesh Build(Mesh.PrimitiveType kind, Vector3[] points, float[] custom, Vector2[]? uv, int[]? indices)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Custom0] = custom;
        if (uv is not null) arrays[(int)Mesh.ArrayType.TexUV] = uv;
        if (indices is not null) arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(kind, arrays, flags: (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift));
        return mesh;
    }

    internal static ArrayMesh WallMesh()
    {
        var (points, shells, indices) = DustRingMesh.Wall();
        return Build(Mesh.PrimitiveType.Triangles, MemoryMarshal.Cast<float, Vector3>(points).ToArray(), shells, null, indices);
    }

    internal static ArrayMesh GrainMesh()
    {
        var (random, kinds) = DustRingMesh.Grains();
        return Build(Mesh.PrimitiveType.Points, new Vector3[kinds.Length], random, [.. kinds.Select(k => new Vector2(k, 0))], null);
    }

    public void Update()
    {
        if (_wallNode.Visible != _ring.WallVisible) _wallNode.Visible = _ring.WallVisible;
        if (_grainNode.Visible != _ring.GrainsVisible) _grainNode.Visible = _ring.GrainsVisible;
        if (_version != _ring.Version)
        {
            _version = _ring.Version;
            _image.SetData(DustRing.Around, DustRing.Out, false, Image.Format.Rf, MemoryMarshal.AsBytes(_ring.Heights.AsSpan()));
            _heights.Update(_image);
        }
        if (!_ring.GrainsVisible) return;
        _host.Place(_grainNode, _ring.At, _ring.Turn);
        Common(_grains);
        double now = _ring.Time;
        var blows = _ring.Blows;
        _grains.SetShaderParameter(Since, (float)(now - blows[0]));
        _grains.SetShaderParameter(Blows, new Vector4((float)(now - blows[1]), (float)(now - blows[2]), (float)(now - blows[3]), (float)(now - blows[4])));
        _grains.SetShaderParameter(Grav, (float)_ring.Gravity);
        _grains.SetShaderParameter(Air, _ring.Air ? 1f : 0f);
        if (!_ring.WallVisible) return;
        _host.Place(_wallNode, _ring.At, _ring.Turn);
        Common(_wall);
        _wall.SetShaderParameter(Radius, (float)_ring.Front);
        _wall.SetShaderParameter(Fall, (float)_ring.Fall);
        _wall.SetShaderParameter(K, (float)_ring.Density);
    }

    private void Common(ShaderMaterial material)
    {
        material.SetShaderParameter(Col, _ring.Color.ToGodot());
        material.SetShaderParameter(Lit, (float)_ring.Lit);
    }
}
