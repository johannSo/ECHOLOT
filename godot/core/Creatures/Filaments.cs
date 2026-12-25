using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>Settings of <see cref="Filaments"/>.</summary>
public sealed record FilamentOptions
{
    /// <summary>Single threads in the box that travels with the player.</summary>
    public int Count { get; init; } = 900;
    public uint Seed { get; init; } = 17;
    /// <summary>Edge of the box in m; it wraps around.</summary>
    public double Box { get; init; } = 18;
    /// <summary>Tangles: threads that caught each other.</summary>
    public int Tangles { get; init; } = 10;
    /// <summary>Wind in m/s in the axes of the object, against the player.</summary>
    public DVec3 Wind { get; init; } = new(0.55, 0.05, 0.2);
    /// <summary>Fine droplets that drift along.</summary>
    public int Droplets { get; init; } = 900;
}

/// <summary>
/// Port of src/entities/creatures/venus_filament.ts without its shaders: the floating threads of Venus, hollow, filled with
/// hydrogen, drifting in the haze. An endless swarm around the player, two calls to draw.
/// </summary>
public sealed class Filaments : ICreature
{
    /// <summary>Points along a thread.</summary>
    public const int Segments = 44;
    /// <summary>Threads of a tangle.</summary>
    private const int PerTangle = 26;

    /// <summary>The ribbon all threads share: x = side −1…1, y = place along the thread 0…1.</summary>
    public MeshData Ribbon { get; }
    /// <summary>One row of four numbers per thread. A: place in the box, random number. B: direction, length. C: radius, curl, width of the tangle, random number.</summary>
    public float[] A { get; }
    public float[] B { get; }
    public float[] C { get; }
    public int Threads { get; }
    /// <summary>Random places 0…1 of the droplets, three numbers each.</summary>
    public float[] DropletPlaces { get; }

    public double Box { get; }
    public DVec3 Wind { get; }
    /// <summary>uTime, uP and uDrift of the shaders.</summary>
    public double Time { get; private set; }
    public DVec3 Player { get; private set; }
    public DVec3 Drift { get; private set; }
    /// <summary>uAmount: share of the threads that are there, 0…1; each fades on its own.</summary>
    public double Amount { get; set; } = 1;
    /// <summary>uNear: radius around the eye that stays free (cabin).</summary>
    public double Near { get; set; } = 0.35;
    public bool DropletsVisible { get; set; } = true;
    public bool Gone { get; private set; }

    public Filaments(FilamentOptions o)
    {
        Box = o.Box;
        Wind = o.Wind;
        Threads = o.Count + o.Tangles * PerTangle;
        A = new float[Threads * 4];
        B = new float[Threads * 4];
        C = new float[Threads * 4];
        var random = new Rng(o.Seed);
        var next = 0;
        for (var k = 0; k < o.Count; k++)
        {
            var length = 0.06 + 2.9 * Math.Pow(random.Next(), 2.6);
            var at = Anywhere(random);
            var radius = (0.0020 + 0.0060 * Math.Min(1, length / 2.2)) * (0.7 + 0.6 * random.Next());
            var curl = 0.25 + 0.75 * random.Next();
            Put(random, next++, at, length, radius, curl, random.Next(), 0);
        }
        for (var t = 0; t < o.Tangles; t++)
        {
            var at = Anywhere(random);
            double seed = random.Next(), width = 0.16 + 0.30 * random.Next();
            for (var k = 0; k < PerTangle; k++)
            {
                double length = 0.5 + 2.2 * random.Next(), radius = 0.0022 + 0.0035 * random.Next(), curl = 1.8 + 2.6 * random.Next();
                Put(random, next++, at, length, radius, curl, seed, width);
            }
        }
        DropletPlaces = new float[o.Droplets * 3];
        for (var i = 0; i < DropletPlaces.Length; i++) DropletPlaces[i] = (float)random.Next();
        Ribbon = MakeRibbon();
    }

    private DVec3 Anywhere(Rng random)
    {
        double x = random.Next() * Box, y = random.Next() * Box, z = random.Next() * Box;
        return new DVec3(x, y, z);
    }

    private void Put(Rng random, int i, in DVec3 at, double length, double radius, double curl, double seed, double width)
    {
        double turn = random.Next() * 6.283, z = (random.Next() * 2 - 1) * 0.55, q = Math.Sqrt(1 - z * z);
        Row(A, i, at.X, at.Y, at.Z, seed);
        Row(B, i, q * Math.Cos(turn), z, q * Math.Sin(turn), length);
        Row(C, i, radius, curl, width, random.Next());
    }

    private static void Row(float[] to, int i, double x, double y, double z, double w)
    {
        to[i * 4] = (float)x;
        to[i * 4 + 1] = (float)y;
        to[i * 4 + 2] = (float)z;
        to[i * 4 + 3] = (float)w;
    }

    private static MeshData MakeRibbon()
    {
        var b = new GeoBuilder(("position", 3));
        for (var s = 0; s <= Segments; s++)
        {
            b.Add(-1, s / (double)Segments, 0);
            b.Add(1, s / (double)Segments, 0);
        }
        b.Strip(0, Segments);
        return b.Build();
    }

    public void Update(double dt, CreatureContext context)
    {
        Time = context.Time;
        Player = context.PlayerPos;
        Drift = Drift.AddScaled(Wind, dt);
    }

    public void Dispose() => Gone = true;
}
