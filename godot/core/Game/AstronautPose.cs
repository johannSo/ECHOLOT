using Echolot.Core.Maths;

namespace Echolot.Core.Game;

// Port of the calculating part of src/entities/astronaut.ts

/// <summary>Soft dark spot below a sole or the body, in the axes of the figure.</summary>
public struct ContactSpot
{
    public DVec3 Pos, Normal;
    public double Strength;
}

/// <summary>Something carried in the left hand: half its width in m. Origin = handle.</summary>
public sealed record Cargo(double HalfWidth = 0.2);

/// <summary>A place and a clip given by a cut scene, instead of the walking figure.</summary>
public sealed class FigureStage(string clip, in DVec3 pos, in DQuat quat)
{
    public string Clip = clip;
    public DVec3 Pos = pos;
    public DQuat Quat = quat;
    public double T;
}

/// <summary>Indices of the bones that lying down moves.</summary>
public readonly record struct LieBones(int Head, int ThighL, int ShinL, int ThighR, int ShinR, int ArmL, int ArmR);

/// <summary>
/// Mika in the suit: blends the clips by speed and gravity, holds the feet on the ground (inverse kinematics with fixed
/// points), turns head and eyes, holds scanner and cargo. Bones have no rotation at rest, view −Z, right +X. All
/// calculations are in the axes of the figure (origin = feet).
/// </summary>
/// <remarks>
/// The Godot side calls Load once, then copies every frame: NodePos/NodeQuat to the bones and nodes named Model.Names
/// (relative to the parent), ModelPos/ModelQuat to the node above them, and RootPos/RootQuat (true) to the root. It also
/// draws the eyelids (Blink), the golden visor (GoldAngle), the scanner at "tool_R", the cargo, the contact shadow
/// (Spots), and hides head and collar in first person (FirstPerson). Has to be added after the system "eva".
/// </remarks>
public sealed class AstronautPose(GameCore g) : IGameSystem
{
    private const double Micro = 0.3, RestAnkle = 0.13, RestToe = 0.04, EyeY = 1.69, EyeZ = -0.085, HopDown = 0.8125, HopLength = 0.36, HopTime = 0.45;
    private static readonly string[] KneelScan = ["kneel_scan_in", "kneel_scan", "kneel_scan_out"];

    public string Name => "astronaut";
    public bool Ready { get; private set; }
    public FigureModel Model { get; private set; } = null!;

    // ---------- For the picture ----------

    /// <summary>Pose of every node of the model, relative to its parent.</summary>
    public DVec3[] NodePos { get; private set; } = [];
    public DQuat[] NodeQuat { get; private set; } = [];
    /// <summary>Between root and skeleton: sunken pelvis and leaning.</summary>
    public DVec3 ModelPos { get; private set; }
    public DQuat ModelQuat { get; private set; } = DQuat.Identity;
    /// <summary>True position and orientation of the figure, valid after Late.</summary>
    public DVec3 RootPos { get; private set; }
    public DQuat RootQuat { get; private set; } = DQuat.Identity;
    public bool Visible { get; private set; }
    public bool FirstPerson { get; private set; }
    /// <summary>Eyelids, 0 open … 1 closed.</summary>
    public double Blink { get; private set; }
    /// <summary>Rotation of the golden visor around X, rad; not drawn when fully open.</summary>
    public double GoldAngle => (1 - _gold) * 1.75;
    public bool GoldVisible => _gold >= 0.01;
    public bool ScannerVisible { get; private set; }
    /// <summary>Position and orientation of the cargo in the axes of the figure.</summary>
    public DVec3 CargoPos { get; private set; }
    public DQuat CargoQuat { get; private set; } = DQuat.Identity;
    public bool CargoVisible { get; private set; }
    /// <summary>Contact shadow: left foot, right foot, body.</summary>
    public ContactSpot[] Spots { get; } = new ContactSpot[3];
    public bool SpotsVisible { get; private set; }

    // ---------- For the game ----------

    /// <summary>The scanner model exists (set by the Godot side); without it the arm stays down.</summary>
    public bool HasScanner;
    public Cargo? Cargo;
    public FigureStage? Stage;
    /// <summary>Head against its rest position: x right, y up, z forward.</summary>
    public DVec3 HeadDelta { get; private set; }
    /// <summary>How much of the head's path comes from the clips.</summary>
    public double GaitWeight => 1;
    public double Pelvis { get; private set; }

    /// <summary>Weight of a clip before scaling, for tests.</summary>
    public double Weight(string clip) => Find(clip) is var i and >= 0 ? _w[i] : 0;
    public DVec3 FootPos(Foot foot) => _world[_legs[(int)foot].Ankle].P;
    public DVec3 ToePos(Foot foot) => _world[_legs[(int)foot].Toe].P;
    public double Plant(Foot foot) => _legs[(int)foot].Plant;

    /// <summary>Columns of a rotation matrix and a position. Matrices, not quaternions: the keys are not exactly of unit length.</summary>
    private struct Frame
    {
        public DVec3 X, Y, Z, P;

        public static Frame From(in DVec3 pos, in DQuat quat, in DVec3 scale)
        {
            var (x, y, z) = quat.ToBasis();
            return new Frame { X = x * scale.X, Y = y * scale.Y, Z = z * scale.Z, P = pos };
        }

        public readonly DVec3 Turn(in DVec3 v) => (X * v.X).AddScaled(Y, v.Y).AddScaled(Z, v.Z);
        public readonly Frame Times(in Frame b) => new() { X = Turn(b.X), Y = Turn(b.Y), Z = Turn(b.Z), P = Turn(b.P) + P };
        public readonly DQuat Quat => DQuat.FromBasis(X, Y, Z);
    }

    private sealed class Leg
    {
        public int Thigh, Shin, Ankle, Toe;
        /// <summary>True point the ball of the foot is held at.</summary>
        public DVec3 Lock;
        public bool Locked;
        public double Dx, Dz, Plant, Off;
        public DVec3 Normal = DVec3.UnitY, Pos;
    }

    private Frame[] _world = [];
    private double[] _w = [], _want = [], _use = [], _time = [];
    /// <summary>Per node and kind (position, rotation): weight so far; Tracked: some clip moves it.</summary>
    private double[] _sumPos = [], _sumQuat = [];
    private bool[] _tracked = [];
    private readonly Leg[] _legs = [new(), new()];
    private FigureContacts K = new();

    private int _idle, _walk, _lope, _hop, _jump, _air, _land, _turnLeft, _turnRight, _ladder;
    private int _spine, _chest, _neck, _head, _eyeL, _eyeR, _eyes, _tether, _tool, _lampL, _lampR;
    private int _armR, _forearmR, _handR, _armL, _forearmL, _handL;

    private double _tIdle, _tAir, _tTurn, _landT = 9, _landW, _clipT, _yaw, _pitch, _leanX, _leanZ;
    private double _blinkT = 2, _glanceT, _glanceX, _glanceY, _scan, _load, _gold, _swingX, _swingZ, _swingVx, _swingVz;
    private string? _clip;
    private bool _jumped;

    public GameTask Init()
    {
        g.Events.On<StepEvent>("step", e =>
        {
            if (e is not { Kind: StepKind.Land, Foot: Foot.R }) return;
            _landT = 0;
            _landW = MathX.Saturate(0.25 + e.Power * 0.9);
        });
        return GameTask.Completed;
    }

    /// <summary>Length of a clip in s, or null if it is unknown.</summary>
    public double? Duration(string name)
    {
        if (!Ready) return null;
        if (name != "kneel_scan") return Find(name) is var i and >= 0 ? Model.Clips[i].Duration : null;
        var sum = 0.0;
        foreach (var part in KneelScan) if (Find(part) is var i and >= 0) sum += Model.Clips[i].Duration;
        return sum > 0 ? sum : null;
    }

    public void Load(FigureModel model)
    {
        Model = model;
        K = model.Contacts;
        NodePos = [.. model.RestPos];
        NodeQuat = [.. model.RestQuat];
        _world = new Frame[model.Count];
        _w = new double[model.Clips.Length];
        _want = new double[_w.Length];
        _use = new double[_w.Length];
        _time = new double[_w.Length];
        _sumPos = new double[model.Count];
        _sumQuat = new double[model.Count];
        _tracked = new bool[model.Count * 2];
        foreach (var clip in model.Clips) foreach (var track in clip.Tracks) _tracked[track.Node * 2 + (track.Rotation ? 1 : 0)] = true;

        (_idle, _walk, _lope, _hop, _jump) = (Find("idle"), Find("walk_mars"), Find("lope_moon"), Find("hop_micro"), Find("jump_start"));
        (_air, _land, _turnLeft, _turnRight, _ladder) = (Find("air"), Find("land"), Find("turn_left"), Find("turn_right"), Find("climb_ladder"));
        if (new[] { _idle, _walk, _lope, _hop, _jump, _air, _land, _turnLeft, _turnRight, _ladder }.Contains(-1)) throw new InvalidDataException("The figure lacks a clip");
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? "_L" : "_R";
            var leg = _legs[i];
            (leg.Thigh, leg.Shin, leg.Ankle, leg.Toe) = (Need("thigh" + side), Need("shin" + side), Need("foot" + side), Need("toe" + side));
        }
        (_spine, _chest, _neck, _head) = (Need("spine"), Need("chest"), Need("neck"), Need("head"));
        (_armL, _forearmL, _handL) = (Need("upperarm_L"), Need("forearm_L"), Need("hand_L"));
        (_armR, _forearmR, _handR) = (Need("upperarm_R"), Need("forearm_R"), Need("hand_R"));
        (_eyeL, _eyeR, _eyes, _tether) = (model.Node("eye_L"), model.Node("eye_R"), model.Node("view_eyes"), model.Node("tether_R"));
        (_tool, _lampL, _lampR) = (model.Node("tool_R"), model.Node("lamp_L"), model.Node("lamp_R"));
        Ready = true;
        if (g.Get<Eva>("eva") is { } eva) eva.FootAt = FootAt;

        int Need(string name) => model.Node(name) is var i and >= 0 ? i : throw new InvalidDataException($"The figure lacks the bone {name}");
    }

    private int Find(string clip)
    {
        if (Model is null) return -1;
        for (var i = 0; i < Model.Clips.Length; i++) if (Model.Clips[i].Name == clip) return i;
        return -1;
    }

    /// <summary>True point of the ball of the foot.</summary>
    private void FootAt(Foot foot, ref DVec3 pos)
    {
        var p = _legs[(int)foot].Pos;
        if (!Visible || p.LengthSq < 1e-6 || g.Get<Eva>("eva") is not { } eva) return;
        pos = new DVec3(p.X, 0, p.Z - 0.04).Rotate(eva.Quat) + eva.Pos;
    }

    // ---------- Clips ----------

    private void SetTime(int clip, double t)
    {
        var c = Model.Clips[clip];
        _time[clip] = c.Loop ? (t % c.End + c.End) % c.End : MathX.Clamp(t, 0, c.End - 1e-4);
    }

    /// <summary>Bends the phase of a clip so that the right foot comes down at "to" instead of "from".</summary>
    private static double Warp(double p, double from, double to) => p < from ? p / from * to : to + (p - from) / (1 - from) * (1 - to);

    /// <summary>Called by Eva.Update before the camera.</summary>
    public void Animate(Eva e, double dt)
    {
        if (!Ready) return;
        var rate = Choose(e, dt);
        var sum = 0.0;
        var k = 1 - Math.Exp(-rate * dt);
        for (var i = 0; i < _w.Length; i++)
        {
            _w[i] += (_want[i] - _w[i]) * k;
            if (_w[i] < 0.002 && _want[i] == 0) _w[i] = 0;
            sum += _w[i];
        }
        for (var i = 0; i < _w.Length; i++) _use[i] = sum > 0 ? _w[i] / sum : i == _idle ? 1 : 0;
        Blend();
        Layers(e, dt);
        Feet(e, dt);
        if (e.Lie > 0)
        {
            DVec3 pos = ModelPos;
            var quat = ModelQuat;
            LayDown(NodeQuat, new LieBones(_head, _legs[0].Thigh, _legs[0].Shin, _legs[1].Thigh, _legs[1].Shin, _armL, _armR), e.Lie * e.Lie * (3 - 2 * e.Lie), ref pos, ref quat);
            (ModelPos, ModelQuat) = (pos, quat);
            RefreshAll();
        }
        if (_eyes < 0) return;
        var eye = _world[_eyes].P;
        HeadDelta = new DVec3(eye.X * 0.8, MathX.Clamp((eye.Y - EyeY) * 0.85, -0.9, 0.3), MathX.Clamp(-(eye.Z - EyeZ) * 0.8, -0.3, 0.6));
    }

    /// <summary>Sets the wanted weights and the times of the clips; returns how fast to blend.</summary>
    private double Choose(Eva e, double dt)
    {
        var W = _want;
        var G = e.Gait;
        Array.Clear(W);
        _tIdle += dt;
        _landT += dt;
        if (e.Clip != _clip)
        {
            _clip = e.Clip;
            _clipT = 0;
        }
        else _clipT += dt;
        double rate = 9;
        bool air = e.State == EvaState.Air, micro = e.Grav < Micro;
        _tAir = air ? _tAir + dt : 0;
        var launch = Model.Clips[_jump].LaunchTime ?? 0.67;
        if (_clip is not null) rate = ChooseOnce(_clip);
        else if (e.State == EvaState.Ladder)
        {
            W[_ladder] = 1;
            SetTime(_ladder, G.Phase * Model.Clips[_ladder].Duration);
            rate = 40;
        }
        else if (e.JumpT >= 0)
        {
            W[_jump] = 1;
            SetTime(_jump, launch * (0.3 + 0.7 * (1 - e.JumpT / Eva.JumpWindup)));
            rate = 22;
        }
        else if (micro && (air ? !_jumped : G.Speed > 0.12)) W[_hop] = 1;
        else if (air)
        {
            W[_air] = 1;
            if (_tAir < 0.16) SetTime(_jump, Math.Min(Model.Clips[_jump].Duration, launch + _tAir * 0.2));
            rate = 7 + 6 * MathX.Smoothstep(0, 0.25, _tAir);
        }
        else
        {
            double move = G.Move, turn = MathX.Smoothstep(0.12, 0.5, Math.Abs(e.Turn)) * (1 - move);
            W[_walk] = move * (1 - G.Lope);
            W[_lope] = move * G.Lope;
            W[e.Turn > 0 ? _turnLeft : _turnRight] = turn;
            W[_idle] = Math.Max(0, 1 - move - turn);
            var length = Model.Clips[_land].Duration;
            var land = _landW * (1 - MathX.Smoothstep(0.35, 0.95, _landT / length)) * (1 - 0.75 * move);
            if (_landT < length && land > 0.01)
            {
                for (var i = 0; i < W.Length; i++) W[i] *= 1 - land;
                W[_land] = land;
                SetTime(_land, _landT);
                rate = 26;
            }
        }
        if (!air) _jumped = e.JumpT >= 0;

        SetTime(_idle, _tIdle);
        var phase = e.Backward ? 1 - G.Phase : G.Phase;
        SetTime(_walk, Warp(phase, G.Right, 0.5) * Model.Clips[_walk].Duration);
        SetTime(_lope, Warp(phase, G.Right, K.LopeRightDown) * Model.Clips[_lope].Duration);
        SetTime(_hop, G.Phase * Model.Clips[_hop].Duration);
        SetTime(_air, _tAir);
        _tTurn += dt * Math.Abs(e.Turn) / 1.047;
        SetTime(_turnLeft, _tTurn);
        SetTime(_turnRight, _tTurn);
        return rate;
    }

    /// <summary>A clip played once; kneeling with the scanner consists of three.</summary>
    private double ChooseOnce(string name)
    {
        var chain = name == "kneel_scan";
        var t = _clipT;
        if (chain)
        {
            foreach (var part in KneelScan)
            {
                name = part;
                var length = Find(part) is var i and >= 0 ? Model.Clips[i].Duration : 0;
                if (t < length || part == KneelScan[^1]) break;
                t -= length;
            }
        }
        var clip = Find(name);
        if (clip < 0) _want[_idle] = 1;
        else
        {
            _want[clip] = 1;
            SetTime(clip, t);
        }
        return chain && _clipT > 0.3 ? 60 : 9;
    }

    /// <summary>Mixes the clips in use into NodePos and NodeQuat, as the AnimationMixer of three.js does.</summary>
    private void Blend()
    {
        var m = Model;
        Array.Clear(_sumPos);
        Array.Clear(_sumQuat);
        for (var c = 0; c < m.Clips.Length; c++)
        {
            var weight = _use[c];
            if (weight <= 0) continue;
            foreach (var track in m.Clips[c].Tracks)
            {
                var n = track.Node;
                if (track.Rotation)
                {
                    var q = SampleQuat(track, _time[c]);
                    var before = _sumQuat[n];
                    _sumQuat[n] = before + weight;
                    NodeQuat[n] = before == 0 ? q : Slerp(NodeQuat[n], q, weight / _sumQuat[n]);
                }
                else
                {
                    var p = SamplePos(track, _time[c]);
                    var before = _sumPos[n];
                    _sumPos[n] = before + weight;
                    NodePos[n] = before == 0 ? p : Mix(NodePos[n], p, weight / _sumPos[n]);
                }
            }
        }
        for (var n = 0; n < m.Count; n++)
        {
            // What the clips leave open comes from the rest pose.
            if (!_tracked[n * 2] || _sumPos[n] == 0) NodePos[n] = m.RestPos[n];
            else if (_sumPos[n] < 1) NodePos[n] = Mix(NodePos[n], m.RestPos[n], 1 - _sumPos[n]);
            if (!_tracked[n * 2 + 1] || _sumQuat[n] == 0) NodeQuat[n] = m.RestQuat[n];
            else if (_sumQuat[n] < 1) NodeQuat[n] = Slerp(NodeQuat[n], m.RestQuat[n], 1 - _sumQuat[n]);
        }
    }

    private static DVec3 Mix(in DVec3 a, in DVec3 b, double t) => a * (1 - t) + b * t;
    private static DQuat Slerp(in DQuat a, in DQuat b, double t) => a == b ? a : a.Slerp(b, t);

    /// <summary>The key after t: 0 = before the first, Length = behind the last.</summary>
    private static int KeyAfter(float[] times, double t)
    {
        int low = 0, high = times.Length;
        while (low < high)
        {
            var middle = (low + high) >> 1;
            if (t < times[middle]) high = middle;
            else low = middle + 1;
        }
        return low;
    }

    private static DVec3 SamplePos(FigureTrack track, double t)
    {
        var i = KeyAfter(track.Times, t);
        if (i == 0) return Key(0);
        if (i == track.Times.Length) return Key(i - 1);
        double t0 = track.Times[i - 1], t1 = track.Times[i];
        return Mix(Key(i - 1), Key(i), (t - t0) / (t1 - t0));

        DVec3 Key(int k) => new(track.Values[k * 3], track.Values[k * 3 + 1], track.Values[k * 3 + 2]);
    }

    private static DQuat SampleQuat(FigureTrack track, double t)
    {
        var i = KeyAfter(track.Times, t);
        if (i == 0) return Key(0);
        if (i == track.Times.Length) return Key(i - 1);
        double t0 = track.Times[i - 1], t1 = track.Times[i];
        return Slerp(Key(i - 1), Key(i), (t - t0) / (t1 - t0));

        DQuat Key(int k) => new(track.Values[k * 4], track.Values[k * 4 + 1], track.Values[k * 4 + 2], track.Values[k * 4 + 3]);
    }

    // ---------- Skeleton ----------

    /// <summary>Calculates the frames of a node and everything below it.</summary>
    private void Refresh(int node)
    {
        for (var i = node; i <= Model.Last[node]; i++)
        {
            var local = Frame.From(NodePos[i], NodeQuat[i], Model.RestScale[i]);
            _world[i] = Parent(i).Times(local);
        }
    }

    private Frame Parent(int node) => Model.Parents[node] is var p and >= 0 ? _world[p] : Frame.From(ModelPos, ModelQuat, DVec3.One);

    private void RefreshAll()
    {
        for (var i = 0; i < Model.Count; i = Model.Last[i] + 1) Refresh(i);
    }

    /// <summary>Extra rotation on top of the clips.</summary>
    private void Rot(int node, in DVec3 axis, double angle)
    {
        if (node >= 0 && angle != 0) NodeQuat[node] = DQuat.FromAxisAngle(axis, angle) * NodeQuat[node];
    }

    /// <summary>
    /// Co-op: on the back. The backpack holds the upper body up, arms and legs lie loosely beside it. Also for the figures of
    /// the crew. nodes: rotations after the clips; pos and quat: the node above the skeleton; e: 0…1.
    /// </summary>
    public static void LayDown(DQuat[] nodes, in LieBones bones, double e, ref DVec3 pos, ref DQuat quat)
    {
        DVec3 X = DVec3.UnitX, Z = DVec3.UnitZ;
        quat = DQuat.FromAxisAngle(X, e * 1.58) * quat;
        // Flat on the backpack, legs to the ground.
        pos = new DVec3(pos.X, 0.352 * e, pos.Z);
        Turn(bones.Head, X, 0.22);
        Turn(bones.ThighL, X, 0.1);
        Turn(bones.ShinL, X, -0.8);
        Turn(bones.ThighR, X, -0.15);
        Turn(bones.ThighR, Z, 0.1);
        Turn(bones.ShinR, X, -0.14);
        Turn(bones.ArmL, X, -0.35);
        Turn(bones.ArmL, Z, -0.5);
        Turn(bones.ArmR, X, -0.3);
        Turn(bones.ArmR, Z, 0.35);

        void Turn(int node, in DVec3 axis, double angle)
        {
            if (node >= 0) nodes[node] = DQuat.FromAxisAngle(axis, angle * e) * nodes[node];
        }
    }

    /// <summary>Sets the rotation of a bone in the axes of the figure.</summary>
    private void SetWorldQuat(int node, in DQuat q)
    {
        NodeQuat[node] = Parent(node).Quat.Inverse() * q;
        Refresh(node);
    }

    /// <summary>Two-bone chain a–b–c to a target: bends first, then turns. The joint points to the side of the pole.</summary>
    private void Solve(int a, int b, int c, in DVec3 target, in DVec3 pole)
    {
        DVec3 pa = _world[a].P, pb = _world[b].P, pc = _world[c].P;
        double la = pa.DistanceTo(pb), lb = pb.DistanceTo(pc), d = MathX.Clamp(pa.DistanceTo(target), Math.Abs(la - lb) + 0.02, (la + lb) * 0.998);
        DVec3 u = (pb - pa).Normalized(), v = (pc - pb).Normalized();
        var now = Math.Acos(MathX.Clamp(u.Dot(v), -1, 1));
        var want = Math.PI - Math.Acos(MathX.Clamp((la * la + lb * lb - d * d) / (2 * la * lb), -1, 1));
        var n = u.Cross(v);
        if (n.LengthSq < 1e-5) n = pole.Cross(u);
        if (n.LengthSq < 1e-8) return;
        SetWorldQuat(b, DQuat.FromAxisAngle(n.Normalized(), want - now) * _world[b].Quat);
        pc = _world[c].P;
        SetWorldQuat(a, DQuat.FromUnitVectors((pc - pa).Normalized(), (target - pa).Normalized()) * _world[a].Quat);
    }

    // ---------- On top of the clips ----------

    /// <summary>Upper body to the view, leaning against acceleration, eyes, eyelids, tether.</summary>
    private void Layers(Eva e, double dt)
    {
        DVec3 X = DVec3.UnitX, Y = DVec3.UnitY, Z = DVec3.UnitZ;
        var inverse = e.Quat.Inverse();
        double free = _clip is not null || e.State == EvaState.Ladder ? 0 : 1;
        var f = e.Fwd.Rotate(inverse);
        var angle = Math.Atan2(-f.X, -f.Z);
        // The view has turned too far around: the head stays with the body.
        var reach = 1 - MathX.Smoothstep(1.7, 2.4, Math.Abs(angle));
        var yaw = MathX.Clamp(angle, -1.15, 1.15) * free * (e.Backward ? 0.6 : 1) * reach;
        _yaw = MathX.Damp(_yaw, yaw, 9, dt);
        _pitch = MathX.Damp(_pitch, MathX.Clamp(e.Pitch, -0.8, 0.7) * free * reach, 9, dt);
        Rot(_spine, Y, _yaw * 0.18);
        Rot(_chest, Y, _yaw * 0.26);
        Rot(_chest, X, _pitch * 0.16);
        Rot(_neck, Y, _yaw * 0.24);
        Rot(_neck, X, _pitch * 0.2);
        Rot(_head, Y, _yaw * 0.26);
        Rot(_head, X, _pitch * 0.34);

        var accel = e.Accel.Rotate(inverse);
        double s = 0.5 / (e.Grav + 2.2), on = e.Grounded ? 1 : 0.15;
        _leanX = MathX.Damp(_leanX, MathX.Clamp(accel.Z * s, -0.26, 0.2) * on, 7, dt);
        _leanZ = MathX.Damp(_leanZ, MathX.Clamp(-accel.X * s, -0.2, 0.2) * on, 7, dt);
        Rot(_spine, X, _leanX * 0.55);
        Rot(_spine, Z, _leanZ * 0.55);
        ModelQuat = DQuat.FromEuler(_leanX * 0.45 - e.Tilt, 0, _leanZ * 0.45);
        Rot(_chest, X, -0.006 * Math.Sin(e.BreathPhase * 6.283) * (1 + e.Exertion));

        // Eyes: small jumps, follow the view.
        _glanceT -= dt;
        if (_glanceT < 0)
        {
            _glanceT = 0.7 + g.Rng.Next() * 2.2;
            _glanceX = (g.Rng.Next() - 0.5) * 0.09;
            _glanceY = (g.Rng.Next() - 0.5) * 0.2;
        }
        TurnEye(_eyeL);
        TurnEye(_eyeR);
        _blinkT -= dt;
        if (_blinkT < -0.16) _blinkT = 1.8 + g.Rng.Next() * 4.5;
        Blink = _blinkT < 0 ? Math.Sin(-_blinkT / 0.16 * Math.PI) : 0;

        // Tether: damped pendulum, its frequency ∝ √(g/l).
        if (_tether < 0) return;
        double w2 = (e.Grav + 0.25) / 0.16, h = Math.Min(dt, 0.033), fade = Math.Exp(-2.2 * h);
        _swingVx = (_swingVx + (-_swingX * w2 + accel.Z * 2.6) * h) * fade;
        _swingVz = (_swingVz + (-_swingZ * w2 - accel.X * 2.6) * h) * fade;
        _swingX = MathX.Clamp(_swingX + _swingVx * h, -0.9, 0.9);
        _swingZ = MathX.Clamp(_swingZ + _swingVz * h, -0.1, 0.8);
        Rot(_tether, X, _swingX);
        Rot(_tether, Z, _swingZ);

        void TurnEye(int eye)
        {
            Rot(eye, Y, MathX.Clamp(yaw - _yaw * 0.94, -0.35, 0.35) + _glanceY);
            Rot(eye, X, _pitch * 0.25 + _glanceX);
        }
    }

    // ---------- Feet ----------

    /// <summary>How much the clip wants foot i on the ground at this moment, 0…1.</summary>
    private double Contact(int i, Eva e)
    {
        var both = _w[_walk] + _w[_lope];
        if (both < 0.05) return 1;
        var G = e.Gait;
        var phase = e.Backward ? 1 - G.Phase : G.Phase;
        double a = Warp(phase, G.Right, 0.5), l = Warp(phase, G.Right, K.LopeRightDown);
        var walk = i == 1 ? Within(a, 0.5, 0.5 + K.WalkOn) : Within(a, 0, K.WalkOn);
        var lope = i == 1 ? Within(l, K.LopeRightDown, K.LopeRightUp) : Within(l, 0, K.LopeLeftUp);
        both = Math.Min(1, both);
        return 1 - both + both * (walk + (lope - walk) * G.Lope);

        static double Within(double p, double from, double to) => p >= from - 0.004 && p <= to ? 1 : 0;
    }

    /// <summary>
    /// The ball of the foot sticks to the ground while it carries weight (the heel may roll off), the stride is fitted to
    /// the true speed, the pelvis follows the lower foot.
    /// </summary>
    private void Feet(Eva e, double dt)
    {
        var G = e.Gait;
        var hopPhase = (G.Phase - HopDown + 1) % 1;
        var hop = (hopPhase < HopLength ? hopPhase / HopLength - 0.5 : 0.5 - MathX.Smoothstep(0, 1, (hopPhase - HopLength) / (1 - HopLength)))
            * Math.Min(0.62, G.Speed * HopTime) * _w[_hop] * (e.Backward ? -1 : 1);
        ModelPos = new DVec3(0, Pelvis, 0);
        RefreshAll();

        var terrain = e.Grounded ? g.Terrain : null;
        double low = 0, need = 0, move = Math.Min(1, _w[_walk] + _w[_lope]);
        var ratio = 1 + (MathX.Clamp(G.Stride / (K.WalkStride + (K.LopeStride - K.WalkStride) * G.Lope), 0.55, 1.45) - 1) * move * G.Move;
        var onMesh = e.FloorSurface is Surface.Metal or Surface.Rock;
        var toFigure = e.Quat.Inverse();
        for (var i = 0; i < 2; i++)
        {
            var l = _legs[i];
            DVec3 a = _world[l.Ankle].P, toe = _world[l.Toe].P;
            var lift = Math.Min(a.Y - RestAnkle, toe.Y - RestToe) - Pelvis;
            var p = terrain is not null ? (1 - MathX.Smoothstep(0.03, 0.085, lift)) * Contact(i, e) : 0;
            l.Plant = MathX.Damp(l.Plant, p, p > l.Plant ? 45 : 22, dt);
            if (terrain is null)
            {
                l.Locked = false;
                l.Off = MathX.Damp(l.Off, 0, 12, dt);
                l.Dx = MathX.Damp(l.Dx, 0, 12, dt);
                l.Dz = MathX.Damp(l.Dz, 0, 12, dt);
                a.X += l.Dx;
                a.Z += l.Dz + hop;
                l.Pos = a;
                continue;
            }
            double tx = toe.X - a.X, tz = toe.Z - a.Z;
            a.Z = a.Z * ratio + hop;
            Hold(l, a, tx, tz, p, e, toFigure);
            if (!l.Locked)
            {
                l.Dx = MathX.Damp(l.Dx, 0, 9, dt);
                l.Dz = MathX.Damp(l.Dz, 0, 9, dt);
            }
            a.X += l.Dx;
            a.Z += l.Dz;

            var under = new DVec3(a.X + tx * 0.5, 0, a.Z + tz * 0.5).Rotate(e.Quat) + e.Pos;
            l.Off = MathX.Damp(l.Off, onMesh ? 0 : MathX.Clamp(-terrain.Altitude(under) - e.VisOff, -0.45, 0.45), 24, dt);
            l.Normal = onMesh ? DVec3.UnitY : l.Normal.Lerp(terrain.NormalAt(under, 0.16).Rotate(toFigure), 1 - Math.Exp(-16 * dt)).Normalized();
            a.Y += l.Off * Math.Max(l.Plant, 0.35) - Pelvis;
            a.Y = Math.Max(a.Y, l.Off + RestAnkle - 0.012);
            l.Pos = a;
            low = Math.Min(low, l.Off * Math.Max(l.Plant, G.Move < 0.2 ? 1 : 0));

            // If the stretched leg is too short, the pelvis sinks.
            const double length = 0.808;
            var hip = _world[l.Thigh].P;
            double hx = a.X - hip.X, hz = a.Z - hip.Z;
            need = Math.Max(need, (hip.Y - Pelvis - a.Y - Math.Sqrt(Math.Max(0.09, length * length - hx * hx - hz * hz))) * MathX.Smoothstep(0.3, 0.8, l.Plant));
        }
        Pelvis = MathX.Damp(Pelvis, terrain is not null ? Math.Max(-0.34, Math.Min(low, -need)) : 0, 14, dt);
        if (terrain is null && (e.State == EvaState.Ladder || _clip is not null)) return;

        foreach (var l in _legs)
        {
            var foot = _world[l.Ankle].Quat;
            if (_world[l.Ankle].P.DistanceToSq(l.Pos) > 1e-7)
            {
                Solve(l.Thigh, l.Shin, l.Ankle, l.Pos, new DVec3(0, 0, -1));
                SetWorldQuat(l.Ankle, foot);
            }
            if (l.Plant > 0.02) SetWorldQuat(l.Ankle, DQuat.Identity.Slerp(DQuat.FromUnitVectors(DVec3.UnitY, l.Normal), l.Plant * 0.9) * foot);
        }
    }

    /// <summary>The ball of the foot stays where it is until the clip lifts it or it is too far away.</summary>
    private static void Hold(Leg l, in DVec3 a, double tx, double tz, double p, Eva e, in DQuat toFigure)
    {
        if (p <= 0.6)
        {
            l.Locked = false;
            return;
        }
        if (!l.Locked)
        {
            l.Locked = true;
            l.Lock = new DVec3(a.X + tx + l.Dx, 0, a.Z + tz + l.Dz).Rotate(e.Quat) + e.Pos;
        }
        var b = (l.Lock - e.Pos).Rotate(toFigure);
        double dx = b.X - a.X - tx, dz = b.Z - a.Z - tz;
        if (MathX.Hypot(dx, dz) > 0.3) l.Locked = false;
        else (l.Dx, l.Dz) = (dx, dz);
    }

    // ---------- Arms ----------

    /// <summary>After the feet, before the camera.</summary>
    public void Arms(Eva e, double dt)
    {
        if (!Ready) return;
        HoldScanner(e, dt);
        HoldCargo(e, dt);
    }

    /// <summary>Raises the scanner in the right hand before the chest.</summary>
    private void HoldScanner(Eva e, double dt)
    {
        var on = HasScanner && e.Clip is null && g.Get<IScan>("scan")?.Active == true;
        _scan = MathX.Damp(_scan, on ? 1 : 0, on ? 7 : 5, dt);
        ScannerVisible = HasScanner && (_scan > 0.05 || e.Clip?.StartsWith("kneel_scan", StringComparison.Ordinal) == true);
        if (_scan < 0.02 || _tool < 0) return;
        var first = e.View == "first";
        var hand = _world[_handR];
        var hold = new DVec3(first ? 0.15 : 0.13, (first ? 1.36 : 1.3) + 0.32 * _pitch, (first ? -0.52 : -0.47) + 0.1 * Math.Abs(_pitch)).RotateAxisAngle(DVec3.UnitY, _yaw * 0.7);
        Solve(_armR, _forearmR, _handR, hand.P.Lerp(hold, _scan), new DVec3(0.55, -0.8, 0.25));
        var turn = DQuat.FromAxisAngle(DVec3.UnitY, _yaw * 0.8) * DQuat.FromAxisAngle(DVec3.UnitX, _pitch * 0.8 + 0.12) * NodeQuat[_tool].Inverse();
        SetWorldQuat(_handR, hand.Quat.Slerp(turn, _scan));
    }

    /// <summary>Carried at the side like a suitcase, the arm away from the leg.</summary>
    private void HoldCargo(Eva e, double dt)
    {
        _load = MathX.Damp(_load, Cargo is not null && e.Clip is null && e.State != EvaState.Ladder ? 1 : 0, 8, dt);
        CargoVisible = Cargo is not null && e.State != EvaState.Ladder;
        if (Cargo is null) return;
        var w = _load;
        var swing = Math.Sin((e.Gait.Phase + 0.25) * 6.283) * e.Gait.Move;
        if (w > 0.02)
        {
            var hand = _world[_handL];
            // In first person a look down shows the cargo.
            var hold = new DVec3(-0.2 - Cargo.HalfWidth, 0.88 + Pelvis - 0.012 * Math.Abs(swing), (e.View == "first" ? -0.27 : -0.1) - 0.05 * swing);
            Solve(_armL, _forearmL, _handL, hand.P.Lerp(hold, w), new DVec3(-0.35, -0.2, 0.9));
            SetWorldQuat(_handL, hand.Quat.Slerp(DQuat.FromAxisAngle(DVec3.UnitX, 0.12 * w) * hand.Quat, w));
        }
        // The right hand hangs loosely beside, instead of holding something that is not there.
        var v = w * (1 - Math.Min(1, _scan * 4)) * (e.Grounded ? 0.85 : 0.4);
        if (v > 0.02)
        {
            var hand = _world[_handR];
            Solve(_armR, _forearmR, _handR, hand.P.Lerp(new DVec3(0.3, 0.86 + Pelvis, -0.05 + 0.13 * swing), v), new DVec3(0.35, -0.2, 0.9));
            SetWorldQuat(_handR, hand.Quat);
        }
        CargoPos = _world[_handL].P - new DVec3(0, 0.085, 0);
        CargoQuat = DQuat.FromAxisAngle(DVec3.UnitX, MathX.Clamp(_swingX * 0.3, -0.2, 0.2)) * DQuat.FromAxisAngle(DVec3.UnitZ, MathX.Clamp(_swingZ * 0.3 - 0.03, -0.15, 0.15));
    }

    // ---------- Frame ----------

    public void Update(double dt)
    {
        if (!Ready || Stage is not { } stage || dt <= 0) return;
        stage.T += dt;
        var clip = Find(stage.Clip);
        Array.Clear(_use);
        if (clip >= 0)
        {
            _use[clip] = 1;
            SetTime(clip, stage.T);
        }
        Blend();
        ModelPos = DVec3.Zero;
        ModelQuat = DQuat.Identity;
        RefreshAll();
    }

    public void Late(double dt)
    {
        var e = g.Get<Eva>("eva");
        Visible = Ready && e is not null && (Stage is not null || (g.Mode == "eva" && e.Active));
        if (!Visible) return;
        FirstPerson = Stage is null && e!.View == "first";
        (RootPos, RootQuat) = Stage is { } stage ? (stage.Pos, stage.Quat) : (e!.Pos.AddScaled(e.Up, e.VisOff), e.Quat);
        _gold = MathX.Damp(_gold, e!.Visor ? 1 : 0, 5, dt == 0 ? 0.016 : dt);
        SpotsVisible = Stage is null && e.State != EvaState.Ladder && g.Terrain is not null;
        if (SpotsVisible) Shadow(e);
        if (Stage is null && !FirstPerson && e.Lamp && _lampL >= 0 && _lampR >= 0) MoveLamps(e);
    }

    /// <summary>Dark spots where feet and body keep the light of the sky away from the ground.</summary>
    private void Shadow(Eva e)
    {
        double h = e.Grounded ? 0 : Math.Max(0, g.Terrain!.Altitude(e.Pos)), far = 1 / (1 + h * h * 14);
        for (var i = 0; i < 2; i++)
        {
            var l = _legs[i];
            var lift = Math.Max(0, l.Pos.Y - l.Off - RestAnkle);
            Spots[i] = new ContactSpot { Pos = new DVec3(l.Pos.X, l.Off - h, l.Pos.Z - 0.045), Normal = l.Normal, Strength = 0.62 * far / (1 + lift * lift * 90) };
        }
        Spots[2] = new ContactSpot { Pos = new DVec3(0, (_legs[0].Off + _legs[1].Off) / 2 - h, 0), Normal = (_legs[0].Normal + _legs[1].Normal).Normalized(), Strength = 0.3 * far };
    }

    /// <summary>In third person the light comes from the lamps of the figure.</summary>
    private void MoveLamps(Eva e)
    {
        var dir = (e.Fwd * Math.Cos(e.Pitch * 0.8)).AddScaled(e.Up, Math.Sin(e.Pitch * 0.8) - 0.05);
        for (var i = 0; i < 2; i++)
        {
            var lamp = g.Lamps[i];
            lamp.Position = (_world[i == 0 ? _lampL : _lampR].P.Rotate(RootQuat) + RootPos - g.World.Camera).AddScaled(dir, 0.05);
            lamp.Target = lamp.Position.AddScaled(dir, 5);
        }
    }
}
