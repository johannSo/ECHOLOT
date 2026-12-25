using System.Runtime.InteropServices;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

// The pages of the displays, statement by statement from src/entities/cockpitScreens.ts.
public sealed partial class CockpitScreens
{
    private static readonly Color MeridianThin = new("ede6d62e"), Meridian = new("ede6d670"), Grid = new("1c1f20"), Shade = new("000000b0"), Clear = new("00000000");
    private static readonly int[] RollMarks = [-60, -45, -30, -20, -10, 0, 10, 20, 30, 45, 60];

    // ---------- 0 Flight ----------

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
        foreach (var (color, width) in ((Color, double)[])[(Colors.Black, 9), (Ink.Accent, 5)])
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
        var (vsValue, vsUnit) = Velocity(vs);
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
        Text(Num(t.GLoad, 2) + " g", 136, 470, 24, Ink.White, TextAlign.Right);
        if (t.RadarAlt is { } radar)
        {
            Text("RADAR", 502, 446, 19, Ink.Dim);
            var (a, u) = Distance(radar);
            Fit($"{a} {u}", 626, 470, 26, 122, radar < 100 ? Ink.Accent : Ink.White, TextAlign.Right, radar < 100);
        }
        else
        {
            Text(Loc.L("SCHUB", "THRUST"), 502, 446, 19, Ink.Dim);
            Text(Num(t.Throttle * 100) + Percent, 626, 470, 24, Ink.White, TextAlign.Right);
        }
        if (t.Warnings.Count > 0 && _time % 1 < 0.7)
        {
            c.FillStyle = Ink.Red;
            c.FillRect(cx - 128, 336, 256, 32);
            Fit(Warning(t.Warnings[0]).ToUpperInvariant(), cx, 353, 23, 244, new Color("fff4ea"), TextAlign.Center, true);
        }

        static (double X, double Y, bool Inside) OnBall(Bearing d)
        {
            double z = Math.Cos(d.El) * Math.Cos(d.Az), x = R * Math.Cos(d.El) * Math.Sin(d.Az), y = -R * Math.Sin(d.El), l = MathX.Hypot(x, y);
            if (l == 0) l = 1;
            var inside = z > 0 && l < R * 0.93;
            if (inside) return (cx + x, cy + y, true);
            return (cx + x / l * R * 0.93, cy + y / l * R * 0.93, false);
        }

        void Outline(Color color, bool inside)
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

        Color GroundColor(Vector2 p)
        {
            // Radial gradient from (−0.2 R, 0) with 0.1 R to the rim
            var from = new Vector2((float)(-R * 0.2), 0);
            var away = Mathf.Clamp((p.DistanceTo(from) / (float)R - 0.1f) / 0.9f, 0, 1);
            return Ink.Ground.Lerp(Ink.GroundDark, away);
        }

        (double X, double Y, double Z) At(double latitude, double longitude)
        {
            double a = Math.Cos(latitude) * Math.Cos(longitude), y = Math.Sin(latitude);
            return (R * Math.Cos(latitude) * Math.Sin(longitude), -R * (y * cp - a * sp), y * sp + a * cp);
        }

        void Curve(int n, Color color, double width, Func<double, (double X, double Y, double Z)> f)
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
            Fit(Num(q, step < 1 ? 1 : 0), left ? x + w - 20 : x + w - 8, yy, 20, w - 34, Ink.Dim, TextAlign.Right);
        }
        c.Restore();
        Box(x - 2, cy - 23, w + 4, 46, Ink.White, Colors.Black);
        var text = km ? (m < 100 ? Num(s, 2) : m < 1000 ? Num(s, 1) : Thousands(s)) : m < 100 ? Num(s, 1) : Thousands(s);
        Fit(text, x + w - 8, cy + 1, 32, w - 14, Ink.White, TextAlign.Right, true);
        var unit = km ? (left ? "km/s" : far ? Loc.L("Mio km", "M km") : "km") : left ? "m/s" : "m";
        Text(unit, left ? x + 2 : x + w - 2, y + h + 18, 19, Ink.Dim, left ? TextAlign.Left : TextAlign.Right);
    }

    // ---------- 1 Navigation ----------

    private void NavigationPage(ShipTelemetry t)
    {
        const double cx = 226, cy = 262;
        var b = t.Body;
        double R = b.R, mu = b.Mu, r = R + Math.Max(0, t.Altitude);
        // Orbit from speed and vertical speed: a conic section around the body
        double v = Math.Max(1e-3, t.Speed), vr = MathX.Clamp(t.VSpeed, -v, v), vt = Math.Sqrt(Math.Max(0, v * v - vr * vr)), hh = r * vt;
        double p = hh * hh / mu, energy = v * v / 2 - mu / r, e = Math.Sqrt(Math.Max(0, 1 + 2 * energy * hh * hh / (mu * mu)));
        double nu = Math.Atan2(vr * hh / mu, hh * hh / (mu * r) - 1), a = -mu / (2 * energy), rp = p / (1 + e), ra = e < 1 ? a * (1 + e) : double.PositiveInfinity;
        bool bound = e < 0.985, far = r > R * 60;
        var name = b.Name.ToString().ToUpperInvariant();
        Head("NAV", t.Cruise ? $"{Loc.L("REISEFLUG", "CRUISE")} ×{Thousands(t.TimeWarp)}"
            : t.Altitude < 50 && t.Speed < 1 ? $"{Loc.L("AM BODEN", "SURFACE")} {name}"
            : bound && rp > R ? $"ORBIT {name}"
            : bound ? $"{Loc.L("ABSTIEG", "DESCENT")} {name}"
            : $"{Loc.L("ANFLUG", "APPROACH")} {name}", t.Cruise ? Ink.Accent : Ink.White);
        var S = 196 / Math.Max(bound ? MathX.Clamp(ra, r, r * 6) : r * 1.35, R * 1.25);

        c.Save();
        c.ClipToRect(0, 42, 452, 452);
        for (var k = 1; k < 5; k++) Ring(cx, cy, k * 49, Grid, 2);
        Line([cx - 210, cy, cx + 210, cy], Grid);
        Line([cx, cy - 210, cx, cy + 210], Grid);
        var Rp = Math.Max(5, R * S);
        if (!far || !t.Cruise)
        {
            c.FillDisc(cx - Rp * 0.35, cy - Rp * 0.4, Rp * 0.1, Planet(b.Id == "earth" ? [0.2, 0.34, 0.56] : b.Albedo, 0.32), cx, cy, Rp, Planet(b.Id == "earth" ? [0.2, 0.34, 0.56] : b.Albedo, 0.05));
            Ring(cx, cy, Rp, Ink.Dim, 2);
        }
        (double X, double Y) At(double n)
        {
            double q = p / Math.Max(1e-6, 1 + e * Math.Cos(n)), th = n - nu;
            return (cx + q * S * Math.Sin(th), cy - q * S * Math.Cos(th));
        }
        c.BeginPath();
        var on = false;
        var limit = e < 1 ? Math.PI : Math.Acos(MathX.Clamp(-1 / e, -1, 1)) * 0.985;
        for (var i = 0; i <= 120; i++)
        {
            var n = -limit + 2 * limit * i / 120;
            if (p / (1 + e * Math.Cos(n)) < R * 0.999)
            {
                on = false;
                continue;
            }
            var (x, y) = At(n);
            if (on) c.LineTo(x, y);
            else c.MoveTo(x, y);
            on = true;
        }
        c.StrokeStyle = Ink.White;
        c.LineWidth = 3;
        c.Stroke();
        var (sx, sy) = At(nu);
        Shape([sx + 13, sy, sx - 8, sy - 9, sx - 8, sy + 9], Ink.Accent);
        if (bound && ra - rp > R * 0.02)
        {
            if (rp > R) Text("PE", At(0).X, At(0).Y, 18, Ink.Ok, TextAlign.Center, true);
            if (ra * S < 230) Text("AP", At(Math.PI).X, At(Math.PI).Y, 18, Ink.Ok, TextAlign.Center, true);
        }
        if (rp < R && bound) Text(Loc.L("BAHN SCHNEIDET OBERFLÄCHE", "ORBIT HITS SURFACE"), 226, 474, 20, Ink.Warn, TextAlign.Center);
        c.Restore();

        if (t.TargetDir is { } goal) Line([cx + Math.Sin(goal.Az) * 186, cy - Math.Cos(goal.Az) * 186, cx + Math.Sin(goal.Az) * 206, cy - Math.Cos(goal.Az) * 206], Ink.Accent, 5);
        const double X = 466, w = 160;
        Line([452, 40, 452, H], Ink.Faint);
        Text(Loc.L("ZIEL", "TARGET"), X, 62, 19, Ink.Dim);
        Fit((t.TargetName ?? Loc.L("KEINS", "NONE")).ToUpperInvariant(), X, 92, 30, w, t.TargetName is null ? Ink.Dim : Ink.Accent, TextAlign.Left, true);
        var (dv, du) = t.TargetDistance is { } d ? Distance(d) : ("––", "");
        Value(Loc.L("ENTFERNUNG", "DISTANCE"), dv, du, X, 130, w, 30);
        Value(Loc.L("ANKUNFT", "ARRIVAL"), t.TargetEta is { } eta ? Duration(eta) : "––", "", X, 200, w + 8, 30);
        Line([452, 262, W, 262], Ink.Faint);
        var (vv, vu) = Velocity(t.Speed);
        Value(Loc.L("BAHNTEMPO", "VELOCITY"), vv, vu, X, 284, w, 28);
        var (pv, pu) = rp > R ? Distance(rp - R) : ("––", "");
        Value("PERI", pv, pu, X, 354, w, 26);
        var (av, au) = double.IsFinite(ra) ? Distance(ra - R) : ("∞", "");
        Value("APO", av, au, X, 420, w, 26);
    }

    private static Color Planet(double[] albedo, double k)
    {
        var most = Math.Max(albedo[0], Math.Max(albedo[1], albedo[2]));
        float Of(double z) => (float)Math.Pow(Math.Pow(z / most, 1.9) * k, 1 / 2.2);
        return new Color(Of(albedo[0]), Of(albedo[1]), Of(albedo[2]));
    }

    // ---------- 2 Systems ----------

    private void SystemsPage(ShipTelemetry t)
    {
        var y0 = t.Sys;
        Head(Loc.L("SYSTEME", "SYSTEMS"), t.Warnings.Count > 0 ? Loc.L("WARNUNG", "WARNING") : "NORMAL", t.Warnings.Count > 0 ? Ink.Red : Ink.Ok);
        var fuel = MathX.Clamp(t.Fuel, 0, 1);
        var lift = y0.Lift > 0.02 && y0.Lift > y0.Thrust[1];
        var level = fuel < 0.1 ? Ink.Red : fuel < 0.25 ? Ink.Warn : Ink.Ok;

        // Tanks, pipes, engines
        Text("O₂", 52, 66, 21, Ink.Dim, TextAlign.Center);
        Text("CH₄", 128, 66, 21, Ink.Dim, TextAlign.Center);
        Bar(24, 84, 56, 132, y0.Lox, level);
        Bar(100, 84, 56, 132, y0.Ch4, level);
        Text(Num(fuel * 100) + Percent, 90, 240, 32, fuel < 0.25 ? level : Ink.White, TextAlign.Center, true);
        var pipe = y0.Thrust[1] > 0.01 ? Ink.Ok : Ink.Line;
        Line([156, 118, 204, 118, 204, 84, 236, 84], pipe, 4);
        Line([204, 118, 236, 118], pipe, 4);
        Line([204, 118, 204, 152, 236, 152], pipe, 4);
        for (var i = 0; i < 3; i++)
        {
            var y = 84 + i * 34;
            Shape([238, y - 7, 252, y - 5, 270, y - 13, 270, y + 13, 252, y + 5, 238, y + 7], y0.Thrust[i] > 0.01 ? Ink.Accent : Ink.Well);
            c.StrokeStyle = Ink.White;
            c.LineWidth = 2;
            c.Stroke();
            Text($"{Loc.L("TW", "ENG")} {i + 1}", 280, y, 20, Ink.Dim);
            Text(Num(y0.Thrust[i] * 100) + Percent, 430, y, 22, Ink.White, TextAlign.Right);
        }
        Text(lift ? Loc.L("HUB", "LIFT") : Loc.L("KAMMER", "CHAMBER"), 238, 196, 19, lift ? Ink.Accent : Ink.Dim);
        Text(Num(lift ? y0.LiftChamber : y0.Chamber[1]) + " bar", 430, 196, 21, Ink.White, TextAlign.Right);
        Text(Loc.L("DÜSE", "NOZZLE"), 238, 226, 19, Ink.Dim);
        Text(Thousands(lift ? y0.LiftT : y0.NozzleT) + " K", 430, 226, 21, Ink.White, TextAlign.Right);
        Line([440, 40, 440, 262, 0, 262], Ink.Faint);
        Line([440, 262, W, 262], Ink.Faint);

        Text(Loc.L("FAHRWERK", "LANDING GEAR"), 540, 64, 20, Ink.Dim, TextAlign.Center);
        c.BeginPath();
        c.MoveTo(540, 84);
        c.LineTo(558, 112);
        c.LineTo(562, 190);
        c.LineTo(552, 204);
        c.LineTo(528, 204);
        c.LineTo(518, 190);
        c.LineTo(522, 112);
        c.ClosePath();
        c.StrokeStyle = Ink.Line;
        c.LineWidth = 2;
        c.Stroke();
        var gear = t.Gear;
        var state = gear > 0.99 ? Ink.Ok : gear > 0.01 ? Ink.Warn : Ink.Faint;
        foreach (var (x, y) in ((double, double)[])[(504, 116), (576, 116), (496, 190), (584, 190)])
        {
            Line([540 + (x - 540) * 0.5, y, x, y], state, 4);
            if (gear > 0.99) Dot(x, y, 11, state);
            else Ring(x, y, 11, gear > 0.01 ? state : Ink.Line, 3);
        }
        Text(gear > 0.99 ? Loc.L("VERRIEGELT", "LOCKED") : gear > 0.01 ? Loc.L("FÄHRT", "MOVING") : Loc.L("EINGEFAHREN", "RETRACTED"), 540, 238, 21, gear > 0.01 ? state : Ink.White, TextAlign.Center);

        // Cabin, power, outside
        Line([217, 270, 217, H - 8], Ink.Faint);
        Line([427, 270, 427, H - 8], Ink.Faint);
        Text(Loc.L("KABINE", "CABIN"), 16, 284, 20, Ink.Dim);
        Row(16, 0, Loc.L("DRUCK", "PRESS"), Num(y0.CabinP, 3), "bar");
        Row(16, 1, "O₂", Num(y0.PpO2, 1), "kPa", y0.PpO2 < 17 ? Ink.Red : null);
        Row(16, 2, "TEMP", Num(y0.CabinT, 1), "°C");
        Row(16, 3, "CO₂", Num(y0.Co2, 2), "kPa", y0.Co2 > 0.7 ? Ink.Warn : null);
        Text(Loc.L("STROM", "POWER"), 226, 284, 20, Ink.Dim);
        Row(226, 0, "BUS A", Num(y0.BusA, 1), "V");
        Row(226, 1, "BUS B", Num(y0.BusB, 1), "V");
        Row(226, 2, Loc.L("LAST", "LOAD"), Num(y0.Load, 1), "kW");
        Row(226, 3, Loc.L("AKKU", "BATT"), Num(y0.Soc * 100), "%");
        Text(Loc.L("AUSSEN", "OUTSIDE"), 436, 284, 20, Ink.Dim);
        var pressure = t.Pressure <= 0 ? "0" : t.Pressure > 1e3 ? Num(t.Pressure / 1e5, 2) : t.Pressure < 0.01 ? Loc.L("<0,01", "<0.01") : Num(t.Pressure, t.Pressure < 10 ? 2 : 0);
        Row(436, 0, Loc.L("DRUCK", "PRESS"), pressure, t.Pressure > 1e3 ? "bar" : "Pa");
        Row(436, 1, "TEMP", Thousands(t.OutsideTemp - 273.15), "°C");
        Row(436, 2, Loc.L("HÜLLE", "HULL"), Thousands(t.HullTemp - 273.15), "°C", t.HullTemp > 1300 ? Ink.Red : t.HullTemp > 900 ? Ink.Warn : null);
        Row(436, 3, "g", Num(t.Gravity, 2), "m/s²");

        void Bar(double x, double y, double w, double h, double v, Color color)
        {
            v = MathX.Clamp(v, 0, 1);
            Box(x, y, w, h, Ink.Line, Ink.Well);
            c.FillStyle = color;
            c.FillRect(x + 4, y + h - 4 - (h - 8) * v, w - 8, (h - 8) * v);
            for (var k = 1; k < 4; k++) Line([x, y + h * k / 4, x + 8, y + h * k / 4], Ink.Line);
        }

        void Row(double x, int i, string label, string value, string unit, Color? color = null)
        {
            var y = 320 + i * 40;
            Text(label, x, y, 20, Ink.Dim);
            Text(unit, x + 186, y, 18, Ink.Dim, TextAlign.Right);
            Fit(value, x + 180 - Measure(unit, 18), y, 25, 80, color, TextAlign.Right);
        }
    }

    // ---------- 3 Surface and landing ----------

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
        var (a, u) = ra is { } h ? Distance(h) : ("––––", "m");
        Text(Loc.L("RADARHÖHE", "RADAR ALT"), 16, 328, 20, Ink.Dim);
        Fit(a, 190, 376, 62, 176, ra < 100 ? Ink.Accent : Ink.White, TextAlign.Right, true);
        Text(u, 198, 390, 24, Ink.Dim);
        var sink = -t.VSpeed;
        var most = ra switch { null => 1e9, < 50 => 3, < 300 => 15, < 1000 => 40, { } high => high / 12 };
        var (sv, su) = Velocity(sink);
        var (dv, du) = Velocity(hs);
        Value(Loc.L("SINKRATE", "SINK RATE"), sv, su, 262, 328, 170, 38, sink > most ? Ink.Red : Ink.White);
        Value(Loc.L("SEITENDRIFT", "DRIFT"), dv, du, 456, 328, 170, 38, ra < 60 && hs > 3 ? Ink.Warn : Ink.White);

        Verdict(14, Loc.L("FAHRWERK", "GEAR"), t.Gear > 0.99);
        Verdict(169, Loc.L("SINKEN", "SINK"), sink <= most);
        Verdict(324, "DRIFT", hs < 2 || ra > 80);
        if (t.Slope is { } slope) Verdict(479, $"{Loc.L("HANG", "SLOPE")} {Num(slope * Deg)}°", slope < 0.21);
        else Verdict(479, Loc.L("LICHT", "LIGHTS"), t.Lights);

        void Verdict(double x, string text, bool good)
        {
            var color = ra is null ? Ink.Line : good ? Ink.Ok : Ink.Warn;
            Box(x, 446, 146, 36, color, ra is not null && good ? new Color("15201a") : null);
            Text(text, x + 73, 465, 21, ra is null ? Ink.Dim : color, TextAlign.Center);
        }
    }

    /// <summary>Ground of the last 30 s with the ship above it.</summary>
    private void Profile(ShipTelemetry t, double hs)
    {
        const double x0 = 14, y0 = 54, w = 372, h = 238, shipY = y0 + 40, sx = x0 + w * 0.62;
        Box(x0, y0, w, h, Ink.Faint, new Color("0a0d0e"));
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
                Line([x0, Y(a), x0 + w, Y(a)], new Color("1c2021"));
                Text(Thousands(a), x0 + 8, Y(a) - 11, 17, Ink.Line);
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
            for (var k = 0; k < 7; k++) Line([x0, y0 + 60 + k * 26, x0 + w, y0 + 60 + k * 26], new Color("141718"));
        }

        c.Save();
        c.Translate(sx, shipY);
        c.Rotate(-t.Pitch);
        Shape([28, 2, 12, -8, -24, -9, -26, 7, 18, 8], new Color("0a0d0e"));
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

    private static readonly Color Soil = new("2a2620");
    private readonly List<Vector2> _ground = [], _bottom = [];

    // ---------- 4 Mission and radio ----------

    private void MissionPage(ShipTelemetry t)
    {
        Head("MISSION", $"{Loc.L("TAG", "DAY")} {t.MissionDay}", Ink.White);
        Fit(t.MissionDate.ToUpperInvariant(), 16, 74, 34, 390);
        Text(Loc.L("BORDZEIT UTC", "SHIP'S TIME UTC"), 16, 106, 18, Ink.Dim);

        // Time of the light: a dot travels to Earth
        const double x0 = 24, x1 = 392, y = 148;
        c.SetLineDash(4, 8);
        Line([x0, y, x1, y], Ink.Line);
        c.SetLineDash();
        Dot(x0, y, 10, Ink.Sky);
        Shape([x1 + 12, y, x1 - 7, y - 8, x1 - 7, y + 8], Ink.Accent);
        Dot(x1 - (x1 - x0) * (_time / 6 % 1), y, 4, Ink.White);
        Text(Loc.L("ERDE", "EARTH"), 16, 176, 18, Ink.Dim);
        var delay = t.LightDelay < 1 ? "<1 s" : t.LightDelay < 90 ? Num(t.LightDelay, 1) + " s" : Duration(t.LightDelay) + (t.LightDelay >= 3600 ? "" : " min");
        Text($"{Loc.L("FUNK EINFACH", "RADIO ONE-WAY")} {delay}", 402, 176, 20, Ink.White, TextAlign.Right);

        // Pilot
        Line([424, 40, 424, 194], Ink.Faint);
        Text(Loc.L("PULS", "PULSE"), 440, 64, 19, Ink.Dim);
        Text(Num(t.HeartRate), 626, 70, 38, Ink.White, TextAlign.Right, true);
        c.BeginPath();
        for (var i = 0; i <= 92; i++)
        {
            var q = (_beat - (92 - i) / 46.0) % 1;
            var u = q < 0 ? q + 1 : q;
            var wave = 5 * Bump(u, 0.18, 0.03) - 7 * Bump(u, 0.275, 0.01) + 34 * Bump(u, 0.3, 0.013) - 11 * Bump(u, 0.33, 0.013) + 8 * Bump(u, 0.52, 0.05);
            c.LineTo(438 + i * 2.03, 134 - wave);
        }
        c.StrokeStyle = Ink.Ok;
        c.LineWidth = 3;
        c.Stroke();
        Text("O₂", 440, 174, 19, Ink.Dim);
        Text(Num(t.O2 > 1.5 ? t.O2 : t.O2 * 100) + Percent, 626, 174, 24, Ink.White, TextAlign.Right);

        // Objective
        Line([0, 194, W, 194], Ink.Faint);
        Text(Loc.L("AUFTRAG", "OBJECTIVE"), 16, 216, 19, Ink.Accent);
        var objective = _objective.Length > 0 ? _objective : Loc.L("Kein aktiver Auftrag. Freies Erkunden.", "No active objective. Free exploration.");
        var lines = Wrap(objective, 604, 31, 3, true);
        for (var i = 0; i < lines.Count; i++) Text(lines[i], 16, 248 + i * 36, 31, Ink.White, TextAlign.Left, true);
        if (_hint.Length > 0 && lines.Count < 3) Text(Wrap(_hint, 604, 22, 1)[0], 16, 250 + lines.Count * 36, 22, Ink.Dim);

        // Last radio message
        Line([0, 358, W, 358], Ink.Faint);
        Text(Loc.L("FUNK", "RADIO"), 16, 380, 19, Ink.Dim);
        if (_radioText.Length > 0)
        {
            Text(_radioWho.ToUpperInvariant(), 84, 380, 20, Ink.Warn);
            var message = Wrap(_radioText, 604, 22, 4);
            for (var i = 0; i < message.Count; i++) Text(message[i], 16, 406 + i * 24.5, 22, new Color("cfc8b8"));
        }
        else
        {
            Text(Loc.L("KEINE NACHRICHT", "NO MESSAGE"), 84, 380, 20, Ink.Line);
        }

        static double Bump(double x, double at, double width) => Math.Exp(-((x - at) / width) * ((x - at) / width));
    }

    private List<string> Wrap(string text, double width, double size, int most, bool bold = false)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length > 0 ? line + " " + word : word;
            if (line.Length > 0 && Measure(longer, size, bold) > width)
            {
                lines.Add(line);
                line = word;
            }
            else
            {
                line = longer;
            }
        }
        if (line.Length > 0 || lines.Count == 0) lines.Add(line);
        if (lines.Count <= most) return lines;
        lines.RemoveRange(most, lines.Count - most);
        var last = lines[^1];
        while (last.Contains(' ') && Measure(last + " …", size, bold) > width) last = last[..last.LastIndexOf(' ')];
        lines[^1] = last + " …";
        return lines;
    }

    // ---------- 5 Receiver ----------

    private static readonly Color ReceiverGrid = new("122028"), ReceiverAxis = new("23343c"), ReceiverFrame = new("2b3f48"), ReceiverLabel = new("6f8f9d"), ReceiverOff = new("14242c");

    private void ReceiverPage(ShipTelemetry t)
    {
        const double w = ReceiverW, h = ReceiverH;
        c.FillStyle = new Color("04090c");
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
            Text(Loc.L("EMPFÄNGER AUS", "RECEIVER OFF"), w / 2, 96, 30, new Color("5d7986"), TextAlign.Center);
        }
        Line([0, 294, w, 294], ReceiverFrame, 3);
        Text(Loc.L("PEGEL", "LEVEL"), 14, 322, 24, ReceiverLabel);
        var level = MathX.Clamp(t.SignalStrength, 0, 1);
        for (var i = 0; i < 16; i++)
        {
            c.FillStyle = i < level * 16 ? Ink.Cool : ReceiverOff;
            c.FillRect(112 + i * 19, 308, 14, 28);
        }
        Text(Num(level * 100), 474, 323, 34, Ink.Cool, TextAlign.Right, true);
        Text("%", 480, 325, 22, ReceiverLabel);
        Text(Loc.L("PEILUNG", "BEARING"), 14, 372, 24, ReceiverLabel);
        var bearing = t.SignalBearing is { } b
            ? $"{(b.Az >= 0 ? 'R' : 'L')}{Num(Math.Abs(b.Az) * Deg).PadLeft(3, '0')}°  {(b.El >= 0 ? Loc.L("H", "U") : Loc.L("T", "D"))}{Num(Math.Abs(b.El) * Deg).PadLeft(2, '0')}°"
            : "–––";
        Text(bearing, 474, 372, 30, Ink.Cool, TextAlign.Right);
        const double X = 570, Y = 348, R = 44;
        Ring(X, Y, R, ReceiverFrame, 3);
        Line([X - R, Y, X + R, Y], ReceiverFrame, 3);
        Line([X, Y - R, X, Y + R], ReceiverFrame, 3);
        if (t.SignalBearing is not { } d) return;
        double m = Math.Min(1, MathX.Hypot(d.Az, d.El) / 0.8), q = Math.Atan2(d.Az, d.El);
        Dot(X + Math.Sin(q) * m * R, Y - Math.Cos(q) * m * R, 8, Ink.Accent);
    }
}
