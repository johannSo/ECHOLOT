using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Game;

// How the mast sways, falls and rises; push on the figure; what the picture needs.
public sealed partial class Storm
{
    /// <summary>What the lying mast rests on: height at the mast, radius there (straps, clamps, head).</summary>
    private static readonly (double At, double Radius)[] Rests = [(0.8, 0.135), (1.7, 0.135), (2.58, 0.145), (3.5, 0.135), (4.4, 0.15), (9, 0.08)];

    private DVec3 _fallDir, _sway, _swaySpeed;
    /// <summary>Angular speed of the fall, greatest lean, progress of rising, and the lean it began with.</summary>
    private double _speed, _max = 1.5, _rise, _from;
    /// <summary>After the end the front fades: 1 → 0, from this strength.</summary>
    private double _out, _lastK;

    public MastPose Pose { get; private set; }
    /// <summary>Lean of the mast in rad.</summary>
    public double Lean { get; private set; }
    /// <summary>Turn of the mast from the vertical (true axes).</summary>
    public DQuat MastTurn { get; private set; } = DQuat.Identity;
    /// <summary>The front for the picture.</summary>
    public Squall Look { get; } = new(game);
    /// <summary>Anchors and ropes near the camera, or null.</summary>
    public MastRig? Rig { get; private set; }
    /// <summary>Unrest of the ropes, 0…1.</summary>
    public double Stir => Math.Min(1, Gust + _sway.Length * 2 + (Pose is MastPose.Falls or MastPose.Rises ? 1 : 0));

    /// <summary>The foot tips over the rim of its plate: so much the middle rises, in m.</summary>
    public double Lift() => Lift(Lean);
    public static double Lift(double lean) => 0.2 * Math.Sin(Math.Min(lean, Math.PI / 2));

    /// <summary>How the mast fell at the host.</summary>
    /// <param name="Loose">Anchor that gave way.</param>
    /// <param name="Along">Direction of the fall along the wind, −1…1; Across = across it.</param>
    /// <param name="Lean">Lean now, rad.</param>
    /// <param name="Down">It lies already.</param>
    internal readonly record struct Told(int? Loose, double Along, double Across, double Lean, bool Down);

    /// <summary>The mast falls; a guest is told how (null = by itself).</summary>
    internal void Topple(Told? told = null)
    {
        _fell = Fallen = true;
        Pose = told is { Down: true } ? MastPose.Lies : MastPose.Falls;
        _speed = 0;
        if (told is { Loose: { } gone }) _fixed[gone] = false;
        Loose = told is { } at ? at.Loose : Array.IndexOf(_fixed, false);
        ChooseFall(told);
        Lean = told is { Down: true } lies ? MathX.Clamp(lies.Lean, 0.05, 1.95) : Math.Max(0.05, _sway.Dot(_fallDir));
        _sway = _sway.AddScaled(_fallDir, -_sway.Dot(_fallDir));
        Store();
        Emit("fall", Loose);
    }

    // ---------- For the ropes of a crew (Crew.Ropes) ----------

    /// <summary>Has fallen in this storm already.</summary>
    internal bool Toppled => _fell;
    /// <summary>Seconds since the front arrived, negative before.</summary>
    internal double Since => _t - _wait;
    internal void SetTime(double since) => _t = Math.Max(0, since + _wait);
    internal void SetFixed(int i, bool on) => _fixed[i] = on;

    /// <summary>Stands again without being raised.</summary>
    internal void Stand()
    {
        Fallen = _fell = false;
        Pose = MastPose.Stands;
        Lean = _speed = 0;
        Store();
    }

    /// <summary>A jerk at the mast.</summary>
    internal void Jerk(double k) => _swaySpeed = _swaySpeed.AddScaled(Dir, 0.5 * k);

    /// <summary>Direction of the fall along (X) and across the wind (Y).</summary>
    internal (double X, double Y) Falling => (_fallDir.Dot(Dir), _fallDir.Dot(Mast.Normalized().Cross(Dir)));

    /// <summary>With the wind, but only where no set rope holds against it.</summary>
    private void ChooseFall(Told? told)
    {
        var up = Mast.Normalized();
        var across = up.Cross(Dir).Normalized();
        DVec3? ship = g.Ship.Landed ? g.Ship.Pos - Mast : null;
        var best = -9.0;
        var known = told is { } at && MathX.Hypot(at.Along, at.Across) > 0.3;
        if (known) _fallDir = (Dir * told!.Value.Along).AddScaled(across, told.Value.Across).Normalized();
        for (var i = 0; i < 48 && !known; i++)
        {
            var f = i / 48.0 * Math.PI * 2;
            var d = (Dir * Math.Cos(f)).AddScaled(across, Math.Sin(f));
            var s = d.Dot(Dir);
            for (var k = 0; k < 3; k++) if (_fixed[k]) s -= 6 * Math.Max(0, 0.25 - (_anchors[k] - Mast).Normalized().Dot(d));
            if (ship is { } to && to.Length < 14 && to.Dot(d) > 0.4 * to.Length) s -= 2;
            if (s <= best) continue;
            best = s;
            _fallDir = d;
        }
        _max = 1.5;
        if (g.Ground is not { } terrain) return;
        for (_max = 1.05; _max < 1.95; _max += 0.01)
        {
            if (Clearance(up, terrain) >= 0) continue;
            _max -= 0.01;
            break;
        }
    }

    /// <summary>Smallest distance of the mast to the ground if it leans by _max.</summary>
    private double Clearance(in DVec3 up, ITerrain terrain)
    {
        var least = 9.0;
        foreach (var (at, radius) in Rests)
        {
            var l = Math.Min(at, StormRules.Tip);
            var p = Mast.AddScaled(_fallDir, Math.Sin(_max) * l).AddScaled(up, Lift(_max) + Math.Cos(_max) * l);
            least = Math.Min(least, p.Length - g.World.Ref.R - terrain.HeightAt(p.Normalized()) - radius);
        }
        return least;
    }

    /// <summary>Mast: sways on springs, falls as a rod around its foot (thick air brakes), stands up again.</summary>
    private void MoveMast(double dt)
    {
        if (_anchors.Count == 0) return;
        var across = Mast.Normalized().Cross(Dir);
        var pose = Pose;
        var n = Math.Max(1, (int)Math.Ceiling(dt / 0.02));
        for (var i = 0; i < n; i++)
        {
            if (pose is MastPose.Stands or MastPose.Rises) Sway(across, dt / n);
            else if (!Fall(dt / n)) break;
        }
        if (pose == MastPose.Rises)
        {
            _rise += dt / StormRules.Raise;
            var k = MathX.Saturate(_rise);
            Lean = _from * (1 - k * k * (3 - 2 * k));
            if (k >= 1)
            {
                Lean = 0;
                Pose = MastPose.Stands;
            }
        }
        MastTurn = Turn();
        g.Get<Posts>("posts")?.Tilt(_id, MastTurn, Lift());
    }

    private void Sway(in DVec3 across, double h)
    {
        var held = AllFixed;
        double stiff = held ? 60 : 9, free = held ? 0.28 : 0.95;
        // Somebody holds the foot: half as much; a rope creaks: more.
        if (g.Crew is { } crew) free *= (crew.Ropes.Steady ? 0.5 : 1) * (crew.Ropes.Creak is not null ? 1.8 : 1);
        var soft = Pose == MastPose.Stands && !_fell && Phase == "da" && !held
            ? 1 + 0.9 * MathX.Smoothstep(StormRules.Creak, StormRules.Yield, _t - _wait)
            : 1;
        var a = (Dir * (Gust * free * soft)).AddScaled(across, Gust * free * 0.45 * Math.Sin(_clock * 2.3 + 1))
            .AddScaled(_sway, -stiff).AddScaled(_swaySpeed, held ? -2.4 : -1.1);
        _swaySpeed = _swaySpeed.AddScaled(a, h);
        _sway = _sway.AddScaled(_swaySpeed, h);
    }

    /// <summary>False as soon as it lies still.</summary>
    private bool Fall(double h)
    {
        _sway *= Math.Exp(-2 * h);
        if (Pose != MastPose.Falls) return true;
        _speed += (1.5 * StormRules.Gravity / StormRules.Tip * Math.Sin(Lean) + 0.13 * Gust * Math.Cos(Lean) - 0.2 * _speed * Math.Abs(_speed)) * h;
        Lean += _speed * h;
        if (Lean < _max || _speed <= 0) return true;
        var v = _speed;
        Lean = _max;
        _speed = v > 0.25 ? -0.24 * v : 0;
        if (v > 0.5) Emit("impact");
        if (_speed != 0) return true;
        Pose = MastPose.Lies;
        return false;
    }

    private DQuat Turn()
    {
        var v = _sway.AddScaled(_fallDir, Lean);
        var l = v.Length;
        return l < 1e-5 ? DQuat.Identity : DQuat.FromAxisAngle(Mast.Normalized().Cross(v).Normalized(), l);
    }

    /// <summary>The wind pushes a little; whoever holds something stands firm.</summary>
    private void Push(double dt)
    {
        if (g.Get<Eva>("eva") is not { Active: true, Locked: false, Goal: null } eva || Gust < 0.15) return;
        if (g.Get<Interact>("interact")?.Progress > 0 || g.Get<StorySystem>("story")?.Cine == true) return;
        var strength = Gust * (0.65 + 0.35 * Math.Sin(_clock * 3.1));
        eva.Vel = eva.Vel.AddScaled(Dir, StormRules.Push * strength * dt * (eva.Grounded ? 1 : 0.5));
        if (eva.View != "first") return;
        double s = 0.0032 * Gust, c = _clock;
        g.View.Quat *= new DQuat(s * Math.Sin(c * 6.1 + Math.Sin(c * 1.7)), s * 0.6 * Math.Sin(c * 4.7), s * Math.Sin(c * 3.9 + 2), 1).Normalized();
    }

    // ---------- Picture ----------

    public void Late(double dt)
    {
        if (_anchors.Count == 0)
        {
            if (Look.Enabled) Look.Reset();
            return;
        }
        var distance = g.World.Camera.DistanceTo(Mast);
        if (!ShowRig(distance, dt)) return;
        ShowFront(distance, dt);
    }

    /// <summary>False if everything was cleared away.</summary>
    private bool ShowRig(double distance, double dt)
    {
        if (distance < 450 && g.Mode is not ("dive" or "cruise"))
        {
            Rig ??= new MastRig(g, Mast, _anchors, (Flags?["posts"]?[_id]?["h"]).Number() ?? 0);
            Rig.Update(this, dt);
            return true;
        }
        if (Rig is null) return true;
        if (distance <= 3000)
        {
            Rig.Visible = false;
            return true;
        }
        if (Phase != "aus")
        {
            Rig = null;
            return true;
        }
        Drop();
        _seen = 2;
        Look.Reset();
        return false;
    }

    /// <summary>The front approaches at a constant speed, passes over us and fades inland.</summary>
    private void ShowFront(double distance, double dt)
    {
        var a = _t - _wait;
        double k;
        if (Phase == "aus")
        {
            _out = Math.Max(0, _out - dt / 5);
            k = _out * _lastK;
        }
        else k = _lastK = MathX.Smoothstep(0, 9, _t) * (1 - MathX.Smoothstep(StormRules.Pass + 13, StormRules.Pass + 30, a));
        if (k <= 0 && !Look.Enabled) return;
        Look.Front = -a * StormRules.Speed;
        Look.Length = StormRules.Pass * StormRules.Speed;
        Look.K = k * (1 - MathX.Smoothstep(1500, 5000, distance));
        Look.Wind = StormRules.Wind * Math.Max(Gust, 0.06);
        Look.Rain = MathX.Clamp(a < 0
            ? 0.14 * MathX.Smoothstep(-9, -1, a) + 0.86 * MathX.Smoothstep(-1, 1.5, a)
            : 1 - 0.55 * MathX.Smoothstep(9, 14, a) - 0.45 * MathX.Smoothstep(14, 32, a), 0, 1);
        Look.Spray = MathX.Smoothstep(0.2, 0.75, Gust);
        Look.Update(Mast, Dir, _sea, dt);
        if (!Look.Enabled)
        {
            if (Phase == "aus" || a > StormRules.Pass) Look.Reset();
            return;
        }
        Darken(Look.Dark);
    }

    /// <summary>
    /// Below the cloud the sun is missing and the light of the sky turns grey; the exposure must not make up for all of it.
    /// </summary>
    private void Darken(double dark)
    {
        if (dark <= 0.001) return;
        g.Light.Sun *= 1 - 0.94 * dark;
        g.Light.AmbientSky *= 1 - 0.3 * dark;
        g.Pipeline.SceneGain *= 1 - 0.6 * dark;
        g.Pipeline.SunVisible *= 1 - dark;
    }
}
