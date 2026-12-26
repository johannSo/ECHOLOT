using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.Crew;

/// <summary>One of the other capsules, for the picture.</summary>
public sealed class CapsuleView
{
    /// <summary>Faded in, 0…1.</summary>
    public double K { get; internal set; }
    /// <summary>Is drawn.</summary>
    public bool On { get; internal set; }
    /// <summary>Local place (true = plus RY upwards), and the place relative to the camera.</summary>
    public DVec3 P { get; internal set; }
    public DVec3 Pos { get; internal set; }
    public DQuat Quat { get; internal set; } = DQuat.Identity;
    /// <summary>Position light on top, in the colour of the suit, "#rrggbb".</summary>
    public string Color { get; internal set; } = "";
    /// <summary>How far the headlights are open, 0…1: they dim in front of near surfaces like the own ones.</summary>
    public double Auto { get; internal set; } = 1;
    /// <summary>Headlights in cd, from the middle of <see cref="Dive.LampSpots"/> straight ahead; 0 = none.</summary>
    public double Beam { get; internal set; }
    /// <summary>Light density of the halo around each of the two lenses; 0 = none.</summary>
    public double Halo { get; internal set; }
    /// <summary>Emission of the glass of the lenses and of the position light.</summary>
    public double Lens { get; internal set; }
    public double Mark { get; internal set; }

    internal double Aim = 13, Look;
    internal bool Known;
}

/// <summary>
/// Port of src/crew/capsules.ts without its models (CREW.md 12): the capsules of the others under the ice of Europa, with
/// headlights that dim like the own ones, bubbles in the wake and their pressure waves. Capsules push each other away gently, and
/// at the wreck everybody has a place of their own.
/// </summary>
/// <remarks>
/// The Godot side draws the outer model of the own capsule for every <see cref="Shown"/> with On, and the light of <see cref="Lamps"/>. The pressure waves go to <see cref="DiveWater"/>, shells 0 and 1.
/// </remarks>
public sealed class Capsules(GameCore g) : ICapsules
{
    /// <summary>Closer than this they push each other away, m; farther away than Sight the water swallows everything.</summary>
    private const double Close = 3.7, Sight = 130;

    private readonly GameCore g = g;
    private readonly CapsuleView[] _ones = [new(), new(), new(), new()];
    private readonly List<(DVec3 P, double R)> _shells = new(3);
    private DVec3? _mid;
    private double _radius = 6, _wait;
    private DVec3 _berth;
    private (int Slot, double T, double Length) _lift = (-1, 0, 0);

    public string Name => "capsules";

    private ICrew Crew => g.Crew!;
    private Dive? Dive => g.Get<Dive>("dive");

    /// <summary>Light of their headlights on ice, bed and wreck. The surfaces bring their weakening along, so it comes after the water.</summary>
    public FriendLamps Lamps { get; } = new(g)
    {
        Spread = (0.752, 1), Tint = new DVec3(0.62, 0.96, 1), Absorb = DiveWater.Extinction, Ground = new DVec3(0.42, 0.46, 0.46), Air = 0.00095,
    };

    /// <summary>The capsule of this slot, null = there has been none yet.</summary>
    public CapsuleView? Shown(int slot) => slot is >= 0 and < CrewTables.Max && _ones[slot].Known ? _ones[slot] : null;

    public GameTask Init()
    {
        Crew.OnEvent((from, kind, _) =>
        {
            if (kind == EventKind.Sonar && from != Crew.Me) Sonar(from);
        });
        return GameTask.Completed;
    }

    private Member? Find(int slot)
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Crew.Members[i].Slot == slot) return Crew.Members[i];
        return null;
    }

    private static DVec3 Local(in DVec3 p) => new(p.X, p.Y - RY, p.Z);

    public DVec3? At(int slot) => Shown(slot) is { K: > 0 } o ? new DVec3(o.P.X, o.P.Y + RY, o.P.Z) : null;

    public void Lift(int slot, double seconds) => _lift = (slot, 0, seconds);

    // ---------- At the wreck ----------

    public bool Settled => _mid is null || Dive is not { Active: true, Phase: DivePhase.Water } dive || dive.Local.DistanceTo(_berth) < 0.9;

    /// <summary>Arc in front of the readable side of the wreck, everybody in their place, from left to right by number.</summary>
    public void Arc(DVec3? center, double radius = 0)
    {
        _mid = center;
        if (radius <= 0) radius = 6;
        _radius = radius;
        if (Dive is not { } dive) return;
        if (center is not { } c)
        {
            dive.Berth = null;
            return;
        }
        int n = 0, own = 0;
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (!m.Me && (m.Lost || m.Body is not { Dive: true })) continue;
            n++;
            if (m.Slot < Crew.Me) own++;
        }
        double dx = Stage.X - c.X, dz = Stage.Z - c.Z;
        var r = Math.Max(_radius, MathX.Hypot(dx, dz));
        var w = Math.Atan2(dz, dx) + (own - (n - 1) / 2.0) * Math.Min(0.5, 4.1 / r);
        _berth = new DVec3(c.X + Math.Cos(w) * r, Stage.Y, c.Z + Math.Sin(w) * r);
        dive.Berth = _berth;
    }

    // ---------- In the water ----------

    /// <summary>Is in the water. Out of the shaft everyone comes into the picture by itself, the ice hides them until then.</summary>
    private bool Wet(Member m) =>
        m is { Me: false, Lost: false, Body: { Dive: true } b } && g.Mode == "dive" && Dive is { Active: true } dive && dive.Phase != DivePhase.Ascent && b.Pos.Y - RY < 7;

    public double Ahead(in DVec3 from, in DVec3 dir, double max)
    {
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (!Wet(m)) continue;
            var d = m.Body!.Pos - from;
            var l = d.Length;
            if (l <= 1 || l >= max + 1.2) continue;
            var near = Math.Min(max, Math.Max(1.5, l - 1.2));
            max = near + (max - near) * MathX.Smoothstep(0.94, 0.78, d.Dot(dir) / l);
        }
        return max;
    }

    private void Sonar(int from)
    {
        if (Find(from) is not { } m || !Wet(m)) return;
        if (_shells.Count > 1) _shells.RemoveAt(0);
        _shells.Add((Local(m.Body!.Pos), 1));
    }

    public void Update(double dt)
    {
        if (g.Mode != "dive" || Dive is not { Active: true } dive)
        {
            _shells.Clear();
            foreach (var o in _ones) o.K = 0;
            return;
        }
        if (!dive.Ready || dt <= 0) return;
        // Whoever joins or leaves moves the arc.
        if (_mid is not null && (_wait -= dt) < 0)
        {
            _wait = 1;
            Arc(_mid, _radius);
        }
        for (var slot = 0; slot < _ones.Length; slot++)
        {
            var o = _ones[slot];
            if (Find(slot) is { } m && Wet(m))
            {
                Swim(dive, m, o, dt);
            }
            else if (o.K > 0)
            {
                // Comes up or is gone: lights out first, then away.
                o.K = Math.Max(0, o.K - dt * 0.8);
                o.P = o.P.AddScaled(DVec3.UnitY, dt * 1.5);
            }
        }
        if (_lift.Slot >= 0 && (_lift.T += dt) > _lift.Length + 0.6) _lift.Slot = -1;
        for (var i = 0; i < _shells.Count; i++) _shells[i] = (_shells[i].P, _shells[i].R + 48 * dt);
        while (_shells.Count > 0 && _shells[0].R > 190) _shells.RemoveAt(0);
    }

    private void Swim(Dive dive, Member m, CapsuleView o, double dt)
    {
        var b = m.Body!;
        var d = b.Pos.DistanceTo(dive.Pos);
        o.Known = true;
        o.Color = m.Color;
        o.K = Math.Min(1, o.K + dt * 0.9);
        o.P = Local(b.Pos);
        var quat = MathX.LookQuat(b.Fwd, DVec3.UnitY);
        o.Quat = o.K < 0.05 ? quat : o.Quat.Slerp(quat, 1 - Math.Exp(-7 * dt));

        // The lamps dim in front of near surfaces like the own ones.
        if ((o.Look -= dt) < 0)
        {
            o.Look = 0.25;
            o.Aim = Ahead(b.Pos, b.Fwd, dive.Clear(b.Pos, b.Fwd, 26));
            var way = dive.Pos - b.Pos;
            var l = way.Length;
            if (l > 1 && way.Dot(b.Fwd) / l > 0.86) o.Aim = Math.Min(o.Aim, Math.Max(1.5, l - 1.2));
        }
        o.Auto = MathX.Damp(o.Auto, b.Lamp ? MathX.Clamp(Math.Pow(o.Aim / 13, 1.75), 0.035, 1) : 0, 1.8, dt);

        var v = b.Vel.Length;
        if (v > 0.7 && g.Rng.Next() < dt * Math.Min(9, 2.2 * v) && d < 60)
        {
            var at = new DVec3((g.Rng.Next() - 0.5) * 1.6, -0.9, 1.1).Rotate(o.Quat) + o.P;
            dive.Bubbles.Emit(at.X, at.Y, at.Z, 0.007, 0.2);
        }
        if (d >= Close || dive.Phase != DivePhase.Water) return;
        var push = dive.Pos - b.Pos;
        if (d < 0.6)
        {
            // Exactly in the same place, since all come out of the same shaft: apart by number.
            var w = Crew.Me * 1.571;
            push = new DVec3(Math.Cos(w), -0.1, Math.Sin(w));
        }
        dive.Push(push.Normalized() * ((Close - d) * 2.6 * dt));
    }

    // ---------- Picture ----------

    public void Late(double dt)
    {
        Lamps.Clear();
        if (g.Mode != "dive" || Dive is not { Active: true, Ready: true } dive)
        {
            foreach (var o in _ones) o.On = false;
            return;
        }
        var camera = dive.Water.Camera;
        var cine = g.Get<IStoryGoal>("story")?.Cine == true;
        for (var slot = 0; slot < _ones.Length; slot++)
        {
            var o = _ones[slot];
            var d = o.P.DistanceTo(camera);
            o.On = o.K > 0.02 && d is >= 1.6 and < Sight;
            if (!o.On) continue;
            o.Pos = o.P - camera;
            var lifted = _lift.Slot == slot ? MathX.Smoothstep(0, 0.5, _lift.T) * MathX.Smoothstep(_lift.Length + 0.6, _lift.Length, _lift.T) : 0;
            var k = o.K * (cine ? 0.3 + 0.7 * lifted : 1);
            var open = MathX.Saturate(o.Auto * 3);
            o.Lens = 0.02 + 9 * open * k;
            o.Mark = 1.6 * o.K * (0.55 + 0.45 * MathX.Smoothstep(-0.2, 0.6, Math.Sin(g.Time * 2.1 + slot * 1.7)));
            o.Beam = d > 70 ? 0 : 520 * o.Auto * k;
            o.Halo = d > 70 ? 0 : 2.2 * open * k;
            if (d <= 70) Shine(o);
        }
        Waves(dive.Water, camera);
    }

    /// <summary>One cone from the middle of both headlights, and a halo around each lens.</summary>
    private void Shine(CapsuleView o)
    {
        var ahead = new DVec3(0, 0, -1).Rotate(o.Quat);
        var spots = Echolot.Core.Game.Dive.LampSpots;
        Lamps.Cone(((spots[0] + spots[1]) * 0.5).Rotate(o.Quat) + o.Pos, ahead, o.Beam);
        for (var i = 0; i < spots.Length; i++) Lamps.Glow(spots[i].Rotate(o.Quat) + o.Pos, ahead, o.Halo);
    }

    /// <summary>Pressure waves of the others: the two free shells belong to the wreck once it wakes up.</summary>
    private void Waves(DiveWater water, in DVec3 camera)
    {
        if (water.Awake > 0) return;
        for (var i = 0; i < 2; i++)
        {
            if (i >= _shells.Count)
            {
                water.ShellColor[i] = DVec3.Zero;
                continue;
            }
            var (p, r) = _shells[i];
            var q = Math.Max(0, 1 - r / 190);
            water.ShellColor[i] = new DVec3(0.2, 0.85, 1.05) * (0.7 * q * q);
            water.ShellPos[i] = p - camera;
            water.ShellRadius[i] = r;
        }
    }
}
