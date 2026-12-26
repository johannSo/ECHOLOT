using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// The part of the class Rig in src/game/storm.ts that needs no graphics card: three anchors and three ropes from the head
/// of a mast to them.
/// </summary>
/// <remarks>
/// The picture draws the node "anker" of props/horchposten.glb three times and the ropes as bands turned to the camera, never
/// thinner than a pixel. All positions are relative to <see cref="Mast"/> on true axes. It has to be drawn anew when
/// <see cref="Version"/> has changed, and only while <see cref="Visible"/>.
/// </remarks>
public sealed class MastRig
{
    /// <summary>Segments of a rope.</summary>
    public const int Segments = 24;

    /// <summary>Eyes at the mast: nodes a_seil_0 to a_seil_2 of props/horchposten.glb.</summary>
    private static readonly DVec3[] ModelEyes =
    [
        new(0, 4.400000095367432, -0.17800000309944153), new(-0.15415175259113312, 4.400000095367432, 0.08900132775306702),
        new(0.1541537195444107, 4.400000095367432, 0.08899793028831482),
    ];

    private static readonly int[][] Orders = [[0, 1, 2], [1, 2, 0], [2, 0, 1], [0, 2, 1], [2, 1, 0], [1, 0, 2]];

    private readonly GameCore g;
    private readonly DVec3 _up;
    private readonly DVec3[] _rel = new DVec3[3], _out = new DVec3[3], _side = new DVec3[3], _eyes = new DVec3[3];
    private readonly double[] _k = new double[3], _slack = [1.05, 1.05, 1.05];
    private readonly double[,] _ground = new double[3, Segments + 1];
    private bool _first = true;

    /// <summary>modelEyes false: ropes at the height of <see cref="StormRules.Eye"/>, as before the model is loaded.</summary>
    internal MastRig(GameCore game, in DVec3 mast, IReadOnlyList<DVec3> anchors, double heading, bool modelEyes = true)
    {
        g = game;
        Mast = mast;
        _up = mast.Normalized();
        for (var w = 0; w < 3; w++)
        {
            _rel[w] = anchors[w] - mast;
            _out[w] = _rel[w].AddScaled(_up, -_rel[w].Dot(_up)).Normalized();
            _side[w] = _up.Cross(_out[w]);
            _eyes[w] = (_out[w] * 0.18).AddScaled(_up, StormRules.Eye);
            for (var i = 0; i <= Segments; i++) _ground[w, i] = GroundAt(_rel[w] * ((double)i / Segments) + mast);
        }
        if (modelEyes) TurnEyes(heading);
    }

    public DVec3 Mast { get; }
    public bool Visible { get; internal set; } = true;
    public int Version { get; private set; }
    /// <summary>Feet and orientation of the three anchors.</summary>
    public DVec3[] AnchorPos { get; } = new DVec3[3];
    public DQuat[] AnchorQuat { get; } = [DQuat.Identity, DQuat.Identity, DQuat.Identity];
    /// <summary>Points of a rope from the mast to the anchor: [rope · (Segments + 1) + i], and the direction there.</summary>
    public DVec3[] Points { get; } = new DVec3[3 * (Segments + 1)];
    public DVec3[] Tangents { get; } = new DVec3[3 * (Segments + 1)];

    private double GroundAt(in DVec3 p)
    {
        if (g.Ground is not { } terrain) return 0;
        var dir = p.Normalized();
        return (dir * (g.World.Ref.R + terrain.HeightAt(dir)) - Mast).Dot(_up);
    }

    /// <summary>Turns the eyes with the course of the mast and gives each to the nearest anchor.</summary>
    private void TurnEyes(double heading)
    {
        var (east, north) = MathX.EastNorth(_up);
        var turn = MathX.LookQuat((north * Math.Cos(heading)).AddScaled(east, Math.Sin(heading)), _up);
        var eyes = ModelEyes.Select(e => e.Rotate(turn)).ToArray();
        var best = -9.0;
        foreach (var order in Orders)
        {
            double sum = 0;
            for (var i = 0; i < 3; i++) sum += eyes[order[i]].Dot(_out[i]);
            if (sum <= best) continue;
            best = sum;
            for (var i = 0; i < 3; i++) _eyes[i] = eyes[order[i]];
        }
    }

    internal void Update(Storm s, double dt)
    {
        Visible = true;
        var busy = _first || s.Stir > 0.004;
        for (var i = 0; i < 3; i++)
        {
            double to = s.Fixed[i] ? 1 : 0, was = _k[i];
            _k[i] = _first ? to : to > was ? Math.Min(1, was + dt / 0.55) : to;
            if (_k[i] != was) busy = true;
            _slack[i] = 1.05 - 0.0494 * MathX.Smoothstep(0.25, 1, _k[i]);
        }
        if (!busy) return;
        _first = false;
        Version++;
        for (var i = 0; i < 3; i++) PutAnchor(i);
        for (var w = 0; w < 3; w++) Hang(s, w);
    }

    /// <summary>Lying ready → driven in, leaning away from the mast a little.</summary>
    private void PutAnchor(int i)
    {
        double k = _k[i], e = k * k * (3 - 2 * k);
        var upright = DQuat.FromUnitVectors(DVec3.UnitY, _up) * DQuat.FromAxisAngle(DVec3.UnitY, i * 1.9 + 0.4);
        AnchorQuat[i] = DQuat.FromAxisAngle(_side[i], 1.42 + (0.2 - 1.42) * e) * upright;
        AnchorPos[i] = _rel[i].AddScaled(_up, 0.07 * (1 - e) + 0.12 * Math.Sin(Math.PI * k));
    }

    private void Hang(Storm s, int w)
    {
        var e = _k[w];
        var tip = _eyes[w].Rotate(s.MastTurn).AddScaled(_up, s.Lift());
        var foot = _rel[w].AddScaled(_up, 0.1 + 0.25 * e).AddScaled(_out[w], 0.35 - 0.28 * e);
        var chord = foot.DistanceTo(tip);
        // A rope that creaks flaps.
        var flap = g.Crew?.Ropes.Stir(w) ?? 0;
        var length = Math.Max(chord * 1.0004, e > 0.99 && s.Lean < 0.05 ? chord * (1.0006 + 0.006 * flap) : MathX.Hypot(_rel[w].Length, StormRules.Eye) * _slack[w]);
        var sag = Math.Sqrt(0.375 * chord * (length - chord));
        var loose = MathX.Smoothstep(0.35, 1.4, sag);
        double swing = s.Stir * (0.022 + 0.32 * loose), f = 9.5 - 6.8 * loose, t = g.Time;
        var first = w * (Segments + 1);
        for (var i = 0; i <= Segments; i++)
        {
            double u = (double)i / Segments, m = 4 * u * (1 - u);
            var y = swing * Math.Sin(Math.PI * u) * Math.Sin(t * f + w * 2.1) + swing * 0.4 * Math.Sin(2 * Math.PI * u) * Math.Sin(t * f * 1.9 + w);
            // A slack rope lies on the ground in curves.
            var p = tip.Lerp(foot, u).AddScaled(_up, -sag * m).AddScaled(_side[w], y + loose * 0.35 * Math.Sin(u * 9 + w) * m);
            var along = MathX.Clamp(p.Dot(_out[w]) / _rel[w].Dot(_out[w]), 0, 1) * Segments;
            var j = Math.Min(Segments - 1, (int)Math.Floor(along));
            var ground = _ground[w, j] + (_ground[w, j + 1] - _ground[w, j]) * (along - j) + 0.012;
            var height = p.Dot(_up);
            Points[first + i] = height < ground ? p.AddScaled(_up, ground - height) : p;
        }
        for (var i = 0; i <= Segments; i++) Tangents[first + i] = (Points[first + Math.Min(Segments, i + 1)] - Points[first + Math.Max(0, i - 1)]).Normalized();
    }
}
