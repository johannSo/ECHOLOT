using Echolot.Core.Crew;
using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>One piece of ice as the picture sees it (Chunk in src/render/icechunks.ts). Everything relative to the ship, in reference axes.</summary>
public class IceChunk
{
    public bool Live;
    /// <summary>A block instead of a chunk.</summary>
    public bool Big;
    /// <summary>Middle relative to the ship.</summary>
    public DVec3 Offset;
    public DVec3 Vel;
    /// <summary>Radius in m.</summary>
    public double R = 1;
    public DQuat Quat = DQuat.Identity;
    /// <summary>Number from which the shader rolls the shape.</summary>
    public double Seed;
    /// <summary>Cracks, 0…1.</summary>
    public double Crack;
    /// <summary>The beam is on it, 0…1.</summary>
    public double Glow;
}

/// <summary>A splinter; alive while T is above 0. Drawn with the size Size · min(1, 3 T).</summary>
public struct IceShard
{
    /// <summary>Seconds left.</summary>
    public double T;
    public DVec3 Pos, Vel;
    public DQuat Quat;
    /// <summary>Axis times rad/s.</summary>
    public DVec3 Spin;
    public double Size, Seed;
}

/// <summary>Visible beam of a friend, relative to the ship, in reference axes.</summary>
public struct IceFriendRay
{
    public DVec3 From, To;
    /// <summary>0…1; not to be drawn at 0.02 and below.</summary>
    public double Strength;
    /// <summary>Brightness (uK).</summary>
    public readonly double Light => 0.8 * Strength;
}

/// <summary>
/// Port of the parts of src/render/icechunks.ts that are not shaders: splinters, mist and sparkle of bursting ice, and the
/// two ends of the visible beam. Everything is relative to the ship, in reference axes.
/// </summary>
/// <remarks>
/// It belongs to the simulation because it draws from the random numbers of the game. What a picture reads: the pieces
/// themselves (<see cref="IceFight.Pieces"/>), <see cref="Shards"/>, the three buffers of the particles (upload them when
/// <see cref="ParticleVersion"/> changes; the vertex shader computes the places from <see cref="Time"/>), and the beam.
/// </remarks>
public sealed class IceDebris(GameCore g)
{
    /// <summary>Most splinters and particles at the same time.</summary>
    public const int ShardCount = 84, ParticleCount = 700;
    /// <summary>
    /// Largest splinter and largest cloud of mist in m: they do not grow with the piece, otherwise a hit fills the window (at
    /// the hull only a third of this).
    /// </summary>
    private const double Shard = 1.5, Mist = 6;
    /// <summary>The hull as an ellipsoid (half width, height, length): splinters slide off it.</summary>
    public static readonly DVec3 Hull = new(4.6, 3.1, 8.6);

    /// <summary>Kinds of particles.</summary>
    private const int Fog = 0, Sparkle = 1, Glint = 2;

    private int _next;
    private double _until, _tick;

    /// <summary>Seconds since the beginning (uT).</summary>
    public double Time { get; private set; }
    /// <summary>Something is still to be seen.</summary>
    public bool Busy => Time < _until;

    public IceShard[] Shards { get; } = NewShards();

    /// <summary>Per particle: start (x, y, z) and time of birth (iP).</summary>
    public float[] ParticleStart { get; } = NewStarts();
    /// <summary>Per particle: velocity and length of life (iV).</summary>
    public float[] ParticleMotion { get; } = new float[ParticleCount * 4];
    /// <summary>Per particle: size at birth and at the end, strength, kind: 0 mist, 1 sparkle, 2 flash of sunlight (iC).</summary>
    public float[] ParticleLook { get; } = new float[ParticleCount * 4];
    public int ParticleVersion { get; private set; }

    /// <summary>Strength of the visible beam, 0…1; not to be drawn at 0.02 and below.</summary>
    public double Ray { get; private set; }
    /// <summary>Brightness of the beam with its flicker (uK).</summary>
    public double RayLight => Ray * (0.9 + 0.1 * Math.Sin(Time * 61));
    /// <summary>Beams of the others in a crew; they fade in and out like the own one.</summary>
    public IceFriendRay[] Others { get; } = new IceFriendRay[CrewTables.Max];
    /// <summary>Ends of the beam: at the bow or at the own sensor head, and at the piece.</summary>
    public DVec3 RayFrom { get; private set; }
    public DVec3 RayTo { get; private set; }

    private static IceShard[] NewShards()
    {
        var shards = new IceShard[ShardCount];
        for (var i = 0; i < shards.Length; i++) shards[i] = new IceShard { Quat = DQuat.Identity, Size = 1 };
        return shards;
    }

    private static float[] NewStarts()
    {
        var starts = new float[ParticleCount * 4];
        Array.Fill(starts, -99);
        return starts;
    }

    private double Roll() => g.Rng.Next();

    /// <summary>Random direction.</summary>
    private DVec3 Ball()
    {
        var z = 2 * Roll() - 1;
        var a = Roll() * 6.28318;
        var r = Math.Sqrt(1 - z * z);
        return new DVec3(r * Math.Cos(a), z, r * Math.Sin(a));
    }

    private void Puff(in DVec3 p, in DVec3 v, double life, double size, double end, double strength, int kind)
    {
        var i = _next++ % ParticleCount * 4;
        Set(ParticleStart, i, p, Time);
        Set(ParticleMotion, i, v, life);
        ParticleLook[i] = (float)size;
        ParticleLook[i + 1] = (float)end;
        ParticleLook[i + 2] = (float)strength;
        ParticleLook[i + 3] = kind;
        ParticleVersion++;
        _until = Math.Max(_until, Time + life);
    }

    private static void Set(float[] target, int i, in DVec3 v, double w)
    {
        target[i] = (float)v.X;
        target[i + 1] = (float)v.Y;
        target[i + 2] = (float)v.Z;
        target[i + 3] = (float)w;
    }

    /// <summary>A piece bursts.</summary>
    /// <param name="c">The piece.</param>
    /// <param name="hull">At the hull: splinters bounce back and slide off.</param>
    public void Burst(IceChunk c, bool hull)
    {
        var big = c.Big;
        var keep = hull ? -0.1 : 0.82;
        for (var i = 0; i < (big ? 26 : 13); i++) Splinter(c, hull, keep);
        for (var i = 0; i < (hull ? 7 : big ? 16 : 9); i++)
        {
            var way = Ball();
            var v = (c.Vel * keep).AddScaled(way, 3 + 9 * Roll());
            var p = c.Offset.AddScaled(way, c.R * 0.5);
            var life = 0.9 + 1.4 * Roll();
            var size = Math.Min(c.R * 0.7, Mist * 0.4);
            var wide = c.R * (2.4 + 2.4 * Roll());
            var end = Math.Min(wide, Mist * (0.7 + 0.3 * Roll()));
            Puff(p, v, life, size, end, hull ? 0.24 : big ? 0.3 : 0.24, Fog);
        }
        for (var i = 0; i < (big ? 60 : 30); i++)
        {
            var way = Ball();
            var v = (c.Vel * keep).AddScaled(way, 4 + 16 * Roll());
            var p = c.Offset.AddScaled(way, c.R * 0.7 * Roll());
            var life = 0.8 + 1.9 * Roll();
            Puff(p, v, life, 0.06, 0.03, 5 + 9 * Roll(), Sparkle);
        }
    }

    private void Splinter(IceChunk c, bool hull, double keep)
    {
        var oldest = 0;
        for (var i = 1; i < Shards.Length; i++) if (Shards[i].T < Shards[oldest].T) oldest = i;
        ref var s = ref Shards[oldest];
        s.T = 1.6 + Roll() * 1.5;
        var way = Ball();
        s.Pos = c.Offset.AddScaled(way, c.R * 0.6);
        var along = keep * (0.9 + 0.2 * Roll());
        s.Vel = (c.Vel * along).AddScaled(way, (hull ? 9 : 6) * (0.5 + Roll()) * (c.Big ? 1.25 : 1));
        s.Size = Math.Min(hull ? Shard / 3 : Shard, c.R * (0.09 + 0.25 * Math.Pow(Roll(), 2.2)));
        s.Seed = Roll() * 60;
        var axis = Ball();
        s.Spin = axis * (2 + 5 * Roll());
        s.Quat = new DQuat(way.X, way.Y, way.Z, Roll()).Normalized();
        _until = Math.Max(_until, Time + s.T);
    }

    /// <summary>
    /// A large face of a tumbling piece reflects the sun: at least three pixels, so that the ice is seen from far away.
    /// </summary>
    private void Reflect(IceChunk c)
    {
        var d = c.Offset.Length;
        var half = (c.Offset / -d + g.Light.SunDir).Normalized().Rotate(c.Quat.Inverse());
        var k = Math.Max(Math.Abs(half.X), Math.Max(Math.Abs(half.Y), Math.Abs(half.Z)));
        if (k > 0.9) Puff(c.Offset, c.Vel, 0.4, d * 0.005, d * 0.005, 14 * MathX.Smoothstep(0.9, 0.985, k), Glint);
    }

    public void Update(double dt, IReadOnlyList<IceChunk> pieces)
    {
        if (dt <= 0) return;
        Time += dt;
        _tick -= dt;
        if (_tick <= 0)
        {
            _tick = 0.13;
            for (var i = 0; i < pieces.Count; i++) if (pieces[i].Live) Trail(pieces[i]);
        }
        var toShip = g.Ship.Quat.Inverse();
        for (var i = 0; i < Shards.Length; i++) if (Shards[i].T > 0) Fly(ref Shards[i], dt, toShip);
    }

    /// <summary>Hoarfrost comes off, falls back a little and catches the sunlight; under the beam it sparkles.</summary>
    private void Trail(IceChunk c)
    {
        var way = Ball();
        var v = (c.Vel * (0.55 + 0.37 * Roll())).AddScaled(way, 1.2);
        Puff(c.Offset.AddScaled(way, c.R * 0.7), v, 2.6, Math.Min(c.R * 0.6, Mist * 0.5), Math.Min(c.R * 1.7, Mist), 0.2 + 0.3 * c.Glow, Fog);
        Reflect(c);
        if (c.Glow <= 0.2) return;
        for (var i = 0; i < 3; i++)
        {
            way = Ball();
            Puff(c.Offset.AddScaled(way, c.R * 0.9), c.Vel.AddScaled(way, 7), 0.7, 0.05, 0.03, 8, Sparkle);
        }
    }

    private void Fly(ref IceShard s, double dt, in DQuat toShip)
    {
        s.T -= dt;
        s.Pos = s.Pos.AddScaled(s.Vel, dt);
        var turn = s.Spin.Length;
        s.Quat = DQuat.FromAxisAngle(s.Spin / turn, turn * dt) * s.Quat;
        var p = DivideByHull(s.Pos.Rotate(toShip));
        var l = p.Length;
        if (l >= 1.08) return;
        var normal = DivideByHull(p).Normalized().Rotate(g.Ship.Quat);
        s.Pos = s.Pos.AddScaled(normal, (1.08 - l) * 4);
        var towards = s.Vel.Dot(normal);
        if (towards < 0) s.Vel = s.Vel.AddScaled(normal, -towards * 1.25);
    }

    public static DVec3 DivideByHull(in DVec3 v) => new(v.X / Hull.X, v.Y / Hull.Y, v.Z / Hull.Z);

    /// <summary>The ship is where it is drawn: aims the visible beam.</summary>
    /// <param name="hot">The piece under the beam, or null.</param>
    /// <param name="dt">Game time since the last frame.</param>
    /// <param name="rays">Beams of the others.</param>
    /// <param name="from">Where the own beam comes from, relative to the ship; null = bow.</param>
    public void Late(IceChunk? hot, double dt, IReadOnlyList<IceRay>? rays = null, DVec3? from = null)
    {
        var fade = 1 - Math.Exp(-dt * 16);
        Ray += ((hot is null ? 0 : 1) - Ray) * fade;
        for (var i = 0; i < Others.Length && rays is not null; i++)
        {
            ref var other = ref Others[i];
            var on = i < rays.Count;
            other.Strength += ((on ? 1 : 0) - other.Strength) * fade;
            if (!on) continue;
            other.From = rays[i].From;
            other.To = rays[i].To.Offset;
        }
        if (Ray <= 0.02) return;
        if (hot is not null) RayTo = hot.Offset;
        RayFrom = from ?? new DVec3(0, -1.7, -7.6).Rotate(g.Ship.Quat);
    }
}
