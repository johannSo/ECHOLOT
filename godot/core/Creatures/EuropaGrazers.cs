using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>
/// Port of the flock in src/entities/creatures/eur_grazer.ts: ice grazers that hang under the ceiling and walk on it. The
/// object's y = 0 is the ice, the animals hang at y &lt; 0. The two nearest get the fine mesh.
/// </summary>
public sealed class EuropaGrazers
{
    /// <summary>Numbers per animal in the lists for the picture: a matrix in columns (16) and gait, seed, activity, curl.</summary>
    public const int Stride = 20;
    private const int Fine = 2;
    private const double FineWithin = 4;

    public sealed class Grazer
    {
        public double X, Z, Heading, TargetX, TargetZ, Size, Seed, Gait, Act = 1, Curl, Rest;
        /// <summary>To the player, for the order in which they are drawn.</summary>
        internal double Distance;
    }

    /// <summary>What a mesh is drawn with: Count animals with <see cref="Stride"/> numbers each.</summary>
    public sealed class Shown(int most)
    {
        public readonly float[] Values = new float[most * Stride];
        public int Count { get; internal set; }
    }

    private readonly Rng _random;
    private readonly double _radius;
    private readonly Func<double, double, double> _ceiling;
    private readonly Grazer[] _order;

    public Grazer[] Flock { get; }
    /// <summary>Skins (transparent, back to front) and guts, fine and coarse.</summary>
    public Shown Near { get; } = new(Fine);
    public Shown NearGuts { get; } = new(Fine);
    public Shown Far { get; }
    public Shown FarGuts { get; }
    /// <summary>uTime and uBeat of the materials; radius around the middle that contains all of them.</summary>
    public double Time { get; private set; }
    public double Beat { get; private set; }
    public double Reach { get; private set; } = 1;

    /// <param name="ceiling">Height of the ice in the axes of the object.</param>
    public EuropaGrazers(int count, uint seed, double radius, double smallest, double largest, Func<double, double, double> ceiling)
    {
        (_radius, _ceiling, _random) = (radius, ceiling, new Rng(seed));
        Far = new Shown(count);
        FarGuts = new Shown(count);
        Flock = new Grazer[count];
        for (var i = 0; i < count; i++)
        {
            double x = 0, z = 0;
            for (var k = 0; k < 30; k++)
            {
                (x, z) = Somewhere();
                var free = true;
                for (var o = 0; o < i && free; o++) free = MathX.Hypot(Flock[o].X - x, Flock[o].Z - z) > 1;
                if (free) break;
            }
            Flock[i] = new Grazer
            {
                X = x, Z = z, TargetX = x, TargetZ = z,
                Heading = 0.6 + (_random.Next() - 0.5) * 1.4, Size = MathX.Lerp(smallest, largest, _random.Next()), Seed = _random.Next(), Gait = _random.Next(),
            };
        }
        _order = [.. Flock];
    }

    private (double X, double Z) Somewhere()
    {
        var a = _random.Next() * 6.283;
        var q = Math.Sqrt(_random.Next()) * _radius;
        return (Math.Cos(a) * q, Math.Sin(a) * q);
    }

    public void Update(double dt, CreatureContext context)
    {
        (Time, Beat) = (context.Time, context.BeatPhase);
        // They pause for the beat.
        var hush = 1 - 0.85 * context.Pulse;
        foreach (var g in Flock) Walk(g, dt, hush);
        Arrange(context.PlayerPos);
    }

    private void Walk(Grazer g, double dt, double hush)
    {
        if (g.Rest > 0) g.Rest -= dt;
        else if (MathX.Hypot(g.TargetX - g.X, g.TargetZ - g.Z) < 0.35)
        {
            if (_random.Next() < 0.35) g.Rest = 3 + 8 * _random.Next();
            (g.TargetX, g.TargetZ) = Somewhere();
        }
        double dx = g.TargetX - g.X, dz = g.TargetZ - g.Z;
        var l = MathX.Hypot(dx, dz);
        if (l == 0) l = 1;
        dx /= l;
        dz /= l;
        foreach (var o in Flock)
        {
            if (o == g) continue;
            double ex = g.X - o.X, ez = g.Z - o.Z, d = MathX.Hypot(ex, ez), room = (g.Size + o.Size) * 0.62;
            if (d >= room || d <= 1e-3) continue;
            dx += ex / d * (room - d) * 5;
            dz += ez / d * (room - d) * 5;
        }
        var off = Math.Atan2(dx, dz) - g.Heading;
        off = Math.Atan2(Math.Sin(off), Math.Cos(off));
        g.Act += ((g.Rest > 0 ? 0.12 : 1) - g.Act) * Math.Min(1, dt * 0.8);
        var turn = MathX.Clamp(off, -1, 1) * 0.10 * g.Act;
        g.Heading += turn * dt;
        g.Curl += (turn * 6 - g.Curl) * Math.Min(1, dt * 0.4);
        var speed = 0.034 * g.Size * g.Act * hush * (1.1 - 0.5 * Math.Min(1, Math.Abs(off)));
        g.X += Math.Sin(g.Heading) * speed * dt;
        g.Z += Math.Cos(g.Heading) * speed * dt;
        // Feet stay where they are during the stance.
        g.Gait += speed * dt / (0.121 * g.Size);
    }

    /// <summary>Nearest first, then into the lists of the meshes.</summary>
    private void Arrange(in DVec3 player)
    {
        foreach (var g in Flock) g.Distance = MathX.Hypot(g.X - player.X, g.Z - player.Z, _ceiling(g.X, g.Z) - 0.2 - player.Y);
        // As stable as the sorting of the browser: animals at the same distance keep the order of the flock.
        Flock.CopyTo(_order, 0);
        for (var i = 1; i < _order.Length; i++)
        {
            var g = _order[i];
            var k = i;
            for (; k > 0 && _order[k - 1].Distance > g.Distance; k--) _order[k] = _order[k - 1];
            _order[k] = g;
        }
        var near = 0;
        while (near < Math.Min(Fine, _order.Length) && _order[near].Distance < FineWithin) near++;
        Reach = 1;
        for (var i = 0; i < _order.Length; i++)
        {
            var g = _order[i];
            if (i < near)
            {
                Put(Near, near - 1 - i, g);
                Put(NearGuts, i, g);
            }
            else
            {
                Put(Far, _order.Length - 1 - i, g);
                Put(FarGuts, i - near, g);
            }
        }
        Near.Count = NearGuts.Count = near;
        Far.Count = FarGuts.Count = _order.Length - near;
    }

    private void Put(Shown to, int at, Grazer g)
    {
        const double e = 0.18;
        var height = _ceiling(g.X, g.Z);
        var y = new DVec3(-(_ceiling(g.X + e, g.Z) - _ceiling(g.X - e, g.Z)) / (2 * e), 1, -(_ceiling(g.X, g.Z + e) - _ceiling(g.X, g.Z - e)) / (2 * e)).Normalized();
        var z = new DVec3(Math.Sin(g.Heading), 0, Math.Cos(g.Heading));
        var x = y.Cross(z).Normalized();
        z = x.Cross(y);
        var v = to.Values.AsSpan(at * Stride, Stride);
        Column(v, x * g.Size, 0);
        Column(v[4..], y * g.Size, 0);
        Column(v[8..], z * g.Size, 0);
        Column(v[12..], new DVec3(g.X, height, g.Z), 1);
        (v[16], v[17], v[18], v[19]) = ((float)(g.Gait % 64), (float)g.Seed, (float)(0.25 + 0.75 * g.Act), (float)g.Curl);
        Reach = Math.Max(Reach, MathX.Hypot(g.X, height, g.Z) + 1);
    }

    private static void Column(Span<float> to, in DVec3 v, float w) => (to[0], to[1], to[2], to[3]) = ((float)v.X, (float)v.Y, (float)v.Z, w);
}
