using Godot;

namespace Echolot.Game.Render;

/// <summary>A picture that is wanted once. After a failure it may be asked for again, some seconds of real time later.</summary>
public sealed class RetryLoad(double pause)
{
    private bool _running, _done;
    private double _again;

    /// <summary>Nothing is on its way.</summary>
    public bool Quiet => !_running;

    /// <summary>True if the caller has to load now; it reports with <see cref="End"/>.</summary>
    public bool Begin()
    {
        if (_running || _done || Time.GetTicksMsec() / 1000.0 < _again) return false;
        return _running = true;
    }

    public void End(bool success)
    {
        (_running, _done) = (false, success);
        if (!success) _again = Time.GetTicksMsec() / 1000.0 + pause;
    }

    /// <summary>What was loaded is gone; the next Begin loads it again.</summary>
    public void Forget() => _done = false;
}
