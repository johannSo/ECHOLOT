using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>Port of src/game/interact.ts: using things with F, the nearest one within reach and in view; some have to be held.</summary>
/// <remarks>Nothing to draw: the display gets its line through <see cref="IUi.Prompt"/> under the name "interact".</remarks>
public sealed class Interact(GameCore g) : IInteract
{
    private readonly OrderedDictionary<string, Interactable> _things = [];
    private double _wait;
    private bool _release, _before;
    private (string? Id, string? Label, double Step) _shown;

    public string Name => "interact";
    public Interactable? Current { get; private set; }
    /// <summary>How long the key has been held, 0…1.</summary>
    public double Progress { get; private set; }
    /// <summary>The mission blocks everything.</summary>
    public bool Locked { get; set; }

    /// <summary>The way in and out of the ship comes from Eva (ship_exit, ship_hatch).</summary>
    public void Add(Interactable target) => _things[target.Id] = target;

    public void Remove(string id)
    {
        _things.Remove(id);
        if (Current?.Id == id) Current = null;
    }

    public bool Has(string id) => _things.ContainsKey(id);

    /// <summary>Where the player is, in the axes of the current mode.</summary>
    public DVec3 PlayerPos() => g.Mode switch
    {
        "dive" when g.Get<IDive>("dive") is { } dive => dive.Pos,
        "eva" when g.Get<IEva>("eva") is { } eva => eva.Pos,
        "flight" => g.Ship.Pos,
        _ => g.View.Pos,
    };

    public void Update(double dt)
    {
        var ui = g.Ui;
        _wait = Math.Max(0, _wait - dt);
        if (dt <= 0) return;
        if (Locked || ui?.MenuOpen == true)
        {
            Choose(null);
            Show(ui);
            return;
        }
        var held = g.Input.Held("interact") > 0.3;
        if (!held) _release = false;
        Choose(_wait <= 0 ? Nearest() : null);
        if (Current is { } c && !_release)
        {
            if (c.Hold > 0)
            {
                var before = Progress;
                Progress = held ? Math.Min(1, Progress + dt / c.Hold) : Math.Max(0, Progress - dt * 3);
                if (held && (before == 0 || Progress == 1)) g.Events.Emit("interact:hold", new HoldEvent(c.Id, Progress));
                if (Progress >= 1) Fire(c);
            }
            else if (g.Input.Pressed("interact") || (held && !_before))
            {
                Fire(c);
            }
        }
        _before = held;
        Show(ui);
    }

    private Interactable? Nearest()
    {
        Interactable? best = null;
        var bestScore = 1e9;
        var p = PlayerPos();
        var view = g.View.Pos;
        var f = new DVec3(0, 0, -1).Rotate(g.View.Quat);
        foreach (var thing in _things.Values)
        {
            if (!HasMode(thing, g.Mode) || (thing.Enabled is { } enabled && !enabled())) continue;
            if (thing.Pos() is not { } q) continue;
            var d = Math.Min(q.DistanceTo(p), q.DistanceTo(view));
            if (d > thing.Radius) continue;
            var score = d / thing.Radius;
            if (!thing.Anywhere && g.Mode != "flight")
            {
                var dot = (q - view).Normalized().Dot(f);
                if (dot < 0.25 && d > 1.3) continue;
                score += (1 - dot) * 1.4;
            }
            if (ReferenceEquals(thing, Current)) score -= 0.15;
            if (score >= bestScore) continue;
            bestScore = score;
            best = thing;
        }
        return best;
    }

    private static bool HasMode(Interactable thing, string mode)
    {
        for (var i = 0; i < thing.Modes.Count; i++) if (thing.Modes[i] == mode) return true;
        return false;
    }

    private void Choose(Interactable? thing)
    {
        if (ReferenceEquals(thing, Current)) return;
        Current = thing;
        Progress = 0;
    }

    private void Fire(Interactable thing)
    {
        Progress = 0;
        _release = true;
        _wait = 0.5;
        Choose(null);
        g.Events.Emit("interact", new IdEvent(thing.Id));
        try
        {
            thing.Use();
        }
        catch (Exception e)
        {
            g.Warn($"interact {thing.Id}", e);
        }
    }

    private void Show(IUi? ui)
    {
        var c = Current;
        (string? Id, string? Label, double Step) now = c is null ? default : (c.Id, c.Label(), MathX.Round(Progress * 50));
        if (now == _shown) return;
        _shown = now;
        ui?.Prompt("interact", now.Label, c is null ? null : new PromptOpts("F", c.Hold > 0 ? Progress : null));
    }
}
