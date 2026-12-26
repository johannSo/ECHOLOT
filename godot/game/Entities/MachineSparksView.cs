using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>
/// Draws what glows at the prospectors (src/render/sparks.ts) and the tracks of their wheels (src/render/tracks.ts), one call
/// each. Both come from the system "machineSparks"; the beam begins at the scanner in the hand of the figure.
/// </summary>
public sealed class MachineSparksView : IRenderPart, IDisposable
{
    private static readonly StringName P = "uP", C = "uC", S = "uS", A = "uA", E = "uE", Beam = "uBeam", BeamColour = "uBC", O = "uO", Age = "uAge",
        UpAxis = "uUpA", Spark = "uSpark", Gravity = "uGrav", Pixel = "uPix";
    /// <summary>Order among the transparent marks: tracks 5, prints 6, contact shadow 7.</summary>
    private const int TrackPriority = 5, SparkPriority = 40;

    private readonly RenderHost _host;
    private readonly MachineSparks _machines;
    private readonly Astronaut? _astronaut;
    private readonly ShaderMaterial _sparks = FarMesh.Material("sparks");
    private readonly MeshInstance3D _node;
    private readonly RowInstances _tracks;
    private readonly Vector3[] _glowAt = new Vector3[Sparks.GlowCount], _burstAt = new Vector3[Sparks.BurstCount];
    private readonly Vector4[] _glow = new Vector4[Sparks.GlowCount];

    /// <param name="astronaut">Knows where the scanner is; null in checks.</param>
    public MachineSparksView(RenderHost host, MachineSparks machines, Astronaut? astronaut)
    {
        (_host, _machines, _astronaut) = (host, machines, astronaut);
        _sparks.RenderPriority = SparkPriority;
        _node = FarMesh.Create("sparks", Squares(), _sparks);
        host.AddChild(_node);
        var material = FarMesh.Material("tracks");
        material.RenderPriority = TrackPriority;
        _tracks = new RowInstances("tracks", RowInstances.Quad(1), material, Tracks.Most);
        host.AddChild(_tracks.Node);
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

    /// <summary>For drawing them behind the loading screen (see WarmUp).</summary>
    public Node3D[] Samples() => [(Node3D)_node.Duplicate(), _tracks.Sample()];

    void IRenderPart.FrameDone(double real)
    {
        DrawTracks();
        var s = _machines.Sparks;
        if (_node.Visible != s.Visible) _node.Visible = s.Visible;
        if (!s.Visible) return;
        if (_machines.AtScanner && _astronaut?.Muzzle is { } muzzle) s.MoveMuzzle(muzzle);
        for (var i = 0; i < Sparks.GlowCount; i++)
        {
            _glowAt[i] = s.GlowAt[i].ToGodot();
            var colour = s.GlowColour[i].ToGodot();
            _glow[i] = new Vector4(colour.X, colour.Y, colour.Z, (float)s.GlowLight[i]);
        }
        for (var i = 0; i < Sparks.BurstCount; i++) _burstAt[i] = s.BurstAt[i].ToGodot();
        var material = _sparks.GetRid();
        RenderingServer.MaterialSetParam(material, P, _glowAt);
        RenderingServer.MaterialSetParam(material, C, _glow);
        RenderingServer.MaterialSetParam(material, S, new Vector3((float)s.GlowSize[0], (float)s.GlowSize[1], (float)s.GlowSize[2]));
        RenderingServer.MaterialSetParam(material, A, s.From.ToGodot());
        RenderingServer.MaterialSetParam(material, E, s.To.ToGodot());
        RenderingServer.MaterialSetParam(material, Beam, new Vector4((float)s.BeamLight, (float)s.BeamClock, (float)s.Charge, s.Jammed ? 1 : 0));
        RenderingServer.MaterialSetParam(material, BeamColour, s.Tint.ToGodot());
        RenderingServer.MaterialSetParam(material, O, _burstAt);
        RenderingServer.MaterialSetParam(material, Age, new Vector3((float)s.Age(0), (float)s.Age(1), (float)s.Age(2)));
        RenderingServer.MaterialSetParam(material, UpAxis, s.Up.ToGodot());
        RenderingServer.MaterialSetParam(material, Spark, Vector3.One * (float)s.SparkLight);
        RenderingServer.MaterialSetParam(material, Gravity, (float)s.Gravity);
        RenderingServer.MaterialSetParam(material, Pixel, (float)s.Pixel);
    }

    private void DrawTracks()
    {
        var tracks = _machines.Tracks;
        _tracks.Count = tracks.Visible ? tracks.Count : 0;
        if (!tracks.Visible) return;
        var ring = tracks.Rows;
        for (var k = 0; k < ring.Changed; k++)
        {
            var i = (ring.ChangedFrom + k) % ring.Capacity;
            Span<float> from = ring.Row(i), to = _tracks.Rows.Row(i);
            from[..3].CopyTo(to);
            to[3] = from[9];
            from.Slice(3, 3).CopyTo(to[4..]);
            to[7] = from[10];
            from.Slice(6, 3).CopyTo(to[8..]);
        }
        if (ring.Changed > 0) _tracks.Rows.Upload();
        ring.Uploaded();
        _host.Place(_tracks.Node, tracks.Anchor);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_node)) _node.Free();
        _sparks.Dispose();
        _tracks.Dispose();
    }
}
