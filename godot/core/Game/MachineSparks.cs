using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the class MachineFx in src/entities/schuerfer.ts without its model: lamp, measuring beam, glow in the horn, sparks,
/// tracks of the wheels, ring of dust, and how the parts of every machine stand (<see cref="MachineMotion"/>). It only reads
/// the machines.
/// </summary>
public sealed class MachineSparks : IGameSystem
{
    /// <summary>Machines are seen from this distance in m, and leave tracks up to 70 m away.</summary>
    public const double Far = 350;
    private const double TrackRange = 70, DustRange = 60;
    /// <summary>How far behind the middle the mark of a wheel comes out, in m.</summary>
    private const double Behind = 0.62;
    /// <summary>Place of the lamp on the model.</summary>
    private static readonly DVec3 LampAt = new(-0.315, 1.0, -0.335);
    private static readonly DVec3 Orange = new(1, 0.15, 0), Blue = new(0, 0.14, 1), Beam = new(0.32, 0.86, 1);

    /// <summary>What only the eye needs to know of a machine.</summary>
    private sealed class View(Prospector machine)
    {
        public readonly Prospector Machine = machine;
        public double MarkLeft = machine.WayLeft, MarkRight = machine.WayRight;
        /// <summary>Hits already answered with sparks; from 100 on the bursts of the end.</summary>
        public int Shots = 9;
        public double Bright;
        public DVec3 Colour;
        public bool Seen;
        public readonly MachineMotion Motion = new(machine);
    }

    private readonly GameCore g;
    private readonly List<View> _views = [];
    private double _time;
    private DVec3 _from, _to;

    public MachineSparks(GameCore game)
    {
        g = game;
        Sparks = new Sparks(game);
        Tracks = new Tracks(game);
        Dust = new DustRing(game, MachineRules.RingSpeed);
        g.Events.On("machine", (MachineEvent? e) =>
        {
            if (e is null || g.Get<Machines>("machines")?.Get(e.Id) is not { } x) return;
            if (e is { Kind: "blow", N: { } n }) Blow(x, n);
            else if (e.Kind == "ring") Dust.Launch(StrikeOf(x));
        });
        g.Events.On("scan:jam", _ =>
        {
            if (g.Mode == "eva") Sparks.Broke();
        });
    }

    public string Name => "machineSparks";
    public Sparks Sparks { get; }
    public Tracks Tracks { get; }
    /// <summary>Dust under the hammer; it belongs to the machine that strikes.</summary>
    public DustRing Dust { get; }
    /// <summary>
    /// The player is outside: beam and glow begin at the mouth of the scanner, if there is one to be seen. Also while the beam
    /// fades or breaks down.
    /// </summary>
    public bool AtScanner { get; private set; }

    /// <summary>Brightness of the lamp of a machine; light of its glass = Brightness · 0.36 · RefLum.</summary>
    public double Brightness(Prospector machine) => Find(machine)?.Bright ?? 0;
    public DVec3 LampColour(Prospector machine) => Find(machine)?.Colour ?? Orange;

    /// <summary>How the parts of a machine stand, or null while nobody can see it.</summary>
    public MachineMotion? Motion(Prospector machine) => Find(machine)?.Motion;

    private static DVec3 StrikeOf(Prospector x) => x.Pos.AddScaled(x.Fwd, MachineMotion.StrikeAhead);

    /// <summary>Blow n (1 to 3) of the hammer.</summary>
    internal void Blow(Prospector x, int n)
    {
        Dust.Blow(StrikeOf(x), n);
        Find(x)?.Motion.Blow(n);
    }

    private View? Find(Prospector machine)
    {
        foreach (var v in _views) if (v.Machine == machine) return v;
        return null;
    }

    public void Late(double dt)
    {
        var machines = g.Get<Machines>("machines");
        if (machines is null) return;
        var eva = g.Get<Eva>("eva");
        var scan = g.Get<Scan>("scan");
        var foot = g.Mode == "eva" && eva?.Active == true;
        var active = machines.Active;
        var on = foot && active is not null && scan is { Active: true, Fight: true };
        var hit = on && scan!.Current is { } point && IsPointOf(point.Id, active!.Id);
        Step(dt, machines.List, active, eva?.Up ?? DVec3.UnitY, eva?.Grav ?? 1.62, foot, on, hit);
    }

    /// <summary>The scan point of a machine is called "schuerfer_" and its id. Compared without making a string.</summary>
    private static bool IsPointOf(string point, string machine)
    {
        const string prefix = "schuerfer_";
        return point.Length == prefix.Length + machine.Length && point.StartsWith(prefix, StringComparison.Ordinal) && point.EndsWith(machine, StringComparison.Ordinal);
    }

    /// <param name="dt">Game time since the last frame.</param>
    /// <param name="machines">All of them.</param>
    /// <param name="active">The one the player fights against, or null.</param>
    /// <param name="up">Straight up at the player.</param>
    /// <param name="gravity">In m/s².</param>
    /// <param name="foot">The player is outside.</param>
    /// <param name="on">The beam is on.</param>
    /// <param name="hit">It is on the horn of the active machine.</param>
    internal void Step(double dt, IReadOnlyList<Prospector> machines, Prospector? active, in DVec3 up, double gravity, bool foot, bool on, bool hit)
    {
        _time += dt;
        Sparks.Clear();
        for (var i = _views.Count - 1; i >= 0; i--) _views[i].Seen = false;
        for (var i = 0; i < machines.Count; i++)
        {
            var x = machines[i];
            // A machine left behind loses its view, as in Machines.update of the browser version.
            if (!x.Placed) continue;
            var v = Find(x);
            var distance = x.Pos.DistanceTo(g.View.Pos);
            if (v is null)
            {
                if (distance >= Far) continue;
                _views.Add(v = new View(x));
            }
            v.Seen = true;
            if (distance < Far) Animate(v, dt, distance);
            if (x.Phase is MachinePhase.Anchor or MachinePhase.Listen && distance < DustRange) Dust.Prepare(StrikeOf(x));
        }
        for (var i = _views.Count - 1; i >= 0; i--) if (!_views[i].Seen) _views.RemoveAt(i);
        Dust.Late(dt, gravity);
        Tracks.Late();
        AimBeam(dt, active, up, gravity, foot, on, hit);
    }

    private void Animate(View v, double dt, double distance)
    {
        if (g.Ground is not { } ground) return;
        var x = v.Machine;
        v.Motion.Step(dt, _time, ground, g.World.Ref.R);
        Roll(x, -1, x.WayLeft, ref v.MarkLeft, distance);
        Roll(x, 1, x.WayRight, ref v.MarkRight, distance);
        Shine(v, dt);
        // Sparks for a hit, and three bursts when it is switched off.
        var dead = x.Dead;
        if (dead < 0)
        {
            if (x.Hits > v.Shots)
            {
                Sparks.Burst(x.Horn);
                v.Motion.Hit();
            }
            v.Shots = x.Hits;
        }
        else if (dead < 4)
        {
            var bursts = dead < 0.32 ? 1 : dead < 0.8 ? 2 : 3;
            if (v.Shots < 100) v.Shots = 100;
            if (v.Shots >= 100 + bursts) return;
            v.Shots++;
            Sparks.Burst(x.Horn);
            // With the last burst the hull sinks into the dust.
            if (v.Shots == 103) Dust.Blow(StrikeOf(x), 4);
        }
    }

    /// <summary>Marks of the wheels of one side.</summary>
    private void Roll(Prospector x, int side, double way, ref double mark, double distance)
    {
        var rolled = Math.Abs(way - mark);
        if (rolled < Tracks.Step) return;
        if (rolled < 1 && distance < TrackRange) Tracks.Add(new DVec3(side * MachineMotion.Gauge, 0, Behind).Rotate(x.Quat) + x.Pos, x.Fwd, way, 0.9);
        mark = way;
    }

    /// <summary>Orange: awake and dangerous. Blue: it listens. Dark: dead.</summary>
    private void Shine(View v, double dt)
    {
        var x = v.Machine;
        var colour = Orange;
        double k;
        if (x.Off) k = x.Dead < 1.4 ? (Math.Sin(x.Dead * 53) + Math.Sin(x.Dead * 31) > 0.1 ? 1.5 : 0.1) * (1 - x.Dead / 1.4) : 0;
        else if (x.Phase == MachinePhase.Sleep) k = _time % 2.8 < 0.16 ? 0.7 : 0;
        else if (x.Phase == MachinePhase.Listen)
        {
            colour = Blue;
            k = x.Lit ? 1.5 + 1.1 * x.Fill * (0.5 + 0.5 * Math.Sin(_time * 47)) : 1.5 + 0.25 * Math.Sin(_time * 5);
        }
        else
        {
            k = x.Phase switch { MachinePhase.Hammer => 2.1, MachinePhase.Anchor => Math.Sin(x.T * 38) > -0.2 ? 1.9 : 0.35, _ => 0.9 };
            // Awake but listening to the radio: it breathes; otherwise it flickers while waking up.
            if (x.Phase == MachinePhase.Drive && x.T < 0) k *= x.Mute ? 0.45 + 0.55 * Math.Pow(Math.Sin(_time * 3.4), 2) : Math.Sin(_time * 71) > 0 ? 1 : 0.2;
        }
        v.Colour = colour;
        v.Bright = MathX.Damp(v.Bright, k, 30, dt == 0 ? 0.016 : dt);
        // The tone of the picture turns every overexposed colour white: the glass stays below, the glow shows how bright it is.
        if (v.Bright > 0.02) Sparks.Glow(0, LampAt.Rotate(x.Quat) + x.Pos, colour, v.Bright * 0.34, 0.22 + 0.12 * v.Bright);
    }

    private void AimBeam(double dt, Prospector? active, in DVec3 up, double gravity, bool foot, bool on, bool hit)
    {
        AtScanner = foot;
        if (foot)
        {
            _from = new DVec3(0.16, -0.24, -0.5).Rotate(g.View.Quat);
            if (on)
            {
                var target = hit ? active!.Horn : g.View.Pos.AddScaled(new DVec3(0, 0, -1).Rotate(g.View.Quat), MachineRules.Reach + 1.5);
                _to = _to.DistanceToSq(target) > 400 ? target : _to.Lerp(target, 1 - Math.Exp(-28 * dt));
                Sparks.Glow(2, _from + g.World.Camera, Beam, 1.6, 0.05);
                if (hit) GlowInHorn(active!);
            }
        }
        Sparks.Late(dt, up, gravity, on, _from, _to, active?.Lit == true ? active.Fill : 0);
    }

    private void GlowInHorn(Prospector x)
    {
        double k = x.Fill, flicker = 0.85 + 0.15 * Math.Sin(_time * 40);
        Sparks.Glow(1, x.Horn, Beam.Lerp(DVec3.One, k * 0.6), (x.Open ? 0.8 + 1.1 * k : 0.3) * flicker, x.Open ? 0.12 + 0.2 * k : 0.08);
    }
}
