namespace Echolot.Core.Game;

/// <summary>Port of Retry in src/entities/cloudlife.ts: a pause after a failure to load, 3 s, then twice as long up to 30 s, in real time.</summary>
/// <param name="clock">Real time in s; null = the clock of the computer.</param>
public sealed class RetryPause(Func<double>? clock = null)
{
    private readonly Func<double> _clock = clock ?? (() => Environment.TickCount64 / 1000.0);
    private int _failures;
    private double _at;

    public bool Due => _clock() >= _at;

    public void Ok()
    {
        _failures = 0;
        _at = 0;
    }

    public void Fail() => _at = _clock() + Math.Min(30, 3 * Math.Pow(2, _failures++));
}
