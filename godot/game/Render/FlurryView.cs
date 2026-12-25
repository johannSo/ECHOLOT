using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Draws a <see cref="Flurry"/> (src/render/flurry.ts): particles near the camera, one call, only while there are any. The
/// plumes have one, the clouds another.
/// </summary>
public sealed class FlurryView : IRenderPart, IDisposable
{
    private static readonly StringName Off = "uOff", Vel = "uVel", Col = "uCol", K = "uK", Min = "uMin";
    private const int Priority = 20;

    private readonly Flurry _flurry;
    private readonly ShaderMaterial _material = FarMesh.Material("flurry");
    private readonly MeshInstance3D _node;

    /// <param name="count">Number of particles.</param>
    public FlurryView(RenderHost host, Flurry flurry, int count)
    {
        _flurry = flurry;
        _material.RenderPriority = Priority;
        _material.SetShaderParameter("uB", (float)flurry.Box);
        _node = FarMesh.Create("flurry", Lines(count), _material);
        host.AddChild(_node);
    }

    private static ArrayMesh Lines(int count)
    {
        var (points, ends) = Flurry.Lines(count);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = MemoryMarshal.Cast<float, Vector3>(points).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = Array.ConvertAll(ends, end => new Vector2(end, 0));
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
        return mesh;
    }

    /// <summary>For drawing it behind the loading screen (see WarmUp).</summary>
    public Node3D Sample() => (Node3D)_node.Duplicate();

    void IRenderPart.FrameDone(double real)
    {
        if (_node.Visible != _flurry.Visible) _node.Visible = _flurry.Visible;
        if (!_flurry.Visible) return;
        var material = _material.GetRid();
        RenderingServer.MaterialSetParam(material, Off, _flurry.Offset.ToGodot());
        RenderingServer.MaterialSetParam(material, Vel, _flurry.Streak.ToGodot());
        RenderingServer.MaterialSetParam(material, Col, _flurry.Colour.ToGodot());
        RenderingServer.MaterialSetParam(material, K, (float)_flurry.Light);
        RenderingServer.MaterialSetParam(material, Min, (float)_flurry.Nearest);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_node)) _node.Free();
        _material.Dispose();
    }
}
