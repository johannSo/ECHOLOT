using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the calculating part of Bubbles in src/entities/dive/snow.ts: air from the melting ice, the breakthrough and the
/// ballast. They rise, wobble and gather below the ice. Single precision as in the browser version's arrays.
/// </summary>
public sealed class DiveBubbles(GameCore g)
{
    public const int Count = 260;

    /// <summary>Position (x, y, z) relative to Origin, and radius (0 = none) with a random number per bubble (attribute aS).</summary>
    public readonly float[] Positions = new float[Count * 3], Sizes = new float[Count * 2];
    private readonly float[] _speed = new float[Count], _life = new float[Count];
    private int _last;
    private double _t;

    /// <summary>Local position the bubbles are counted from; it follows the camera in steps.</summary>
    public DVec3 Origin { get; private set; }

    public void Emit(double x, double y, double z, double radius, double spread, double speed = 0.32)
    {
        var i = _last = (_last + 1) % Count;
        Positions[i * 3] = (float)(x - Origin.X + (g.Rng.Next() - 0.5) * spread);
        Positions[i * 3 + 1] = (float)(y - Origin.Y + (g.Rng.Next() - 0.5) * spread);
        Positions[i * 3 + 2] = (float)(z - Origin.Z + (g.Rng.Next() - 0.5) * spread);
        var size = g.Rng.Next();
        Sizes[i * 2] = (float)(radius * (0.4 + 1.1 * (size * size)));
        Sizes[i * 2 + 1] = (float)g.Rng.Next();
        _speed[i] = (float)(speed * (0.7 + 0.6 * g.Rng.Next()));
        _life[i] = 14;
    }

    public void Clear()
    {
        Array.Clear(Sizes);
        Array.Clear(_life);
    }

    /// <param name="camera">Local.</param>
    /// <param name="slide">Speed at which the wall of the shaft passes; then nothing stops at the ice.</param>
    public void Update(double dt, in DVec3 camera, IceUnderside ice, double slide)
    {
        _t += dt;
        if (Origin.DistanceTo(camera) > 60)
        {
            var d = Origin - camera;
            for (var i = 0; i < Count; i++)
            {
                Positions[i * 3] = (float)(Positions[i * 3] + d.X);
                Positions[i * 3 + 1] = (float)(Positions[i * 3 + 1] + d.Y);
                Positions[i * 3 + 2] = (float)(Positions[i * 3 + 2] + d.Z);
            }
            Origin = camera;
        }
        for (var i = 0; i < Count; i++)
        {
            if (_life[i] <= 0) continue;
            _life[i] = (float)(_life[i] - dt);
            if (_life[i] <= 0)
            {
                Sizes[i * 2] = 0;
                continue;
            }
            var w = Sizes[i * 2 + 1] * 40.0;
            var x = Positions[i * 3] = (float)(Positions[i * 3] + Math.Sin(_t * 6 + w) * 0.06 * dt);
            var z = Positions[i * 3 + 2] = (float)(Positions[i * 3 + 2] + Math.Cos(_t * 5.3 + w) * 0.06 * dt);
            var y = Positions[i * 3 + 1] + (_speed[i] + slide) * dt;
            double wx = x + Origin.X, wz = z + Origin.Z;
            if (slide == 0 && MathX.Hypot(wx, wz) > 2.4)
            {
                var top = ice.HeightAt(wx, wz) - Origin.Y - 0.02;
                if (y > top)
                {
                    y = top;
                    _speed[i] = 0;
                }
            }
            Positions[i * 3 + 1] = (float)y;
        }
    }
}
