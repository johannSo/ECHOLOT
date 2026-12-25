namespace Echolot.Core.Game;

/// <summary>Port of src/render/quality.ts: all knobs of the three quality levels in one place.</summary>
public sealed record QualityTier
{
    /// <summary>Highest pixel density, basic resolution (factor per edge), lowest factor of the dynamic resolution.</summary>
    public required double Dpr { get; init; }
    public required double Scale { get; init; }
    public required double Floor { get; init; }
    public required int Msaa { get; init; }
    /// <summary>Sharpening when the picture is enlarged.</summary>
    public required double Sharp { get; init; }
    /// <summary>Steps of the scattering in the sky, divisor of its picture.</summary>
    public required int Sky { get; init; }
    public required int SkyDiv { get; init; }
    /// <summary>Terrain: factor of splitting, allowed deviation of the mesh in pixels, the same for shadows, finest grain.</summary>
    public required double Lod { get; init; }
    public required double Tol { get; init; }
    public required double CastTol { get; init; }
    public required bool Micro { get; init; }
    /// <summary>Shadows: edge of the maps, frames between updates of the middle and far cascade, reach of the middle one.</summary>
    public required int Shadow { get; init; }
    public required int Mid { get; init; }
    public required int Far { get; init; }
    public required double Reach { get; init; }
    /// <summary>Highest number of shadow splits (2 or 4). Only here: the browser version saves by drawing its far maps rarely.</summary>
    public required int Splits { get; init; }
    /// <summary>Rocks: reach, smallest size drawn and limits of the mesh steps in pixels.</summary>
    public required double Rocks { get; init; }
    public required double RockMin { get; init; }
    public required double RockHi { get; init; }
    public required double RockLo { get; init; }

    private static readonly QualityTier Low = new()
    {
        Dpr = 1, Scale = 0.75, Floor = 0.4, Msaa = 0, Sharp = 0.3, Sky = 8, SkyDiv = 3, Lod = 1.25, Tol = 4, CastTol = 2, Micro = false,
        Shadow = 1024, Mid = 3, Far = 60, Reach = 0.72, Splits = 2, Rocks = 0.6, RockMin = 2.2, RockHi = 260, RockLo = 40,
    };
    private static readonly QualityTier Medium = new()
    {
        Dpr = 1.5, Scale = 1, Floor = 0.5, Msaa = 2, Sharp = 0.18, Sky = 16, SkyDiv = 2, Lod = 1.8, Tol = 2.2, CastTol = 1, Micro = true,
        Shadow = 1536, Mid = 2, Far = 24, Reach = 1, Splits = 4, Rocks = 1, RockMin = 1.4, RockHi = 170, RockLo = 27,
    };
    private static readonly QualityTier High = Medium with { Floor = 0.55, Msaa = 4, Sky = 24, Tol = 1.3, CastTol = 0.7, Shadow = 2048, Far = 16 };

    public static QualityTier Of(Settings settings) => settings.Quality switch { "niedrig" => Low, "hoch" => High, _ => Medium };
}

/// <summary>
/// Port of Game.adapt in src/core/game.ts. A step down has to be worth it: if frames are not at least 8 % shorter after
/// two steps, something else is the brake (processor, power saving with fixed 30 frames per second). Then the old
/// resolution returns and there is peace for 60 s, twice as long after every further failure, or until frames get much
/// longer. A step that proved too expensive is tried again after a minute, then ever more rarely, so that the picture
/// does not swing.
/// </summary>
public sealed class DynamicResolution
{
    /// <summary>From this duration on a frame counts as slow.</summary>
    private const double Slow = 1 / 46.0;

    /// <summary>Factor on the resolution of the quality level.</summary>
    public double Scale { get; private set; } = 1;

    private double _ms = 1 / 60.0, _beat = 1 / 60.0;
    private double _before, _from;
    private int _steps, _n, _skip, _slow, _fast;
    private double _cap = 1, _wait, _hold = 60;
    private double _lock, _pause = 60, _stuck;

    /// <summary>Back to full resolution (setting switched off).</summary>
    public void Reset()
    {
        Scale = 1;
        _slow = _fast = _steps = 0;
        _from = _lock = _wait = 0;
        _cap = 1;
        _pause = _hold = 60;
    }

    /// <summary>Takes the duration of a frame in s; true if Scale has changed.</summary>
    public bool Frame(double dt, QualityTier tier)
    {
        var lowest = tier.Floor / tier.Scale;
        _wait -= dt;
        _lock -= dt;
        if (_skip > 0)
        {
            _skip--;
            return false;
        }
        if (dt < 0.09) _ms += (dt - _ms) * 0.06;
        // Beat of the display: follows short frames quickly, long ones hardly (50, 60, 120 Hz …).
        if (dt > 0.004) _beat += (Math.Min(dt, Slow) - _beat) * (dt < _beat ? 0.1 : 0.001);

        if (_from != 0 && ++_n == 60)
        {
            if (_ms < Slow || _ms < _before * 0.92)
            {
                _from = 0;
                _steps = 0;
                _pause = 60;
            }
            else if (_steps > 1 || Scale <= lowest + 0.01)
            {
                var back = _from;
                _from = 0;
                _steps = 0;
                _lock = _pause;
                _pause = Math.Min(900, _pause * 2);
                _stuck = _ms;
                _cap = 1;
                return Set(back);
            }
        }
        if (_wait <= 0) _cap = 1;
        if (_lock > 0 && _ms > _stuck * 1.25) _lock = 0;
        if (dt > Slow)
        {
            _slow++;
            _fast = 0;
        }
        else
        {
            _slow = Math.Max(0, _slow - 1);
            if (dt <= Math.Max(1 / 57.0, _beat * 1.08)) _fast++;
        }
        if (_slow > 40 && _lock <= 0 && (_from == 0 || _n >= 60) && Scale > lowest + 0.01)
        {
            if (_from == 0)
            {
                _before = _ms;
                _from = Scale;
            }
            _steps++;
            _cap = Math.Max(lowest, Scale - 0.05);
            if (_wait < -300) _hold = 60;
            _wait = _hold;
            _hold = Math.Min(960, _hold * 2);
            return Set(Math.Max(lowest, Scale - 0.15));
        }
        return _fast > 600 && Scale < _cap - 0.01 && Set(Math.Min(_cap, Scale + 0.05));
    }

    private bool Set(double scale)
    {
        Scale = scale;
        _slow = _fast = 0;
        _skip = 6;
        _n = 0;
        return true;
    }
}
