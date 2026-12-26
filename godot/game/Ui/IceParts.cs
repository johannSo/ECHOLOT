using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Fight with the ice: how full the sample is and what has just happened to it (.probe in src/ui/style.css).</summary>
public sealed partial class SamplePart(IceReadout ice) : Part
{
    private const float NameSize = 1.08f, NoteSize = 0.92f;
    private static readonly Color Dark = new(3 / 255f, 4 / 255f, 5 / 255f, 0.66f);
    private Letters _name = null!, _note = null!;
    private string _label = "", _noteText = "";
    private float _sample = -1;

    protected override void Arrange()
    {
        _name = new Letters(Style.Text, M.Font(NameSize));
        _note = new Letters(Style.Text, M.Font(NoteSize));
    }

    private float NameHeight => NameSize * 1.35f * M.Rem;
    private float Height => NameHeight + NoteSize * 1.3f * M.Rem;

    public void Refresh(bool talking)
    {
        On = ice.On;
        if (!On) return;
        // In the cockpit it stands on the frame between window and displays, where it hides nothing.
        var top = ice.Below is { } below ? M.Height / 2 + (float)below : (1 - (talking ? 0.31f : 0.24f)) * M.Height - Height;
        MoveTo(M.Width / 2 - 7.5f * M.Rem, top);
        // A thousandth is less than a pixel of the bar.
        if (ReferenceEquals(ice.Label, _label) && ReferenceEquals(ice.Note, _noteText) && Mathf.Abs((float)ice.Sample - _sample) < 0.001f) return;
        (_label, _noteText, _sample) = (ice.Label, ice.Note, (float)ice.Sample);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = M.Rem, bar = 5.4f * r, height = Mathf.Round(0.3125f * r);
        Pen.Gradient(this, new Rect2(-2.6f * r, -0.3f * r, 20.2f * r, Height + 0.6f * r), false, (0, Pen.Clear), (0.2f, Dark), (0.8f, Dark), (1, Pen.Clear));
        var place = new Rect2(0, Mathf.Round((NameHeight - height) / 2), bar, height);
        DrawRect(place, Style.Faint);
        DrawRect(new Rect2(place.Position, new Vector2(bar * Mathf.Clamp(_sample, 0, 1), height)), Style.Sig);
        var x = Mathf.Round(bar + 0.8f * r);
        Pen.Text(this, _name, x, _name.Baseline(0, NameHeight), _label, Style.Ink);
        if (_noteText.Length > 0) Pen.Text(this, _note, x, _note.Baseline(NameHeight, Height - NameHeight), _noteText, Style.Sig);
    }
}

/// <summary>A ring around a place in the picture that is only drawn again when its size changes.</summary>
public abstract partial class RingPart : Part
{
    protected static readonly Color Dark = new(0, 0, 0, 0.45f);
    protected float Radius { get; private set; }

    protected void Place(double x, double y, double radius)
    {
        var at = new Vector2(MathF.Round((float)x, 1), MathF.Round((float)y, 1));
        if (at != Position) Position = at;
        if (Mathf.Abs((float)radius - Radius) < 0.1f) return;
        Radius = (float)radius;
        QueueRedraw();
    }

    /// <summary>Part of a circle on a dark seam, so that it can be seen in front of ice.</summary>
    protected void Arc(float radius, float from, float to, Color color, float width)
    {
        var points = Mathf.Clamp((int)(radius * (to - from) / 5), 8, 160);
        DrawArc(Vector2.Zero, radius, from, to, points, new Color(Dark, Dark.A * color.A), width + 2 * M.Line, true);
        DrawArc(Vector2.Zero, radius, from, to, points, color, width, true);
    }
}

/// <summary>Four arcs around the axis of the beam (.sight).</summary>
public sealed partial class SightPart(IceReadout ice) : RingPart
{
    /// <summary>An arc goes this far to both sides of its middle.</summary>
    private static readonly float Half = Mathf.Atan2(22.5f, 42.9f);
    private const float Faint = 0.7f, HitTime = 0.15f;
    private float _bright = Faint;

    protected override float FadeIn => 0.25f;

    public override void Tick(float real)
    {
        base.Tick(real);
        var goal = ice.LockOn ? 1 : Faint;
        if (!On || _bright == goal) return;
        _bright = Mathf.MoveToward(_bright, goal, real * (1 - Faint) / HitTime);
        SelfModulate = new Color(1, 1, 1, _bright);
    }

    public void Refresh()
    {
        On = ice.SightOn;
        if (!On) return;
        Place(ice.SightX, ice.SightY, ice.SightRadius);
    }

    public override void _Ready() => SelfModulate = new Color(1, 1, 1, Faint);

    public override void _Draw()
    {
        for (var k = 0; k < 4; k++)
        {
            var middle = Mathf.Pi / 4 + k * Mathf.Pi / 2;
            Arc(Radius * 0.968f, middle - Half, middle + Half, Style.Ink, M.Line);
        }
    }
}

/// <summary>Ring around the piece in the beam, which fills up with its cracks (.lock).</summary>
public sealed partial class LockPart(IceReadout ice) : RingPart
{
    private float _crack;

    protected override float FadeIn => 0.12f;

    public void Refresh()
    {
        On = ice.LockOn;
        if (!On) return;
        Place(ice.LockX, ice.LockY, ice.LockRadius);
        if (Mathf.Abs((float)ice.Crack - _crack) < 0.004f) return;
        _crack = (float)ice.Crack;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var radius = Radius * 0.92f;
        Arc(radius, 0, Mathf.Tau, new Color(Style.Ink, 0.45f), M.Line);
        if (_crack > 0.004f) Arc(radius, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * Mathf.Min(1, _crack), Style.Sig, 0.1875f * M.Rem);
    }
}
