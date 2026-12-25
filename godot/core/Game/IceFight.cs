using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>A piece of ice on its way to the ship.</summary>
public sealed class IcePiece : IceChunk
{
    /// <summary>It has cracked halfway.</summary>
    public bool Half;
    /// <summary>Seconds until it arrives, and since it appeared.</summary>
    public double Left, Age;
    public DVec3 Spin = DVec3.UnitY;
    /// <summary>Rad/s around Spin.</summary>
    public double Turn;
    /// <summary>True position when it was last asked for (<see cref="IceFight.PosOf"/>).</summary>
    public DVec3 Pos;
    public ScanPoint Point { get; internal set; } = null!;
}

/// <summary>What the display of the ice sample reads from the fight with the ice (src/ui/hud.ts).</summary>
public interface IIceDisplay
{
    /// <summary>Line for the sample, or null = no fight.</summary>
    string? Label { get; }
    /// <summary>What stands below it; empty = nothing.</summary>
    string Note { get; }
    /// <summary>The sample, 0…1.</summary>
    double Sample { get; }
    /// <summary>True position of the ring to aim with and its radius in m, 0 = none.</summary>
    double Ring(out DVec3 at);
    /// <summary>The piece in the beam: true position, radius in m and how far it has cracked, 0…1.</summary>
    (DVec3 Pos, double R, double Crack)? Grip { get; }
}

/// <summary>
/// Port of src/game/ice.ts: chunks of ice in the plume of Enceladus. The collector takes 45 s; meanwhile chunks come towards
/// the ship in waves until it is almost full. The beam blows them apart; a hit shakes the ship and costs some of the sample,
/// nothing else. Everything is computed relative to the ship (reference axes), so turning to aim changes nothing about the
/// paths. Ends by itself. Contract: docs/ACTION.md; numbers: <see cref="IceRules"/>.
/// </summary>
/// <remarks>
/// For the picture: <see cref="Pieces"/> with Live, <see cref="Debris"/> (null while nothing is to be drawn) and
/// <see cref="Hot"/>. For the display: <see cref="Ring"/>, <see cref="Held"/>, <see cref="Label"/>, <see cref="Note"/>.
/// </remarks>
public sealed class IceFight : IIce, IIceDisplay
{
    private readonly GameCore g;
    private readonly IcePiece[] _pieces = new IcePiece[6];
    private readonly MarkerDef _mark;
    private Func<DVec3?> _center = () => null;
    private IcePiece? _urgent, _target;
    private int _next, _wave;
    private double _loss, _lost, _side = 1, _nudge;
    private bool _fighting, _steering;
    private (int Value, Lang Lang, string Text) _label = (-1, Lang.De, ""), _note = (-1, Lang.De, "");

    public IceFight(GameCore game)
    {
        g = game;
        for (var i = 0; i < _pieces.Length; i++) _pieces[i] = NewPiece(i);
        _mark = new MarkerDef(MarkPos, "", "target") { Caption = () => _urgent?.Big == true ? Loc.L("Eisblock", "Ice block") : Loc.L("Eisbrocken", "Chunk of ice") };
        g.Events.On("mode", _ =>
        {
            if (g.Mode != "flight" && State == "läuft") Pause();
        });
        // A new stage or a loaded game: begins from the start.
        g.Events.On("story", _ => End());
    }

    public string Name => "ice";
    public string State { get; private set; } = "aus";
    /// <summary>How close the fight is, 0…1, for the music.</summary>
    public double Heat { get; private set; }
    public double Sample { get; private set; }
    /// <summary>Seconds since the beginning, without breaks.</summary>
    public double T { get; private set; }
    public int Hits { get; private set; }
    public int Broken { get; private set; }
    /// <summary>T: the computer aims, the beam stays with the player.</summary>
    public bool Auto { get; private set; }
    /// <summary>Nothing is collected: chunks cross the path, Sample is only the clock, hits are counted.</summary>
    public bool Shield { get; private set; }

    public IReadOnlyList<IcePiece> Pieces => _pieces;
    public IceDebris? Debris { get; private set; }
    /// <summary>The piece that arrives next.</summary>
    public IcePiece? Urgent => _urgent;
    /// <summary>The piece under the beam.</summary>
    public IcePiece? Hot { get; private set; }
    public DVec3? Target => _target?.Pos;

    private Scan? Scan => g.Get<Scan>("scan");
    private Flight? Flight => g.Get<Flight>("flight");
    // Phase G: at a sensor head the view aims in every camera, and another player flies.
    private bool Outside => Flight?.Cam == "chase";

    private IcePiece NewPiece(int i)
    {
        var p = new IcePiece();
        p.Point = new ScanPoint
        {
            // Ring and marker show the piece already: no label.
            Id = "eis_" + i, Log = "", Range = () => 1500, Label = () => "", Radius = 1,
            Miss = () => Miss(p),
            Pos = () => p.Live && State == "läuft" ? PosOf(p) : null,
            Beam = dt => Beam(p, dt),
            Fill = () => p.Crack,
        };
        return p;
    }

    /// <summary>Slightly above, so that the ice stays visible.</summary>
    private DVec3? MarkPos()
    {
        if (_urgent is not { } p) return null;
        var d = PosOf(p).DistanceTo(g.View.Pos);
        if (d < 60) return null;
        return new DVec3(0, 1, 0).Rotate(g.View.Quat) * (p.R * 1.3 + d * 0.016) + p.Pos;
    }

    /// <summary>True position of a piece now.</summary>
    public DVec3 PosOf(IcePiece p) => p.Pos = g.Ship.Pos + p.Offset;

    // ---------- Aiming ----------

    /// <summary>
    /// Axis of the beam: the view in the cockpit, the nose in the outside view (there the ship stands in the middle of the
    /// picture, and every piece flies there by itself).
    /// </summary>
    public (DVec3 From, DVec3 Dir) Sight()
    {
        var outside = Outside;
        return (outside ? g.Ship.Pos : g.View.Pos, new DVec3(0, 0, -1).Rotate(outside ? g.Ship.Quat : g.View.Quat));
    }

    /// <summary>Angle beside the axis compared with the beam, up to 1 = hit.</summary>
    private double Miss(IcePiece p)
    {
        var (from, dir) = Sight();
        var to = PosOf(p) - from;
        return dir.AngleTo(to) / Math.Max(IceRules.Aim, Math.Atan(p.R / Math.Max(1, to.Length)));
    }

    /// <summary>
    /// Point on the axis of the beam at the distance of the most urgent piece, for the ring to aim with. Returns its radius in
    /// m, 0 = no fight.
    /// </summary>
    public double Ring(out DVec3 at)
    {
        at = default;
        if (State != "läuft") return 0;
        var (from, dir) = Sight();
        var d = Target is { } target ? MathX.Clamp(target.DistanceTo(from), 60, IceRules.Far) : 200;
        at = from.AddScaled(dir, d);
        return d * Math.Tan(IceRules.Aim);
    }

    /// <summary>The piece that is in the beam's reach right now.</summary>
    public IcePiece? Held
    {
        get
        {
            if (Scan?.Current is not { Miss: not null } c) return null;
            foreach (var p in _pieces) if (p.Live && p.Point == c) return p;
            return null;
        }
    }

    (DVec3 Pos, double R, double Crack)? IIceDisplay.Grip => Held is { } p ? (p.Pos, p.R, p.Crack) : null;

    // ---------- Beginning and end ----------

    public void Begin(Func<DVec3?> center, double shield = 0)
    {
        End();
        _center = center;
        State = "läuft";
        Sample = T = _loss = 0;
        _next = Hits = Broken = _wave = 0;
        Shield = shield != 0;
        if (Shield) Sample = MathX.Clamp(1 - shield / IceRules.Fill, 0, 1);
        Flight?.CancelAuto();
        foreach (var p in _pieces) Scan?.Add(p.Point);
        g.Ui?.Marker("ice", _mark);
        Debris ??= new IceDebris(g);
        // Phase G: roles of the crew (icecrew.begin).
    }

    public void End()
    {
        if (State == "aus") return;
        Clear();
        State = "aus";
        _center = () => null;
        foreach (var p in _pieces) Scan?.Remove(p.Point.Id);
        g.Ui?.Marker("ice", null);
    }

    /// <summary>Nothing more arrives before the end.</summary>
    public bool Over => _next >= IceRules.Plan.Length || (1 - Sample) * IceRules.Fill < IceRules.Eta || T + IceRules.Eta > IceRules.Cap;

    public bool Tail => State == "läuft" && _urgent is null && Over;

    public string Hint
    {
        get
        {
            var pad = g.Input.OnPad;
            if (Tail)
            {
                return Shield
                    ? Loc.L("Es werden weniger. Gleich sind wir durch.", "There are fewer of them now. We're nearly through.")
                    : Loc.L("Das Eis lässt nach. Der Fänger schließt gleich.", "The ice is letting up. The collector is about to close.");
            }
            if (Auto)
            {
                return pad
                    ? Loc.L("Die Automatik zielt   ·   X  gedrückt halten", "The autopilot is aiming   ·   X  hold")
                    : Loc.L("Die Automatik zielt   ·   R  gedrückt halten", "The autopilot is aiming   ·   R  hold");
            }
            return pad
                ? Loc.L("X  auf das Eis halten   ·   Steuerkreuz rechts: Automatik zielt", "X  hold on the ice   ·   D-pad right: autopilot aims")
                : Loc.L("R  auf das Eis halten   ·   T  Automatik zielt", "R  hold on the ice   ·   T  autopilot aims");
        }
    }

    /// <summary>Drops all pieces, lets go of beam and controls.</summary>
    internal void Clear()
    {
        foreach (var p in _pieces) p.Live = false;
        _urgent = _target = Hot = null;
        SetFight(false);
        Aim(false);
    }

    private void Pause()
    {
        foreach (var p in _pieces) if (p.Live) Debris?.Burst(p, false);
        State = "pause";
        Clear();
    }

    private void SetFight(bool on)
    {
        if (on == _fighting) return;
        _fighting = on;
        if (Scan is { } scan) scan.Fight = on;
        if (Flight is { } flight) flight.Cap = on ? IceRules.Speed : double.PositiveInfinity;
    }

    private void Emit(string kind, IcePiece? p = null, int? n = null, double? sample = null, bool? calm = null) =>
        g.Events.Emit("ice", new IceEvent(kind, p?.Big, p is null ? null : PosOf(p), n, sample, calm));

    // ---------- Pieces ----------

    internal void Spawn(bool big)
    {
        var ship = g.Ship;
        var p = Array.Find(_pieces, x => !x.Live);
        if (p is null) return;
        // Left and right of the nose in turn, above the console; better before the black sky than before the bright moon.
        _side = -_side;
        var ratio = g.World.Ref.R / ship.Pos.Length;
        var dip = -Math.Sqrt(Math.Max(0, 1 - ratio * ratio));
        var dir = DVec3.Zero;
        for (var i = 0; i < 4; i++)
        {
            var a = 0.08 + (IceRules.Cone - 0.08) * g.Rng.Next();
            var up = -0.12 + 0.87 * g.Rng.Next();
            dir = new DVec3(Math.Cos(up) * _side, Math.Sin(up), 0) * Math.Sin(a);
            dir.Z = -Math.Cos(a);
            dir = dir.Rotate(ship.Quat);
            if (dir.Dot(ship.Pos.Normalized()) > dip + 0.03) break;
        }
        p.Live = true;
        p.Big = big;
        p.Half = false;
        p.R = (big ? IceRules.BigRadius : IceRules.SmallRadius) * (0.9 + 0.2 * g.Rng.Next());
        p.Point.Radius = p.R;
        p.Seed = 1 + g.Rng.Next() * 50;
        p.Crack = p.Glow = p.Age = 0;
        p.Left = IceRules.Eta;
        p.Offset = dir * IceRules.Far;
        var end = HullReach(dir) + p.R * 0.6;
        var beside = Offsets() * 2.4;
        p.Vel = (dir * end + beside - p.Offset) / IceRules.Eta;
        p.Spin = Offsets().Normalized();
        p.Turn = (big ? 0.35 : 0.8) + 0.8 * g.Rng.Next();
        p.Quat = DQuat.FromAxisAngle(p.Spin, g.Rng.Next() * 6);
        Emit("spawn", p);
    }

    private DVec3 Offsets()
    {
        double x = g.Rng.Next() - 0.5, y = g.Rng.Next() - 0.5, z = g.Rng.Next() - 0.5;
        return new DVec3(x, y, z);
    }

    /// <summary>How far the hull reaches in this direction (ellipsoid).</summary>
    private double HullReach(in DVec3 dir) => 1 / IceDebris.DivideByHull(dir.Normalized().Rotate(g.Ship.Quat.Inverse())).Length;

    private void Beam(IcePiece p, double dt)
    {
        if (!p.Live || State != "läuft") return;
        p.Glow = 1;
        // Phase G: the crew shoots together (icecrew.shoot).
        p.Crack = Math.Min(1, p.Crack + dt / (p.Big ? IceRules.Big : IceRules.Small));
        if (!p.Half && p.Crack >= 0.5)
        {
            p.Half = true;
            Emit("crack", p);
        }
        if (p.Crack < 1) return;
        p.Live = false;
        Broken++;
        Debris?.Burst(p, false);
        Emit("break", p);
    }

    private void Hit(IcePiece p)
    {
        var ship = g.Ship;
        var calm = g.Settings.Resist == "ruhig";
        p.Live = false;
        Hits++;
        Debris?.Burst(p, true);
        if (calm) Flight?.AddShake(0.18);
        else
        {
            _lost = Math.Min(Sample, IceRules.Cost);
            Sample -= _lost;
            _loss = 1.8;
            Flight?.AddShake(p.Big ? 1.1 : 0.7);
            // A push that the attitude control evens out within half a second.
            var k = p.Big ? 0.16 : 0.09;
            var d = p.Offset.Normalized().Rotate(ship.Quat.Inverse());
            ship.Rate.X += k * (d.Y > 0 ? -1 : 1);
            ship.Rate.Z += k * (d.X > 0 ? 1 : -1);
        }
        Emit("hit", p, calm: calm);
    }

    private void Finish()
    {
        Clear();
        State = "fertig";
        g.Ui?.Marker("ice", null);
        foreach (var p in _pieces) Scan?.Remove(p.Point.Id);
        Emit("done", sample: Sample);
    }

    // ---------- Every frame ----------

    public void Update(double dt)
    {
        if (dt <= 0) return;
        if (State is "aus" or "fertig")
        {
            Heat = MathX.Damp(Heat, 0, 0.8, dt);
            Debris?.Update(dt, _pieces);
            if (State == "aus" && Debris?.Busy == false) Debris = null;
            return;
        }
        // Phase G: icecrew.step; only the host decides about the break.
        var far = g.Mode == "flight" && _center() is { } center ? center.DistanceTo(g.Ship.Pos) : double.PositiveInfinity;
        if (State == "läuft" && far > IceRules.Out) Pause();
        else if (State == "pause" && far < IceRules.Back) State = "läuft";
        if (State == "läuft") Advance(dt);
        var near = _urgent is null ? 0 : 1 - MathX.Saturate(_urgent.Left / IceRules.Eta);
        Heat = MathX.Damp(Heat, State != "läuft" ? 0 : _urgent is not null ? 0.5 + 0.5 * near : Tail ? 0.2 : 0.4, 1.2, dt);
        _loss = Math.Max(0, _loss - dt);
        Debris?.Update(dt, _pieces);
    }

    private void Advance(double dt)
    {
        T += dt;
        Sample = Math.Min(1, Sample + dt / IceRules.Fill * (Tail ? IceRules.Rush : 1));
        while (_next < IceRules.Plan.Length && T >= IceRules.Plan[_next].T)
        {
            var i = _next;
            var wave = 0;
            foreach (var first in IceRules.Waves) if (first <= i) wave++;
            var enough = Over;
            _next++;
            if (enough) continue;
            if (wave > _wave) Emit("wave", n: _wave = wave);
            Spawn(IceRules.Plan[i].Big);
        }
        _urgent = Hot = null;
        foreach (var p in _pieces) if (p.Live) Move(p, dt);
        if (Hot is { Live: false }) Hot = null;
        _target = _urgent;
        if (_target is not null) PosOf(_target);
        SetFight(true);
        Steer(dt);
        Frame(dt);
        if (Sample >= 1 || T >= IceRules.Cap) Finish();
    }

    private void Move(IcePiece p, double dt)
    {
        p.Age += dt;
        p.Left -= dt;
        p.Offset = p.Offset.AddScaled(p.Vel, dt);
        p.Quat = DQuat.FromAxisAngle(p.Spin, p.Turn * dt) * p.Quat;
        if (p.Glow > 0.99) Hot = p;
        p.Glow = Math.Max(0, p.Glow - dt * 3.5);
        if (p.Offset.Length < HullReach(p.Offset) + p.R * 0.7 || p.Left < -0.5)
        {
            Hit(p);
            return;
        }
        if (_urgent is null || p.Left < _urgent.Left) _urgent = p;
    }

    /// <summary>
    /// Outside view: leads the camera behind the ship, otherwise the ice is outside the picture. The right mouse button looks
    /// around freely.
    /// </summary>
    private void Frame(double dt)
    {
        if (Flight is not { } flight || !Outside || flight.FreeLook || g.Input.RightMouse) return;
        var chase = flight.Chase;
        const double turn = 2 * Math.PI;
        chase.Yaw = MathX.Damp(chase.Yaw, MathX.Round(chase.Yaw / turn) * turn, 2.2, dt);
        chase.Pitch = MathX.Damp(chase.Pitch, 0.2, 2.2, dt);
    }

    /// <summary>
    /// T (the guide takes the key): turns the nose to the most urgent piece. A key of the controls or a clear movement of the
    /// mouse takes over; a wobble while pressing the button does not.
    /// </summary>
    public void Assist() => Aim(!Auto);

    private void Aim(bool on)
    {
        Auto = on;
        _nudge = 0;
        if (on || !_steering) return;
        _steering = false;
        g.Input.Virtual.Remove("yaw");
        g.Input.Virtual.Remove("pitch");
    }

    private void Steer(double dt)
    {
        if (!Auto) return;
        var i = g.Input;
        var (lookX, lookY) = i.Look();
        // Way of the mouse in the last moments (rad).
        _nudge = _nudge * Math.Exp(-dt / 0.3) + MathX.Hypot(lookX, lookY);
        var keys = i.Held("forward") + i.Held("back") + i.Held("left") + i.Held("right") + i.Held("up") + i.Held("down");
        if (_nudge > 0.05 || keys > 0.3)
        {
            Aim(false);
            g.Ui?.Notify(Loc.L("Automatik aus, du zielst selbst", "Autopilot off, you are aiming"));
            return;
        }
        double x = 0, y = 0;
        if (_urgent is not null)
        {
            var (from, forward) = Sight();
            var to = (_urgent.Pos - from).Normalized();
            var angle = forward.AngleTo(to);
            var axis = forward.Cross(to).Normalized().Rotate(g.Ship.Quat.Inverse()) * MathX.Clamp(angle * 2.2, 0, 0.8);
            x = axis.X;
            y = axis.Y;
        }
        i.Virtual["pitch"] = x;
        i.Virtual["yaw"] = y;
        _steering = true;
    }

    public void Late(double dt) => Debris?.Late(Hot, dt);

    public void OnRef(string from, string to)
    {
        if (State == "läuft") Pause();
    }

    // ---------- Display ----------

    /// <summary>Line of the display for the sample, or null.</summary>
    public string? Label
    {
        get
        {
            if (State is not ("läuft" or "pause")) return null;
            var value = Shield ? 1000 + Hits : (int)MathX.Round(Sample * 100);
            if (_label.Value != value || _label.Lang != Loc.Lang) _label = (value, Loc.Lang, LabelText(value));
            return _label.Text;
        }
    }

    private string LabelText(int percent)
    {
        if (!Shield) return Loc.L($"Eisprobe {percent} %", $"Ice sample {percent}%");
        return Hits > 0 ? Loc.L($"Treffer am Rumpf: {Hits}", $"Hits on the hull: {Hits}") : Loc.L("Rumpf unversehrt", "Hull intact");
    }

    /// <summary>What stands below it; empty = nothing.</summary>
    public string Note
    {
        get
        {
            var hit = Loc.L("Treffer", "Hit");
            if (Shield) return _loss > 0 ? hit : "";
            if (State == "pause") return Loc.L("Der Fänger wartet", "The collector is waiting");
            if (_loss <= 0) return "";
            if (_lost < 0.005) return hit;
            var percent = (int)Math.Ceiling(_lost * 100);
            if (_note.Value != percent || _note.Lang != Loc.Lang) _note = (percent, Loc.Lang, Loc.L($"Treffer, {percent} % verloren", $"Hit, {percent}% lost"));
            return _note.Text;
        }
    }
}
