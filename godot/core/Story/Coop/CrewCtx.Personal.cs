using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>Lines only one person hears (<see cref="CrewCtx.Window"/>). To: null = whoever sits at the controls.</summary>
public readonly record struct Letter(Who? To, params string[] Ids);

// Personal lines (CREW.md 3.8), and what all do together.
public sealed partial class CrewCtx
{
    /// <summary>
    /// Everybody hears only their part, all wait for the longest. Parts for somebody who is not there fall away.
    /// </summary>
    public async GameTask Window(IReadOnlyList<Letter> parts, string key = "fenster")
    {
        var c = Crew;
        List<Letter> here = [.. parts.Where(p => c.Members.Any(m => !m.Lost && Fits(m, p.To)))];
        await Split(key, [.. c.Members.Where(m => !m.Lost).Select(For)], For(c.My));
        foreach (var part in here) foreach (var id in part.Ids) S.Radio.Heard.Add(Base.GetValueOrDefault(id, id));

        static bool Fits(Member m, Who? to) => to is { } who ? m.Who == who : m.Station == Station.Pilot;
        string[] For(Member m) => [.. here.Where(p => Fits(m, p.To)).SelectMany(p => p.Ids)];
    }

    /// <summary>The same in general. Waits for the longest, at most <paramref name="extra"/> longer.</summary>
    /// <param name="sets">What each one hears (for the length).</param>
    /// <param name="mine">My part.</param>
    public async GameTask Split(string key, IReadOnlyList<string[]> sets, string[] mine, double extra = 0)
    {
        var c = Crew;
        double max = 0;
        foreach (var set in sets) max = Math.Max(max, Length(set));
        var end = await Stamp(key, max + extra);
        // Whoever joins in the middle of the letters waits with the others instead of running ahead of them, and still hears their own if there is time.
        var late = Fast && c.Now() < end - 1;
        if (late) c.Fast = false;
        if (mine.Length > 0 && !Fast && c.Now() + (late ? Length(mine) : 1) < end) _ = S.Radio.Aside(mine);
        await Until(() => c.Now() >= end);

        // A click before it, a breath in between (Radio).
        double Length(string[] ids) => ids.Sum(id => S.Radio.Length(id) + 1.1);
    }

    /// <summary>A recording during which all are silent: the displays stay, but LOT says only afterwards who is gone or back.</summary>
    public async GameTask Hush(Func<GameTask> scene)
    {
        S.Barks.Hush++;
        try
        {
            await scene();
        }
        finally
        {
            S.Barks.Hush--;
        }
    }

    /// <summary>No labels, marks and hints.</summary>
    public async GameTask Quiet(Func<GameTask> scene)
    {
        var c = Crew;
        c.Quiet = true;
        try
        {
            await scene();
        }
        finally
        {
            c.Quiet = false;
        }
    }

    // ---------- Together ----------

    /// <summary>All hold F: whoever holds claims it; so many seconds together, or after the timeout LOT does the rest.</summary>
    /// <param name="modes">Only in these modes; null = always.</param>
    public async GameTask Together(string key, string label, double seconds, double timeout = 20, By by = By.All, string[]? modes = null)
    {
        Goal(new Goal { Kind = "use", Id = key });
        await Keep(key, () => Ui?.MenuOpen != true && (modes is null || Array.IndexOf(modes, G.Mode) >= 0) && G.Input.Held("interact") > 0.5,
            seconds, $"F  {label}", by, timeout, decay: 1);
        Goal(new Goal { Kind = "wait" });
    }

    /// <summary>Everybody presses F once; goes on when all have, or <paramref name="after"/> s after the first one.</summary>
    /// <param name="limit">At the latest then, even if nobody has yet.</param>
    /// <param name="pos">At a place (on foot), otherwise anywhere.</param>
    /// <param name="radius">null = 3 m at a place.</param>
    public async GameTask Each(string key, string label, double after, double limit = double.PositiveInfinity, double hold = 1, string[]? modes = null,
        Func<DVec3?>? pos = null, double? radius = null, string? text = null, Txt? hint = null)
    {
        var c = Crew;
        if (G.Get<Interact>("interact") is not { } interact || c.Rec(key) is not null) return;
        var id = "alle_" + key;
        double t = 0, all = 0;
        Items.Add(id);
        interact.Add(new Interactable(id, pos ?? (() => G.View.Pos), radius ?? (pos is null ? 1e9 : 3), () => label, () => c.Claim(key))
        {
            Anywhere = pos is null, Hold = hold, Modes = modes ?? ["flight"], Enabled = () => !Claimed(key),
        });
        bool? was = null;
        var show = pos is not null ? Outdoors(Set) : redo =>
        {
            if (redo) Set();
        };
        await Until(() =>
        {
            if (Due(key, By.All) is not null) return true;
            var mine = Claimed(key);
            show(mine != was);
            was = mine;
            if (c.Claims(key).Count > 0) t += S.Dt;
            all += S.Dt;
            return (t > after || all > limit) && Force(key);
        });
        interact.Remove(id);
        Items.Remove(id);
        if (text is not null) Objective();
        Goal(new Goal { Kind = "wait" });

        void Set()
        {
            var mine = Claimed(key);
            Goal(mine ? new Goal { Kind = "wait" } : new Goal { Kind = "use", Id = id, Pos = pos, R = pos is null ? null : radius ?? 3 });
            if (text is null) return;
            if (mine) Objective(Txt.Live(Waiting));
            else Objective(text, hint ?? Loc.L("F  gedrückt halten", "F  hold"));
        }

        string? Waiting()
        {
            var names = Names(c.Active.Where(m => !Has(c.Claims(key), m.Slot)));
            return names.Length > 0 ? Loc.L($"Warten auf {names}", $"Waiting for {names}") : null;
        }
    }

    /// <summary>Climbing until <paramref name="up"/>; whoever does not fly reads along.</summary>
    /// <param name="km">Height to reach, as a text.</param>
    public async GameTask Climb(string key, Func<bool> up, double min, string text, Txt km)
    {
        var s = G.Ship;
        var c = Crew;
        Goal(new Goal { Kind = "alt", Min = min });
        Objective(text, Txt.Live(() =>
        {
            if (s.Landed) return c.Pilot ? Loc.L("LEER  Abheben und steigen", "LEER  lift off and climb") : null;
            var now = Loc.Dec(s.Alt / 1000);
            return Loc.L($"Höhe {now} von {km.Now}", $"Altitude {now} of {km.Now}") + (c.Pilot ? Loc.L("   ·   LEER  steigen", "   ·   LEER  climb") : "");
        }));
        await Once(key, up);
        Objective();
        Goal(new Goal { Kind = "wait" });
    }
}
