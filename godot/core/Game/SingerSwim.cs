using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>One animal of <see cref="SingerSwim"/>. The nose points along its path, the body follows the track of its front end.</summary>
public sealed class SingerBody
{
    /// <summary>Position of the head, direction, and where it swims to (local axes of the dive).</summary>
    public DVec3 Position, Dir, Target;
    public double Speed = 0.8, Scale, Roll;
    /// <summary>Measure of time: 1 = calm travel, up to about 14 as an escort.</summary>
    public double Pace = 1;
    /// <summary>Phase of the wave in the fins; also the time of its materials (uTime).</summary>
    public double FinPhase;
    /// <summary>uSeed, and how far the veil is open (uVeil, 0…1): it opens when something interesting is close.</summary>
    public double LookSeed, Veil = 0.3;
    /// <summary>The spine: 32 points from nose to tail with the roll of the body at each.</summary>
    public readonly DVec3[] Spine = new DVec3[SingerSwim.SpinePoints];
    public readonly double[] SpineRoll = new double[SingerSwim.SpinePoints];
    /// <summary>Close enough for the fine meshes.</summary>
    public bool Near;
    /// <summary>The right fin lies on the far side and is drawn first.</summary>
    public bool RightFinFirst;

    /// <summary>Points the head has passed, newest first, <see cref="SingerSwim.Step"/> apart; a ring that starts at First.</summary>
    internal DVec3[] Track = [];
    internal int First;
    internal double Acc, Seed;
    /// <summary>Distance to the player, for the choice of meshes.</summary>
    internal double Distance;

    internal ref DVec3 Passed(int k) => ref Track[(First + k) % Track.Length];
}

/// <summary>
/// Port of the calculating part of src/entities/creatures/eur_singer.ts: how the singers of Europa swim. The picture
/// (meshes, materials) bends its meshes along Spine.
/// </summary>
/// <remarks>Waypoints and the autopilot of the browser version are only used by its creature viewer and are left out.</remarks>
public sealed class SingerSwim
{
    /// <summary>Length of a body in m at scale 1.</summary>
    public const double Length = 14;
    public const int SpinePoints = 32;
    internal const double Step = 0.12;

    private static readonly int[] Probed = [0, 8, 16, 24, 31];

    private readonly double _minY, _maxY;
    private readonly SingerBody[] _order;

    public SingerBody[] Bodies { get; }
    /// <summary>Strength of the discharge (radiance), set by the direction; uGlow and uBeat of the materials.</summary>
    public double Glow = 1;
    public double Beat { get; private set; }

    public SingerSwim(int count, uint seed, DVec3 home, double radius, double minY, double maxY)
    {
        (_minY, _maxY) = (minY, maxY);
        var r = new Rng(seed);
        Bodies = new SingerBody[count];
        for (var i = 0; i < count; i++) Bodies[i] = Spawn(i, count, r, home, radius);
        _order = [.. Bodies];
        // Runs in, so that the bodies already lie on their tracks
        for (var i = 0; i < 260; i++) Steer(0.12, 0);
        Place();
    }

    private SingerBody Spawn(int i, int count, Rng r, in DVec3 home, double radius)
    {
        var a = (double)i / count * 6.283 + r.Next();
        var look = r.Next();
        var x = Math.Cos(a) * radius * (0.5 + 0.5 * r.Next());
        var y = MathX.Lerp(_minY, _maxY, 0.35 + 0.4 * r.Next());
        var z = Math.Sin(a) * radius * (0.5 + 0.5 * r.Next());
        var pos = new DVec3(x, y, z) + home;
        var dir = new DVec3(-Math.Sin(a), 0, Math.Cos(a));
        var body = new SingerBody
        {
            LookSeed = look, Position = pos, Dir = dir, Target = pos.AddScaled(dir, 10),
            Track = new DVec3[(int)Math.Ceiling(Length * 1.25 / Step) + 4],
        };
        for (var k = 0; k < body.Track.Length; k++) body.Track[k] = pos.AddScaled(dir, -k * Step);
        body.Scale = i == 0 ? 1 : 0.72 + 0.4 * r.Next();
        body.Seed = r.Next() * 100;
        body.FinPhase = r.Next() * 6;
        return body;
    }

    private void Steer(double dt, double time)
    {
        foreach (var a in Bodies)
        {
            var way = (a.Target - a.Position).Normalized();
            foreach (var o in Bodies)
            {
                if (o == a) continue;
                // Keep distance
                var apart = a.Position - o.Position;
                var d = apart.Length;
                if (d < 9) way = way.AddScaled(apart, (9 - d) / 9 / Math.Max(d, 0.1) * 0.8);
            }
            if (a.Position.Y > _maxY - 2) way.Y -= 0.4;
            if (a.Position.Y < _minY + 2) way.Y += 0.4;
            way.Y = MathX.Clamp(way.Y, -0.45, 0.45);
            way = way.Normalized();
            var turn = Math.Acos(MathX.Clamp(way.Dot(a.Dir), -1, 1));
            var most = 0.11 * dt * a.Pace;
            if (turn > 1e-4)
            {
                if (turn > 2.9) way = way.AddScaled(new DVec3(-a.Dir.Z, 0, a.Dir.X), 0.4).Normalized();
                a.Dir = a.Dir.Lerp(way, Math.Min(1, most * Math.Min(1, turn * 2.5) / turn)).Normalized();
            }
            var yaw = new DVec3(-a.Dir.Z, 0, a.Dir.X).Dot(way);
            a.Roll += (MathX.Clamp(yaw, -1, 1) * 0.38 * Math.Min(1, turn * 1.5) - a.Roll) * Math.Min(1, dt * 0.35);
            a.Speed = (0.82 + 0.18 * Math.Sin(time * 0.11 + a.Seed)) * a.Pace;
            var step = a.Speed * dt;
            a.Position = a.Position.AddScaled(a.Dir, step);
            a.Acc += step;
            while (a.Acc >= Step)
            {
                a.Acc -= Step;
                a.First = (a.First + a.Track.Length - 1) % a.Track.Length;
                a.Passed(0) = a.Position.AddScaled(a.Dir, -a.Acc);
            }
            a.FinPhase += dt * (0.55 + 0.45 * a.Speed);
        }
    }

    private void Place()
    {
        foreach (var a in Bodies)
        {
            var length = Length * a.Scale;
            for (var i = 0; i < SpinePoints; i++)
            {
                var s = (double)i / (SpinePoints - 1);
                // The first point of the track lies Acc behind the head.
                var at = (s * length - a.Acc) / Step;
                DVec3 p;
                if (at < 0) p = a.Position.Lerp(a.Passed(0), s * length / Math.Max(a.Acc, 1e-5));
                else
                {
                    var j = (int)Math.Floor(at);
                    p = a.Passed(Math.Min(j, a.Track.Length - 2)).Lerp(a.Passed(Math.Min(j + 1, a.Track.Length - 1)), at - j);
                }
                // A very gentle wave of the body, growing towards the tail
                double amp = (0.03 + 0.30 * s * s) * a.Scale, phase = s * 7.5 - a.FinPhase * 0.62;
                p.Y += amp * Math.Sin(phase);
                var side = amp * 0.6 * Math.Sin(phase * 0.71 + 1.7);
                p.X += -a.Dir.Z * side;
                p.Z += a.Dir.X * side;
                a.Spine[i] = p;
                a.SpineRoll[i] = a.Roll * (1 - 0.55 * s) + 0.12 * s * Math.Sin(phase * 0.6);
            }
        }
    }

    /// <param name="player">Middle of the capsule, local.</param>
    public void Update(double dt, double time, double beatPhase, in DVec3 player)
    {
        if (dt > 0) Steer(Math.Min(dt, 0.1), time);
        Place();
        Beat = beatPhase;
        foreach (var a in Bodies)
        {
            a.Distance = double.PositiveInfinity;
            foreach (var i in Probed) a.Distance = Math.Min(a.Distance, a.Spine[i].DistanceTo(player));
        }
        SortByDistance();
        for (var rank = 0; rank < _order.Length; rank++)
        {
            var a = _order[rank];
            a.Near = a.Distance < (rank == 0 ? 30 : rank == 1 ? 12 : 0);
            var want = MathX.Clamp(1 - (a.Position.DistanceTo(player) - 4) / 10, 0.12, 0.85);
            a.Veil += (want - a.Veil) * Math.Min(1, dt * 0.4);
            DVec3 middle = a.Spine[12], next = a.Spine[13];
            double fx = middle.X - next.X, fz = middle.Z - next.Z;
            a.RightFinFirst = !((player.X - middle.X) * -fz + (player.Z - middle.Z) * fx > 0);
        }
    }

    /// <summary>Nearest first; equal ones keep the order of Bodies.</summary>
    private void SortByDistance()
    {
        Array.Copy(Bodies, _order, _order.Length);
        for (var i = 1; i < _order.Length; i++)
        {
            var a = _order[i];
            var j = i;
            for (; j > 0 && _order[j - 1].Distance > a.Distance; j--) _order[j] = _order[j - 1];
            _order[j] = a;
        }
    }

    /// <summary>Moves an animal (only in the dark): afterwards its body lies straight behind the head.</summary>
    public void Put(int i, in DVec3 p, DVec3 dir)
    {
        dir = dir.Normalized();
        var a = Bodies[i];
        a.Position = p;
        a.Dir = dir;
        for (var k = 0; k < a.Track.Length; k++) a.Passed(k) = p.AddScaled(dir, -k * Step - 0.02 * Math.Sin(k * 0.1));
        a.Acc = 0;
        a.Roll = 0;
        a.Target = p.AddScaled(dir, 10);
    }
}
