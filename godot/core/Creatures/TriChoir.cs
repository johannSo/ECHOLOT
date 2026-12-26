using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>Settings of <see cref="TriChoir"/>.</summary>
public sealed record TriChoirOptions
{
    /// <summary>Rosettes: x, z, size, depth below the ice in m, brightness 0…1.</summary>
    public required double[][] Spots { get; init; }
    /// <summary>Radius of the field they fill, in m; beyond it goes on as a glow in the shader of the ice up to Horizon.</summary>
    public double Radius { get; init; } = 110;
    public double Horizon { get; init; } = 1600;
    public uint Seed { get; init; } = 77;
    /// <summary>Of the wave of light, in m/s.</summary>
    public double WaveSpeed { get; init; } = 45;
    public double Intensity { get; init; } = 1;
    /// <summary>uSurface: they are drawn projected onto this height, so that the ice above does not hide them.</summary>
    public double Surface { get; init; } = 0.012;
}

/// <summary>A rosette of the choir.</summary>
public sealed record Rosette(DVec3 Pos, double Size, double Turn, int Variant, double Brightness)
{
    internal double Distance;
}

/// <summary>
/// Port of src/entities/creatures/tri_choir.ts without its shaders: the choir of light of Triton, fields of glowing rosettes
/// under clear ice and a wave of light that runs from the player to the horizon. The window of ice and the even scatter of
/// the browser version are not used by the game and left out.
/// </summary>
public sealed class TriChoir : ICreature
{
    /// <summary>Kinds of rosettes, and how many are drawn at most as true threads.</summary>
    public const int Variants = 4, NearMost = 48;
    /// <summary>Between these distances threads turn into pictures, in m.</summary>
    public const double FadeFrom = 6, FadeTo = 9;
    public const int Voices = 5;

    private readonly Rosette[] _close;

    public TriChoirOptions Options { get; }
    /// <summary>Threads of the four kinds.</summary>
    public ChoirThread[][] Threads { get; }
    public Rosette[] Rosettes { get; }
    /// <summary>The nearest ones, closest first; only the first CloseCount count.</summary>
    public ReadOnlySpan<Rosette> Close => _close.AsSpan(0, CloseCount);
    public int CloseCount { get; private set; }

    // The uniforms of the browser version, without their u
    public double Time { get; private set; }
    public double Beat { get; private set; }
    public double Glow { get; private set; } = 0.5;
    public double Answer { get; private set; }
    /// <summary>uP; uOrigin are its x and z.</summary>
    public DVec3 Player { get; private set; }
    public DVec3 LampPos { get; private set; }
    public DVec3 LampDir { get; private set; } = -DVec3.UnitY;
    public bool LampOn { get; private set; }
    /// <summary>uInt, uBody, uLampK: light of the choir, tissue without light, reflection of the lamp.</summary>
    public double Light { get; private set; }
    public double Body { get; private set; } = 1;
    public double Lamp { get; private set; } = 1;
    /// <summary>uFront: a single front of light, its radius and width in m, its strength.</summary>
    public DVec3 Front { get; private set; } = new(-1e4, 10, 0);
    /// <summary>uFrostT, and uClear: no frost in this circle (x, z, radius).</summary>
    public double FrostFrom { get; init; } = 0.56;
    public DVec3 Clear { get; init; }
    public bool Gone { get; private set; }

    public TriChoir(TriChoirOptions o)
    {
        Options = o;
        Light = o.Intensity;
        var random = new Rng(o.Seed);
        Threads = new ChoirThread[Variants][];
        for (var i = 0; i < Variants; i++) Threads[i] = ChoirThread.Grow(o.Seed * 13 + (uint)i);
        Rosettes = new Rosette[o.Spots.Length];
        for (var i = 0; i < Rosettes.Length; i++)
        {
            var s = o.Spots[i];
            var turn = random.Next() * 6.283;
            var variant = (int)Math.Floor(random.Next() * Variants);
            Rosettes[i] = new Rosette(new DVec3(s[0], -s[3], s[1]), s[2], turn, variant, Math.Min(0.999, Math.Max(0, s[4])));
        }
        _close = new Rosette[Math.Min(NearMost, Rosettes.Length)];
    }

    public void SetLight(double light, double body, double lamp) => (Light, Body, Lamp) = (light, body, lamp);

    /// <summary>Front of light at a distance from the listener; strength 0 = off.</summary>
    public void SetFront(double radius, double width, double strength) => Front = new DVec3(radius, width, strength);

    public void Update(double dt, CreatureContext context)
    {
        Time = context.Time;
        Beat = context.BeatPhase;
        Player = context.PlayerPos;
        LampPos = context.LampPos;
        LampDir = context.LampDir;
        LampOn = context.LampOn;
        var glow = context.Mood switch { CreatureMood.Silent => 0.035, CreatureMood.Answer => 1.5, _ => 0.8 };
        var share = 1 - Math.Exp(-dt * 0.7);
        Glow += (glow - Glow) * share;
        Answer += ((context.Mood == CreatureMood.Answer ? 1 : 0) - Answer) * share;

        CloseCount = 0;
        foreach (var r in Rosettes)
        {
            r.Distance = MathX.Hypot(r.Pos.X - Player.X, r.Pos.Z - Player.Z);
            if (r.Distance >= FadeTo) continue;
            if (CloseCount == _close.Length && r.Distance >= _close[^1].Distance) continue;
            var k = CloseCount < _close.Length ? CloseCount++ : CloseCount - 1;
            for (; k > 0 && _close[k - 1].Distance > r.Distance; k--) _close[k] = _close[k - 1];
            _close[k] = r;
        }
    }

    public void Dispose() => Gone = true;
}

/// <summary>One thread of a rosette, for a rosette of size 1.</summary>
/// <param name="Points">From the middle outwards.</param>
/// <param name="Radius">At its beginning.</param>
/// <param name="From">Length of the way from the middle to its beginning.</param>
public sealed record ChoirThread(DVec3[] Points, double Radius, double From)
{
    /// <summary>A new kind of rosette.</summary>
    public static ChoirThread[] Grow(uint seed)
    {
        var random = new Rng(seed);
        var threads = new List<ChoirThread>();
        var count = 44 + (int)Math.Floor(random.Next() * 18);
        for (var i = 0; i < count; i++)
        {
            var angle = (i + (random.Next() - 0.5) * 0.9) / count * 6.2832;
            var length = 0.24 + 0.24 * Math.Pow(random.Next(), 0.7);
            Branch(random, threads, default, angle, length, 0.0030 * (0.7 + 0.6 * random.Next()), 0, 0);
        }
        return [.. threads];
    }

    /// <summary>A branch joins the list after all that grow from it, as in the browser version: the order decides what is drawn on top.</summary>
    private static void Branch(Rng random, List<ChoirThread> threads, DVec3 at, double angle, double length, double radius, double from, int depth)
    {
        var count = depth > 0 ? 5 : 9;
        var points = new DVec3[count + 1];
        points[0] = at;
        var bend = (random.Next() - 0.5) * 1.2;
        double step = length / count, up = (random.Next() - 0.4) * 0.16;
        Span<int> forks = stackalloc int[3];
        forks.Fill(-1);
        if (depth == 1) forks[0] = 2 + (int)Math.Floor(random.Next() * 2);
        if (depth == 0) (forks[0], forks[1], forks[2]) = (3, 5 + (int)Math.Floor(random.Next() * 2), 7);
        for (var i = 1; i <= count; i++)
        {
            bend += (random.Next() - 0.5) * 1.6;
            angle += bend * step * 1.5;
            at += new DVec3(Math.Cos(angle) * step, step * (up * (1 - 1.6 * i / count) + (random.Next() - 0.5) * 0.05), Math.Sin(angle) * step);
            points[i] = at;
            if (!forks.Contains(i) || !(random.Next() < 0.8)) continue;
            var side = random.Next() < 0.5 ? -1 : 1;
            var turned = angle + side * (0.28 + 0.4 * random.Next());
            Branch(random, threads, at, turned, length * (0.30 + 0.26 * random.Next()), radius * 0.6, from + length * i / count, depth + 1);
        }
        threads.Add(new ChoirThread(points, radius, from));
    }

    /// <summary>
    /// aT.z: way from the middle, 0…1, at a point of the thread.
    /// </summary>
    public double Along(double share) => Math.Min(1, (From + share * 0.3) / 0.62);

    /// <summary>
    /// Threads as ribbons that the shader turns towards the camera: position; "along" = direction and unused; "side" = side
    /// −1 or 1, radius, way from the middle 0…1, way along the thread 0…1.
    /// </summary>
    public static MeshData Ribbons(ChoirThread[] threads)
    {
        var mesh = new GeoBuilder(("position", 3), ("along", 4), ("side", 4));
        foreach (var t in threads)
        {
            var first = mesh.Count;
            var last = t.Points.Length - 1;
            for (var i = 0; i <= last; i++)
            {
                var direction = t.Points[Math.Min(last, i + 1)] - t.Points[Math.Max(0, i - 1)];
                var p = t.Points[i];
                var share = i / (double)last;
                for (var side = -1; side <= 1; side += 2)
                    mesh.Add(p.X, p.Y, p.Z, direction.X, direction.Y, direction.Z, 0, side, t.Radius * (1 - 0.65 * share), t.Along(share), share);
            }
            mesh.Strip(first, last);
        }
        return mesh.Build();
    }
}
