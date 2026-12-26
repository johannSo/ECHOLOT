using System.Numerics;
using System.Runtime.InteropServices;
using Echolot.Core.Maths;
using Echolot.Core.Ui;

namespace Echolot.Core.Game;

// Port of src/entities/cockpitScreens.ts: display 3, ground below and drift, for landing.
public sealed partial class CockpitPages
{
    private void SurfacePage(ShipTelemetry t)
    {
        var ra = t.RadarAlt;
        Head(Loc.L("OBERFLÄCHE", "SURFACE"), ra is null ? Loc.L("KEIN RADARECHO", "NO RADAR ECHO") : t.Gear > 0.99 ? Loc.L("LANDEBEREIT", "READY TO LAND") : Loc.L("FAHRWERK EIN?", "GEAR NOT DOWN"),
            ra is null ? Ink.Dim : t.Gear > 0.99 ? Ink.Ok : Ink.Warn);
        var hs = t.HSpeed;
        Profile(t, hs);

        // Drift seen from above
        const double cx = 514, cy = 172, R = 104;
        for (var k = 1; k <= 3; k++) Ring(cx, cy, R * k / 3, Ink.Faint, 2);
        Line([cx - R, cy, cx + R, cy], Ink.Faint);
        Line([cx, cy - R, cx, cy + R], Ink.Faint);
        Text("DRIFT", 404, 64, 19, Ink.Dim);
        var full = hs < 9 ? 9 : hs < 90 ? 90 : 900;
        Text(full switch { 9 => "9 m/s", 90 => "90 m/s", _ => "900" }, W - 12, 64, 18, Ink.Dim, TextAlign.Right);
        if (t.VelocityDir is { } dir)
        {
            double k = Math.Min(1, hs / full) * R, x = cx + Math.Sin(dir.Az) * k, y = cy - Math.Cos(dir.Az) * k;
            Line([cx, cy, x, y], Ink.Accent, 5);
            Dot(x, y, 8, Ink.Accent);
        }
        Line([cx, cy - 14, cx - 9, cy + 11, cx + 9, cy + 11, cx, cy - 14], Ink.White, 3);

        // Numbers
        Line([0, 306, W, 306], Ink.Faint);
        var (a, u) = ra is { } h ? DisplayNumbers.Distance(h) : ("––––", "m");
        Text(Loc.L("RADARHÖHE", "RADAR ALT"), 16, 328, 20, Ink.Dim);
        Fit(a, 190, 376, 62, 176, ra < 100 ? Ink.Accent : Ink.White, TextAlign.Right, true);
        Text(u, 198, 390, 24, Ink.Dim);
        var sink = -t.VSpeed;
        var most = ra switch { null => 1e9, < 50 => 3, < 300 => 15, < 1000 => 40, { } high => high / 12 };
        var (sv, su) = DisplayNumbers.Speed(sink);
        var (dv, du) = DisplayNumbers.Speed(hs);
        Value(Loc.L("SINKRATE", "SINK RATE"), sv, su, 262, 328, 170, 38, sink > most ? Ink.Red : Ink.White);
        Value(Loc.L("SEITENDRIFT", "DRIFT"), dv, du, 456, 328, 170, 38, ra < 60 && hs > 3 ? Ink.Warn : Ink.White);

        Verdict(14, Loc.L("FAHRWERK", "GEAR"), t.Gear > 0.99);
        Verdict(169, Loc.L("SINKEN", "SINK"), sink <= most);
        Verdict(324, "DRIFT", hs < 2 || ra > 80);
        if (t.Slope is { } slope) Verdict(479, $"{Loc.L("HANG", "SLOPE")} {DisplayNumbers.Number(slope * Deg)}°", slope < 0.21);
        else Verdict(479, Loc.L("LICHT", "LIGHTS"), t.Lights);

        void Verdict(double x, string text, bool good)
        {
            var color = ra is null ? Ink.Line : good ? Ink.Ok : Ink.Warn;
            Box(x, 446, 146, 36, color, ra is not null && good ? Rgba.Hex("15201a") : null);
            Text(text, x + 73, 465, 21, ra is null ? Ink.Dim : color, TextAlign.Center);
        }
    }

    /// <summary>Ground of the last 30 s with the ship above it.</summary>
    private void Profile(ShipTelemetry t, double hs)
    {
        const double x0 = 14, y0 = 54, w = 372, h = 238, shipY = y0 + 40, sx = x0 + w * 0.62;
        Box(x0, y0, w, h, Ink.Faint, Rgba.Hex("0a0d0e"));
        c.Save();
        c.ClipToRect(x0, y0, w, h);
        if (t.RadarAlt is { } now)
        {
            var top = Math.Max(40, now * 1.35);
            double Y(double a) => shipY + a / top * (h - 62) * 1.3;
            var power = Math.Pow(10, Math.Floor(Math.Log10(top)));
            var step = power / (top / power < 2.5 ? 2 : 1);
            for (var a = step; a < top; a += step)
            {
                Line([x0, Y(a), x0 + w, Y(a)], Rgba.Hex("1c2021"));
                Text(DisplayNumbers.Thousands(a), x0 + 8, Y(a) - 11, 17, Ink.Line);
            }
            _ground.Clear();
            for (var i = 0; i < 120; i++)
                if (History(i) is { } q && double.IsFinite(q.Radar)) _ground.Add(new Vector2((float)(x0 + i / 119.0 * (w * 0.62)), (float)Y(q.Radar - (q.Altitude - t.Altitude))));
            var yg = Y(now);
            _ground.Add(new Vector2((float)sx, (float)yg));
            _ground.Add(new Vector2((float)(x0 + w), (float)yg));
            _bottom.Clear();
            foreach (var p in _ground) _bottom.Add(new Vector2(p.X, (float)(y0 + h)));
            c.FillBetween(CollectionsMarshal.AsSpan(_ground), CollectionsMarshal.AsSpan(_bottom), 1, _ => Soil);
            c.BeginPath();
            c.MoveTo(x0, y0 + h);
            c.LineTo(_ground[0].X, y0 + h);
            foreach (var p in _ground) c.LineTo(p.X, p.Y);
            c.LineTo(x0 + w, y0 + h);
            c.ClosePath();
            c.StrokeStyle = Ink.Ground;
            c.LineWidth = 3;
            c.Stroke();
            c.SetLineDash(6, 6);
            Line([sx, shipY + 14, sx, yg], Ink.Dim);
            c.SetLineDash();
        }
        else
        {
            for (var k = 0; k < 7; k++) Line([x0, y0 + 60 + k * 26, x0 + w, y0 + 60 + k * 26], Rgba.Hex("141718"));
        }

        c.Save();
        c.Translate(sx, shipY);
        c.Rotate(-t.Pitch);
        Shape([28, 2, 12, -8, -24, -9, -26, 7, 18, 8], Rgba.Hex("0a0d0e"));
        c.StrokeStyle = Ink.White;
        c.LineWidth = 3;
        c.Stroke();
        if (t.Gear > 0.5)
        {
            Line([12, 8, 17, 18], Ink.White, 3);
            Line([-18, 8, -24, 18], Ink.White, 3);
        }
        c.Restore();
        var speed = MathX.Hypot(hs, t.VSpeed);
        if (speed > 0.05)
        {
            double l = 26 + 46 * Math.Min(1, Math.Log10(1 + speed) / 3), ax = hs / speed * l, ay = -t.VSpeed / speed * l, q = Math.Atan2(ay, ax), x = sx + ax, y = shipY + ay;
            Line([sx, shipY, x, y], Ink.Accent, 4);
            Shape([x + 11 * Math.Cos(q), y + 11 * Math.Sin(q), x + 7 * Math.Cos(q + 2.2), y + 7 * Math.Sin(q + 2.2), x + 7 * Math.Cos(q - 2.2), y + 7 * Math.Sin(q - 2.2)], Ink.Accent);
        }
        c.Restore();
    }

    private static readonly Rgba Soil = Rgba.Hex("2a2620");
    private readonly List<Vector2> _ground = [], _bottom = [];
}
