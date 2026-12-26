using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// The skeleton of a person in a suit: mixes clips as the AnimationMixer of three.js does, and bends arms and legs to a target. Used by the
/// own figure (<see cref="AstronautPose"/>) and by those of the crew. All in the axes of the figure (origin = feet).
/// </summary>
public sealed class FigureRig
{
    /// <summary>Per node and kind (position, rotation): weight so far; Tracked: some clip moves it.</summary>
    private readonly double[] _sumPos, _sumQuat;
    private readonly bool[] _tracked;

    public FigureRig(FigureModel model)
    {
        Model = model;
        NodePos = [.. model.RestPos];
        NodeQuat = [.. model.RestQuat];
        World = new Frame[model.Count];
        W = new double[model.Clips.Length];
        Want = new double[W.Length];
        Use = new double[W.Length];
        Time = new double[W.Length];
        _sumPos = new double[model.Count];
        _sumQuat = new double[model.Count];
        _tracked = new bool[model.Count * 2];
        foreach (var clip in model.Clips) foreach (var track in clip.Tracks) _tracked[track.Node * 2 + (track.Rotation ? 1 : 0)] = true;
    }

    public FigureModel Model { get; }
    /// <summary>Pose of every node of the model, relative to its parent.</summary>
    public DVec3[] NodePos { get; }
    public DQuat[] NodeQuat { get; }
    /// <summary>Between root and skeleton: sunken pelvis and leaning.</summary>
    public DVec3 ModelPos;
    public DQuat ModelQuat = DQuat.Identity;
    /// <summary>Every node in the axes of the figure, valid after Refresh.</summary>
    internal Frame[] World { get; }
    /// <summary>Per clip: weight as it fades, weight wanted, share in use, time in s.</summary>
    internal double[] W { get; }
    internal double[] Want { get; }
    internal double[] Use { get; }
    internal double[] Time { get; }

    /// <summary>Columns of a rotation matrix and a position. Matrices, not quaternions: the keys are not exactly of unit length.</summary>
    internal struct Frame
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

    // ---------- Clips ----------

    internal int Find(string clip)
    {
        for (var i = 0; i < Model.Clips.Length; i++) if (Model.Clips[i].Name == clip) return i;
        return -1;
    }

    internal void SetTime(int clip, double t)
    {
        var c = Model.Clips[clip];
        Time[clip] = c.Loop ? (t % c.End + c.End) % c.End : MathX.Clamp(t, 0, c.End - 1e-4);
    }

    /// <summary>Bends the phase of a clip so that the right foot comes down at "to" instead of "from".</summary>
    internal static double Warp(double p, double from, double to) => p < from ? p / from * to : to + (p - from) / (1 - from) * (1 - to);

    /// <summary>Weights move towards those wanted; the shares in use follow from them. k: 1 = at once.</summary>
    internal void Fade(double k, int idle)
    {
        var sum = 0.0;
        for (var i = 0; i < W.Length; i++)
        {
            W[i] += (Want[i] - W[i]) * k;
            if (W[i] < 0.002 && Want[i] == 0) W[i] = 0;
            sum += W[i];
        }
        for (var i = 0; i < W.Length; i++) Use[i] = sum > 0 ? W[i] / sum : i == idle ? 1 : 0;
    }

    /// <summary>Mixes the clips in use into NodePos and NodeQuat, as the AnimationMixer of three.js does.</summary>
    internal void Blend()
    {
        var m = Model;
        Array.Clear(_sumPos);
        Array.Clear(_sumQuat);
        for (var c = 0; c < m.Clips.Length; c++)
        {
            var weight = Use[c];
            if (weight <= 0) continue;
            foreach (var track in m.Clips[c].Tracks)
            {
                var n = track.Node;
                if (track.Rotation)
                {
                    var q = SampleQuat(track, Time[c]);
                    var before = _sumQuat[n];
                    _sumQuat[n] = before + weight;
                    NodeQuat[n] = before == 0 ? q : Slerp(NodeQuat[n], q, weight / _sumQuat[n]);
                }
                else
                {
                    var p = SamplePos(track, Time[c]);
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
    internal void Refresh(int node)
    {
        for (var i = node; i <= Model.Last[node]; i++)
        {
            var local = Frame.From(NodePos[i], NodeQuat[i], Model.RestScale[i]);
            World[i] = Parent(i).Times(local);
        }
    }

    private Frame Parent(int node) => Model.Parents[node] is var p and >= 0 ? World[p] : Frame.From(ModelPos, ModelQuat, DVec3.One);

    internal void RefreshAll()
    {
        for (var i = 0; i < Model.Count; i = Model.Last[i] + 1) Refresh(i);
    }

    /// <summary>Extra rotation on top of the clips.</summary>
    internal void Rot(int node, in DVec3 axis, double angle)
    {
        if (node >= 0 && angle != 0) NodeQuat[node] = DQuat.FromAxisAngle(axis, angle) * NodeQuat[node];
    }

    /// <summary>Sets the rotation of a bone in the axes of the figure.</summary>
    internal void SetWorldQuat(int node, in DQuat q)
    {
        NodeQuat[node] = Parent(node).Quat.Inverse() * q;
        Refresh(node);
    }

    /// <summary>Two-bone chain a–b–c to a target: bends first, then turns. The joint points to the side of the pole.</summary>
    internal void Solve(int a, int b, int c, in DVec3 target, in DVec3 pole)
    {
        DVec3 pa = World[a].P, pb = World[b].P, pc = World[c].P;
        double la = pa.DistanceTo(pb), lb = pb.DistanceTo(pc), d = MathX.Clamp(pa.DistanceTo(target), Math.Abs(la - lb) + 0.02, (la + lb) * 0.998);
        DVec3 u = (pb - pa).Normalized(), v = (pc - pb).Normalized();
        var now = Math.Acos(MathX.Clamp(u.Dot(v), -1, 1));
        var want = Math.PI - Math.Acos(MathX.Clamp((la * la + lb * lb - d * d) / (2 * la * lb), -1, 1));
        var n = u.Cross(v);
        if (n.LengthSq < 1e-5) n = pole.Cross(u);
        if (n.LengthSq < 1e-8) return;
        SetWorldQuat(b, DQuat.FromAxisAngle(n.Normalized(), want - now) * World[b].Quat);
        pc = World[c].P;
        SetWorldQuat(a, DQuat.FromUnitVectors((pc - pa).Normalized(), (target - pa).Normalized()) * World[a].Quat);
    }
}
