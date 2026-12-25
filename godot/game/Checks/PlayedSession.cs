using Echolot.Core;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>A check that plays a real session with real key events. Needs a graphics device.</summary>
public abstract class PlayedSession : Check
{
    protected GameSession Session { get; set; } = null!;

    /// <summary>Lets frames go by.</summary>
    protected abstract Task Steps(int count);

    protected override async Task Run()
    {
        var before = Loc.Lang;
        try
        {
            await Play();
        }
        finally
        {
            Loc.Lang = before;
        }
    }

    protected abstract Task Play();

    protected async Task Until(Func<bool> done, string what, double seconds = 180)
    {
        var end = Time.GetTicksMsec() + seconds * 1000;
        while (!done())
        {
            if (Time.GetTicksMsec() > end) throw new TimeoutException(what);
            await Steps(1);
        }
    }

    protected async Task Tap(Key key)
    {
        foreach (var down in (bool[])[true, false])
        {
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down });
            await Steps(1);
        }
    }
}
