using Echolot.Core;
using Echolot.Core.Maths;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>A large number with its unit and rows of small readings below, in the lower corners of the picture.</summary>
public abstract partial class ReadingsPart : Part
{
    protected const float BigSpacing = -0.03f;
    protected Letters Number { get; private set; } = null!;
    protected Letters Unit { get; private set; } = null!;
    protected Letters Label { get; private set; } = null!;
    protected Letters Value { get; private set; } = null!;
    private int _version = -1;

    /// <summary>Reading with a text, or with a bar if Bar is set.</summary>
    protected readonly record struct Row(string Label, string Value, double? Bar = null, bool Hot = false);

    protected readonly List<Row> Rows = [];

    protected override void Arrange()
    {
        Number = new Letters(Style.Mono, M.Font(2.3f));
        Unit = new Letters(Style.Text, M.Font(1));
        Label = new Letters(Style.Text, M.Font(0.95f));
        Value = new Letters(Style.Mono, M.Font(0.86f));
    }

    public void Refresh(bool on, int version)
    {
        On = on;
        if (!on || version == _version) return;
        _version = version;
        QueueRedraw();
    }

    protected float RowHeight => 0.95f * 1.5f * M.Rem;
    private float BarWidth => 5.4f * M.Rem;
    protected float UnitWidth(string unit) => Mathf.Max(2.5f * M.Rem, Unit.Width(unit));
    protected float BigWidth(string number, string unit) => Pen.NumberWidth(Number, number, BigSpacing) + 0.35f * M.Rem + UnitWidth(unit);

    protected float RowsWidth()
    {
        var width = 0f;
        foreach (var row in Rows) width = Mathf.Max(width, Label.Width(row.Label) + 0.6f * M.Rem + (row.Bar is null ? Pen.NumberWidth(Value, row.Value) : BarWidth));
        return width;
    }

    /// <summary>Draws number and rows; x = left edge of the column, bottom = its lower edge.</summary>
    protected void DrawColumn(float x, float width, float bottom, string number, string unit, bool right, string? caption = null)
    {
        var r = M.Rem;
        x = Mathf.Round(x);
        var y = bottom - Rows.Count * RowHeight;
        var top = y - 0.55f * r;
        foreach (var row in Rows)
        {
            Pen.Text(this, Label, x, Label.Baseline(y, RowHeight), row.Label, row.Hot ? Style.Sig : Style.DimHud);
            if (row.Bar is { } bar)
            {
                var line = Mathf.Round(0.1875f * r);
                var place = new Rect2(x + width - BarWidth, Mathf.Round(y + (RowHeight - line) / 2), BarWidth, line);
                Bar(place, 1, Style.Faint);
                Bar(place, (float)bar, row.Hot ? Style.Sig : Style.Ink);
            }
            else Pen.Number(this, Value, x + width - Pen.NumberWidth(Value, row.Value), Value.Baseline(y, 0.86f * 1.5f * r) + 0.02f * r, row.Value, row.Hot ? Style.Sig : Style.Ink);
            y += RowHeight;
        }
        if (caption is not null)
        {
            var height = 0.9f * 1.3f * r;
            top -= height;
            var small = new Letters(Style.Text, M.Font(0.9f));
            Pen.Text(this, small, Mathf.Round(right ? x + width - small.Width(caption) : x), small.Baseline(top, height), caption, Style.DimHud);
        }
        top -= 2.3f * r;
        var baseline = Number.Baseline(top, 2.3f * r);
        var start = Mathf.Round(right ? x + width - BigWidth(number, unit) : x);
        var end = start + Pen.Number(this, Number, start, baseline, number, Style.Ink, Halo.Hud, BigSpacing);
        var x2 = Mathf.Round(end + 0.35f * r);
        // The font has no small digit two.
        var oxygen = unit.EndsWith('₂');
        if (oxygen) unit = unit[..^1];
        Pen.Text(this, Unit, x2, baseline, unit, Style.DimHud);
        if (oxygen) Pen.Text(this, new Letters(Style.Text, M.Font(0.62f)), x2 + Unit.Width(unit), baseline + 0.12f * r, "2", Style.DimHud);
    }

    private void Bar(Rect2 r, float part, Color color)
    {
        if (part <= 0) return;
        var size = new Vector2(r.Size.X * part, r.Size.Y);
        // A tilted display needs smooth edges.
        if (Rotation == 0) DrawRect(new Rect2(r.Position, size), color);
        else DrawLine(r.Position + new Vector2(0, size.Y / 2), r.Position + new Vector2(size.X, size.Y / 2), color, size.Y, true);
    }

    /// <summary>Shadow in the lower corner behind everything.</summary>
    protected void DrawShadow(bool right, float width, float height, float edge)
    {
        float r = M.Rem, margin = 1.2f * edge;
        if (right) Pen.Shadow(this, Pen.CornerBottomRight, -width - 7 * r, -height - 5 * r, margin, margin);
        else Pen.Shadow(this, Pen.CornerBottomLeft, -margin, -height - 5 * r, width + 7 * r, margin);
    }
}

/// <summary>Speed, heading and fuel of the ship, to the right of the artificial horizon.</summary>
public sealed partial class SpeedPart(Readouts r) : ReadingsPart
{
    protected override void Arrange()
    {
        base.Arrange();
        MoveTo(M.Edge, M.Height - M.Edge);
    }

    public override void _Draw()
    {
        Rows.Clear();
        Rows.Add(new Row(Loc.L("Kurs", "Heading"), r.Heading.Text));
        if (r.Warp.Text.Length > 0) Rows.Add(new Row(Loc.L("Zeitraffer", "Time-lapse"), r.Warp.Text));
        Rows.Add(new Row(Loc.L("Schub", "Thrust"), "", r.Thrust.Value));
        Rows.Add(new Row(Loc.L("Treibstoff", "Fuel"), "", r.Fuel.Value, r.FuelLow));
        var width = Mathf.Max(RowsWidth(), BigWidth(r.Speed.Text, r.SpeedUnit.Text));
        var height = 2.85f * M.Rem + Rows.Count * RowHeight;
        DrawShadow(false, 8.2f * M.Rem + width, height, M.Edge);
        DrawColumn(8.2f * M.Rem, width, 0, r.Speed.Text, r.SpeedUnit.Text, false);
    }
}

/// <summary>Artificial horizon.</summary>
public sealed partial class HorizonPart(Readouts r) : Part
{
    private const int Corners = 48;
    private static readonly Color Ground = new(Style.Ink, 0.17f), Sky = new(3 / 255f, 4 / 255f, 5 / 255f, 0.42f), Dim = new(Style.Ink, 0.66f);
    private readonly Vector2[] _disc = new Vector2[Corners];
    private double _pitch = 9, _roll = 9;

    protected override void Arrange() => MoveTo(M.Edge, M.Height - M.Edge - 7 * M.Rem);

    public void Refresh()
    {
        On = r.Outside;
        // A quarter of a pixel on the instrument is the smallest step one can see.
        if (!On || (Math.Abs(r.Pitch - _pitch) < 0.004 && Math.Abs(MathX.WrapPi(r.Roll - _roll)) < 0.004)) return;
        (_pitch, _roll) = (r.Pitch, r.Roll);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float u = M.Rem / 16, size = 7 * M.Rem, radius = size / 2 - 2 * u, k = radius / 0.75f;
        var middle = new Vector2(size / 2, size / 2);
        DrawCircle(middle, radius, Sky, true, -1, true);
        DrawSetTransform(middle, (float)_roll);
        var y = (float)_pitch * k;
        DrawGround(y, radius);
        // Lines end at the rim of the disc.
        Chord(y, radius, radius, Style.Ink, 1.2f * u);
        for (var degrees = -80; degrees <= 80; degrees += 10)
        {
            if (degrees == 0) continue;
            var q = y - Mathf.DegToRad(degrees) * k;
            if (Mathf.Abs(q) <= radius) Chord(q, radius, radius * (degrees % 30 != 0 ? 0.14f : 0.3f), Dim, u);
        }
        DrawSetTransform(middle);
        DrawArc(Vector2.Zero, radius, 0, Mathf.Tau, 64, Style.Hair, u, true);
        for (var side = -1; side <= 1; side += 2)
        {
            Vector2 a = new(side * radius * 0.52f, 0), b = new(side * radius * 0.2f, 0), c = new(side * radius * 0.1f, radius * 0.1f);
            DrawLine(a, b, Style.Sig, 2 * u, true);
            DrawLine(b, c, Style.Sig, 2 * u, true);
        }
    }

    private void Chord(float y, float radius, float half, Color color, float width)
    {
        if (Mathf.Abs(y) >= radius) return;
        half = Mathf.Min(half, Mathf.Sqrt(radius * radius - y * y));
        DrawLine(new Vector2(-half, y), new Vector2(half, y), color, width, true);
    }

    /// <summary>The part of the disc below the horizon.</summary>
    private void DrawGround(float y, float radius)
    {
        if (y >= radius * 0.998f) return;
        if (y <= -radius * 0.998f)
        {
            DrawCircle(Vector2.Zero, radius, Ground, true, -1, true);
            return;
        }
        var from = Mathf.Asin(y / radius);
        var sweep = Mathf.Pi - 2 * from;
        for (var i = 0; i < Corners; i++) _disc[i] = Vector2.FromAngle(from + sweep * i / (Corners - 1)) * radius;
        DrawColoredPolygon(_disc, Ground);
    }
}

/// <summary>Altitude and rate of climb, with the plumb line on the right: its bob shows the height on a logarithmic scale.</summary>
public sealed partial class AltitudePart(Readouts r) : ReadingsPart
{
    private static readonly Color Dim = new(Style.Ink, 0.66f);
    private readonly Vector2[] _bob = new Vector2[5];

    protected override void Arrange()
    {
        base.Arrange();
        MoveTo(M.Width - M.Edge, M.Height - M.Edge);
    }

    public override void _Draw()
    {
        Rows.Clear();
        Rows.Add(new Row(r.Sinking ? Loc.L("Sinken", "Sink") : Loc.L("Steigen", "Climb"), r.Climb.Text));
        if (r.Radar.Text.Length > 0) Rows.Add(new Row(Loc.L("Über Grund", "Above ground"), r.Radar.Text));
        if (r.Pressure.Text.Length > 0) Rows.Add(new Row(Loc.L("Außendruck", "Pressure"), r.Pressure.Text));
        Rows.Add(new Row(Loc.L("Fahrwerk", "Gear"), r.Gear.Text));
        var lead = 4.4f * M.Rem;
        var width = Mathf.Max(RowsWidth(), BigWidth(r.Altitude.Text, r.AltitudeUnit.Text));
        var left = -lead - 0.6f * M.Rem - width;
        DrawShadow(true, -left, Mathf.Max(8.6f * M.Rem, 2.85f * M.Rem + Rows.Count * RowHeight), M.Edge);
        DrawColumn(left, width, 0, r.Altitude.Text, r.AltitudeUnit.Text, true);
        DrawLead(lead);
    }

    private void DrawLead(float width)
    {
        float u = M.Rem / 16, height = 8.6f * M.Rem, x = -7.5f * u, top = -height + 8 * u, bottom = -8 * u;
        var small = new Letters(Style.Text, Mathf.RoundToInt(height * 0.078f));
        DrawLine(new Vector2(x, top), new Vector2(x, bottom), Dim, u);
        float Y(double metres) => bottom - (float)Math.Log10(metres) / 8 * (bottom - top);
        for (var e = 0; e <= 8; e++) DrawLine(new Vector2(x, Y(Math.Pow(10, e))), new Vector2(x - (e % 2 == 1 ? 4 : 7) * u, Y(Math.Pow(10, e))), Dim, u);
        var y = bottom - (float)r.Lead.Value * (bottom - top);
        LeadLabel(10, "10 m");
        LeadLabel(1e3, "1 km");
        LeadLabel(1e5, "100 km");
        LeadLabel(1e7, Loc.L("10 000 km", "10,000 km"));
        (_bob[0], _bob[1], _bob[2], _bob[3], _bob[4]) = (new Vector2(x - 4.5f * u, y - 6 * u), new Vector2(x + 4.5f * u, y - 6 * u), new Vector2(x + 4.5f * u, y - u), new Vector2(x, y + 8 * u), new Vector2(x - 4.5f * u, y - u));
        Pen.Shape(this, _bob, Style.Sig);

        void LeadLabel(double metres, string text)
        {
            var at = Y(metres);
            if (Mathf.Abs(at - y) <= height * 0.075f) return;
            Pen.Text(this, small, Mathf.Round(x - 11 * u - small.Width(text)), Mathf.Round(at + (small.Ascent - small.Descent) / 2), text, Dim);
        }
    }
}

/// <summary>Landing aid: drift as a cross, sink rate with its limit, slope of the ground.</summary>
public sealed partial class LandingPart(Readouts r) : Part
{
    private static readonly Color Dim = new(Style.Ink, 0.66f), Rings = new(Style.Ink, 0.3f), Disc = new(3 / 255f, 4 / 255f, 5 / 255f, 0.55f), Danger = new(Style.Sig, 0.5f);
    private readonly Vector2[] _hand = new Vector2[3];
    private Letters _small = null!, _value = null!;
    private Vector2 _drift = new(-99, 0);
    private float _sink = -1, _limit = -1;
    private string _driftText = "", _slopeText = "", _sinkText = "";

    // The original draws on 240 × 168 units.
    private float U => 10.5f * M.Rem / 168;
    private float Radius => 56 * U;

    protected override void Arrange()
    {
        MoveTo((M.Width - 15 * M.Rem) / 2, M.Height - 12.1f * M.Rem);
        _small = new Letters(Style.Text, Mathf.RoundToInt(12.5f * U));
        _value = new Letters(Style.Mono, Mathf.RoundToInt(13 * U));
    }

    private float Scaled(double v) => (float)Math.Min(1, Math.Sqrt(Math.Abs(v) / 20)) * Radius;
    private float SinkY(double v) => (10 + (float)Math.Min(1, Math.Sqrt(Math.Max(0, v) / 60)) * 112) * U;

    public void Refresh()
    {
        On = r.Landing;
        if (!On) return;
        var speed = r.Drift;
        var k = speed > 1e-3 ? Scaled(speed) / (float)speed : 0;
        var drift = new Vector2((float)r.DriftX * k, -(float)r.DriftY * k);
        float sink = SinkY(r.Sink), limit = SinkY(Math.Min(60, r.SinkLimit));
        if (drift.DistanceSquaredTo(_drift) < 0.06f && Mathf.Abs(sink - _sink) < 0.25f && Mathf.Abs(limit - _limit) < 0.25f
            && ReferenceEquals(_driftText, r.DriftText.Text) && ReferenceEquals(_slopeText, r.SlopeText.Text) && ReferenceEquals(_sinkText, r.SinkText.Text)) return;
        (_drift, _sink, _limit, _driftText, _slopeText, _sinkText) = (drift, sink, limit, r.DriftText.Text, r.SlopeText.Text, r.SinkText.Text);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float u = U, rem = M.Rem, line = rem / 16;
        Pen.Shadow(this, Pen.Spot, -4 * rem, -2.5f * rem, 19 * rem, 14.5f * rem);
        var middle = new Vector2(74 * u, 66 * u);
        DrawCircle(middle, Radius, Disc, true, -1, true);
        foreach (var v in (ReadOnlySpan<double>)[1, 5, 20]) DrawArc(middle, Scaled(v), 0, Mathf.Tau, 48, Rings, line, true);
        DrawLine(middle - new Vector2(Radius, 0), middle + new Vector2(Radius, 0), Rings, line);
        DrawLine(middle - new Vector2(0, Radius), middle + new Vector2(0, Radius), Rings, line);
        var at = middle + _drift;
        var color = r.DriftBad ? Style.Sig : Style.Ink;
        DrawLine(middle, at, color, 1.6f * line, true);
        DrawLine(at - new Vector2(7 * u, 0), at + new Vector2(7 * u, 0), color, 1.6f * line);
        DrawLine(at - new Vector2(0, 7 * u), at + new Vector2(0, 7 * u), color, 1.6f * line);
        DrawCircle(at, 3 * u, color, true, -1, true);

        float x = 162 * u, bottom = 122 * u;
        DrawLine(new Vector2(x, 10 * u), new Vector2(x, bottom), Dim, line);
        foreach (var v in (ReadOnlySpan<double>)[0, 2, 5, 10, 20, 40, 60]) DrawLine(new Vector2(x, SinkY(v)), new Vector2(x + 5 * u, SinkY(v)), Dim, line);
        DrawRect(new Rect2(x - 3 * u, _limit, 3 * u, bottom - _limit), Danger);
        (_hand[0], _hand[1], _hand[2]) = (new Vector2(x - line, _sink), new Vector2(x - 11 * u, _sink - 6 * u), new Vector2(x - 11 * u, _sink + 6 * u));
        Pen.Shape(this, _hand, r.SinkBad ? Style.Sig : Style.Ink);
        SinkMark(2, "2");
        SinkMark(10, "10");
        SinkMark(40, "40");

        Reading(36, "Drift", _driftText, r.DriftBad);
        Reading(118, Loc.L("Hang", "Slope"), _slopeText, r.Slope > 18);
        Reading(198, Loc.L("Sinken", "Sink"), _sinkText, r.SinkBad);

        void SinkMark(double v, string text) => Pen.Text(this, _small, x + 9 * u, Mathf.Round(SinkY(v) + (_small.Ascent - _small.Descent) / 2), text, Dim, Halo.None);

        void Reading(float middleX, string label, string value, bool hot)
        {
            Pen.Text(this, _small, Mathf.Round(middleX * u - _small.Width(label) / 2), Mathf.Round(142 * u), label, Dim);
            Pen.Text(this, _value, Mathf.Round(middleX * u - _value.Width(value) / 2), Mathf.Round(160 * u), value, hot ? Style.Sig : Style.Ink);
        }
    }
}

/// <summary>Air, gas and temperature, lower left and slightly tilted like a projection in the helmet.</summary>
public sealed partial class SuitPart(Readouts r) : ReadingsPart
{
    protected override void Arrange()
    {
        base.Arrange();
        MoveTo(1.6f * M.Edge, M.Height - M.Edge);
        // Closest flat match to perspective(60rem) rotateY(11deg) rotateZ(-1.2deg) over the width of the display.
        Rotation = Mathf.DegToRad(-1.2f);
        Scale = new Vector2(0.945f, 0.98f);
    }

    public override void _Draw()
    {
        Rows.Clear();
        Rows.Add(new Row(Loc.L("Sauerstoff", "Oxygen"), "", r.OxygenBar.Value, r.OxygenLow));
        Rows.Add(new Row(Loc.L("Kaltgas", "Cold gas"), "", r.Gas.Value));
        Rows.Add(new Row(Loc.L("Anzugdruck", "Suit pressure"), r.SuitPressure.Text));
        Rows.Add(new Row(Loc.L("Außen", "Outside"), r.Outdoors.Text));
        var width = Mathf.Max(Mathf.Max(RowsWidth(), 11 * M.Rem), BigWidth(r.Oxygen.Text, "% O₂"));
        DrawShadow(false, width, 2.85f * M.Rem + Rows.Count * RowHeight, M.Edge);
        DrawColumn(0, width, 0, r.Oxygen.Text, "% O₂", false);
    }
}

/// <summary>Way back to the ship, gravity, lamp and visor, lower right.</summary>
public sealed partial class SuitRightPart(Readouts r) : ReadingsPart
{
    protected override void Arrange()
    {
        base.Arrange();
        MoveTo(M.Width - 1.6f * M.Edge, M.Height - M.Edge);
        Rotation = Mathf.DegToRad(1.2f);
        Scale = new Vector2(0.945f, 0.98f);
    }

    public override void _Draw()
    {
        Rows.Clear();
        Rows.Add(new Row(Loc.L("Schwerkraft", "Gravity"), r.Gravity.Text));
        Rows.Add(new Row(Loc.L("Helmlampe", "Helmet lamp"), r.Lamp ? Loc.L("an", "on") : Loc.L("aus", "off")));
        Rows.Add(new Row(Loc.L("Sonnenvisier", "Sun visor"), r.Visor ? Loc.L("unten", "down") : Loc.L("oben", "up")));
        var width = Mathf.Max(Mathf.Max(RowsWidth(), 11 * M.Rem), BigWidth(r.ShipDistance.Text, r.ShipDistanceUnit.Text));
        DrawShadow(true, width, 4.02f * M.Rem + Rows.Count * RowHeight, M.Edge);
        DrawColumn(-width, width, 0, r.ShipDistance.Text, r.ShipDistanceUnit.Text, true, Loc.L("bis zur Kormoran", "to the Kormoran"));
    }
}

/// <summary>Darker rim of the helmet. Only the rim is drawn: a full-screen picture would cost the laptop more.</summary>
public sealed partial class VisorPart : Part
{
    private const int Steps = 64;

    public override void _Draw()
    {
        // radial-gradient(ellipse 74% 78% at 50% 47%, transparent 72%, black 34 %)
        var middle = new Vector2(0.5f * M.Width, 0.47f * M.Height);
        var radius = new Vector2(0.74f * M.Width, 0.78f * M.Height);
        var points = new Vector2[Steps * 3];
        var colors = new Color[Steps * 3];
        var indices = new int[Steps * 12];
        for (var i = 0; i < Steps; i++)
        {
            var d = Vector2.FromAngle(Mathf.Tau * i / Steps) * radius;
            (points[i], points[Steps + i], points[2 * Steps + i]) = (middle + d * 0.72f, middle + d, middle + d * 1.6f);
            (colors[i], colors[Steps + i], colors[2 * Steps + i]) = (Colors.Transparent, new Color(0, 0, 0, 0.34f), new Color(0, 0, 0, 0.34f));
            var next = (i + 1) % Steps;
            for (var ring = 0; ring < 2; ring++)
            {
                int a = ring * Steps + i, b = ring * Steps + next, k = (ring * Steps + i) * 6;
                (indices[k], indices[k + 1], indices[k + 2], indices[k + 3], indices[k + 4], indices[k + 5]) = (a, b, a + Steps, b, b + Steps, a + Steps);
            }
        }
        RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), indices, points, colors);
    }
}

/// <summary>Journey between two worlds, at the bottom.</summary>
public sealed partial class TripPart(Readouts r) : Part
{
    private Letters _ends = null!, _day = null!, _small = null!;
    private int _version = -1;

    protected override void Arrange()
    {
        _ends = new Letters(Style.Big, M.Font(1.7f));
        _day = new Letters(Style.Mono, M.Font(0.95f));
        _small = new Letters(Style.Text, M.Font(0.94f));
        MoveTo(M.Width / 2, M.Height - 1.7f * M.Rem);
    }

    public void Refresh()
    {
        On = r.Cruising;
        if (!On || r.CruiseVersion == _version) return;
        _version = r.CruiseVersion;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float rem = M.Rem, width = Mathf.Round(Mathf.Min(46 * rem, 0.7f * M.Width)), left = Mathf.Round(-width / 2);
        float low = 0.94f * 1.45f * rem, high = 1.7f * 1.1f * rem, lineY = Mathf.Round(-low - 0.5f * rem), top = lineY - 0.65f * rem - high;
        var dark = new Color(2 / 255f, 3 / 255f, 4 / 255f);
        Pen.Gradient(this, new Rect2(-M.Width / 2, top - 5.5f * rem, M.Width, -top + 7.2f * rem), true, (0, new Color(dark, 0)), (0.38f, new Color(dark, 0.72f)), (0.62f, new Color(dark, 0.94f)), (1, new Color(dark, 0.94f)));
        var baseline = _ends.Baseline(top, high);
        Pen.Text(this, _ends, left, baseline, r.From.Text, Style.Ink);
        Pen.Text(this, _ends, Mathf.Round(left + width - _ends.Width(r.To.Text)), baseline, r.To.Text, Style.Ink);
        // The middle text sits between both names, not in the middle of the line (justify-content: space-between).
        Pen.Text(this, _day, Mathf.Round(Between(_ends.Width(r.From.Text), _ends.Width(r.To.Text), _day.Width(r.Days.Text))), baseline, r.Days.Text, Style.Ink);
        DrawRect(new Rect2(left, lineY, width, M.Line), Style.Faint);
        var done = Mathf.Round(width * (float)r.Way.Value);
        DrawRect(new Rect2(left, lineY, done, M.Line), Style.Sig);
        Pen.Diamond(this, new Vector2(left + done, lineY + M.Line / 2), 0.31f * rem, Style.Sig);
        baseline = _small.Baseline(-low, low);
        Pen.Text(this, _small, left, baseline, r.Date.Text, Style.Dim);
        Pen.Text(this, _small, Mathf.Round(left + width - _small.Width(r.Left.Text)), baseline, r.Left.Text, Style.Dim);
        if (r.CanSkip)
        {
            var key = KeyNames.Of("cruise");
            var text = " " + Loc.L("Vorspulen", "Fast forward");
            var x = Between(_small.Width(r.Date.Text), _small.Width(r.Left.Text), (float)_small.Key(key) + _small.Width(text));
            _small.DrawKey(this, x, baseline, key, Style.Dim, M.Line);
            Pen.Text(this, _small, Mathf.Round(x + (float)_small.Key(key)), baseline, text, Style.Dim);
        }

        float Between(float a, float b, float own) => left + a + (width - a - b - own) / 2;
    }
}

/// <summary>Display of the Listener: what it hears, and in which direction the source lies.</summary>
public sealed partial class ListenerPart(Readouts r) : Part
{
    private static readonly Color Dim = new(Style.Ear, 0.3f), Scale0 = new(Style.Ear, 0.4f), Clear = new(Style.Ear, 0);
    private readonly Vector2[] _wave = new Vector2[510];
    private Letters _label = null!, _value = null!;
    private float[]? _source;
    private float _last = 9, _first = 9;
    private double _bearing = 9, _level = -1;
    private string _text = "";

    protected override void Arrange()
    {
        _label = new Letters(Style.Text, M.Font(0.92f));
        _value = new Letters(Style.Mono, M.Font(0.86f));
        MoveTo(M.Width - M.Edge - 15.5f * M.Rem, 0.34f * M.Height);
    }

    public void Refresh(ListenerSource? source)
    {
        On = r.ListenerOn && source is not null;
        if (!On) return;
        _source = source!.Wave;
        // New values enter at the end and push the others on: two of them tell whether anything has moved.
        var bearing = r.Bearing ?? 9;
        if (_source[^1] == _last && _source[0] == _first && Math.Abs(bearing - _bearing) < 0.002 && Math.Abs(r.ReceptionLevel - _level) < 0.01 && ReferenceEquals(_text, r.Reception.Text)) return;
        (_last, _first, _bearing, _level, _text) = (_source[^1], _source[0], bearing, r.ReceptionLevel, r.Reception.Text);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_source is null) return;
        float rem = M.Rem, u = rem / 16, width = 15.5f * rem, head = 0.92f * 1.45f * rem, height = 4.6f * rem;
        var dark = Style.Band;
        var box = new Rect2(-3.6f * rem, -0.7f * rem, width + 3.6f * rem + 1.2f * M.Edge, head + height + 1.2f * rem);
        Pen.Gradient(this, box, false, (0, Pen.Clear), (3.2f * rem / box.Size.X, dark), (1, dark));
        Pen.Text(this, _label, 0, _label.Baseline(0, head), Loc.L("Horcher", "Listener"), Style.Ear);
        Pen.Text(this, _value, Mathf.Round(width - _value.Width(_text)), _value.Baseline(0, 0.86f * 1.6f * rem), _text, Style.Ear);
        var middle = head + height * 0.44f;
        DrawLine(new Vector2(0, middle), new Vector2(width, middle), Dim, u);
        // Single lines: a polyline breaks at bends as sharp as these.
        var n = Math.Min(_wave.Length / 2 + 1, _source.Length);
        for (var i = 0; i < n; i++)
        {
            var at = new Vector2(width * i / (n - 1), middle - _source[i] * height * 0.44f * 0.94f);
            if (i > 0) _wave[2 * i - 1] = at;
            if (i < n - 1) _wave[2 * i] = at;
        }
        DrawMultiline(_wave, Style.Ear, 1.2f * u, true);
        // Direction: how far to the side the source lies; the weaker, the more blurred.
        var y = head + height - 7 * u;
        DrawLine(new Vector2(0, y), new Vector2(width, y), Scale0, u);
        DrawLine(new Vector2(width / 2, y - 5 * u), new Vector2(width / 2, y + 5 * u), Scale0, u);
        if (_bearing > 1) return;
        var x = width / 2 + (float)_bearing * (width / 2 - 6 * u);
        var blur = (4 + 26 * (1 - (float)MathX.Saturate(_level * 1.6))) * u;
        Pen.Gradient(this, new Rect2(x - blur, y - 3.5f * u, 2 * blur, 7 * u), false, (0, Clear), (0.5f, Style.Ear), (1, Clear));
    }
}
