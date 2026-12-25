namespace Echolot.Core.Maths;

/// <summary>mulberry32, digit for digit the generator of tests/baseline/env.mjs. Replaces every Math.random().</summary>
public sealed class Rng(uint seed)
{
    private uint _state = seed;

    /// <summary>Next number in [0, 1).</summary>
    public double Next()
    {
        unchecked
        {
            _state += 0x6d2b79f5;
            var t = (_state ^ (_state >> 15)) * (1 | _state);
            t = (t + (t ^ (t >> 7)) * (61 | t)) ^ t;
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }
}
