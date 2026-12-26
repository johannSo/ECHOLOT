using Echolot.Core.Maths;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.Game;

/// <summary>What the five singers are doing.</summary>
public enum SingState { Patrol, Approach, Procession, Gather, Reveal }

/// <summary>
/// Port of Singers in src/entities/dive/singers.ts: direction of the five near singers of Europa. Paths, curiosity, escort,
/// gathering. Local coordinates.
/// </summary>
public sealed class Singers
{
    private const int Count = 5;
    /// <summary>This animal has arrived at the wreck (value of _along).</summary>
    private const double Arrived = 1e9;

    private static readonly double Home = NearRoute(Singer.X, Singer.Z).S;
    private static readonly double[] Ahead = [0, 9, 4, 15, 21], Aside = [4.5, 7.5, 13, 14, 2], Below = [1, 4, 0, 6, 8], Flank = [1, -1, 1, -1, 1];

    /// <summary>How far each animal has come along the way.</summary>
    private readonly double[] _along = new double[Count];
    private double _answerIn = -1, _nearest = 1e9, _glow = 0.55, _t, _side = 1;
    private bool _started;
    private DVec3 _spawn, _spawnDir;

    public SingerSwim Swim { get; } = new(Count, 11, new DVec3(Singer.X, -44, Singer.Z), 34, -110, -3);
    public SingState State { get; set; } = SingState.Patrol;
    /// <summary>Middle of the body of the leading animal.</summary>
    public DVec3 Lead { get; private set; } = Singer;
    /// <summary>Answer to a ping: 1 falling to 0.</summary>
    public double Answer { get; private set; }
    /// <summary>Smallest distance between the skin of the leading animal and the middle of the capsule.</summary>
    public double Closest { get; private set; } = 1e9;

    public Singers()
    {
        for (var i = 0; i < Count; i++)
        {
            _along[i] = Home;
            var a = i * 1.257 + 0.5;
            Swim.Put(i, Singer + new DVec3(Math.Cos(a) * 33, -20 - 4 * (i % 3), Math.Sin(a) * 33), new DVec3(-Math.Sin(a), 0, Math.Cos(a)));
        }
    }

    public DVec3 Middle(int i) => Swim.Bodies[i].Spine[11];

    /// <summary>The first singer comes out of the dark and passes by.</summary>
    /// <param name="capsule">Middle of the capsule.</param>
    /// <param name="forward">Where the player looks.</param>
    public void Approach(in DVec3 capsule, in DVec3 forward)
    {
        State = SingState.Approach;
        _t = 0;
        _started = false;
        _nearest = 1e9;
        _side = Math.Sin(forward.X * 9 + forward.Z * 5) > 0 ? 1 : -1;
        // It enters from ahead and aslant out of the dark, there where the player looks.
        var yaw = Math.Atan2(forward.X, forward.Z) + _side * 0.42;
        _spawn = new DVec3(capsule.X + Math.Sin(yaw) * 32, Math.Max(capsule.Y - 5, FloorY(capsule.X, capsule.Z) + 8), capsule.Z + Math.Cos(yaw) * 32);
        var to = capsule - _spawn;
        to.Y = 1.2;
        _spawnDir = to.Normalized();
    }

    /// <summary>All move to the wreck, always a bit ahead of the player, who has come so far along the way.</summary>
    public void Procession(double player)
    {
        State = SingState.Procession;
        _t = 0;
        for (var i = 0; i < Count; i++) _along[i] = Math.Max(_along[i], Math.Min(player, RouteLength - 40));
    }

    public void Gather()
    {
        if (State is SingState.Gather or SingState.Reveal) return;
        State = SingState.Gather;
        _t = 0;
    }

    /// <summary>Puts all at the wreck at once (jump in the script).</summary>
    public void Jump()
    {
        for (var i = 0; i < Count; i++)
        {
            var a = 1.1 * i + 0.4;
            var at = Ring(i, a);
            Swim.Put(i, at, Ring(i, a + 0.1) - at);
        }
        Gather();
    }

    public void Reveal()
    {
        State = SingState.Reveal;
        _t = 0;
    }

    /// <summary>They have heard a ping and answer after so many seconds.</summary>
    public void Ping(double delay) => _answerIn = delay;

    /// <summary>Centre of the circle at the wreck, behind it as seen from the stage.</summary>
    private static (double X, double Z) RingCentre(int i)
    {
        var b = Math.Atan2(Nereus.X - Stage.X, Nereus.Z - Stage.Z);
        return (Nereus.X + Math.Sin(b) * (9 + i * 2.2), Nereus.Z + Math.Cos(b) * (9 + i * 2.2));
    }

    private static DVec3 Ring(int i, double a)
    {
        var (x, z) = RingCentre(i);
        var r = 10.5 + 2.6 * i;
        return new DVec3(x + Math.Cos(a) * r, -5 - 1.3 * i + 1.2 * Math.Sin(a * 2 + i), z + Math.Sin(a) * r);
    }

    private static DVec3 Orbit(int i, in DVec3 pos)
    {
        var (x, z) = RingCentre(i);
        return Ring(i, Math.Atan2(pos.Z - z, pos.X - x) + (i % 2 != 0 ? -0.75 : 0.75));
    }

    /// <summary>Chooses where an animal swims to, and how fast.</summary>
    private void Aim(int i, double dt, in DVec3 capsule, in DVec3 velocity, double capsuleAlong)
    {
        var a = Swim.Bodies[i];
        var pace = 1.0;
        if (State == SingState.Patrol)
        {
            var angle = Math.Atan2(a.Position.Z - Singer.Z, a.Position.X - Singer.X) + 9 / 33.0;
            a.Target = new DVec3(Singer.X + Math.Cos(angle) * 33, -44 - 5 * (i % 3), Singer.Z + Math.Sin(angle) * 33);
            pace = 0.9;
        }
        else if (State == SingState.Approach && i > 0)
        {
            double r = 17 + 5 * i, angle = Math.Atan2(a.Position.Z - capsule.Z, a.Position.X - capsule.X) + 9 / r;
            a.Target = new DVec3(capsule.X + Math.Cos(angle) * r, capsule.Y - 4 + 5 * Math.Sin(i * 2.1), capsule.Z + Math.Sin(angle) * r);
            pace = 1.25;
        }
        else if (State == SingState.Approach) pace = PassBy(a, capsule);
        else if (State == SingState.Procession) pace = Escort(i, a, velocity, capsuleAlong);
        else
        {
            a.Target = Orbit(i, a.Position);
            pace = State == SingState.Reveal ? 0.8 : 1;
        }

        // Never ram the capsule: give way to the side.
        if (State != SingState.Approach || i != 0)
        {
            var away = a.Position - capsule;
            var d = away.Length;
            if (d < 9) a.Target = a.Target.AddScaled(away.Normalized(), (9 - d) * 2.2);
        }
        a.Pace = MathX.Damp(a.Pace, pace, 0.7, dt);
    }

    /// <summary>Comes near, passes with a good three metres between skin and capsule, then circles.</summary>
    private double PassBy(SingerBody a, in DVec3 capsule)
    {
        var from = a.Position - capsule;
        var d = from.Length;
        _nearest = Math.Min(_nearest, d);
        if (_nearest > 8.2)
        {
            a.Target = capsule + new DVec3(-from.Z, 0, from.X).Normalized() * (_side * 5.4);
            a.Target.Y = capsule.Y + 0.4;
            return 1.45 + 1.5 * MathX.Smoothstep(11, 24, d);
        }
        var turn = MathX.Sign(from.X * a.Dir.Z - from.Z * a.Dir.X);
        if (turn == 0) turn = 1;
        var angle = Math.Atan2(from.Z, from.X) + turn * 0.85;
        a.Target = new DVec3(capsule.X + Math.Cos(angle) * 7, capsule.Y + 0.9 * Math.Sin(_t * 0.16) - 0.3, capsule.Z + Math.Sin(angle) * 7);
        return 1.35;
    }

    private double Escort(int i, SingerBody a, in DVec3 velocity, double capsuleAlong)
    {
        var want = Math.Min(RouteLength + 5, capsuleAlong + (17 + Ahead[i]));
        var s = NearRoute(a.Position.X, a.Position.Z).S;
        // Stays ahead of a fast capsule too.
        var pace = MathX.Clamp(1.7 + velocity.Length * 1.05 + (want - s) * 0.14, 0.75, 14);
        var target = RouteAt(s + 11);
        var n = NearRoute(target.X, target.Z);
        var along = (RouteAt(n.S + 3) - RouteAt(n.S - 3)).Normalized();
        var aside = Flank[i] * Aside[i];
        target.X += -along.Z * aside;
        target.Z += along.X * aside;
        var height = -27 + 17 * MathX.Smoothstep(Home, RouteLength - 60, s);
        target.Y = Math.Max(height - Below[i] + 1.5 * Math.Sin(s * 0.05 + i), FloorY(target.X, target.Z) + 7);
        a.Target = target;
        if (s > RouteLength - 26) _along[i] = Arrived;
        if (_along[i] < 1e8) return pace;
        a.Target = Orbit(i, a.Position);
        return 1.3;
    }

    /// <param name="water">Gets the light of the animals (entries 1…5).</param>
    public void Update(double dt, double time, double beatPhase, in DVec3 capsule, in DVec3 velocity, DiveWater water)
    {
        _t += dt;
        var along = NearRoute(capsule.X, capsule.Z).S;
        if (State == SingState.Approach && !_started && (Rhythm.PulseAtPhase(beatPhase) < 0.05 || _t > 2))
        {
            _started = true;
            Swim.Put(0, _spawn, _spawnDir);
        }
        for (var i = 0; i < Count; i++) Aim(i, dt, capsule, velocity, along);
        if (State == SingState.Procession && AllArrived()) Gather();
        if (_answerIn >= 0)
        {
            _answerIn -= dt;
            if (_answerIn < 0) Answer = 1;
        }
        Answer = Math.Max(0, Answer - dt * 0.45);

        // Glow: restrained in the open, bright at an answer and at the turning point
        var want = State switch { SingState.Reveal => 2.1, SingState.Gather => 0.6, SingState.Approach => 0.95, _ => 0.8 };
        _glow = MathX.Damp(_glow, want, State == SingState.Reveal ? 1.4 : 0.8, dt);
        Swim.Glow = _glow + Answer * 2.4;
        Swim.Update(dt, time, beatPhase, capsule);
        Lead = Middle(0);
        Closest = 1e9;
        foreach (var v in Swim.Bodies[0].Spine) Closest = Math.Min(Closest, v.DistanceTo(capsule));
        Shine(beatPhase, water);
    }

    private bool AllArrived()
    {
        foreach (var s in _along) if (s < 1e8) return false;
        return true;
    }

    /// <summary>Halo and light in the water: the pulse runs through the organ from front to back.</summary>
    private void Shine(double beatPhase, DiveWater water)
    {
        var flash = Rhythm.PulseAtPhase(beatPhase - 0.11) * Swim.Glow;
        var point = 5 + (int)MathX.Round(8 * MathX.Saturate(beatPhase % 1 * 2.2));
        for (var i = 0; i < Count; i++)
        {
            var at = Swim.Bodies[i].Spine[point] - water.Camera;
            water.BioPos[1 + i] = at;
            water.BioSize[1 + i] = 0.7;
            // The browser version measures the length of the four numbers, size included.
            var reach = MathX.Smoothstep(150, 40, Math.Sqrt(at.LengthSq + 0.7 * 0.7));
            water.BioColor[1 + i] = new DVec3(0.16, 0.5, 0.78) * (flash * 0.85 * reach);
        }
    }
}
