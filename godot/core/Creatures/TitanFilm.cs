using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>One component of a swell: height += Amp · sin(dot(Dir, xz) · 2π / Length − time · Speed · 2π / Length).</summary>
public readonly record struct Swell(double DirX, double DirZ, double Length, double Amp, double Speed);

/// <summary>Settings of <see cref="TitanFilm"/>.</summary>
public sealed record TitanFilmOptions
{
    public int Count { get; init; } = 12;
    public uint Seed { get; init; } = 6;
    /// <summary>They stay about this close to the middle, in m.</summary>
    public double Radius { get; init; } = 26;
    public double MinSize { get; init; } = 1.8;
    public double MaxSize { get; init; } = 8;
    /// <summary>Three components of the sea they ride on; the liquid is at y = 0.</summary>
    public required Swell[] Swell { get; init; }
    /// <summary>Drift in m/s towards x and z.</summary>
    public (double X, double Z) Drift { get; init; } = (0.035, 0.012);
}

public sealed class Raft
{
    public double X, Z, Heading;
    public required double Size { get; init; }
    public required double Spin { get; init; }
    public required double Seed { get; init; }
}

/// <summary>
/// Port of src/entities/creatures/tit_film.ts without its shaders: the film drifters of Titan, rafts of stacked membranes on
/// liquid methane. One call to draw.
/// </summary>
public sealed class TitanFilm : ICreature
{
    private const int Rows = 40, Sides = 132;

    private readonly (double X, double Z) _drift;
    private readonly double _radius;

    public Raft[] Rafts { get; }
    /// <summary>One raft: position.x = way from the middle 0…1, closer towards the curled rim, position.y = angle.</summary>
    public MeshData Sheet { get; }
    /// <summary>Per raft x, z, size and heading (new after every Update), and random number, strength of the sail, curl, 0.</summary>
    public float[] A { get; }
    public float[] B { get; }
    /// <summary>uSwell; the height may change while they drift, for example with the beat.</summary>
    public Swell[] Swell { get; }
    /// <summary>uTime.</summary>
    public double Time { get; private set; }
    /// <summary>Radius of a ball around all rafts.</summary>
    public double Reach { get; private set; } = 1;
    public bool Gone { get; private set; }

    public TitanFilm(TitanFilmOptions o)
    {
        _drift = o.Drift;
        _radius = o.Radius;
        Swell = [.. o.Swell];
        var random = new Rng(o.Seed);
        Rafts = new Raft[o.Count];
        for (var i = 0; i < o.Count; i++)
        {
            var size = MathX.Lerp(o.MinSize, o.MaxSize, i == 0 ? 0.8 : Math.Pow(random.Next(), 1.7));
            double x = 0, z = 0;
            for (var k = 0; k < 60; k++)
            {
                double angle = random.Next() * 6.283, q = Math.Sqrt(random.Next()) * _radius * (0.35 + 0.65 * (k / 60.0) + 0.2);
                x = Math.Cos(angle) * q;
                z = Math.Sin(angle) * q;
                if (Free(i, x, z, size)) break;
            }
            var heading = random.Next() * 6.283;
            var spin = (random.Next() - 0.5) * 0.008;
            Rafts[i] = new Raft { X = x, Z = z, Size = size, Heading = heading, Spin = spin, Seed = random.Next() * 6.283 };
        }
        A = new float[o.Count * 4];
        B = new float[o.Count * 4];
        for (var i = 0; i < o.Count; i++)
        {
            B[i * 4] = (float)Rafts[i].Seed;
            B[i * 4 + 1] = (float)(0.55 + 0.45 * random.Next());
            B[i * 4 + 2] = (float)(0.7 + 0.8 * random.Next());
        }
        Fill();

        var sheet = new GeoBuilder(("position", 3), ("normal", 3));
        sheet.Grid(Sides, Rows, (u, v, _, _, to) => (to[0], to[1], to[2], to[3], to[4], to[5]) = (1 - Math.Pow(1 - v, 1.7), u * Math.PI * 2, 0, 0, 1, 0));
        Sheet = sheet.Build();
    }

    private bool Free(int before, double x, double z, double size)
    {
        for (var i = 0; i < before; i++) if (!(MathX.Hypot(Rafts[i].X - x, Rafts[i].Z - z) > (Rafts[i].Size + size) * 0.62)) return false;
        return true;
    }

    private void Fill()
    {
        for (var i = 0; i < Rafts.Length; i++)
        {
            var r = Rafts[i];
            (A[i * 4], A[i * 4 + 1], A[i * 4 + 2], A[i * 4 + 3]) = ((float)r.X, (float)r.Z, (float)r.Size, (float)r.Heading);
        }
    }

    public void Update(double dt, CreatureContext context)
    {
        Time = context.Time;
        Reach = 1;
        foreach (var r in Rafts)
        {
            r.X += _drift.X * dt;
            r.Z += _drift.Z * dt;
            r.Heading += r.Spin * dt;
            double d = MathX.Hypot(r.X, r.Z), most = _radius * 1.3;
            // Out at one side, in again at the other
            if (d > most)
            {
                r.X *= -0.98 * (most / d);
                r.Z *= -0.98 * (most / d);
            }
            Reach = Math.Max(Reach, d + r.Size);
        }
        Fill();
    }

    public void Dispose() => Gone = true;
}
