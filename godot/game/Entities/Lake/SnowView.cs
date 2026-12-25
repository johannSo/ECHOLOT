using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.World.Lake;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>Draws marine snow and bubbles of air (src/entities/dive/snow.ts). <see cref="DiveBubbles"/> moves the bubbles.</summary>
public sealed class SnowView
{
    private static readonly StringName Off = "uOff", Hole = "uHole", Box = "uBox", PixelSize = "uPx", Strength = "uK", Stir = "uStir", Origin = "uO", Day = "uDay", Points = "uBubbles";

    private readonly (double Box, Rid Material)[] _clouds;
    private readonly Rid _bubbles;
    private readonly FloatPicture _places;

    public SnowView(LakeKit kit, Node3D root, LakeSnow.Cloud[] clouds)
    {
        _clouds = Array.ConvertAll(clouds, cloud =>
        {
            var material = kit.Material("lake_snow", 20);
            material.SetShaderParameter(Box, (float)cloud.Box);
            Show(kit, root, $"snow_{cloud.Box}", Mesh(MemoryMarshal.Cast<float, Vector3>(cloud.Positions).ToArray(), MemoryMarshal.Cast<float, Vector2>(cloud.Sizes).ToArray()), material);
            return (cloud.Box, material.GetRid());
        });
        _places = kit.Keep(new FloatPicture(DiveBubbles.Count, 2));
        var air = kit.Material("lake_bubbles", 21);
        air.SetShaderParameter(Points, _places.Texture);
        Show(kit, root, "bubbles", Mesh(new Vector3[DiveBubbles.Count], null), air);
        _bubbles = air.GetRid();
    }

    /// <summary>They stand around the camera wherever it looks.</summary>
    private static void Show(LakeKit kit, Node3D root, string name, ArrayMesh mesh, ShaderMaterial material) =>
        RenderingServer.InstanceSetIgnoreCulling(LakeKit.Show(root, name, kit.Keep(mesh), material).GetInstance(), true);

    private static ArrayMesh Mesh(Vector3[] points, Vector2[]? sizes)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        arrays[(int)Godot.Mesh.ArrayType.Vertex] = points;
        if (sizes is not null) arrays[(int)Godot.Mesh.ArrayType.TexUV] = sizes;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Points, arrays);
        return mesh;
    }

    private static double Mod(double a, double b) => (a % b + b) % b;

    /// <param name="dive">The state.</param>
    /// <param name="height">Of the picture in pixels.</param>
    /// <param name="fov">Vertical, in degrees.</param>
    public void Update(Dive dive, double height, double fov)
    {
        var camera = dive.Water.Camera;
        var water = dive.Phase == DivePhase.Water;
        // Pixels per metre at a distance of 1 m, twice: the sizes are radii.
        var pixels = height / Math.Tan(fov * Math.PI / 360);
        var from = camera - dive.SnowDrift;
        var middle = dive.Local - camera;
        var hole = new Vector4((float)middle.X, (float)middle.Y, (float)middle.Z, dive.View == "inside" ? 1.12f : 1.3f);
        foreach (var (box, material) in _clouds)
        {
            RenderingServer.MaterialSetParam(material, Off, new Vector3((float)Mod(from.X, box), (float)Mod(from.Y, box), (float)Mod(from.Z, box)));
            RenderingServer.MaterialSetParam(material, Hole, hole);
            RenderingServer.MaterialSetParam(material, PixelSize, (float)pixels);
            RenderingServer.MaterialSetParam(material, Stir, (float)dive.Stir);
            RenderingServer.MaterialSetParam(material, Strength, water ? 1f : 0.4f);
        }

        var bubbles = dive.Bubbles;
        var to = _places.Values;
        for (var i = 0; i < DiveBubbles.Count; i++)
        {
            bubbles.Positions.AsSpan(i * 3, 3).CopyTo(to.AsSpan(i * 4));
            to[i * 4 + 3] = bubbles.Sizes[i * 2];
            to[(DiveBubbles.Count + i) * 4] = bubbles.Sizes[i * 2 + 1];
        }
        _places.Upload();
        RenderingServer.MaterialSetParam(_bubbles, Origin, (bubbles.Origin - camera).ToGodot());
        RenderingServer.MaterialSetParam(_bubbles, PixelSize, (float)(pixels * 2));
        RenderingServer.MaterialSetParam(_bubbles, Day, dive.Phase == DivePhase.Ascent ? 0.5f : 0f);
    }
}
