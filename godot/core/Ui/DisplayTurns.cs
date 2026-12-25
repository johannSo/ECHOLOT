namespace Echolot.Core.Ui;

/// <summary>
/// Whose turn it is among several displays that share one canvas (update in src/entities/cockpitScreens.ts): at most one is
/// drawn per frame, the one that is most overdue, and none before its time.
/// </summary>
/// <param name="every">Seconds between two drawings of each display.</param>
public sealed class DisplayTurns(params double[] every)
{
    private readonly double[] _age = [.. every];
    private int _next, _urgent = (1 << every.Length) - 1;

    /// <summary>Some display is due at once, whatever its age (first look, after a long time outside).</summary>
    public bool Urgent => _urgent != 0;

    public void Step(double dt)
    {
        for (var i = 0; i < _age.Length; i++) _age[i] += dt;
    }

    /// <summary>Its contents have changed: it is drawn next, unless something is due at once.</summary>
    public void Hurry(int i) => _age[i] = 9;

    /// <summary>Every display as soon as possible: one per frame.</summary>
    public void Refresh() => _urgent = (1 << _age.Length) - 1;

    /// <summary>The display to draw now, or −1. It counts as drawn from then on.</summary>
    public int Take()
    {
        var best = -1;
        double over = 1;
        for (var k = 0; k < _age.Length; k++)
        {
            var i = (_next + k) % _age.Length;
            var overdue = (_urgent & (1 << i)) != 0 ? 1e6 : _age[i] / every[i];
            // Of equals the last one wins, as in the browser version; of those due at once the first.
            if (overdue < over || (overdue == 1e6 && over == 1e6)) continue;
            over = overdue;
            best = i;
        }
        if (best < 0) return -1;
        _next = best + 1;
        _urgent &= ~(1 << best);
        _age[best] = 0;
        return best;
    }
}
