using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

// Port of the calculating part of src/crew/figure.ts

/// <summary>
/// A friend in a suit: the same clips, fades and fixed feet as the own figure (<see cref="AstronautPose"/>), fed by what is shown of the
/// other player. Computes nothing about the world that does not come from the network, except the height of the ground below the feet.
/// </summary>
/// <remarks>
/// The Godot side copies every frame what the remarks at <see cref="AstronautPose"/> list. In the cabin the figure sits (<see cref="Sit"/>).
/// </remarks>
public sealed partial class FigurePose
{
    private const double RestAnkle = 0.13, RestToe = 0.04, Micro = 0.3, HopDown = 0.8125, HopLength = 0.36, HopTime = 0.45, LegLength = 0.808;
    /// <summary>Beyond so many metres the feet only keep their height, and beyond Far not even that.</summary>
    private const double Near = 45, FarFeet = 120;
    private static readonly string[] KneelScan = ["kneel_scan_in", "kneel_scan", "kneel_scan_out"];
    private static readonly DVec3 X = DVec3.UnitX, Y = DVec3.UnitY, Z = DVec3.UnitZ;
    /// <summary>Mouth of the scanner in the axes of the node "tool_R".</summary>
    private static readonly DVec3 Mouth = new(0, 0.09, -0.182);

    private readonly GameCore g;
    private readonly FigureRig _rig;
    private readonly FigureContacts K;

    private readonly int _idle, _walk, _lope, _hop, _jump, _air, _land, _turnLeft, _turnRight, _ladder, _sit;
    private readonly int _spine, _chest, _neck, _head, _eyeL, _eyeR, _eyes, _tether, _tool, _lampL, _lampR;
    private readonly int _armR, _forearmR, _handR, _armL, _forearmL, _handL;
    private readonly Leg[] _legs = [new(), new()];

    private sealed class Leg
    {
        public int Thigh, Shin, Ankle, Toe;
        public DVec3 Lock, Normal = DVec3.UnitY, Pos;
        public bool Locked;
        public double Dx, Dz, Plant, Off;
    }

    private string? _clip;
    private double _clipT, _clipOn = 9, _tIdle, _tAir, _tTurn, _landT = 9, _landW, _vDown, _turn;
    private DVec3 _was, _faceWas, _velWas, _accel;
    private double _yaw, _pitch, _leanX, _leanZ, _blinkT, _glanceT, _glanceX, _glanceY;
    private double _swingX, _swingZ, _swingVx, _swingVz, _pelvis, _armW, _loadW, _lift, _move, _breath, _gold;
    private bool _fresh = true, _hopped;

    public FigurePose(GameCore game, FigureModel model)
    {
        g = game;
        _rig = new FigureRig(model);
        K = model.Contacts;
        (_idle, _walk, _lope, _hop, _jump) = (Clip("idle"), Clip("walk_mars"), Clip("lope_moon"), Clip("hop_micro"), Clip("jump_start"));
        (_air, _land, _turnLeft, _turnRight, _ladder, _sit) = (Clip("air"), Clip("land"), Clip("turn_left"), Clip("turn_right"), Clip("climb_ladder"), Clip("sit"));
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? "_L" : "_R";
            var leg = _legs[i];
            (leg.Thigh, leg.Shin, leg.Ankle, leg.Toe) = (Bone("thigh" + side), Bone("shin" + side), Bone("foot" + side), Bone("toe" + side));
        }
        (_spine, _chest, _neck, _head) = (Bone("spine"), Bone("chest"), Bone("neck"), Bone("head"));
        (_armL, _forearmL, _handL) = (Bone("upperarm_L"), Bone("forearm_L"), Bone("hand_L"));
        (_armR, _forearmR, _handR) = (Bone("upperarm_R"), Bone("forearm_R"), Bone("hand_R"));
        (_eyeL, _eyeR, _eyes, _tether) = (model.Node("eye_L"), model.Node("eye_R"), model.Node("view_eyes"), model.Node("tether_R"));
        (_tool, _lampL, _lampR) = (model.Node("tool_R"), model.Node("lamp_L"), model.Node("lamp_R"));
        _tIdle = g.Rng.Next() * 6;
        _blinkT = 1 + g.Rng.Next() * 3;
        _breath = g.Rng.Next();

        int Clip(string name) => _rig.Find(name) is var i and >= 0 ? i : throw new InvalidDataException("The figure lacks the clip " + name);
        int Bone(string name) => model.Node(name) is var i and >= 0 ? i : throw new InvalidDataException("The figure lacks the bone " + name);
    }

    // ---------- Given from outside ----------

    /// <summary>True target of the beam; it lifts the arm. Null = none.</summary>
    public DVec3? Aim { get; set; }
    /// <summary>Holds up a scanner.</summary>
    public bool Scanning { get; set; }
    /// <summary>Distance to the camera, m.</summary>
    public double Far { get; set; }
    /// <summary>The scanner model exists; without it the arm stays down.</summary>
    public bool HasScanner { get; set; }
    /// <summary>In the left hand.</summary>
    public Cargo? Cargo { get; set; }

    /// <summary>For tests: the numbers that chance decides.</summary>
    internal void Calm(double idle, double blink, double breath) => (_tIdle, _blinkT, _breath) = (idle, blink, breath);
    internal bool ArmsUp => _armW > 0.05;

    // ---------- For the picture ----------

    public FigureModel Model => _rig.Model;
    /// <summary>Pose of every node of the model, relative to its parent.</summary>
    public DVec3[] NodePos => _rig.NodePos;
    public DQuat[] NodeQuat => _rig.NodeQuat;
    /// <summary>Between root and skeleton.</summary>
    public DVec3 ModelPos => _rig.ModelPos;
    public DQuat ModelQuat => _rig.ModelQuat;
    /// <summary>True point of the feet, as shown, and orientation.</summary>
    public DVec3 Pos { get; private set; }
    public DQuat Quat { get; private set; } = DQuat.Identity;
    public DVec3 Up { get; private set; } = DVec3.UnitY;
    /// <summary>0…1: lies on the back.</summary>
    public double Lie { get; private set; }
    /// <summary>Has touched down before the packet says so.</summary>
    public bool Hit { get; private set; }
    /// <summary>Eyelids, 0 open … 1 closed.</summary>
    public double Blink { get; private set; }
    /// <summary>Rotation of the golden visor around X, rad.</summary>
    public double GoldAngle => (1 - _gold) * 1.75;
    public bool GoldVisible { get; private set; }
    /// <summary>Face, eyes and pane; the display on the chest.</summary>
    public bool FaceVisible { get; private set; }
    public bool DisplayVisible => Far < 40;
    public bool ScannerVisible { get; private set; }
    public DVec3 CargoPos { get; private set; }
    public DQuat CargoQuat { get; private set; } = DQuat.Identity;
    public bool CargoVisible { get; private set; }
    /// <summary>Contact shadow: left foot, right foot, body.</summary>
    public ContactSpot[] Spots { get; } = new ContactSpot[3];
    public bool SpotsVisible { get; private set; }
    /// <summary>Luminances of the display, of the scanner's screen, of the lamps, of the line at the helmet, and the light in the visor ring.</summary>
    public double DisplayLight { get; private set; }
    public double ScreenLight { get; private set; }
    public double LampLight { get; private set; }
    public double LineLight { get; private set; }
    public double FaceLight { get; private set; }

    // ---------- Points ----------

    /// <summary>True place of a point in the axes of the figure.</summary>
    private DVec3 True(in DVec3 p) => p.Rotate(Quat) + Pos;
    /// <summary>Both helmet lamps, true.</summary>
    public DVec3 LampL => _lampL < 0 ? True(new DVec3(0, 1.8, 0)) : True(_rig.World[_lampL].P);
    public DVec3 LampR => _lampR < 0 ? True(new DVec3(0, 1.8, 0)) : True(_rig.World[_lampR].P);
    /// <summary>Mouth of the scanner, true.</summary>
    public DVec3 Muzzle => _tool < 0 ? True(new DVec3(0.2, 1.3, -0.5)) : True(_rig.World[_tool].Turn(Mouth) + _rig.World[_tool].P);
    /// <summary>Middle of the head, true.</summary>
    public DVec3 Head => True(_rig.World[_head].P);
    /// <summary>True point of the ball of a foot.</summary>
    public DVec3 Sole(Foot foot)
    {
        var p = _legs[(int)foot].Pos;
        return True(new DVec3(p.X, 0, p.Z - 0.04));
    }

    /// <summary>Weight of a clip before scaling, for tests.</summary>
    public double Weight(string clip) => _rig.Find(clip) is var i and >= 0 ? _rig.W[i] : 0;
    public double Plant(Foot foot) => _legs[(int)foot].Plant;
    /// <summary>The ball of this foot is held where it stands, for tests.</summary>
    internal bool Sticks(Foot foot) => _legs[(int)foot].Locked;

    /// <summary>The next frame begins anew, without fades.</summary>
    public void Reset() => _fresh = true;

    /// <summary>Length of a clip in s; kneeling with the scanner consists of three.</summary>
    public static double Length(FigureModel model, string name)
    {
        if (name != "kneel_scan") return One(name) ?? 1;
        var sum = 0.0;
        foreach (var part in KneelScan) sum += One(part) ?? 0;
        return sum;

        double? One(string clip)
        {
            foreach (var c in model.Clips) if (c.Name == clip) return c.Duration;
            return null;
        }
    }

    private double Duration(int clip) => _rig.Model.Clips[clip].Duration;

    // ---------- Outside ----------

    /// <summary>One frame further.</summary>
    /// <param name="still">No packet for seconds: stands quietly.</param>
    /// <param name="down">Lies without air.</param>
    /// <param name="clip">Animation that plays once, with its time.</param>
    public void Step(CrewBody b, Figure? f, double dt, bool still, bool down, string? clip, double clipT)
    {
        if (_was.DistanceTo(b.Pos) > 5 || _fresh)
        {
            _fresh = true;
            _velWas = b.Vel;
            _faceWas = b.Face;
            _accel = DVec3.Zero;
            _lift = _pelvis = 0;
            foreach (var l in _legs) l.Locked = false;
        }
        _was = b.Pos;
        if (dt <= 0 && !_fresh) return;
        double grav = g.World.Ref.Mu / b.Pos.LengthSq;
        var micro = grav < Micro;
        var up = Up = b.Up;
        var back = f?.Backward == true;
        Array.Clear(_rig.Want);
        _tIdle += dt;
        _landT += dt;
        _breath += dt * 0.26;
        Derive(b, up, dt);

        Quat = MathX.LookQuat(b.Face, up);
        var terrain = g.Terrain is { } t && g.SurfaceId == g.World.Ref.Id ? t : null;
        var alt = terrain?.Altitude(b.Pos) ?? 0;
        // Between two packets the fall would go on through the ground: whoever reaches it has landed.
        if (b.State != EvaState.Air || alt > 0.3) Hit = false;
        else if (terrain is not null && alt < 0.02 && b.Vel.Dot(up) < 0 && _tAir > 0.1) Hit = true;
        var grounded = (b.Grounded || Hit) && !b.Dive;
        // Step, rock, ramp: the other one has measured there.
        var mesh = terrain is null || alt > 0.3;
        _lift = alt < 0 && terrain is not null && !b.Dive && b.State != EvaState.Ladder ? -alt
            : MathX.Damp(_lift, grounded && !mesh ? -alt : 0, _fresh ? 1e3 : 30, dt == 0 ? 0.016 : dt);
        Pos = b.Pos.AddScaled(up, _lift);

        var air = b.State == EvaState.Air && !Hit;
        if (air)
        {
            _vDown = -b.Vel.Dot(up);
            _tAir += dt;
        }
        else
        {
            if (_tAir > 0.12)
            {
                _landT = 0;
                _landW = MathX.Saturate(0.4 + _vDown / 4 * 0.9);
            }
            _tAir = 0;
        }
        _move = MathX.Damp(_move, still ? 0 : b.Gait.Move, still ? 5 : 30, dt);
        Lie = MathX.Damp(Lie, down ? 1 : 0, 2, dt);
        if (Lie < 0.004 && !down) Lie = 0;
        _clipOn += dt;
        if (clip != _clip)
        {
            _clip = clip;
            _clipT = clipT;
            _clipOn = 0;
        }
        else _clipT = Math.Abs(clipT - _clipT - dt) > 0.4 ? clipT : _clipT + dt;

        var rate = Choose(b, down, air, micro, still, dt);
        _hopped = air && micro ? _hopped : b.Vel.Dot(up) > 0.35;
        Times(b.Gait, back, dt);
        _rig.Fade(_fresh ? 1 : 1 - Math.Exp(-rate * dt), _idle);
        _rig.Blend();
        Layers(b, back, dt, grav, grounded);
        Feet(b, dt, terrain, grounded && !down, mesh, back);
        if (Lie > 0) Lay(terrain);
        else Arms(b, dt);
        _fresh = false;
    }

    /// <summary>Nobody sends turning and acceleration; they follow from what is shown.</summary>
    private void Derive(CrewBody b, in DVec3 up, double dt)
    {
        var s = Math.Atan2(_faceWas.Cross(b.Face).Dot(up), _faceWas.Dot(b.Face));
        _turn = MathX.Damp(_turn, dt > 0 ? MathX.Clamp(s / dt, -3, 3) : 0, 9, dt);
        _faceWas = b.Face;
        var a = (b.Vel - _velWas) * (1 / Math.Max(dt, 1e-3));
        if (a.Length > 8) a = a.WithLength(8);
        _accel = _accel.Lerp(a, 1 - Math.Exp(-8 * dt));
        _velWas = b.Vel;
    }

    /// <summary>Sets the wanted weights; returns how fast to blend.</summary>
    private double Choose(CrewBody b, bool down, bool air, bool micro, bool still, double dt)
    {
        var want = _rig.Want;
        var gait = b.Gait;
        if (down)
        {
            want[_idle] = 1;
            return 9;
        }
        if (_clip is { } clip) return ChooseOnce(clip);
        if (b.State == EvaState.Ladder)
        {
            want[_ladder] = 1;
            _rig.SetTime(_ladder, gait.Phase * Duration(_ladder));
            return 40;
        }
        if (micro && (air ? !_hopped || _rig.W[_hop] > 0.3 : gait.Speed > 0.12 && !still))
        {
            want[_hop] = 1;
            return 9;
        }
        if (air)
        {
            want[_air] = 1;
            if (_tAir < 0.16) _rig.SetTime(_jump, Math.Min(Duration(_jump), (_rig.Model.Clips[_jump].LaunchTime ?? 0.67) + _tAir * 0.2));
            return 7 + 6 * MathX.Smoothstep(0, 0.25, _tAir);
        }
        var turning = MathX.Smoothstep(0.2, 0.7, Math.Abs(_turn)) * (1 - _move);
        want[_walk] = _move * (1 - gait.Lope);
        want[_lope] = _move * gait.Lope;
        want[_turn > 0 ? _turnLeft : _turnRight] = turning;
        want[_idle] = Math.Max(0, 1 - _move - turning);
        double length = Duration(_land), land = _landW * (1 - MathX.Smoothstep(0.35, 0.95, _landT / length)) * (1 - 0.75 * _move);
        if (_landT >= length || land <= 0.01) return 9;
        for (var i = 0; i < want.Length; i++) want[i] *= 1 - land;
        want[_land] = land;
        _rig.SetTime(_land, _landT);
        return 26;
    }

    private double ChooseOnce(string name)
    {
        var chain = name == "kneel_scan";
        var t = _clipT;
        if (chain)
        {
            foreach (var part in KneelScan)
            {
                name = part;
                var length = _rig.Find(part) is var i and >= 0 ? Duration(i) : 1;
                if (t < length || part == KneelScan[^1]) break;
                t -= length;
            }
        }
        if (_rig.Find(name) is var clip and >= 0)
        {
            _rig.Want[clip] = 1;
            _rig.SetTime(clip, t);
        }
        else _rig.Want[_idle] = 1;
        // If it came late, it begins in the middle: softly nevertheless.
        return chain && _clipOn > 0.45 ? 60 : 9;
    }

    private void Times(in CrewGait gait, bool back, double dt)
    {
        var phase = back ? 1 - gait.Phase : gait.Phase;
        _rig.SetTime(_idle, _tIdle);
        _rig.SetTime(_walk, FigureRig.Warp(phase, gait.Right, 0.5) * Duration(_walk));
        _rig.SetTime(_lope, FigureRig.Warp(phase, gait.Right, K.LopeRightDown) * Duration(_lope));
        _rig.SetTime(_hop, gait.Phase * Duration(_hop));
        _rig.SetTime(_air, _tAir);
        _tTurn += dt * Math.Abs(_turn) / 1.047;
        _rig.SetTime(_turnLeft, _tTurn);
        _rig.SetTime(_turnRight, _tTurn);
    }

    // ---------- On top of the clips ----------

    /// <summary>Upper body to the view, leaning against acceleration, eyes, eyelids, tether.</summary>
    private void Layers(CrewBody b, bool back, double dt, double grav, bool grounded)
    {
        var inverse = Quat.Inverse();
        var free = (_clip is not null || b.State == EvaState.Ladder ? 0 : 1) * (1 - Lie);
        var v = (Aim is { } aim ? aim - b.Pos : b.Fwd).Rotate(inverse);
        var angle = Math.Atan2(-v.X, -v.Z);
        var reach = 1 - MathX.Smoothstep(1.7, 2.4, Math.Abs(angle));
        _yaw = MathX.Damp(_yaw, MathX.Clamp(angle, -1.05, 1.05) * free * (back ? 0.6 : 1) * reach, 9, dt);
        _pitch = MathX.Damp(_pitch, MathX.Clamp(b.Pitch, -0.8, 0.7) * free * reach, 9, dt);
        _rig.Rot(_spine, Y, _yaw * 0.18);
        _rig.Rot(_chest, Y, _yaw * 0.26);
        _rig.Rot(_chest, X, _pitch * 0.16);
        _rig.Rot(_neck, Y, _yaw * 0.24);
        _rig.Rot(_neck, X, _pitch * 0.2);
        _rig.Rot(_head, Y, _yaw * 0.26);
        _rig.Rot(_head, X, _pitch * 0.34);

        var accel = _accel.Rotate(inverse);
        double s = 0.5 / (grav + 2.2), on = (grounded ? 1 : 0.15) * free;
        _leanX = MathX.Damp(_leanX, MathX.Clamp(accel.Z * s, -0.26, 0.2) * on, 5, dt);
        _leanZ = MathX.Damp(_leanZ, MathX.Clamp(-accel.X * s, -0.2, 0.2) * on, 5, dt);
        _rig.Rot(_spine, X, _leanX * 0.55);
        _rig.Rot(_spine, Z, _leanZ * 0.55);
        _rig.ModelQuat = DQuat.FromEuler(_leanX * 0.45 - (b.State == EvaState.Ladder ? 0.2 : 0), 0, _leanZ * 0.45);
        _rig.Rot(_chest, X, -0.008 * Math.Sin(_breath * 6.283) * (1 + Lie * 2));

        if (Far < 14 && !b.Visor) Eyes(MathX.Clamp(angle * free - _yaw * 0.94, -0.35, 0.35), _pitch * 0.25, 0.2, Lie > 0.5 ? 0.35 : 0, dt);
        if (_tether < 0 || Far >= 30) return;
        double w2 = (grav + 0.25) / 0.16, h = Math.Min(dt, 0.033), fade = Math.Exp(-2.2 * h);
        _swingVx = (_swingVx + (-_swingX * w2 + accel.Z * 2.6) * h) * fade;
        _swingVz = (_swingVz + (-_swingZ * w2 - accel.X * 2.6) * h) * fade;
        _swingX = MathX.Clamp(_swingX + _swingVx * h, -0.9, 0.9);
        _swingZ = MathX.Clamp(_swingZ + _swingVz * h, -0.1, 0.8);
        _rig.Rot(_tether, X, _swingX);
        _rig.Rot(_tether, Z, _swingZ);
    }

    /// <summary>Small jumps on top of the view, and blinking; lids: so far they are closed at least.</summary>
    private void Eyes(double yaw, double pitch, double wide, double lids, double dt)
    {
        _glanceT -= dt;
        if (_glanceT < 0)
        {
            _glanceT = 0.7 + g.Rng.Next() * 2.2;
            _glanceX = (g.Rng.Next() - 0.5) * 0.09;
            _glanceY = (g.Rng.Next() - 0.5) * wide;
        }
        _rig.Rot(_eyeL, Y, yaw + _glanceY);
        _rig.Rot(_eyeL, X, pitch + _glanceX);
        _rig.Rot(_eyeR, Y, yaw + _glanceY);
        _rig.Rot(_eyeR, X, pitch + _glanceX);
        _blinkT -= dt;
        if (_blinkT < -0.16) _blinkT = 1.8 + g.Rng.Next() * 4.5;
        Blink = Math.Max(lids, _blinkT < 0 ? Math.Sin(-_blinkT / 0.16 * Math.PI) : 0);
    }

    // ---------- Frame ----------

    /// <summary>Before drawing: light, and what is to be seen from so far away. b: null = in the cabin.</summary>
    /// <param name="shown">Faded in, 0…1.</param>
    public void Late(double dt, CrewBody? b, double shown)
    {
        var light = g.Pipeline.RefLum;
        _gold = MathX.Damp(_gold, b?.Visor == true ? 1 : 0, 5, dt == 0 ? 0.016 : dt);
        GoldVisible = _gold > 0.01 || b?.Visor == true;
        FaceVisible = Far < 26 && _gold < 0.985;
        DisplayLight = light * 0.5;
        ScreenLight = light * 0.45;
        LampLight = b?.Lamp == true ? light * 9 : 0;
        FaceLight = light * (b is not null ? 0.16 : 0.2);
        LineLight = light * (b is not null ? 1 : 0.35) * (Lie > 0.5 ? 0.9 + 0.5 * Math.Sin(g.Time * 3) : 0.75) * (1 + MathX.Saturate(Far / 40) * 2);
        SpotsVisible = b is not null && b.State != EvaState.Ladder && g.Terrain is not null && Far < Near && shown > 0.9;
        if (!SpotsVisible) return;
        double h = b!.Grounded ? 0 : Math.Max(0, g.Terrain!.Altitude(Pos)), far = 1 / (1 + h * h * 14);
        for (var i = 0; i < 2; i++)
        {
            var l = _legs[i];
            var lift = Math.Max(0, l.Pos.Y - l.Off - RestAnkle);
            Spots[i] = new ContactSpot { Pos = new DVec3(l.Pos.X, l.Off - h, l.Pos.Z - 0.045), Normal = l.Normal, Strength = 0.62 * far * (1 - Lie) / (1 + lift * lift * 90) };
        }
        Spots[2] = new ContactSpot
        {
            Pos = new DVec3(0, (_legs[0].Off + _legs[1].Off) / 2 - h, 0.9 * Lie), Normal = (_legs[0].Normal + _legs[1].Normal).Normalized(), Strength = 0.3 * far + 0.25 * Lie,
        };
    }
}
