using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>Settings of <see cref="Floaters"/>.</summary>
public sealed record FloaterOptions
{
    /// <summary>Animals, if no herd is given; spread sideways and upwards in m; smallest and largest diameter.</summary>
    public int Count { get; init; } = 7;
    public double Spread { get; init; } = 520;
    public double Height { get; init; } = 220;
    public double MinSize { get; init; } = 60;
    public double MaxSize { get; init; } = 200;
    public uint Seed { get; init; } = 4;
    /// <summary>Places and diameters of a given herd.</summary>
    public IReadOnlyList<(DVec3 Position, double Diameter)>? Herd { get; init; }
    /// <summary>Number of the small ones, and the edge of the box around the player they fall through.</summary>
    public int Sinkers { get; init; } = 700;
    public double SinkerBox { get; init; } = 420;
}

/// <summary>One floater of a herd.</summary>
public sealed class Floater
{
    /// <summary>In the axes of the herd, in m. May be moved.</summary>
    public DVec3 Position;
    /// <summary>How many beats later it breathes than the first one.</summary>
    public double Delay;
    public required double Diameter { get; init; }
    public required double Yaw { get; init; }
    public required double Seed { get; init; }
    public required int Ribs { get; init; }
    /// <summary>0 young … 1 old.</summary>
    public required double Age { get; init; }
}

/// <summary>Transforms and numbers of the animals that share a mesh, ready for a MultiMesh: three rows of a matrix, then seed, ribs, delay, age.</summary>
public sealed class FloaterRows(int capacity)
{
    public const int Stride = 16;

    public float[] Values { get; } = new float[capacity * Stride];
    public int Capacity => capacity;
    public int Count { get; internal set; }

    internal void Put(int i, in DVec3 at, in DVec3 x, in DVec3 y, in DVec3 z, Floater f)
    {
        var row = Values.AsSpan(i * Stride, Stride);
        for (var axis = 0; axis < 3; axis++)
        {
            var (a, b, c, d) = axis switch { 0 => (x.X, y.X, z.X, at.X), 1 => (x.Y, y.Y, z.Y, at.Y), _ => (x.Z, y.Z, z.Z, at.Z) };
            row[axis * 4] = (float)a;
            row[axis * 4 + 1] = (float)b;
            row[axis * 4 + 2] = (float)c;
            row[axis * 4 + 3] = (float)d;
        }
        row[12] = (float)f.Seed;
        row[13] = f.Ribs;
        row[14] = (float)f.Delay;
        row[15] = (float)f.Age;
    }
}

/// <summary>
/// Port of src/entities/creatures/jup_floater.ts without its shaders: the floaters of Jupiter, balloons of hot hydrogen, and the
/// fast small sinkers around them. The two nearest get the fine skin; films are drawn from far to near.
/// </summary>
public sealed class Floaters : ICreature
{
    private const int Tentacles = 62, Arms = 9, TentacleSegments = 40;
    /// <summary>Animals with the fine skin.</summary>
    private const int Fine = 2;

    private readonly int[] _order;
    private readonly double[] _distance;

    public Floater[] Herd { get; }

    /// <summary>Skin (first surface) and siphon (second one), fine and coarse: x = angle, y = 0 crown … 1 mouth … 1.16 lip.</summary>
    public MeshData FineSkin { get; }
    public MeshData CoarseSkin { get; }
    /// <summary>position: angle, place along the strand 0…1, side −1…1. aA: length, radius, random number, 1 = arm.</summary>
    public MeshData Strands { get; }
    public MeshData Sinker { get; }
    /// <summary>Four random numbers per sinker.</summary>
    public float[] SinkerRows { get; }
    public double SinkerBox { get; }

    public FloaterRows FineRows { get; } = new(Fine);
    public FloaterRows CoarseRows { get; }
    /// <summary>Tentacles: row i belongs to animal i.</summary>
    public FloaterRows ArmRows { get; }

    /// <summary>uTime, uBeat, uVoice and uPlayer of the shaders.</summary>
    public double Time { get; private set; }
    public double Beat { get; private set; }
    public double Voice { get; private set; } = 1;
    public DVec3 Player { get; private set; }
    /// <summary>Everything is within this distance of the middle of the herd, in m.</summary>
    public double Reach { get; private set; }
    public bool Gone { get; private set; }

    public Floaters(FloaterOptions o)
    {
        var random = new Rng(o.Seed);
        var count = o.Herd?.Count ?? o.Count;
        Herd = new Floater[count];
        for (var i = 0; i < count; i++)
        {
            var (at, d) = o.Herd?[i] ?? Settle(random, o, i);
            Herd[i] = new Floater
            {
                Position = at,
                Diameter = d,
                Yaw = random.Next() * 6.283,
                Seed = random.Next() * 10,
                Ribs = 18 + (int)Math.Floor(random.Next() * 5) * 2,
                Delay = i == 0 ? 0 : 0.05 * random.Next(),
                Age = MathX.Clamp((d - 60) / 140, 0, 1),
            };
        }
        _order = [.. Enumerable.Range(0, count)];
        _distance = new double[count];
        CoarseRows = new FloaterRows(count);
        ArmRows = new FloaterRows(count);
        FineSkin = Skin(256, 60, 18);
        CoarseSkin = Skin(128, 28, 8);
        Strands = MakeStrands(random);
        Sinker = MakeSinker();
        SinkerBox = o.SinkerBox;
        SinkerRows = new float[o.Sinkers * 4];
        for (var i = 0; i < SinkerRows.Length; i++) SinkerRows[i] = (float)random.Next();
        Update(0, new CreatureContext());
    }

    /// <summary>A place with room around it.</summary>
    private (DVec3, double) Settle(Rng random, FloaterOptions o, int i)
    {
        DVec3 p = default;
        double d = 0;
        for (var k = 0; k < 40; k++)
        {
            var t = i == 0 ? 0.8 : Math.Pow(random.Next(), 1.4);
            d = (1 - t) * o.MinSize + t * o.MaxSize;
            var a = random.Next() * 6.283;
            var q = i == 0 ? 0 : Math.Sqrt(0.08 + 0.92 * random.Next()) * o.Spread;
            p = new DVec3(Math.Cos(a) * q, (random.Next() - 0.5) * o.Height, Math.Sin(a) * q);
            var free = true;
            for (var j = 0; j < i && free; j++) free = Herd[j].Position.DistanceTo(p) > (Herd[j].Diameter + d) * 0.85;
            if (free) break;
        }
        return (p, d);
    }

    private static MeshData Skin(int around, int down, int siphon)
    {
        var b = new GeoBuilder(("position", 3));
        b.Grid(around, down + siphon, (u, _, _, j, point) =>
        {
            point[0] = u * Math.PI * 2;
            point[1] = j <= down ? j / (double)down : 1 + 0.16 * ((j - down) / (double)siphon);
            point[2] = 0;
        });
        var whole = b.Build();
        return new MeshData(whole.Attributes, whole.Indices, [around * down * 6, whole.Indices.Length]);
    }

    private static MeshData MakeStrands(Rng random)
    {
        var b = new GeoBuilder(("position", 3), ("aA", 4));
        for (var i = 0; i < Tentacles; i++)
        {
            var arm = i < Arms;
            var angle = arm ? i / 9.0 * 6.283 + (random.Next() - 0.5) * 0.4 : random.Next() * 6.283;
            var length = arm ? 1.5 + 1.1 * random.Next() : 0.5 + 2.3 * Math.Pow(random.Next(), 1.6);
            var radius = arm ? 0.052 : 0.0016 + 0.0022 * random.Next();
            var seed = random.Next();
            var first = b.Count;
            for (var j = 0; j <= TentacleSegments; j++)
            {
                for (var side = -1; side <= 1; side += 2) b.Add(angle, j / (double)TentacleSegments, side, length, radius, seed, arm ? 1 : 0);
            }
            b.Strip(first, TentacleSegments);
        }
        return b.Build();
    }

    /// <summary>A thin plate with a keel.</summary>
    private static MeshData MakeSinker()
    {
        var b = new GeoBuilder(("position", 3), ("normal", 3));
        b.Grid(8, 4, (u, v, _, _, point) =>
        {
            double a = u * 6.2832, r = Math.Sin(v * Math.PI), y = Math.Cos(v * Math.PI);
            point[0] = Math.Cos(a) * r;
            point[1] = y * 0.12 + 0.22 * r * r * Math.Cos(a) * Math.Cos(a);
            point[2] = Math.Sin(a) * r * 0.55;
            point[3] = Math.Cos(a) * r * 0.12;
            point[4] = y;
            point[5] = Math.Sin(a) * r * 0.2;
        }, flip: true);
        return b.Build();
    }

    public void Update(double dt, CreatureContext context)
    {
        Time = context.Time;
        Beat = context.BeatPhase;
        Voice = context.Mood == CreatureMood.Silent ? 0.15 : 1;
        Player = context.PlayerPos;
        SortFarToNear();
        var (first, second) = Nearest();
        int fine = 0, coarse = 0;
        double reach = 0;
        foreach (var i in _order)
        {
            var f = Herd[i];
            double t = Time, w = f.Seed, size = f.Diameter / 2;
            var at = f.Position + new DVec3(6 * Math.Sin(t * 0.031 + w), 5 * Math.Sin(t * 0.045 + w * 2), 6 * Math.Cos(t * 0.027 + w * 3));
            var turn = DQuat.FromEuler(0.05 * Math.Sin(t * 0.06 + w), f.Yaw + t * 0.004, 0.05 * Math.Cos(t * 0.05 + w * 1.7));
            DVec3 x = DVec3.UnitX.Rotate(turn) * size, y = DVec3.UnitY.Rotate(turn) * size, z = DVec3.UnitZ.Rotate(turn) * size;
            if (i == first || i == second) FineRows.Put(fine++, at, x, y, z, f);
            else CoarseRows.Put(coarse++, at, x, y, z, f);
            ArmRows.Put(i, at, x, y, z, f);
            reach = Math.Max(reach, at.Length + f.Diameter * 2.5);
        }
        FineRows.Count = fine;
        CoarseRows.Count = coarse;
        ArmRows.Count = Herd.Length;
        Reach = reach;
    }

    /// <summary>Sorting by insertion: the order hardly changes from frame to frame.</summary>
    private void SortFarToNear()
    {
        for (var i = 0; i < Herd.Length; i++) _distance[i] = Herd[i].Position.DistanceTo(Player);
        for (var i = 1; i < _order.Length; i++)
        {
            var k = _order[i];
            var j = i - 1;
            for (; j >= 0 && _distance[_order[j]] < _distance[k]; j--) _order[j + 1] = _order[j];
            _order[j + 1] = k;
        }
    }

    /// <summary>The two that look largest, if they are within seven times their size.</summary>
    private (int, int) Nearest()
    {
        int first = -1, second = -1;
        for (var i = 0; i < Herd.Length; i++)
        {
            var q = Apparent(i);
            if (q > 7) continue;
            if (first < 0 || q < Apparent(first))
            {
                second = first;
                first = i;
            }
            else if (second < 0 || q < Apparent(second))
            {
                second = i;
            }
        }
        return (first, second);
    }

    private double Apparent(int i) => _distance[i] / Herd[i].Diameter;

    public void Dispose() => Gone = true;
}
