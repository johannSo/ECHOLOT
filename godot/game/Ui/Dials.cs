using Echolot.Core;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Readings with the plumb line beside them: its bob shows the height above the ground, or the place between ice and lake bed.</summary>
public abstract partial class LeadPart : ReadingsPart
{
    private static readonly Color Dim = new(Style.Ink, 0.66f);
    private readonly Vector2[] _bob = new Vector2[5];
    private Letters _small = null!;

    protected float LeadWidth => 4.4f * M.Rem;
    protected float LeadHeight => 8.6f * M.Rem;

    protected override void Arrange()
    {
        base.Arrange();
        _small = new Letters(Style.Text, Mathf.RoundToInt(LeadHeight * 0.078f));
        MoveTo(M.Width - M.Edge, M.Height - M.Edge);
    }

    private float Unit1 => M.Rem / 16;
    private float X => -7.5f * Unit1;
    private float Top => -LeadHeight + 8 * Unit1;
    private float Bottom => -8 * Unit1;

    /// <summary>Line with nine marks and the bob; at = 0 (above) … 1.</summary>
    /// <returns>The place of the bob.</returns>
    protected float DrawLine(double at)
    {
        float u = Unit1, x = X;
        DrawLine(new Vector2(x, Top), new Vector2(x, Bottom), Dim, u);
        for (var i = 0; i <= 8; i++)
        {
            var y = Mathf.Lerp(Top, Bottom, i / 8f);
            DrawLine(new Vector2(x, y), new Vector2(x - (i % 2 == 1 ? 4 : 7) * u, y), Dim, u);
        }
        var bob = Mathf.Lerp(Top, Bottom, (float)at);
        (_bob[0], _bob[1], _bob[2], _bob[3], _bob[4]) = (new Vector2(x - 4.5f * u, bob - 6 * u), new Vector2(x + 4.5f * u, bob - 6 * u), new Vector2(x + 4.5f * u, bob - u), new Vector2(x, bob + 8 * u), new Vector2(x - 4.5f * u, bob - u));
        Pen.Shape(this, _bob, Style.Sig);
        return bob;
    }

    /// <summary>Text beside the line, at = 0 (above) … 1, unless the bob is as close as this (parts of the height).</summary>
    protected void LeadLabel(double at, string text, float bob, float room)
    {
        var y = Mathf.Lerp(Top, Bottom, (float)at);
        if (Mathf.Abs(y - bob) <= LeadHeight * room) return;
        Pen.Text(this, _small, Mathf.Round(X - 11 * Unit1 - _small.Width(text)), Mathf.Round(y + (_small.Ascent - _small.Descent) / 2), text, Dim);
    }
}

/// <summary>Altitude and rate of climb. The scale of the plumb line is logarithmic, 1 m … 100 000 km.</summary>
public sealed partial class AltitudePart(Readouts r) : LeadPart
{
    public override void _Draw()
    {
        Rows.Clear();
        Rows.Add(new Row(r.Sinking ? Loc.L("Sinken", "Sink") : Loc.L("Steigen", "Climb"), r.Climb.Text));
        if (r.Radar.Text.Length > 0) Rows.Add(new Row(Loc.L("Über Grund", "Above ground"), r.Radar.Text));
        if (r.Pressure.Text.Length > 0) Rows.Add(new Row(Loc.L("Außendruck", "Pressure"), r.Pressure.Text));
        Rows.Add(new Row(Loc.L("Fahrwerk", "Gear"), r.Gear.Text));
        var width = Mathf.Max(RowsWidth(), BigWidth(r.Altitude.Text, r.AltitudeUnit.Text));
        var left = -LeadWidth - 0.6f * M.Rem - width;
        DrawShadow(true, -left, Mathf.Max(LeadHeight, 2.85f * M.Rem + Rows.Count * RowHeight), M.Edge);
        DrawColumn(left, width, 0, r.Altitude.Text, r.AltitudeUnit.Text, true);
        var bob = DrawLine(1 - r.Lead.Value);
        LeadLabel(7 / 8.0, "10 m", bob, 0.075f);
        LeadLabel(5 / 8.0, "1 km", bob, 0.075f);
        LeadLabel(3 / 8.0, "100 km", bob, 0.075f);
        LeadLabel(1 / 8.0, Loc.L("10 000 km", "10,000 km"), bob, 0.075f);
    }
}

/// <summary>Depth, heading, speed and floodlights of the capsule, lower left.</summary>
public sealed partial class DivePart(Readouts r) : ReadingsPart
{
    protected override void Arrange()
    {
        base.Arrange();
        MoveTo(M.Edge, M.Height - M.Edge);
    }

    public override void _Draw()
    {
        Rows.Clear();
        Rows.Add(new Row(Loc.L("Kurs", "Heading"), r.DiveHeading.Text));
        Rows.Add(new Row(Loc.L("Fahrt", "Speed"), r.DiveSpeed.Text));
        Rows.Add(new Row(Loc.L("Scheinwerfer", "Floodlights"), r.DiveLampText));
        var width = Mathf.Max(RowsWidth(), BigWidth(r.Depth.Text, "m"));
        DrawShadow(false, width, 4.02f * M.Rem + Rows.Count * RowHeight, M.Edge);
        DrawColumn(0, width, 0, r.Depth.Text, "m", false, Loc.L("unter dem Eis", "under the ice"));
    }
}

/// <summary>Pressure and temperature of the water, with the plumb line between ice and lake bed, lower right.</summary>
public sealed partial class DiveRightPart(Readouts r) : LeadPart
{
    public override void _Draw()
    {
        Rows.Clear();
        Rows.Add(new Row(Loc.L("Wasserdruck", "Water pressure"), r.WaterPressure.Text));
        Rows.Add(new Row(Loc.L("Wasser", "Water"), r.Water.Text));
        var width = RowsWidth();
        var left = -LeadWidth - 0.6f * M.Rem - width;
        DrawShadow(true, -left, LeadHeight, M.Edge);
        DrawRows(Mathf.Round(left), width, -Rows.Count * RowHeight);
        var bob = DrawLine(r.DepthLead.Value);
        LeadLabel(0, Loc.L("Eis", "Ice"), bob, 0.08f);
        LeadLabel(1, Loc.L("Grund", "Floor"), bob, 0.08f);
    }
}
