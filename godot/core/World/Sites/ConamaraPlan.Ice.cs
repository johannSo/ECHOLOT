using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>The ice of Conamara: broken rafts with rubble at their feet, slabs set on edge along the crack, frozen debris in between.</summary>
public sealed partial class ConamaraPlan
{
    /// <summary>A raft: half edges in m, turn in degrees, height, slope towards the east and the south.</summary>
    private readonly record struct RaftRow(double East, double North, double HalfX, double HalfZ, double Turn, double Height, double SlopeX, double SlopeZ);

    private static readonly RaftRow[] Rafts =
    [
        new(-150, 92, 42, 28, 24, 11, 0.02, -0.21), new(-168, -78, 30, 46, -14, 8, 0.19, 0.04), new(-106, 30, 11, 8, 40, 3.2, 0.26, -0.12),
        new(-14, 122, 28, 19, -18, 7.5, 0.06, 0.27), new(98, 62, 27, 36, 12, 6, -0.2, 0.06), new(42, -116, 36, 21, 33, 8, 0.03, -0.26),
        new(-99, -26, 6, 9, -20, 1.9, 0.27, 0.1), new(74, -40, 9, 6, 60, 2.2, -0.28, 0.08), new(-122, 4, 8, 5, 75, 2.4, 0.2, -0.25),
        new(-70, 78, 12, 8, -40, 2.8, 0.1, 0.24),
        new(-330, 60, 60, 44, 10, 19, 0.16, 0.05), new(-290, 250, 70, 40, -30, 17, 0.1, 0.2), new(-360, -160, 52, 70, 20, 20, 0.17, 0),
        new(90, 300, 80, 46, 15, 15, 0, 0.22), new(330, 120, 60, 80, -12, 18, -0.17, 0), new(260, -210, 70, 50, 40, 17, -0.12, -0.14),
        new(-60, -310, 84, 44, 8, 18, 0, -0.2), new(-560, 120, 90, 70, 0, 30, 0.14, 0), new(-620, -90, 70, 100, 30, 26, 0.12, 0.08),
    ];

    /// <summary>No block here: landing place, derrick, station, the way between them, the place at the crack.</summary>
    private static bool Free(double x, double z, double size) =>
        MathX.Hypot(x, z) > 30 + size && MathX.Hypot(x - ShaftX, z - ShaftZ) > 7.5 + size && MathX.Hypot(x + 73, z + 20) > 5 + size
        && !(x > ShaftX && x < 0 && Math.Abs(z - x / ShaftX * ShaftZ) < 6 + size) && MathX.Hypot(x + 60, z + 10) > 5 + size;

    private static bool OnRaft(double x, double z, double margin = 0)
    {
        foreach (var r in Rafts)
        {
            double w = r.Turn * (Math.PI / 180), dx = x - r.East, dz = -z - r.North;
            double u = dx * Math.Cos(w) - dz * Math.Sin(w), v = dx * Math.Sin(w) + dz * Math.Cos(w);
            if (Math.Pow(u / (r.HalfX + margin), 2) + Math.Pow(v / (r.HalfZ + margin), 2) < 1) return true;
        }
        return false;
    }

    private void BreakIce()
    {
        var random = Near.Rng;
        foreach (var r in Rafts) Raft(r, random);
        Crack(random);
        Debris(random);
    }

    private void Raft(in RaftRow r, IceRng random)
    {
        var isNear = MathX.Hypot(r.East, r.North) < 230;
        var mesh = isNear ? Near : Far;
        var y = 0.0;
        for (var i = 0; i < 6; i++)
        {
            var a = i * 1.047;
            y += Ground(r.East + Math.Cos(a) * r.HalfX, -r.North + Math.Sin(a) * r.HalfZ) / 6;
        }
        var ring = mesh.Raft(new IceRaft(r.East, -r.North, r.HalfX, r.HalfZ, r.Turn, r.Height, y)
        {
            Tilt = (r.SlopeX, r.SlopeZ), Ground = Ground, Facet = isNear ? Math.Max(1.2, r.Height * 0.27) : r.Height * 0.25,
            Ridges = r.Height > 5 ? (int)MathX.Round(Math.Min(r.HalfX, r.HalfZ) / 3.5) : 2, Deep = 3 + r.Height * 0.3,
        });

        // Fallen blocks, the large ones right at the wall
        var count = Math.Min(ring.Count * 2, isNear ? 44 : 28);
        for (var i = 0; i < count; i++)
        {
            var q = ring[(int)Math.Floor(random.Next() * ring.Count)];
            var size = r.Height * (0.05 + 0.36 * Math.Pow(random.Next(), 2.4));
            var away = size * 0.3 + r.Height * 0.9 * Math.Pow(random.Next(), 2);
            var x = q.X + q.OutX * away + (random.Next() - 0.5) * 3;
            var z = q.Z + q.OutZ * away + (random.Next() - 0.5) * 3;
            if (!Free(x, z, size)) continue;
            var look = new IceBlock { Tilt = 0.7, Fresh = 0.35 + 0.5 * random.Next(), Cuts = size > 1.2 ? 6 : 4 };
            (size < 0.7 ? Chips : mesh).Block(x, Ground(x, z), z, size, look);
        }
    }

    /// <summary>Slabs that were set on edge when the ice tore open; smaller towards the camp.</summary>
    private void Crack(IceRng random)
    {
        for (var i = 0; i < 150; i++)
        {
            var north = random.Next() < 0.5;
            var n = (north ? 11 : 13) + 78 * Math.Pow(random.Next(), 1.2);
            var side = random.Next() < 0.5 ? -1 : 1;
            var x = (north ? -50 : -51) + (n - 93) * (north ? 0.105 : 0.087) + side * (4.2 + 4.5 * random.Next() * random.Next());
            var z = north ? -n : n;
            var size = 0.25 + 1.9 * Math.Pow(random.Next(), 2.6) * Math.Min(1, n / 30);
            if (!Free(x, z, size) || OnRaft(x, z)) continue;
            var box = new DVec3(1, 0.24 + 0.2 * random.Next(), 0.6 + 0.3 * random.Next());
            var look = new IceBlock { Box = box, Tilt = 0.9, Sink = 0.3, Fresh = 0.5 + 0.5 * random.Next(), Cuts = 4 };
            (size < 0.7 ? Chips : Near).Block(x, Ground(x, z), z, size, look);
        }
    }

    /// <summary>Nests of edged blocks, half frozen in; smooth faces stay between them.</summary>
    private void Debris(IceRng random)
    {
        for (var nest = 0; nest < 46; nest++)
        {
            double a = random.Next() * 6.283, q = 34 + 150 * Math.Sqrt(random.Next());
            double cx = Math.Cos(a) * q - 28, cz = Math.Sin(a) * q;
            var count = 5 + (int)Math.Floor(12 * random.Next());
            var wide = 2 + 7 * random.Next();
            for (var i = 0; i < count; i++)
            {
                double b = random.Next() * 6.283, w = wide * Math.Sqrt(random.Next()), x = cx + Math.Cos(b) * w, z = cz + Math.Sin(b) * w;
                var size = (0.25 + 2.0 * Math.Pow(random.Next(), 3.2)) * (0.6 + 0.8 * random.Next());
                if (!Free(x, z, size) || OnRaft(x, z, 1) || !(Normal(x, z, 1.5).Y > 0.86)) continue;
                var look = new IceBlock { Sink = 0.34, Fresh = 0.15 + 0.7 * random.Next(), Cuts = size > 1 ? 6 : 4 };
                (size < 0.7 ? Chips : Near).Block(x, Ground(x, z), z, size, look);
            }
        }
    }
}
