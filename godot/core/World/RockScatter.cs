using Echolot.Core.Maths;
using static Echolot.Core.World.Hash;

namespace Echolot.Core.World;

// Port of the rock scattering in src/world/height.ts.

/// <summary>Size class: diameters D0…D1 in m, wanted cell size, range of sight.</summary>
public readonly record struct RockClass(double D0, double D1, double Cell, double Range);

/// <summary>One cell of rocks. K = blocks over 1 m per m², Clump = weight of the blockiness map.</summary>
public readonly record struct RockJob(int Face, int Level, int Ix, int Iy, int Class, double K, double Exp, double Clump, int Variants, int Seed);

/// <summary>A rock: true position, diameter, normal of the ground, turn, variant, depth of sinking 0…1, brightness, random number.</summary>
public readonly record struct Rock(DVec3 Pos, double D, DVec3 Normal, double Angle, int Variant, double Sink, double Alb, double Random);

public static class RockScatter
{
    public static readonly RockClass[] Classes = [new(0.05, 0.16, 7, 15), new(0.16, 0.6, 28, 62), new(0.6, 2.2, 110, 270), new(2.2, 7, 440, 1300)];

    /// <summary>Fills the list with the rocks of a cell. Power law N(&gt;D) ~ K·D^−Exp, clumped around fresh craters and at the foot of slopes.</summary>
    public static void Fill(HeightField field, in RockJob j, List<Rock> rocks)
    {
        rocks.Clear();
        var c = Classes[j.Class];
        double size = 2.0 / (1 << j.Level), u0 = -1 + j.Ix * size, v0 = -1 + j.Iy * size, R = field.R;
        var edge = size * Math.PI * R / 4;
        double a = Math.Pow(c.D0, -j.Exp), b = Math.Pow(c.D1, -j.Exp);
        var count = (int)Math.Floor(Math.Min(900, j.K * (a - b) * edge * edge * (0.25 + 3 * j.Clump) * 1.05));
        var seed = unchecked(j.Seed ^ (j.Class * 7919) ^ (j.Face * 104729));
        for (var i = 0; i < count; i++)
        {
            var h1 = Hash3(j.Ix, j.Iy, i, seed);
            var h2 = Hash3(j.Iy, i, j.Ix, seed ^ 0x77);
            var h3 = Hash3(i, j.Ix, j.Iy, seed ^ 0x1357);
            var d = CubeSphere.Dir(j.Face, u0 + size * (h1 & 0xffff) / 65536, v0 + size * (h1 >> 16) / 65536);
            var h = field.Height(d, 0.3);
            double blocky = field.Rock, alb = field.Alb, pad = field.Pad;
            double px = d.X * R, py = d.Y * R, pz = d.Z * R;
            // Clumping: a coarse pattern of patches on top of the blockiness of the terrain.
            var pattern = Clamp01(0.5 + 0.9 * Noise.Sample(px / 23, py / 23, pz / 23, 4711) + 0.4 * Noise.Sample(px / 6, py / 6, pz / 6, 4712));
            var p = (0.25 * (0.35 + 1.3 * pattern) + 3 * j.Clump * Math.Min(1, blocky) * (0.3 + 0.7 * pattern)) / (0.25 + 3 * j.Clump)
                * (pad > 0.5 && c.D1 > 0.3 ? 0.35 : 1);
            if ((h2 & 1023) / 1023.0 > p) continue;
            if (field.SeaLevel is { } sea && h < sea - 0.3) continue;
            if (pad > 0.97 && c.D0 > 0.5) continue;
            var t = ((h2 >> 10) & 0xfff) / 4096.0;
            var D = Math.Pow(a - t * (a - b), -1 / j.Exp);

            // Slope from central differences at the scale of the rock.
            var eps = Math.Max(0.3, D * 0.5);
            var l = MathX.Hypot(d.X, d.Z);
            if (l == 0) l = 1;
            double ex = d.Z / l, ez = -d.X / l;
            var f = new DVec3(d.Y * ez, d.Z * ex - d.X * ez, -d.Y * ex);
            var k = eps / R;
            var gx = (HeightBeside(field, d, ex, ez, f, k, 0) - HeightBeside(field, d, ex, ez, f, -k, 0)) / (2 * eps);
            var gy = (HeightBeside(field, d, ex, ez, f, 0, k) - HeightBeside(field, d, ex, ez, f, 0, -k)) / (2 * eps);
            var slope = MathX.Hypot(gx, gy);
            if (slope > 1.1) continue;
            double n = 1 / Math.Sqrt(1 + slope * slope), r = R + h;
            rocks.Add(new Rock(
                new DVec3(d.X * r, d.Y * r, d.Z * r), D,
                new DVec3((d.X - ex * gx - f.X * gy) * n, (d.Y - f.Y * gy) * n, (d.Z - ez * gx - f.Z * gy) * n),
                (h3 & 1023) / 1023.0 * 6.2832, (int)((h3 >> 10) % (uint)j.Variants), ((h3 >> 18) & 255) / 255.0, alb, (h3 >> 26) / 63.0));
        }
    }

    private static double HeightBeside(HeightField field, in DVec3 d, double ex, double ez, in DVec3 f, double p, double q)
    {
        double x = d.X + ex * p + f.X * q, y = d.Y + f.Y * q, z = d.Z + ez * p + f.Z * q;
        var w = 1 / Math.Sqrt(x * x + y * y + z * z);
        return field.Height(x * w, y * w, z * w, 0.3);
    }
}
