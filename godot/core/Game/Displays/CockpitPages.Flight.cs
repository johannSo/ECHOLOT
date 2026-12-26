using System.Numerics;
using Echolot.Core.Maths;
using Echolot.Core.Ui;

namespace Echolot.Core.Game;

// Port of src/entities/cockpitScreens.ts: display 0, attitude, speed and altitude.
public sealed partial class CockpitPages
{
    private static readonly Rgba MeridianThin = Rgba.Hex("ede6d62e"), Meridian = Rgba.Hex("ede6d670"), Grid = Rgba.Hex("1c1f20"), Shade = Rgba.Hex("000000b0"), Clear = Rgba.Hex("00000000");
    private static readonly int[] RollMarks = [-60, -45, -30, -20, -10, 0, 10, 20, 30, 45, 60];

    private void FlightPage(ShipTelemetry t)
    {
        const double cx = 318, cy = 226, R = 146;
        Fit(t.Mode.ToUpperInvariant(), cx, 24, 25, 270, t.Cruise ? Ink.Accent : Ink.Ok, TextAlign.Center);
        Text("GS", 14, 24, 20, Ink.Dim);
        var reference = t.AltitudeRef.ToUpperInvariant();
        Text(reference.Length > 10 ? reference[..10] : reference, W - 14, 24, 20, Ink.Dim, TextAlign.Right);
        AttitudeBall(t, cx, cy, R);

        // Scale of the roll angle
        foreach (var a in RollMarks)
        {
            double r = (a - 90) / Deg, l = a % 30 != 0 ? 7 : 13;
            Line([cx + Math.Cos(r) * (R + 3), cy + Math.Sin(r) * (R + 3), cx + Math.Cos(r) * (R + 3 + l), cy + Math.Sin(r) * (R + 3 + l)], Ink.White, a == 0 ? 4 : 2);
        }
        c.Save();
        c.Translate(cx, cy);
        c.Rotate(MathX.Clamp(-t.Roll, -Math.PI, Math.PI));
        Shape([0, -R + 1, -9, -R + 17, 9, -R + 17], Ink.White);
        c.Restore();

        // Velocity and goal
        if (t.VelocityDir is { } velocity)
        {
            var (x, y, inside) = OnBall(velocity);
            c.BeginPath();
            c.Arc(x, y, 9, 0, Tau);
            c.MoveTo(x - 9, y);
            c.LineTo(x - 21, y);
            c.MoveTo(x + 9, y);
            c.LineTo(x + 21, y);
            c.MoveTo(x, y - 9);
            c.LineTo(x, y - 17);
            Outline(Ink.Ok, inside);
        }
        if (t.TargetDir is { } target)
        {
            var (x, y, inside) = OnBall(target);
            c.BeginPath();
            c.MoveTo(x, y - 12);
            c.LineTo(x + 12, y);
            c.LineTo(x, y + 12);
            c.LineTo(x - 12, y);
            c.ClosePath();
            Outline(Ink.Accent, inside);
        }

        // Symbol of the ship
        foreach (var (color, width) in ((Rgba, double)[])[(Rgba.Black, 9), (Ink.Accent, 5)])
        {
            Line([cx - 74, cy, cx - 30, cy, cx - 30, cy + 11], color, width);
            Line([cx + 74, cy, cx + 30, cy, cx + 30, cy + 11], color, width);
        }
        c.FillStyle = Ink.Accent;
        c.FillRect(cx - 4, cy - 4, 8, 8);

        Tape(14, 58, 122, 336, t.Speed, true);
        Tape(502, 58, 124, 336, t.Altitude, false);

        // Vertical speed
        var vs = t.VSpeed;
        var (vsValue, vsUnit) = DisplayNumbers.Speed(vs);
        var vy = 58 + 168 - MathX.Clamp(MathX.Sign(vs) * Math.Log10(1 + Math.Abs(vs)) / 3, -1, 1) * 160;
        c.FillStyle = vs < -4 && t.RadarAlt is < 60 ? Ink.Red : Ink.White;
        c.FillRect(488, Math.Min(226, vy), 7, Math.Max(2, Math.Abs(vy - 226)));
        Line([484, 226, 500, 226], Ink.Dim);

        var heading = CompassBand(t, cx);
        Text(Loc.L("KURS", "HDG"), 160, 470, 19, Ink.Dim);
        Text($"{(int)MathX.Round(heading) % 360:000}°", 224, 469, 26);
        Text("V/S", 316, 470, 19, Ink.Dim);
        Fit((vs > 0 ? "+" : "") + vsValue, 442, 469, 26, 82, Ink.White, TextAlign.Right);
        Text(vsUnit, 448, 470, 17, Ink.Dim);
        Text(Loc.L("LAST", "LOAD"), 14, 446, 19, Ink.Dim);
        Text(DisplayNumbers.Number(t.GLoad, 2) + " g", 136, 470, 24, Ink.White, TextAlign.Right);
        if (t.RadarAlt is { } radar)
        {
            Text("RADAR", 502, 446, 19, Ink.Dim);
            var (a, u) = DisplayNumbers.Distance(radar);
            Fit($"{a} {u}", 626, 470, 26, 122, radar < 100 ? Ink.Accent : Ink.White, TextAlign.Right, radar < 100);
        }
        else
        {
            Text(Loc.L("SCHUB", "THRUST"), 502, 446, 19, Ink.Dim);
            Text(DisplayNumbers.Number(t.Throttle * 100) + DisplayNumbers.Percent, 626, 470, 24, Ink.White, TextAlign.Right);
        }
        if (t.Warnings.Count > 0 && _time % 1 < 0.7)
        {
            c.FillStyle = Ink.Red;
            c.FillRect(cx - 128, 336, 256, 32);
            Fit(Warning(t.Warnings[0]).ToUpperInvariant(), cx, 353, 23, 244, Rgba.Hex("fff4ea"), TextAlign.Center, true);
        }

        static (double X, double Y, bool Inside) OnBall(Bearing d)
        {
            double z = Math.Cos(d.El) * Math.Cos(d.Az), x = R * Math.Cos(d.El) * Math.Sin(d.Az), y = -R * Math.Sin(d.El), l = MathX.Hypot(x, y);
            if (l == 0) l = 1;
            var inside = z > 0 && l < R * 0.93;
            if (inside) return (cx + x, cy + y, true);
            return (cx + x / l * R * 0.93, cy + y / l * R * 0.93, false);
        }

        void Outline(Rgba color, bool inside)
        {
            c.StrokeStyle = color;
            c.LineWidth = 3;
            c.GlobalAlpha = inside ? 1 : 0.55;
            c.Stroke();
            c.GlobalAlpha = 1;
        }
    }

    /// <summary>Ball whose circles of latitude are lines of pitch and whose meridians show the heading.</summary>
    private void AttitudeBall(ShipTelemetry t, double cx, double cy, double R)
    {
        c.Save();
        c.ClipToCircle(cx, cy, R);
        c.Translate(cx, cy);
        c.Rotate(-t.Roll);
        double sp = Math.Sin(t.Pitch), cp = Math.Cos(t.Pitch);
        c.FillDisc(-R * 0.3, -R * 0.4, R * 0.1, Ink.Sky, 0, 0, R, Ink.SkyDark);

        // Lower half: ellipse of the horizon down to the rim of the ball
        const int columns = 33;
        Span<Vector2> horizon = stackalloc Vector2[columns], rim = stackalloc Vector2[columns];
        for (var i = 0; i < columns; i++)
        {
            var (sin, cos) = Math.SinCos(-Math.PI / 2 + Math.PI * i / (columns - 1));
            horizon[i] = new Vector2((float)(R * sin), (float)(R * cos * sp));
            rim[i] = new Vector2((float)(R * sin), (float)((R + 2) * cos));
        }
        c.FillBetween(horizon, rim, 8, GroundColor);

        for (var m = 0; m < 12; m++)
        {
            double at = m * Math.PI / 6 - t.Heading, l = Math.Atan2(Math.Sin(at), Math.Cos(at));
            if (Math.Cos(l) * cp < -0.6) continue;
            Curve(26, m % 3 != 0 ? MeridianThin : Meridian, m % 3 != 0 ? 1.5 : 2.5, s => At((s - 0.5) * 2.62, l));
            var q = At(0, l);
            if (q.Z <= 0.35) continue;
            Text(m switch { 0 => "N", 3 => Loc.L("O", "E"), 6 => "S", 9 => "W", _ => CompassLabels[m] }, q.X, q.Y - 13, 21, Ink.White, TextAlign.Center, true);
        }
        for (var k = -8; k <= 8; k++)
        {
            double th = k * Math.PI / 18, near = Math.Max(0.35, Math.Cos(th)), w = k == 0 ? Math.PI : (k % 3 == 0 ? 0.42 : 0.2) / near;
            Curve(k == 0 ? 40 : 10, Ink.White, k == 0 ? 3 : 2, s => At(th, (s - 0.5) * w));
            if (k == 0 || k % 3 != 0) continue;
            var q = At(th, w / 2 + 0.13);
            if (q.Z > 0.25) Text(PitchLabels[Math.Abs(k) / 3], q.X, q.Y, 19, Ink.White, TextAlign.Center);
        }
        c.Restore();
        c.FillDisc(cx, cy, R * 0.72, Clear, cx, cy, R + 1, Shade, true);
        Ring(cx, cy, R + 1, Ink.Line, 2);

        Rgba GroundColor(Vector2 p)
        {
            // Radial gradient from (−0.2 R, 0) with 0.1 R to the rim
            var from = new Vector2((float)(-R * 0.2), 0);
            var away = Math.Clamp((Vector2.Distance(p, from) / (float)R - 0.1f) / 0.9f, 0, 1);
            return Ink.Ground.Lerp(Ink.GroundDark, away);
        }

        (double X, double Y, double Z) At(double latitude, double longitude)
        {
            double a = Math.Cos(latitude) * Math.Cos(longitude), y = Math.Sin(latitude);
            return (R * Math.Cos(latitude) * Math.Sin(longitude), -R * (y * cp - a * sp), y * sp + a * cp);
        }

        void Curve(int n, Rgba color, double width, Func<double, (double X, double Y, double Z)> f)
        {
            c.BeginPath();
            var on = false;
            for (var i = 0; i <= n; i++)
            {
                var q = f((double)i / n);
                if (q.Z > 0.02)
                {
                    if (on) c.LineTo(q.X, q.Y);
                    else c.MoveTo(q.X, q.Y);
                    on = true;
                }
                else
                {
                    on = false;
                }
            }
            c.StrokeStyle = color;
            c.LineWidth = width;
            c.Stroke();
        }
    }

    private static readonly string[] CompassLabels = ["N", "3", "6", "", "12", "15", "S", "21", "24", "W", "30", "33"], PitchLabels = ["0", "30", "60"];

    /// <summary>Band with the heading; returns the heading in degrees.</summary>
    private double CompassBand(ShipTelemetry t, double cx)
    {
        const double y0 = 420;
        Box(150, y0 - 16, 336, 42, Ink.Faint, Ink.Well);
        c.Save();
        c.ClipToRect(150, y0 - 16, 336, 42);
        var heading = (t.Heading * Deg % 360 + 360) % 360;
        for (var a = Math.Floor(heading / 10) * 10 - 40; a <= heading + 50; a += 10)
        {
            var x = cx + (a - heading) * 4.4;
            var q = (int)((a % 360 + 360) % 360);
            Line([x, y0 - 16, x, y0 - (q % 30 != 0 ? 9 : 5)], Ink.Dim);
            if (q % 30 != 0) continue;
            Text(q switch { 0 => "N", 90 => Loc.L("O", "E"), 180 => "S", 270 => "W", _ => CompassLabels[q / 30] }, x, y0 + 9, 20, Ink.White, TextAlign.Center);
        }
        c.Restore();
        Shape([cx, y0 - 15, cx - 8, y0 - 28, cx + 8, y0 - 28], Ink.Accent);
        return heading;
    }

    /// <summary>Scale that moves past a window with the value.</summary>
    private void Tape(double x, double y, double w, double h, double v, bool left)
    {
        var a = Math.Abs(v);
        bool far = !left && a >= 1e9, km = a >= 1e4;
        double s = far ? v / 1e9 : km ? v / 1e3 : v, m = Math.Abs(s);
        var step = m < 60 ? 5 : m < 300 ? 20 : m < 1500 ? 100 : m < 1e4 ? 500 : Math.Pow(10, Math.Floor(Math.Log10(m)) - 1) * 2;
        double perUnit = 48 / step, cy = y + h / 2;
        Box(x, y, w, h, Ink.Faint, Ink.Well);
        c.Save();
        c.ClipToRect(x, y, w, h);
        for (var k = Math.Floor(s / step) - 4; k <= Math.Ceiling(s / step) + 4; k++)
        {
            double q = k * step, yy = cy - (q - s) * perUnit;
            Line(left ? [x + w - 14, yy, x + w, yy] : [x, yy, x + 14, yy], Ink.Dim);
            Line(left ? [x + w - 8, yy - 24, x + w, yy - 24] : [x, yy - 24, x + 8, yy - 24], Ink.Line);
            if (left && q < 0) continue;
            Fit(DisplayNumbers.Number(q, step < 1 ? 1 : 0), left ? x + w - 20 : x + w - 8, yy, 20, w - 34, Ink.Dim, TextAlign.Right);
        }
        c.Restore();
        Box(x - 2, cy - 23, w + 4, 46, Ink.White, Rgba.Black);
        var text = km ? (m < 100 ? DisplayNumbers.Number(s, 2) : m < 1000 ? DisplayNumbers.Number(s, 1) : DisplayNumbers.Thousands(s)) : m < 100 ? DisplayNumbers.Number(s, 1) : DisplayNumbers.Thousands(s);
        Fit(text, x + w - 8, cy + 1, 32, w - 14, Ink.White, TextAlign.Right, true);
        var unit = km ? (left ? "km/s" : far ? Loc.L("Mio km", "M km") : "km") : left ? "m/s" : "m";
        Text(unit, left ? x + 2 : x + w - 2, y + h + 18, 19, Ink.Dim, left ? TextAlign.Left : TextAlign.Right);
    }
}
