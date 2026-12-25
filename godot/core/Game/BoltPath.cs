using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the shape in src/render/bolt.ts: the jagged channel of a close stroke of lightning with its branches, as one mesh
/// of bands that the shader turns towards the camera. Lives for a single flash.
/// </summary>
/// <remarks>
/// It is part of the simulation because it draws from the random numbers of the game. The picture reads the mesh once,
/// places it at <see cref="At"/> and takes the brightness from <see cref="Level"/> every frame (uL = RefLum · 55 · Level).
/// </remarks>
public sealed class BoltPath
{
    private const int MostBranches = 8;
    private static readonly (int Step, int Side)[] Corners = [(0, -1), (0, 1), (1, 1), (0, -1), (1, 1), (1, -1)];

    private readonly Rng _rng;
    private readonly DVec3 _up, _e, _n;
    private readonly List<float> _positions = [], _directions = [], _sides = [];

    /// <param name="rng">Random numbers of the game.</param>
    /// <param name="at">True position of the middle.</param>
    /// <param name="up">Straight up at the ship.</param>
    public BoltPath(Rng rng, in DVec3 at, in DVec3 up)
    {
        _rng = rng;
        At = at;
        _up = up;
        _e = new DVec3(up.Z, 0, -up.X).Normalized();
        _n = up.Cross(_e);
        double dx = Offset() * 0.3, dy = Offset() * 0.3;
        Run(up * 1100, 120, 20, dx, dy, 1, true);
        Positions = [.. _positions];
        Directions = [.. _directions];
        Sides = [.. _sides];
    }

    /// <summary>True position of the middle; the mesh is relative to it, in reference axes.</summary>
    public DVec3 At { get; }
    /// <summary>Three values per corner, six corners per band.</summary>
    public float[] Positions { get; }
    /// <summary>Direction of the channel at each corner (aD in the shader).</summary>
    public float[] Directions { get; }
    /// <summary>Per corner: side −1 or 1, width, share of the way that is already faded (aK in the shader).</summary>
    public float[] Sides { get; }
    /// <summary>Brightness now, 0…1; not to be drawn at 0.004 and below.</summary>
    public double Level { get; internal set; }

    private double Offset() => _rng.Next() - 0.5;

    /// <summary>First the way, then bands with the mean direction at the bends: no gaps and spikes.</summary>
    private void Run(in DVec3 start, int steps, double length, double dx, double dy, double width, bool main)
    {
        var way = new List<DVec3> { start };
        var branches = new List<DVec3>();
        double bendX = 0, bendY = 0;
        for (var i = 0; i < steps; i++)
        {
            if (i % 5 == 0)
            {
                bendX = Offset() * 1.5;
                bendY = Offset() * 1.5;
                if (main)
                {
                    // The main channel returns to the vertical.
                    bendX -= way[i].Dot(_e) / 160;
                    bendY -= way[i].Dot(_n) / 160;
                }
            }
            var s = length * (0.4 + 1.2 * _rng.Next());
            var next = way[i].AddScaled(_up, -s);
            next = next.AddScaled(_e, s * (dx + bendX + Offset() * 1.7));
            next = next.AddScaled(_n, s * (dy + bendY + Offset() * 1.7));
            way.Add(next);
            if (main && i > 4 && _rng.Next() < 0.11) branches.Add(way[i]);
        }
        AddBands(way, steps, width, main);
        for (var i = 0; i < Math.Min(MostBranches, branches.Count); i++)
        {
            var count = 10 + (int)Math.Floor(_rng.Next() * 16);
            double x = Offset() * 2.4, y = Offset() * 2.4;
            Run(branches[i], count, length * 0.7, x, y, width * 0.45, false);
        }
    }

    private void AddBands(List<DVec3> way, int steps, double width, bool main)
    {
        for (var i = 0; i < steps; i++)
        {
            foreach (var (step, side) in Corners)
            {
                var at = i + step;
                var v = way[at];
                var d = (way[Math.Min(steps, at + 1)] - way[Math.Max(0, at - 1)]).Normalized();
                var f = (double)at / steps;
                _positions.AddRange([(float)v.X, (float)v.Y, (float)v.Z]);
                _directions.AddRange([(float)d.X, (float)d.Y, (float)d.Z]);
                _sides.AddRange([side, (float)(width * (1 - (main ? 0.3 : 0.8) * f)), (float)(main ? 0.4 * f : 0.35 + 0.65 * f)]);
            }
        }
    }
}
