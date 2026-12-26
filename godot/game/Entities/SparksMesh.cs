using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>Draws one <see cref="Sparks"/> in one call: glows, beam and sparks (src/render/sparks.ts).</summary>
public sealed class SparksMesh : IDisposable
{
    private static readonly StringName S = "uS", A = "uA", E = "uE", Beam = "uBeam", BeamColour = "uBC", Age = "uAge", UpAxis = "uUpA", Spark = "uSpark",
        Gravity = "uGrav", Pixel = "uPix";
    private static readonly StringName[] P = ["uP0", "uP1", "uP2"], C = ["uC0", "uC1", "uC2"], O = ["uO0", "uO1", "uO2"];
    /// <summary>Order among the transparent marks.</summary>
    private const int Priority = 40;
    private readonly ShaderMaterial _sparks = FarMesh.Material("sparks");

    public MeshInstance3D Node { get; }

    public SparksMesh()
    {
        _sparks.RenderPriority = Priority;
        Node = FarMesh.Create("sparks", Squares(), _sparks);
    }

    /// <summary>One square per glow, piece of the beam and spark.</summary>
    private static ArrayMesh Squares()
    {
        var (numbers, kinds) = Sparks.Instances();
        var points = new Vector3[kinds.Length * 4];
        var custom = new float[kinds.Length * 16];
        var indices = new int[kinds.Length * 6];
        ReadOnlySpan<Vector2> corners = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
        ReadOnlySpan<int> order = [0, 1, 2, 0, 2, 3];
        for (var i = 0; i < kinds.Length; i++)
        {
            for (var c = 0; c < 4; c++)
            {
                points[i * 4 + c] = new Vector3(corners[c].X, corners[c].Y, kinds[i]);
                numbers.AsSpan(i * 4, 4).CopyTo(custom.AsSpan((i * 4 + c) * 4));
            }
            for (var c = 0; c < 6; c++) indices[i * 6 + c] = i * 4 + order[c];
        }
        return DustRingView.Build(Mesh.PrimitiveType.Triangles, points, custom, null, indices);
    }

    /// <summary>Returns whether it is to be seen.</summary>
    public bool Show(bool visible)
    {
        if (Node.Visible != visible) Node.Visible = visible;
        return visible;
    }

    public void Write(Sparks s)
    {
        var material = _sparks.GetRid();
        for (var i = 0; i < Sparks.GlowCount; i++)
        {
            var colour = s.GlowColour[i].ToGodot();
            RenderingServer.MaterialSetParam(material, P[i], s.GlowAt[i].ToGodot());
            RenderingServer.MaterialSetParam(material, C[i], new Vector4(colour.X, colour.Y, colour.Z, (float)s.GlowLight[i]));
        }
        for (var i = 0; i < Sparks.BurstCount; i++) RenderingServer.MaterialSetParam(material, O[i], s.BurstAt[i].ToGodot());
        RenderingServer.MaterialSetParam(material, S, new Vector3((float)s.GlowSize[0], (float)s.GlowSize[1], (float)s.GlowSize[2]));
        RenderingServer.MaterialSetParam(material, A, s.From.ToGodot());
        RenderingServer.MaterialSetParam(material, E, s.To.ToGodot());
        RenderingServer.MaterialSetParam(material, Beam, new Vector4((float)s.BeamLight, (float)s.BeamClock, (float)s.Charge, s.Jammed ? 1 : 0));
        RenderingServer.MaterialSetParam(material, BeamColour, s.Tint.ToGodot());
        RenderingServer.MaterialSetParam(material, Age, new Vector3((float)s.Age(0), (float)s.Age(1), (float)s.Age(2)));
        RenderingServer.MaterialSetParam(material, UpAxis, s.Up.ToGodot());
        RenderingServer.MaterialSetParam(material, Spark, Vector3.One * (float)s.SparkLight);
        RenderingServer.MaterialSetParam(material, Gravity, (float)s.Gravity);
        RenderingServer.MaterialSetParam(material, Pixel, (float)s.Pixel);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(Node)) Node.Free();
        _sparks.Dispose();
    }
}
