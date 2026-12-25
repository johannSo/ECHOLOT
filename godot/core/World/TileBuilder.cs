using System.Runtime.CompilerServices;
using Echolot.Core.Maths;

namespace Echolot.Core.World;

// Port of build() in src/world/terrain.worker.ts.

public readonly record struct TileJob(int Face, int Level, int Ix, int Iy);

/// <summary>Meshes of a tile, ready for upload. The arrays are reused through TileWorkers.Recycle.</summary>
public sealed class TileData
{
    /// <summary>Quads along an edge.</summary>
    public const int Quads = 32;
    /// <summary>Points along an edge of the position map, with skirt.</summary>
    public const int PosN = Quads + 3;
    /// <summary>Points along an edge of the normal map.</summary>
    public const int NrmN = Quads * 2 + 1;

    public TileJob Job;
    /// <summary>True position of the centre; all positions are relative to it.</summary>
    public DVec3 Center;
    /// <summary>Height at the centre, lowest and highest height, radius around the centre.</summary>
    public double CenterHeight, MinHeight, MaxHeight, Radius;
    /// <summary>Box in the axes of the tile: min and max along u, across, and up.</summary>
    public readonly double[] Box = new double[6];
    /// <summary>Deviation in m of the meshes with 2, 4 and 8 times the spacing.</summary>
    public readonly double[] Error = new double[3];
    /// <summary>x, y, z and height per point, RGBA32F.</summary>
    public readonly float[] Pos = new float[PosN * PosN * 4];
    /// <summary>Normal along T and B, cavity, brightness per point, RGBA16F.</summary>
    public readonly Half[] Nrm = new Half[NrmN * NrmN * 4];
}

/// <summary>Builds tiles on one thread; holds the scratch memory.</summary>
public sealed class TileBuilder(HeightField field)
{
    private const int G = TileData.NrmN + 2;
    private const int V = TileData.Quads + 1;

    private readonly DVec3[] _p = new DVec3[G * G], _dir = new DVec3[G * G];
    private readonly double[] _h = new double[G * G], _up = new double[V * V];
    private readonly float[] _alb = new float[G * G];

    /// <summary>Small values only, rounding halves up like the browser version.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Half ToHalf(double v)
    {
        var x = BitConverter.SingleToInt32Bits((float)v);
        int sign = (x >>> 16) & 0x8000, e = ((x >>> 23) & 255) - 112;
        if (e <= 0) return BitConverter.UInt16BitsToHalf((ushort)sign);
        if (e > 30) return BitConverter.UInt16BitsToHalf((ushort)(sign | 0x7bff));
        return BitConverter.UInt16BitsToHalf((ushort)((sign | (e << 10) | ((x >>> 13) & 1023)) + ((x >>> 12) & 1)));
    }

    public void Build(in TileJob j, TileData o)
    {
        double size = 2.0 / (1 << j.Level), u0 = -1 + j.Ix * size, v0 = -1 + j.Iy * size, R = field.R;
        var spacing = size * Math.PI / 4 * R / (TileData.Quads * 2);
        var up = CubeSphere.Dir(j.Face, u0 + size / 2, v0 + size / 2);
        var hc = field.Height(up, spacing);
        o.Job = j;
        o.CenterHeight = hc;
        o.Center = new DVec3(up.X * (R + hc), up.Y * (R + hc), up.Z * (R + hc));
        Sample(j, u0, v0, size, spacing, o);
        Normals(j.Face, spacing, o);
        Positions(spacing * 14 + (o.MaxHeight - o.MinHeight) * 0.12, o);
        BoxAndError(j.Face, up, o);
    }

    private void Sample(in TileJob j, double u0, double v0, double size, double spacing, TileData o)
    {
        double lo = 1e9, hi = -1e9;
        for (var b = 0; b < G; b++)
        {
            for (var a = 0; a < G; a++)
            {
                var d = CubeSphere.Dir(j.Face, u0 + size * (a - 1) / (TileData.NrmN - 1), v0 + size * (b - 1) / (TileData.NrmN - 1));
                var h = field.Height(d, spacing);
                var i = b * G + a;
                var r = field.R + h;
                _p[i] = new DVec3(d.X * r - o.Center.X, d.Y * r - o.Center.Y, d.Z * r - o.Center.Z);
                _h[i] = h;
                _alb[i] = (float)field.Alb;
                _dir[i] = d;
                if (h < lo) lo = h;
                if (h > hi) hi = h;
            }
        }
        o.MinHeight = lo;
        o.MaxHeight = hi;
    }

    /// <summary>Normals in the smooth axes of the face (two components suffice), with cavity and brightness.</summary>
    private void Normals(int face, double spacing, TileData o)
    {
        const int n = TileData.NrmN;
        for (var b = 0; b < n; b++)
        {
            for (var a = 0; a < n; a++)
            {
                var i = (b + 1) * G + a + 1;
                var normal = (_p[i + 1] - _p[i - 1]).Cross(_p[i + G] - _p[i - G]);
                normal *= 1 / normal.Length;
                var (t, bi) = CubeSphere.Tangents(face, _dir[i]);
                // Curvature (concave < 0) as a cavity term, scaled with the spacing of the points.
                var cavity = (_h[i] * 4 - _h[i + 1] - _h[i - 1] - _h[i + G] - _h[i - G]) / (4 * spacing) * 3;
                var q = (b * n + a) * 4;
                o.Nrm[q] = ToHalf(normal.Dot(t));
                o.Nrm[q + 1] = ToHalf(normal.Dot(bi));
                o.Nrm[q + 2] = ToHalf(Math.Max(-1, Math.Min(1, cavity)));
                o.Nrm[q + 3] = ToHalf(_alb[i]);
            }
        }
    }

    private void Positions(double skirt, TileData o)
    {
        const int n = TileData.PosN;
        double radius = 0;
        for (var b = 0; b < n; b++)
        {
            for (var a = 0; a < n; a++)
            {
                int ai = Math.Clamp(a - 1, 0, TileData.Quads), bi = Math.Clamp(b - 1, 0, TileData.Quads);
                int i = (bi * 2 + 1) * G + ai * 2 + 1, q = (b * n + a) * 4;
                var p = _p[i];
                if (a == 0 || b == 0 || a == n - 1 || b == n - 1)
                {
                    // The skirt leans outwards: seen straight from above a hairline gap between two tiles would remain otherwise.
                    var inner = i + (a == 0 ? 2 : a == n - 1 ? -2 : 0) + (b == 0 ? 2 : b == n - 1 ? -2 : 0) * G;
                    p = p + (p - _p[inner]) * 0.3 - _dir[i] * skirt;
                }
                float x = (float)p.X, y = (float)p.Y, z = (float)p.Z;
                o.Pos[q] = x;
                o.Pos[q + 1] = y;
                o.Pos[q + 2] = z;
                o.Pos[q + 3] = (float)_h[i];
                radius = Math.Max(radius, (double)x * x + (double)y * y + (double)z * z);
            }
        }
        o.Radius = Math.Sqrt(radius);
    }

    /// <summary>Box in the axes of the tile for exact culling, and how far the coarser meshes stray from the full one.</summary>
    private void BoxAndError(int face, in DVec3 up, TileData o)
    {
        var (t, bi) = CubeSphere.Tangents(face, up);
        var box = o.Box;
        for (var k = 0; k < 6; k += 2)
        {
            box[k] = 1e9;
            box[k + 1] = -1e9;
        }
        for (var b = 0; b < V; b++)
        {
            for (var a = 0; a < V; a++)
            {
                var p = _p[(b * 2 + 1) * G + a * 2 + 1];
                double x = p.Dot(t), y = p.Dot(bi), z = _up[b * V + a] = p.Dot(up);
                if (x < box[0]) box[0] = x;
                if (x > box[1]) box[1] = x;
                if (y < box[2]) box[2] = y;
                if (y > box[3]) box[3] = y;
                if (z < box[4]) box[4] = z;
                if (z > box[5]) box[5] = z;
            }
        }
        for (int k = 0, s = 2; k < 3; k++, s *= 2)
        {
            double e = 0;
            for (var b = 0; b < TileData.Quads; b += s)
            {
                for (var a = 0; a < TileData.Quads; a += s)
                {
                    var i = b * V + a;
                    double p = _up[i], q = _up[i + s], r = _up[i + s * V], u = _up[i + s * V + s];
                    for (var y = 0; y <= s; y++)
                    {
                        for (var x = 0; x <= s; x++)
                        {
                            double f = (double)x / s, g = (double)y / s;
                            var w = f >= g ? p + (q - p) * f + (u - q) * g : p + (r - p) * g + (u - r) * f;
                            e = Math.Max(e, Math.Abs(_up[i + y * V + x] - w));
                        }
                    }
                }
            }
            o.Error[k] = Math.Max(e, k > 0 ? o.Error[k - 1] : 0);
        }
    }
}
