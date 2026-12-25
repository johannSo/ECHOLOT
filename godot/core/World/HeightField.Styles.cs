using static Echolot.Core.World.Hash;

namespace Echolot.Core.World;

// Port of the methods europa, enceladus, triton, mars, titan, io and grooves of HeightField in src/world/height.ts.
public sealed partial class HeightField
{
    /// <summary>Noise n sampled at p / l.</summary>
    private double N(int n, double px, double py, double pz, double l) => _n[n].At(px / l, py / l, pz / l);

    /// <summary>Cantaloupe terrain in small: closed round hollows between narrow ridges, 0…about 1.3.</summary>
    private double RidgeNet(double px, double py, double pz, double c, double spacing)
    {
        if (c * 0.2 < spacing) return 0.45;
        var a = N(12, px, py, pz, c);
        var b = _n[13].At(px / (c * 0.62) + 5, py / (c * 0.62), pz / (c * 0.62));
        var w = N(14, px, py, pz, c * 0.21);
        double u = (a + 0.05 * w) / 0.17, v = (b + 0.05 * w) / 0.15;
        return Math.Exp(-u * u) * (0.75 + 0.5 * b) + 0.4 * Math.Exp(-v * v) * (1 - 0.6 * Math.Exp(-u * u)) + 0.25 * a + 0.05 * w;
    }

    /// <summary>Crossing double ridges, younger over older, and chaos regions of rafts in a grainy matrix.</summary>
    private double Europa(double px, double py, double pz, double lim, double d0, double siteW, double siteRes, double k)
    {
        double s = 0;
        for (var i = 0; i < 5; i++)
        {
            var g = _lines[i];
            var w0 = g[0].L * (i < 2 ? 0.1 : i < 4 ? 0.085 : 0.05);
            var f = w0 * 1.1 / lim;
            if (f < 1) continue;
            var q = f < 2 ? f - 1 : 1;
            if (siteW > 0 && w0 * 2.5 > siteRes) q *= 1 - siteW;
            if (q <= 0) continue;
            for (var j = 0; j < 3; j++)
            {
                var l = g[j];
                if (!l.At(px, py, pz, R)) continue;
                var w = w0 * (0.55 + 0.7 * l.H);
                if (Math.Abs(l.D) > w * 3.4) continue;
                // Slides and changing height: ridges are frayed, not smooth rails.
                var jq = 1 / (w * 3.6);
                var jag = _n[10].At(px * jq, py * jq, pz * jq) + (w * 1.2 > lim ? 0.5 * _n[11].At(px * jq * 2.9, py * jq * 2.9, pz * jq * 2.9) : 0);
                var height = 0.8 + 0.55 * _n[12].At(px * jq * 0.23, py * jq * 0.23, pz * jq * 0.23);
                var u = Math.Max(0, Math.Abs(l.D) / w * (1 + 0.16 * jag) + 0.2 * jag * Math.Min(1, Math.Abs(l.D) / w));
                if (u > 2.6) continue;
                var e = u - 0.95;
                var crest = Math.Exp(-e * e * (e > 0 ? 2.6 : 4.6));
                var trough = Math.Exp(-u * u * 5);
                var cover = Math.Exp(-u * u * 0.7) * q * l.A;
                var a = q * l.A;
                s = s * (1 - 0.8 * cover) + a * height * (crest * (1 + 0.22 * jag) - 0.36 * trough) * w * 0.36;
                _ch.Alb += a * (i > 1 ? 0.25 * crest - 0.85 * trough - 0.4 * Smooth(2.6, 1.4, u) * l.H : 0.12 * crest - 0.25 * trough);
                _ch.Rock += a * 0.35 * (crest * (i > 1 ? 1 : 0.4));
            }
        }

        // Chaos: rafts with a matrix of rubble between them.
        var m = Smooth(0.16, 0.3, N(0, px, py, pz, 52000)) * (1 - siteW);
        if (m > 0)
        {
            var a = N(1, px, py, pz, 5200) + 0.35 * N(2, px, py, pz, 1300) + (lim < 150 ? 0.07 * N(5, px, py, pz, 330) : 0);
            var raft = Smooth(0.1, 0.135, a);
            double c = -14;
            for (var i = 0; i < 3; i++)
            {
                double l = i == 0 ? 700 : i == 1 ? 210 : 62;
                if (l * 0.15 < lim) break;
                var n = Rubble(i, px, py, pz, l);
                c += l * 0.075 * (Smooth(0.08, 0.17, n) * (0.7 + n) + 0.5 * n);
            }
            s = s * (1 - m * (1 - raft)) + m * (raft * 85 + (1 - raft) * c);
            _ch.Alb += m * (1 - raft) * -0.45;
            _ch.Rock += m * (1 - raft) * 0.5;
        }

        // Inside a site the elevation model has the rafts; what is missing below is angular rubble.
        var m2 = siteW * 0.8;
        if (m2 > 0)
        {
            var g = Smooth(-0.1, 0.25, N(1, px, py, pz, 1900));
            for (var i = 0; i < 3; i++)
            {
                double l = i == 0 ? 88 : i == 1 ? 31 : 11;
                if (l * 0.15 < lim) break;
                var n = Rubble(i, px, py, pz, l);
                var b = Smooth(0.09, 0.14, n);
                s += m2 * g * l * 0.085 * (b * (0.6 + 1.2 * n) + 0.35 * n);
                _ch.Rock += m2 * g * b * 0.25;
            }
        }
        return d0 + s * k;
    }

    private double Rubble(int i, double px, double py, double pz, double l) =>
        N(6 + i, px, py, pz, l) + 0.3 * _n[9 + i].At(px / l * 2.7, py / l * 2.7, pz / l * 2.7);

    /// <summary>A blanket of snow over sharp fractures, denser at the south pole.</summary>
    private double Enceladus(double px, double py, double pz, double lim, double y, double d0, double siteW, double siteRes, double k)
    {
        double south = Smooth(-0.72, -0.86, y), density = 0.45 + 0.55 * south, s = 0;
        for (var i = 0; i < 4; i++)
        {
            var g = _lines[i];
            double w0 = g[0].L * 0.045, f = w0 * 2 / lim;
            if (f < 1) continue;
            var q = (f < 2 ? f - 1 : 1) * density;
            if (siteW > 0 && w0 * 3 > siteRes) q *= 1 - siteW;
            if (q <= 0) continue;
            foreach (var l in g)
            {
                if (!l.At(px, py, pz, R)) continue;
                var w = w0 * (0.3 + 0.8 * l.H) * (0.4 + 0.6 * l.A);
                if (Math.Abs(l.D) > w * 3.6) continue;
                var nq = 1 / (w0 * 5);
                var jag = _n[5 + i].At(px * nq, py * nq, pz * nq) + 0.45 * _n[4 + i].At(px * nq * 3.1, py * nq * 3.1, pz * nq * 3.1);
                var u = Math.Max(0, Math.Abs(l.D) / w + 0.8 * jag);
                if (u > 3) continue;
                var a = q * l.A;
                var trough = Math.Exp(-Math.Pow(u, 1.3) * 1.7);
                var shoulder = Math.Exp(-(u - 1.5) * (u - 1.5) * 1.8) * (l.D > 0 ? 0.35 : 1.1);
                s = s * (1 - 0.6 * a * trough) + a * w * (0.3 * shoulder - 0.75 * trough);
                _ch.Alb += a * (-0.7 * trough + 0.12 * shoulder);
                _ch.Rock += a * shoulder * 0.4 * (0.4 + 0.6 * south);
            }
        }
        // Hills and block debris at the tiger stripes: irregular, three sizes turned against each other.
        if (south > 0)
        {
            for (var i = 0; i < 3; i++)
            {
                double l = i == 0 ? 130 : i == 1 ? 47 : 16, f = l * 0.22 / lim;
                if (f < 1) break;
                var x = (i == 1 ? py + 0.4 * pz : px + 0.3 * py) / l;
                var y1 = (i == 1 ? pz - 0.4 * py : py - 0.3 * px) / l;
                var z = pz / (l * 0.8);
                var n = _n[1 + i].At(x, y1, z) + 0.45 * _n[3 + i].At(x * 2.3, y1 * 2.3, z * 2.3) + 0.25 * _n[5 + i].At(x * 5.1, y1 * 5.1, z * 5.1);
                s += south * (f < 2 ? f - 1 : 1) * l * 0.03 * (0.75 * n + 0.45 * Smooth(0.22, 0.6, n));
            }
        }
        return d0 * (1 - 0.35 * south) + s * k;
    }

    private double Triton(double px, double py, double pz, double lim, double y, double d0, double k)
    {
        double s = 0, cap = Smooth(0.05, -0.12, y);
        foreach (var l in _lines[0])
        {
            if (!l.At(px, py, pz, R)) continue;
            var u = Math.Abs(l.D) / 5200;
            if (u >= 2.6) continue;
            var e1 = u - 0.95;
            s += l.A * 260 * (Math.Exp(-e1 * e1 * 3.4) - 0.5 * Math.Exp(-u * u * 5)) * (1 - 0.6 * cap);
        }
        // Polygonal cracks in the nitrogen ice.
        if (lim < 5)
        {
            foreach (var l in _lines[1])
            {
                if (!l.At(px, py, pz, R)) continue;
                var u = Math.Abs(l.D) / 0.7;
                if (u >= 3) continue;
                var trough = Math.Exp(-u * u);
                s += l.A * (-0.3 * trough + 0.07 * Math.Exp(-(u - 1.6) * (u - 1.6) * 2)) * k;
                _ch.Alb += -0.35 * trough * l.A;
            }
        }
        // Frayed blanket of frost with an edge.
        var f = N(2, px, py, pz, 14000) + 0.4 * N(3, px, py, pz, 2900) + (lim < 300 ? 0.18 * N(4, px, py, pz, 610) : 0);
        var e = Smooth(-0.02, 0.05, f);
        s += 9 * e * k;
        _ch.Alb += 0.3 * (e - 0.5);
        // Large sheets of nitrogen ice on the southern cap: lobed sharp edge with a bright seam, darker old ground between (colour only).
        if (cap > 0)
        {
            var g = _n[5].At(px / 70000 + 3.1, py / 70000, pz / 70000) + 0.45 * N(6, px, py, pz, 21000) + 0.2 * N(7, px, py, pz, 6500);
            double e2 = Smooth(-0.015, 0.03, g), rim = (g - 0.045) / 0.035;
            _ch.Alb += cap * (e2 * 0.1 - (1 - e2) * 0.42 + 0.35 * Math.Exp(-rim * rim));
        }
        return d0 + s;
    }

    /// <summary>Share of sand, 0…1.</summary>
    private double MarsSand(double px, double py, double pz) =>
        Smooth(0.12, 0.27, N(0, px, py, pz, 3400) + 0.4 * N(1, px, py, pz, 700) + 0.16 * N(14, px, py, pz, 160));

    private double Mars(double px, double py, double pz, double lim, double h, double d0, double sand, double k)
    {
        var d = d0;
        // Steps of strata: hard beds stand out, soft ones weather; the brightness changes from bed to bed.
        var m = (1 - sand) * k * Smooth(-0.45, 0.25, N(2, px, py, pz, 7000));
        // Buttes and gullies make the slopes on which the strata crop out.
        if (m > 0.01 && lim < 170)
        {
            var f = Math.Min(1, 170 / lim - 1);
            double a = N(12, px, py, pz, 430), b = N(13, px, py, pz, 140);
            d += m * f * (11 * a + 5 * (0.35 - Math.Abs(b)));
        }
        if (m > 0.01)
        {
            for (var i = 0; i < 3; i++)
            {
                var L = i == 0 ? 30 : i == 1 ? 7.5 : 2;
                if (L < lim * 0.8) break;
                double wide = L * 24, near = L * 5;
                var t = (h + d) / L + 0.5 * N(3 + i, px, py, pz, wide) + 0.16 * N(6 + i, px, py, pz, near);
                double q = Math.Floor(t), f = t - q;
                var w2 = Math.Min(0.46, Math.Max(i == 0 ? 0.11 : 0.09, lim * 0.8 / L));
                var e = Smooth(0.5 - w2, 0.5 + w2, f);
                double below = Bed((int)q, i), above = Bed((int)q + 1, i);
                var tone = below + (above - below) * e;
                d += (e - f) * L * (i == 2 ? 0.75 : 0.72) * m * (1 - Smooth(0.3, 0.8, lim / L)) * (0.6 + 0.4 * tone);
                _ch.Alb += m * tone * (0.34 - 0.06 * i);
                _ch.Rock += m * 0.3 * (1 - Math.Abs(2 * f - 1));
            }
        }
        if (sand > 0) d += MarsDunes(px, py, pz, lim, sand * k);
        _ch.Rock += (1 - sand) * 0.12;
        return d;
    }

    /// <summary>Tone of a bed of rock, −1…1.</summary>
    private double Bed(int q, int i) => (Hash3(q, i, 7, _seed) & 255) / 127.5 - 1;

    private double MarsDunes(double px, double py, double pz, double lim, double s)
    {
        double d = 0;
        if (lim < 60)
        {
            var w = N(6, px, py, pz, 520) * 0.95 + N(7, px, py, pz, 210) * 0.22;
            double t = (px * 0.3 + py * 0.95 + pz * 0.1) / 185 + w, f = t - Math.Floor(t);
            var a = f < 0.86 ? Math.Pow(f / 0.86, 1.35) : 1 - (f - 0.86) / 0.14;
            var strength = Smooth(-0.35, 0.35, N(8, px, py, pz, 330));
            d += s * 8.5 * strength * a;
            _ch.Alb += s * (-0.72 + 0.15 * a);
        }
        else
        {
            _ch.Alb += s * -0.35; // from above the dark sand fields stay visible
        }
        if (lim < 14)
        {
            var fade = Math.Min(1, 14 / lim - 1);
            var w = N(9, px, py, pz, 74) * 0.9;
            var t = (px * 0.15 + py * 0.97 - pz * 0.18) / 23 + w;
            var f = Math.Abs(2 * (t - Math.Floor(t)) - 1);
            var strength = Smooth(-0.1, 0.5, N(10, px, py, pz, 160));
            d += s * fade * 1.4 * strength * f * f * (1.4 - 0.4 * f);
            _ch.Alb += s * fade * strength * 1.05 * f * f;
        }
        if (lim < 1.5)
        {
            var w = N(11, px, py, pz, 11) * 0.7;
            double t = (px * 0.35 + py * 0.9 + pz * 0.2) / 2.7 + w, f = t - Math.Floor(t);
            var a = f < 0.7 ? f / 0.7 : (1 - f) / 0.3;
            d += s * 0.1 * a * a * (3 - 2 * a);
        }
        return d;
    }

    private double Titan(double px, double py, double pz, double lim, double y, double d0, double k)
    {
        double s = 0, equator = 1 - Smooth(0.42, 0.55, Math.Abs(y));
        if (equator > 0 && lim < 1200)
        {
            double t = (py + _n[0].At(px / 15000, py / 4500, pz / 15000) * 2300) / 2900, f = t - Math.Floor(t);
            var a = f < 0.55 ? f / 0.55 : (1 - f) / 0.45;
            var b = a * a * (3 - 2 * a);
            s += equator * 85 * b;
            _ch.Alb += equator * (0.35 - 1.1 * Smooth(0.25, 0.6, b));
        }
        // Methane valleys with dark floors. Each order is strong only near the next larger one: branched nets instead of meshes.
        double parent = 1;
        if (equator < 0.95)
        {
            for (var i = 0; i < 4; i++)
            {
                double L = i == 0 ? 9000 : i == 1 ? 2300 : i == 2 ? 560 : 120, w = L * 0.042, a = i == 0 ? 70 : i == 1 ? 17 : i == 2 ? 3.6 : 0.7;
                var f = w * 2 / lim;
                if (f < 1) break;
                var n = N(1 + i, px, py, pz, L) + 0.22 * _n[5 + i].At(px / L * 3.1, py / L * 3.1, pz / L * 3.1);
                var q = Math.Abs(n) * L * 0.5 / w;
                var g = q > 3 ? 0 : Math.Exp(-q * q * 0.9) * (f < 2 ? f - 1 : 1) * (1 - equator) * parent;
                parent *= Math.Exp(-q * 0.2);
                s -= a * g * (i < 2 ? 1 : k);
                _ch.Alb -= 0.6 * g * (i == 3 ? 0.5 : 1);
            }
        }
        _ch.Rock += 0.25 + 0.3 * Smooth(0, 0.4, N(10, px, py, pz, 60));
        return d0 + s;
    }

    /// <summary>Layered plains with scarps, young tongues of lava, SO₂ frost.</summary>
    private double Io(double px, double py, double pz, double lim)
    {
        double s = 0;
        for (var i = 0; i < 4; i++)
        {
            double L = i == 0 ? 14000 : i == 1 ? 2600 : i == 2 ? 420 : 70, a = i == 0 ? 48 : i == 1 ? 9 : i == 2 ? 1.8 : 0.4;
            if (L * 0.05 < lim) break;
            var n = N(i, px, py, pz, L) + 0.3 * _n[4 + i].At(px / L * 3.3, py / L * 3.3, pz / L * 3.3);
            var e = Smooth(0, 0.05, n);
            s += a * (e + 0.6 * Smooth(0.26, 0.31, n));
            _ch.Alb += ((i & 1) != 0 ? -0.3 : 0.24) * (e - 0.5);
        }
        var f = N(8, px, py, pz, 30000) + 0.35 * N(9, px, py, pz, 6000) + (lim < 700 ? 0.16 * N(10, px, py, pz, 1500) : 0)
            - 0.55 * Smooth(0.34, 0.1, N(11, px, py, pz, 190000));
        double lava = Smooth(0.4, 0.47, f), halo = Smooth(0.15, 0.42, f);
        _ch.Alb -= (0.35 + 0.6 * Smooth(-0.25, 0.3, N(9, px, py, pz, 41000))) * lava + 0.12 * halo;
        _ch.Rock += 0.5 * lava;
        return s + lava * 14;
    }

    /// <summary>Bands of grooves (sulci on Ganymede, coronae on Miranda): younger over older, parallel ridges inside.</summary>
    private double Grooves(double px, double py, double pz, double lim, double spacing, double amp, double width, double bright)
    {
        if (spacing < lim) return 0;
        double s = 0;
        foreach (var l in _lines[0])
        {
            if (!l.At(px, py, pz, R)) continue;
            double w = width * (0.6 + 0.9 * l.H), u = Math.Abs(l.D) / w;
            if (u > 1.15) continue;
            var c = Smooth(1.15, 0.95, u) * l.A;
            double g = 0, L = spacing, a = spacing * amp;
            for (var i = 0; i < 3; i++, L *= 0.31, a *= 0.27)
            {
                if (L * 0.5 < lim) break;
                var v = N(i, px, py, pz, L * 5);
                g += a * (1 - 2 * Math.Abs(Math.Sin(l.D / L * 3.1416 + v * 1.6))) * (0.65 + 0.7 * v);
            }
            s = s * (1 - c) + c * (g - spacing * 0.04);
            _ch.Alb += c * bright * (0.7 + g / (spacing * amp) * 0.3);
        }
        return s;
    }
}
