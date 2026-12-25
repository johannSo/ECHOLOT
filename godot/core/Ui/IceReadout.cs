using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>
/// Port of ice() in src/ui/hud.ts: level of the sample, ring to aim with, and a ring around the piece in the beam. Places in
/// px from the upper left corner of the picture.
/// </summary>
/// <remarks>
/// Phase E1 draws it (.probe, .sight and .lock in src/ui/style.css): a line of text with a bar and the note below; four arcs
/// with <see cref="SightRadius"/>, brighter while <see cref="LockOn"/>; a faint circle with <see cref="LockRadius"/> that
/// fills up with the cracks.
/// </remarks>
public sealed class IceReadout(GameCore g)
{
    /// <summary>Tangent of the angle below the line of sight at which the cockpit has room between window and displays.</summary>
    private const double Panel = 0.121;

    private DQuat _toCamera;
    private double _width, _height, _scale;

    public bool On { get; private set; }
    public string Label { get; private set; } = "";
    /// <summary>Empty = nothing.</summary>
    public string Note { get; private set; } = "";
    public double Sample { get; private set; }
    /// <summary>In the cockpit: distance of the display from the middle of the picture downwards. Null = above the lower edge, as outside.</summary>
    public double? Below { get; private set; }

    public bool SightOn { get; private set; }
    public double SightX { get; private set; }
    public double SightY { get; private set; }
    public double SightRadius { get; private set; }

    public bool LockOn { get; private set; }
    public double LockX { get; private set; }
    public double LockY { get; private set; }
    public double LockRadius { get; private set; }
    /// <summary>How far the piece has cracked, 0…1.</summary>
    public double Crack { get; private set; }

    /// <summary>Once per frame, when the camera is fixed.</summary>
    /// <param name="outside">Flying with the camera outside.</param>
    public void Update(IIceDisplay? ice, bool outside, double width, double height, double rem)
    {
        var label = g.Mode == "flight" ? ice?.Label : null;
        On = label is not null;
        SightOn = false;
        LockOn = false;
        Note = "";
        if (label is null) return;
        (_width, _height) = (width, height);
        _scale = height / 2 / Math.Tan(g.View.Fov * Math.PI / 360);
        _toCamera = g.View.Quat.Inverse();
        Label = label;
        Note = ice!.Note;
        Sample = ice.Sample;
        Below = outside ? null : MathX.Round(_scale * Panel);
        var radius = ice.Ring(out var at);
        if (radius > 0)
        {
            var p = Project(at);
            SightOn = p.Z > 1;
            (SightX, SightY, SightRadius) = (p.X, p.Y, radius * _scale / p.Z);
        }
        if (ice.Grip is not { } piece) return;
        var q = Project(piece.Pos);
        LockOn = q.Z > 1;
        (LockX, LockY) = (q.X, q.Y);
        LockRadius = Math.Min(height * 0.4, Math.Max(rem * 1.15, piece.R * 1.35 * _scale / q.Z));
        Crack = piece.Crack;
    }

    /// <summary>True position to picture; Z = depth in m.</summary>
    private DVec3 Project(in DVec3 p)
    {
        var v = (p - g.View.Pos).Rotate(_toCamera);
        var k = _scale / Math.Max(1e-3, -v.Z);
        return new DVec3(v.X * k + _width / 2, -v.Y * k + _height / 2, -v.Z);
    }
}
