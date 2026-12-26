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
    /// <summary>Order among the transparent marks: tracks 5, prints 6, contact shadow 7.</summary>
    private const int TrackPriority = 5;

    private readonly RenderHost _host;
    private readonly MachineSparks _machines;
    private readonly Astronaut? _astronaut;
    private readonly SparksMesh _sparks = new();
    private readonly RowInstances _tracks;

    /// <param name="astronaut">Knows where the scanner is; null in checks.</param>
    public MachineSparksView(RenderHost host, MachineSparks machines, Astronaut? astronaut)
    {
        (_host, _machines, _astronaut) = (host, machines, astronaut);
        host.AddChild(_sparks.Node);
        var material = FarMesh.Material("tracks");
        material.RenderPriority = TrackPriority;
        _tracks = new RowInstances("tracks", RowInstances.Quad(1), material, Tracks.Most);
        host.AddChild(_tracks.Node);
    }

    /// <summary>For drawing them behind the loading screen (see WarmUp).</summary>
    public Node3D[] Samples() => [(Node3D)_sparks.Node.Duplicate(), _tracks.Sample()];

    void IRenderPart.FrameDone(double real)
    {
        DrawTracks();
        var s = _machines.Sparks;
        if (!_sparks.Show(s.Visible)) return;
        if (_machines.AtScanner && _astronaut?.Muzzle is { } muzzle) s.MoveMuzzle(muzzle);
        _sparks.Write(s);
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
        _sparks.Dispose();
        _tracks.Dispose();
    }
}
