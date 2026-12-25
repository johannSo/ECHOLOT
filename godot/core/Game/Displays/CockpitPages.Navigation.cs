using Echolot.Core.Maths;
using Echolot.Core.Ui;

namespace Echolot.Core.Game;

// Port of src/entities/cockpitScreens.ts: display 1, orbit and goal.
public sealed partial class CockpitPages
{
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
        Head("NAV", t.Cruise ? $"{Loc.L("REISEFLUG", "CRUISE")} ×{DisplayNumbers.Thousands(t.TimeWarp)}"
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
        Line([sx, sy, sx, sy + (cy - sy) * 0.001], Ink.Accent, 1);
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
        var (dv, du) = t.TargetDistance is { } d ? DisplayNumbers.Distance(d) : ("––", "");
        Value(Loc.L("ENTFERNUNG", "DISTANCE"), dv, du, X, 130, w, 30);
        Value(Loc.L("ANKUNFT", "ARRIVAL"), t.TargetEta is { } eta ? DisplayNumbers.Duration(eta) : "––", "", X, 200, w + 8, 30);
        Line([452, 262, W, 262], Ink.Faint);
        var (vv, vu) = DisplayNumbers.Speed(t.Speed);
        Value(Loc.L("BAHNTEMPO", "VELOCITY"), vv, vu, X, 284, w, 28);
        var (pv, pu) = rp > R ? DisplayNumbers.Distance(rp - R) : ("––", "");
        Value("PERI", pv, pu, X, 354, w, 26);
        var (av, au) = double.IsFinite(ra) ? DisplayNumbers.Distance(ra - R) : ("∞", "");
        Value("APO", av, au, X, 420, w, 26);
    }

    private static Rgba Planet(double[] albedo, double k)
    {
        var most = Math.Max(albedo[0], Math.Max(albedo[1], albedo[2]));
        float Of(double z) => (float)Math.Pow(Math.Pow(z / most, 1.9) * k, 1 / 2.2);
        return new Rgba(Of(albedo[0]), Of(albedo[1]), Of(albedo[2]));
    }
}
