using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

// The others in the world: their feet, their capsules, their pings.
public sealed partial class CrewSound
{
    /// <summary>So far steps are heard in the vacuum, and in air.</summary>
    private const double Near = 6, Far = 60;
    private const int MostFeet = 8;

    private enum Fall { Step, Land, Jump }

    /// <summary>What a figure did in the last frame.</summary>
    private struct Seen
    {
        public bool Known, Dive;
        public double Phase;
        public EvaState State;
        /// <summary>Speed upwards, in the air the last one before the ground.</summary>
        public double Vy;
        /// <summary>Seconds in the air.</summary>
        public double Air;
        public string Ref;
    }

    private static readonly string[] MotorKeys = ["kapsel0", "kapsel1", "kapsel2", "kapsel3"];

    private readonly Seen[] _seen = new Seen[CrewTables.Max];
    private readonly ILoop?[] _motors = new ILoop?[CrewTables.Max];
    /// <summary>When the feet that sound now are over.</summary>
    private readonly double[] _feet = new double[MostFeet];

    /// <summary>The ping of another capsule.</summary>
    private void Sonar(int from)
    {
        var s = Running();
        if (s is null || MemberAt(from)?.Body is not { Dive: true } b || g.Mode != "dive" || Hush || C.Fast) return;
        var t = s.Engine.Now;
        if (_last.TryGetValue(("sonar", from), out var last) && t - last < 1) return;
        _last[("sonar", from)] = t;
        var (d, pan) = Bearing(b.Pos);
        if (d < 900) s.Foley.One("sonar_ping", 0.45 / (1 + d / 60), 0.97, 1200 + 5000 / (1 + d / 40), pan, t + d / 1480);
    }

    /// <summary>A foot of somebody else, at most eight sounds at the same time.</summary>
    private void Foot(Sound s, in DVec3 pos, double power, Fall kind)
    {
        var t = s.Engine.Now;
        var d = Bearing(pos).D;
        var air = s.Foley.Pressure > 100;
        if (d > (air ? Far : Near)) return;
        var free = -1;
        for (var i = 0; i < MostFeet && free < 0; i++) if (_feet[i] <= t) free = i;
        if (free < 0) return;
        _feet[free] = t + 0.6;
        var gain = 0.5 * (0.35 + 0.75 * power);
        var reach = air ? 9 : 4;
        var way = new ActionSounds.Way
        {
            Rate = kind switch { Fall.Land => 0.86, Fall.Jump => 0.94, _ => 0.96 } + s.Rng.Next() * 0.12,
            Ground = d < Near ? air ? 0.6 : 1 : 0,
        };
        s.Action.World(s.Foley.Sole(s.Ear.Floor), pos, gain, reach, way);
        if (kind == Fall.Land && power > 0.35) s.Action.World("land", pos, gain * 0.7, reach, way);
    }

    private void Others(Sound s, double dt, bool quiet)
    {
        var members = C.Members;
        var hear = !quiet && C.My.Body is { Dive: false } && g.Mode == "eva";
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (m.Me) continue;
            var body = m.Lost || m.Gap > 1 ? null : m.Body;
            Motor(s, m.Slot, body is { Dive: true } && g.Mode == "dive" && !quiet ? body : null);
            if (body is null) _seen[m.Slot].Known = false;
            else Walk(s, body, ref _seen[m.Slot], dt, hear && !body.Dive);
        }
        for (var slot = 0; slot < _motors.Length; slot++)
        {
            if (_motors[slot] is not { } motor || MemberAt(slot) is not null) continue;
            motor.Stop();
            _motors[slot] = null;
        }
    }

    /// <summary>Hears from the movement of a figure when its feet touch the ground.</summary>
    private void Walk(Sound s, CrewBody b, ref Seen o, double dt, bool hear)
    {
        var gait = b.Gait;
        var vy = b.Vel.Dot(b.Up);
        var body = g.World.Ref.Id;
        if (!o.Known || o.Dive != b.Dive || o.Ref != body)
        {
            o = new Seen { Known = true, Phase = gait.Phase, State = b.State, Vy = vy, Dive = b.Dive, Ref = body };
            return;
        }
        if (hear)
        {
            if (o.State == EvaState.Air && b.State == EvaState.Ground)
            {
                if (o.Air > 0.12) Foot(s, b.Pos, MathX.Saturate(0.18 - o.Vy / 4), Fall.Land);
            }
            else if (o.State == EvaState.Ground && b.State == EvaState.Air) Foot(s, b.Pos, vy > 1 ? 0.7 : 0.25, Fall.Jump);
            else if (b.State == EvaState.Ground && gait.Move > 0.15) Steps(s, b.Pos, gait, o.Phase);
        }
        o.Air = b.State == EvaState.Air ? o.Air + dt : 0;
        if (b.State == EvaState.Air || o.State != EvaState.Air) o.Vy = vy;
        o.Phase = gait.Phase;
        o.State = b.State;
    }

    /// <summary>The left foot touches the ground at the begin of a stride, the right one at its phase.</summary>
    private void Steps(Sound s, in DVec3 pos, in CrewGait gait, double p)
    {
        var q = gait.Phase;
        var step = q - p;
        // Small corrections go backwards.
        if (step - MathX.Round(step) <= 0) return;
        var full = q < p;
        var right = full ? p < gait.Right || q >= gait.Right : p < gait.Right && q >= gait.Right;
        if (full || right) Foot(s, pos, MathX.Saturate(0.16 + gait.Speed * 0.16 + (full && gait.Lope > 0.5 ? 0.12 : 0)), Fall.Step);
    }

    /// <summary>Motor of another capsule; null = it is not heard.</summary>
    private void Motor(Sound s, int slot, CrewBody? b)
    {
        if (b is null)
        {
            _motors[slot]?.Stop(0.8);
            _motors[slot] = null;
            return;
        }
        var (d, pan) = Bearing(b.Pos);
        var v = b.Vel.Length;
        var motor = _motors[slot] ??= s.Engine.Loop("capsule_motor_loop", MotorKeys[slot], new LoopOptions { Bus = Category.Water, Pan = true, Phase = 0.23 * slot });
        motor.Set(new LoopSettings
        {
            Gain = (0.04 + 0.5 * MathX.Saturate(v * 0.4)) / (1 + Math.Pow(d / 14, 1.5)),
            Rate = 0.84 + 0.05 * slot + Math.Min(0.35, v * 0.12),
            Lowpass = 500 + 4500 / (1 + d / 20),
            Pan = pan,
            T = 0.3,
        });
    }
}
