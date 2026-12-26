using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Draws the stroke of lightning next to the ship (src/render/bolt.ts) while <see cref="Jolts.Bolt"/> holds one. In Godot it
/// is drawn after haze and clouds anyway, which the browser version reached with an overlay of the clouds.
/// </summary>
public sealed class BoltView : IRenderPart, IDisposable
{
    private static readonly StringName Light = "uL";
    /// <summary>Nothing is drawn at this brightness and below.</summary>
    private const double Dark = 0.004;

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly ShaderMaterial _material = FarMesh.Material("bolt");
    private readonly MeshInstance3D _node;
    private BoltPath? _bolt;

    public BoltView(GameCore game, RenderHost host)
    {
        (g, _host) = (game, host);
        _node = FarMesh.Create("bolt", Build([0, 0, 0, 0, 0, 0, 0, 0, 0], [0, -1, 0, 0, -1, 0, 0, -1, 0], [-1, 1, 0, 1, 1, 0, 1, 1, 0]), _material);
        host.AddChild(_node);
    }

    /// <summary>The mesh of a <see cref="BoltPath"/>.</summary>
    internal static ArrayMesh Build(float[] positions, float[] directions, float[] sides)
    {
        var count = positions.Length / 3;
        var custom = new float[count * 4];
        var uv = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            directions.AsSpan(i * 3, 3).CopyTo(custom.AsSpan(i * 4));
            custom[i * 4 + 3] = sides[i * 3];
            uv[i] = new Vector2(sides[i * 3 + 1], sides[i * 3 + 2]);
        }
        return DustRingView.Build(Mesh.PrimitiveType.Triangles, MemoryMarshal.Cast<float, Vector3>(positions).ToArray(), custom, uv, null);
    }

    /// <summary>For drawing it behind the loading screen (see WarmUp).</summary>
    public Node3D Sample() => (Node3D)_node.Duplicate();

    void IRenderPart.FrameDone(double real)
    {
        var bolt = g.Get<Jolts>("jolts")?.Bolt;
        if (bolt != _bolt)
        {
            _bolt = bolt;
            if (bolt is not null)
            {
                var old = _node.Mesh;
                _node.Mesh = Build(bolt.Positions, bolt.Directions, bolt.Sides);
                old.Dispose();
            }
        }
        var visible = bolt is not null && bolt.Level > Dark;
        if (_node.Visible != visible) _node.Visible = visible;
        if (!visible) return;
        RenderingServer.MaterialSetParam(_material.GetRid(), Light, (float)(g.Pipeline.RefLum * 55 * bolt!.Level));
        _host.Place(_node, bolt.At);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_node)) _node.Free();
        _material.Dispose();
    }
}
