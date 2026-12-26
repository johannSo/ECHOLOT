using System.Globalization;
using Echolot.Core.Maths;
using Echolot.Core.Ui;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the drawing in the class Cabin of src/entities/dive/cabin.ts: what the two screens in the capsule "Lot" show, the
/// sonar with the way (0) and the numbers with the place between ice and lake bed (1).
/// </summary>
/// <remarks>Whoever draws begins a page of <see cref="Width"/> x <see cref="Height"/>, calls <see cref="Draw"/> and ends the page.</remarks>
public sealed class CapsulePages(ICanvas c)
{
    public const int Count = 2, Width = 480, Height = 320;
    /// <summary>Seconds between two drawings.</summary>
    public const double Every = 0.16;
    private const double Tau = Math.PI * 2;

    private static readonly Rgba Back = Rgba.Hex("020404"), Ink = Rgba.Hex("ede6d6"), Dim = Ink with { A = 0.62f }, Way = Ink with { A = 0.6f }, Signal = Rgba.Hex("ff7a33"),
        Ice = Rgba.Hex("8fb7c9"), Ground = Rgba.Hex("c8966e") with { A = 0.8f };
    private static readonly double[] Rings = [50, 100, 150, 200];
    private static readonly float[] Dash = [4, 8], Solid = [];

    public void Draw(int i, in DivePanel d, IReadOnlyList<DiveEcho> echoes)
    {
        c.OnBaseline = true;
        c.Align = TextAlign.Left;
        c.FillStyle = Back;
        c.FillRect(0, 0, Width, Height);
        if (i == 0) Sonar(d, echoes);
        else Numbers(d);
    }

    private void Text(string s, double x, double y, double size, in Rgba color)
    {
        c.FontSize = size;
        c.FillStyle = color;
        c.FillText(s, x, y);
    }

    private static string Whole(double v) => MathX.Round(v).ToString("0", CultureInfo.InvariantCulture);

    private void Disc(double x, double y, double r, in Rgba color)
    {
        c.FillStyle = color;
        c.BeginPath();
        c.Arc(x, y, r, 0, Tau);
        c.Fill();
    }

    private void Circle(double x, double y, double r)
    {
        c.BeginPath();
        c.Arc(x, y, r, 0, Tau);
        c.Stroke();
    }

    private void Sonar(in DivePanel d, IReadOnlyList<DiveEcho> echoes)
    {
        const double cx = 178, cy = 190, k = 0.82;
        c.Save();
        c.ClipToRect(8, 8, 340, 304);
        c.LineWidth = 1.5;
        c.StrokeStyle = Ice with { A = 0.5f };
        foreach (var r in Rings) Circle(cx, cy, r * k);
        c.Translate(cx, cy);
        c.Rotate(-d.Yaw);
        c.Scale(k, k);
        c.StrokeStyle = Way;
        c.SetLineDash(Dash);
        c.LineWidth = 3;
        c.BeginPath();
        var first = true;
        foreach (var (x, z) in DiveLayout.Route)
        {
            if (first) c.MoveTo(x - d.X, z - d.Z);
            else c.LineTo(x - d.X, z - d.Z);
            first = false;
        }
        c.Stroke();
        c.SetLineDash(Solid);
        c.StrokeStyle = Dim;
        c.LineWidth = 2.5;
        c.StrokeRect(-d.X - 5, -d.Z - 5, 10, 10);
        if (d.Ping is > 0 and < 220)
        {
            c.StrokeStyle = Ice with { A = (float)(0.9 * (1 - d.Ping / 220)) };
            c.LineWidth = 4;
            Circle(0, 0, d.Ping);
        }
        foreach (var e in echoes) if (e.Strength > 0) Disc(e.X - d.X, e.Z - d.Z, 6, Ice with { A = (float)e.Strength });
        if (d.Target is { } target)
        {
            double x = target.X - d.X, z = target.Z - d.Z;
            var q = Math.Min(1, 172 / MathX.Hypot(x, z));
            Disc(x * q, z * q, 6.5, Signal);
        }
        c.Restore();
        c.FillStyle = Ink;
        c.BeginPath();
        c.MoveTo(cx, cy - 12);
        c.LineTo(cx + 8, cy + 9);
        c.LineTo(cx - 8, cy + 9);
        c.Fill();

        Text("SONAR", 366, 34, 20, Dim);
        Text("200 m", 366, 60, 20, Dim);
        Text(Whole((d.Heading % 360 + 360) % 360).PadLeft(3, '0') + "°", 366, 118, 34, Ink);
        Text(Loc.L("KURS", "HEADING"), 366, 144, 20, Dim);
        Text($"{Whole(MathX.Hypot(d.X, d.Z))} m", 366, 214, 26, Ink);
        Text(Loc.L("SCHACHT", "SHAFT"), 366, 240, 20, Dim);
        if (DiveLayout.NearRoute(d.X, d.Z).D > 70) Text("DRIFT", 366, 296, 20, Signal);
    }

    private void Row(double y, string name, string value, in Rgba color)
    {
        Text(name, 20, y, 20, Dim);
        c.Align = TextAlign.Right;
        Text(value, 300, y, 24, color);
        c.Align = TextAlign.Left;
    }

    private void Numbers(in DivePanel d)
    {
        Text(Loc.L("TIEFE", "DEPTH"), 20, 36, 20, Dim);
        Text(Whole(d.Depth), 16, 96, 58, Ink);
        Text("m", 170, 96, 22, Dim);
        Row(146, Loc.L("DRUCK", "PRESSURE"), $"{Loc.Dec(d.Depth * 1.314 * 960 / 1e5)} bar", Ink);
        Row(182, Loc.L("WASSER", "WATER"), Loc.L("-3,0 °C", "-3.0 °C"), Ink);
        Row(218, Loc.L("FAHRT", "SPEED"), $"{Loc.Dec(d.Speed)} m/s", Ink);
        Row(254, Loc.L("LAMPEN", "LAMPS"), d.Lamp ? Loc.L("EIN", "ON") : Loc.L("AUS", "OFF"), d.Lamp ? Ink : Signal);
        Row(290, Loc.L("EIS", "ICE"), d.Ceiling < 99 ? $"{Loc.Dec(d.Ceiling)} m" : "--", d.Ceiling < 3 ? Signal : Ink);

        // Echo sounder: the place between ice and lake bed
        const double x = 400, top = 30, bottom = 292;
        var y = top + (bottom - top) * d.Ceiling / Math.Max(1, d.Ceiling + d.Floor);
        c.StrokeStyle = Dim;
        c.LineWidth = 2;
        c.StrokeRect(x - 26, top, 52, bottom - top);
        c.FillStyle = Ice;
        c.FillRect(x - 25, top, 50, 6);
        c.FillStyle = Ground;
        c.FillRect(x - 25, bottom - 6, 50, 6);
        if (d.Depth <= DiveLayout.Ice - 40) return;
        c.FillStyle = Signal;
        c.BeginPath();
        c.MoveTo(x - 40, y - 9);
        c.LineTo(x - 24, y);
        c.LineTo(x - 40, y + 9);
        c.Fill();
        c.FillRect(x - 24, y - 1.5, 48, 3);
    }
}
