using Echolot.Core.Maths;
using Echolot.Core.Ui;

namespace Echolot.Core.Game;

// Port of src/entities/cockpitScreens.ts: display 5, what the Listener hears.
public sealed partial class CockpitPages
{
    private static readonly Rgba ReceiverGrid = Rgba.Hex("122028"), ReceiverAxis = Rgba.Hex("23343c"), ReceiverFrame = Rgba.Hex("2b3f48"), ReceiverLabel = Rgba.Hex("6f8f9d"), ReceiverOff = Rgba.Hex("14242c");

    private void ReceiverPage(ShipTelemetry t)
    {
        const double w = ReceiverW, h = ReceiverH;
        c.FillStyle = Rgba.Hex("04090c");
        c.FillRect(0, 0, w, h);
        for (var x = 1; x < 10; x++) Line([x * 64, 0, x * 64, 292], x == 5 ? ReceiverAxis : ReceiverGrid);
        for (var y = 1; y < 6; y++) Line([0, y * 48.7, w, y * 48.7], y == 3 ? ReceiverAxis : ReceiverGrid);
        if (t.Signal is { Length: > 2 } signal)
        {
            c.BeginPath();
            for (var i = 0; i < signal.Length; i++) c.LineTo((double)i / (signal.Length - 1) * w, 146 - MathX.Clamp(signal[i], -1.05, 1.05) * 128);
            c.StrokeStyle = Ink.Cool;
            c.GlobalAlpha = 0.14;
            c.LineWidth = 11;
            c.Stroke();
            c.GlobalAlpha = 1;
            c.LineWidth = 4;
            c.Stroke();
        }
        else
        {
            Line([0, 146, w, 146], Ink.Cool, 3);
            Text(Loc.L("EMPFÄNGER AUS", "RECEIVER OFF"), w / 2, 96, 30, Rgba.Hex("5d7986"), TextAlign.Center);
        }
        Line([0, 294, w, 294], ReceiverFrame, 3);
        Text(Loc.L("PEGEL", "LEVEL"), 14, 322, 24, ReceiverLabel);
        var level = MathX.Clamp(t.SignalStrength, 0, 1);
        for (var i = 0; i < 16; i++)
        {
            c.FillStyle = i < level * 16 ? Ink.Cool : ReceiverOff;
            c.FillRect(112 + i * 19, 308, 14, 28);
        }
        Text(DisplayNumbers.Number(level * 100), 474, 323, 34, Ink.Cool, TextAlign.Right, true);
        Text("%", 480, 325, 22, ReceiverLabel);
        Text(Loc.L("PEILUNG", "BEARING"), 14, 372, 24, ReceiverLabel);
        var bearing = t.SignalBearing is { } b
            ? $"{(b.Az >= 0 ? 'R' : 'L')}{DisplayNumbers.Number(Math.Abs(b.Az) * Deg).PadLeft(3, '0')}°  {(b.El >= 0 ? Loc.L("H", "U") : Loc.L("T", "D"))}{DisplayNumbers.Number(Math.Abs(b.El) * Deg).PadLeft(2, '0')}°"
            : "–––";
        Text(bearing, 474, 372, 30, Ink.Cool, TextAlign.Right);
        const double X = 570, Y = 348, R = 44;
        c.StrokeStyle = ReceiverFrame;
        c.LineWidth = 3;
        c.BeginPath();
        c.Arc(X, Y, R, 0, Tau);
        c.MoveTo(X - R, Y);
        c.LineTo(X + R, Y);
        c.MoveTo(X, Y - R);
        c.LineTo(X, Y + R);
        c.Stroke();
        if (t.SignalBearing is not { } d) return;
        double m = Math.Min(1, MathX.Hypot(d.Az, d.El) / 0.8), q = Math.Atan2(d.Az, d.El);
        Dot(X + Math.Sin(q) * m * R, Y - Math.Cos(q) * m * R, 8, Ink.Accent);
    }
}
