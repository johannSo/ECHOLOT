using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Crew;

/// <summary>
/// Draws the circles of light on the ice (mesh 'lichtkreis' in src/story/crew/ringe.ts) that the story has laid down: whoever
/// steps into one says by that what they want. Without a crew it loads nothing and does nothing.
/// </summary>
public sealed class LightRingsView(GameCore game, RenderHost host) : IRenderPart, IDisposable
{
    private const string Shader = "light_ring";
    /// <summary>renderOrder of the browser version.</summary>
    private const int Priority = 8;
    private static readonly StringName Colour = "uC", Light = "uL", Glow = "uW", Clock = "uT";

    private sealed class Shown(LightRing ring, MeshInstance3D node, ShaderMaterial material)
    {
        public readonly LightRing Ring = ring;
        public readonly MeshInstance3D Node = node;
        public readonly ShaderMaterial Material = material;
        public float Light = -1, Glow = -1;
    }

    private readonly GameCore g = game;
    private readonly List<Shown> _shown = [];
    private bool _warm;

    void IRenderPart.FrameDone(double real)
    {
        if (g.Crew is null || g.Get<StorySystem>("story") is not { } story) return;
        if (!_warm)
        {
            // Compiled in the lobby, and not when LOT speaks of the choice.
            _warm = true;
            _ = WarmUp.Draw(host, WarmUp.Sample(Shader, normals: false));
        }
        for (var i = _shown.Count - 1; i >= 0; i--) if (!story.Rings.Contains(_shown[i].Ring)) Remove(i);
        foreach (var ring in story.Rings) if (ring.Made) Draw(Find(ring) ?? Add(ring));
    }

    private Shown? Find(LightRing ring)
    {
        foreach (var shown in _shown) if (shown.Ring == ring) return shown;
        return null;
    }

    private Shown Add(LightRing ring)
    {
        var material = new ShaderMaterial { Shader = ModelMaterials.Shader(Shader), RenderPriority = Priority };
        material.SetShaderParameter(Colour, ring.Color.ToGodot());
        var node = new MeshInstance3D
        {
            Name = "light_ring", Mesh = Strip(ring), MaterialOverride = material, Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        };
        host.AddChild(node);
        var shown = new Shown(ring, node, material);
        _shown.Add(shown);
        return shown;
    }

    private static ArrayMesh Strip(LightRing ring)
    {
        var across = LightRing.Across.Count;
        var uvs = new Vector2[(LightRing.Parts + 1) * across];
        var indices = new int[LightRing.Parts * (across - 1) * 6];
        var n = 0;
        for (var i = 0; i <= LightRing.Parts; i++)
        {
            for (var j = 0; j < across; j++)
            {
                var a = i * across + j;
                uvs[a] = new Vector2((float)LightRing.Across[j], (float)i / LightRing.Parts * Mathf.Tau);
                if (i == LightRing.Parts || j == across - 1) continue;
                foreach (var corner in (ReadOnlySpan<int>)[a, a + 1, a + across, a + across, a + 1, a + across + 1]) indices[n++] = corner;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = MemoryMarshal.Cast<float, Vector3>(ring.Points).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddArrays(Mesh.PrimitiveType.Triangles, arrays);
        GC.KeepAlive(arrays);   // see MeshArrays
        return mesh;
    }

    private void Draw(Shown shown)
    {
        var ring = shown.Ring;
        if (shown.Node.Visible != ring.Visible) shown.Node.Visible = ring.Visible;
        if (!ring.Visible) return;
        host.Place(shown.Node, ring.At);
        var (light, glow) = ((float)ring.Light, (float)ring.Glow);
        if (light != shown.Light) shown.Material.SetShaderParameter(Light, shown.Light = light);
        if (glow != shown.Glow) shown.Material.SetShaderParameter(Glow, shown.Glow = glow);
        shown.Material.SetShaderParameter(Clock, (float)ring.Time);
    }

    private void Remove(int i)
    {
        var shown = _shown[i];
        _shown.RemoveAt(i);
        var mesh = shown.Node.Mesh;
        shown.Node.Free();
        mesh.Dispose();
        shown.Material.Dispose();
    }

    public void Dispose()
    {
        for (var i = _shown.Count - 1; i >= 0; i--) if (GodotObject.IsInstanceValid(_shown[i].Node)) Remove(i);
    }
}
