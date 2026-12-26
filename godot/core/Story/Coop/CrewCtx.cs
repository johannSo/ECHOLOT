using System.Text.RegularExpressions;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/ctx.ts: the tools of a stage in co-op (CREW.md 3.5). Every computer runs the stage itself; what
/// counts for all is decided by the host under a key. Rule: never branch on something only this computer knows.
/// </summary>
/// <remarks>
/// Where a tool of <see cref="Ctx"/> can do more here, there is a method of the same name with further optional parameters;
/// the overrides only forward, so that a stage of the solo game runs too (<see cref="Solo"/>).
/// </remarks>
public sealed partial class CrewCtx(StorySystem story, int token) : Ctx(story, token)
{
    /// <summary>Way back to the ship when everything is done and said: at most so many seconds.</summary>
    public const double Back = 22;

    /// <summary>Goals that only the controls can fulfil.</summary>
    private static readonly HashSet<string> Flying = ["travel", "land", "liftoff", "align", "thrust", "alt", "fly", "quiet"];

    /// <summary>Under which name a line counts as heard.</summary>
    private static readonly Dictionary<string, string> Base = Lines.OfCrew.ToDictionary(l => l.Id, l => l.For ?? l.Id);

    /// <summary>Lines that exist only if their person is on board: only those who heard them have heard them.</summary>
    private static readonly HashSet<string> Extra = [.. Lines.OfCrew.Where(l => l.For is null).Select(l => l.Id)];

    private readonly HashSet<string> _had = [];
    private Lane? _lane;
    private bool _roled;

    /// <summary>In <see cref="Par"/>: how urgent this task is for me now (1 = I carry something for it, −1 = I can only help here).</summary>
    public Func<double> Urge { get; set; } = () => 0;

    public ICrew Crew => G.Crew!;

    /// <summary>Active players when the stage began.</summary>
    public int N
    {
        get
        {
            var k = 0;
            for (var m = Crew.At.Mask; m > 0; m >>= 1) k += m & 1;
            return Math.Max(1, k);
        }
    }

    /// <summary>My rank among them, 0 … N − 1.</summary>
    public int Rank
    {
        get
        {
            var k = 0;
            for (var i = 0; i < Crew.Me; i++) k += (Crew.At.Mask >> i) & 1;
            return k;
        }
    }

    /// <summary>I am outside.</summary>
    public bool Out => Crew.My.Body is not null;
    public bool Mika => Crew.My.Who == Who.Mika;
    /// <summary>Catching up: no pauses, no titles, no sounds, no fades.</summary>
    public bool Fast => Crew.Fast;

    /// <summary>My number when jobs are handed out: 0 = the controls, then the others in turn.</summary>
    public int Job
    {
        get
        {
            var on = Crew.Active;
            int pilot = -1, me = -1;
            for (var i = 0; i < on.Count; i++)
            {
                if (pilot < 0 && on[i].Station == Station.Pilot) pilot = i;
                if (me < 0 && on[i].Me) me = i;
            }
            return pilot < 0 || me < 0 ? Rank : me == pilot ? 0 : me < pilot ? me + 1 : me;
        }
    }

    /// <summary>A stage that runs exactly as in solo play: only for pure talk, because GoTo and Hold do not exist in a crew (CREW.md 3.5).</summary>
    public static Func<CrewCtx, GameTask> Solo(Missions.Mission m, string id)
    {
        var stage = Array.Find(m.Stages, s => s.Id == id) ?? throw new ArgumentException($"Etappe fehlt: {m.Id}/{id}", nameof(id));
        return c => stage.Run(c);
    }

    /// <summary>Names as an enumeration.</summary>
    public static string Names(IEnumerable<Member> members)
    {
        var text = string.Join(", ", members.Select(m => m.Name));
        var last = text.LastIndexOf(',');
        return last < 0 || last + 1 >= text.Length || text[last + 1] != ' ' ? text : text[..last] + Loc.L(" und ", " and ") + text[(last + 2)..];
    }

    /// <summary>Is tidied up with the stage, also if it is broken off.</summary>
    public void After(Action action) => AtEnd(action);

    public override void Dispose()
    {
        if (Dead) return;
        base.Dispose();
        if (_lane is not null) return;
        if (_roled) Crew.Ui.Role(null);
        Crew.Ui.Tasks([]);
    }

    protected override void ClearTask()
    {
        if (_lane is { } lane)
        {
            lane.Clear();
            return;
        }
        _ask = new Shown(new Goal { Kind = "wait" }, default, default);
        if (!_own) base.ClearTask();
    }

    // ---------- Waiting; without pauses, titles, sounds and fades while catching up ----------

    public override async GameTask<bool> Until(Func<bool> condition, double timeout = double.PositiveInfinity)
    {
        Alive();
        var fulfilled = await S.WaitFor(() => Dead || condition(), timeout, Token);
        Alive();
        return fulfilled;
    }

    public override GameTask<bool> Delay(double seconds)
    {
        double t = 0;
        return Until(() => Fast || (t += S.Dt) >= seconds);
    }

    public override void Title(string big, string? small = null, double seconds = 5)
    {
        if (!Fast) base.Title(big, small, seconds);
    }

    public override void Cue(string id)
    {
        if (!Fast) base.Cue(id);
    }

    public override void Notify(string text)
    {
        if (!Fast) base.Notify(text);
    }

    public override void BeginCine(Func<DVec3?>? look, double weight = 0.6, double fov = 0.86)
    {
        if (!Fast) base.BeginCine(look, weight, fov);
    }

    /// <summary>Whoever has done something only for themselves waits for nothing here: barred, because players would drift apart.</summary>
    public override GameTask GoTo(string place, Func<DVec3?> pos, double r, string text, string? label = null, Txt hint = default) =>
        throw new NotSupportedException("GoTo does not exist in a crew: Go");

    /// <inheritdoc cref="GoTo"/>
    public override GameTask<bool> Hold(Func<bool> condition, double seconds, string label, double timeout = double.PositiveInfinity, double decay = 0.35) =>
        throw new NotSupportedException("Hold does not exist in a crew: Keep");

    // ---------- Keys ----------

    /// <summary>Key made of a name.</summary>
    private static string KeyOf(string prefix, string id)
    {
        var key = $"{prefix}_{id}";
        if (key.Length > 20) key = key[..20];
        return KeyPattern().IsMatch(key) ? key : throw new ArgumentException($"Schlüssel ungültig: {key}", nameof(id));
    }

    [GeneratedRegex(@"\A[a-z0-9_]{1,20}\z")]
    private static partial Regex KeyPattern();

    private bool Claimed(string key) => Has(Crew.Claims(key), Crew.Me);

    internal static bool Has(IReadOnlyList<int> slots, int slot)
    {
        for (var i = 0; i < slots.Count; i++) if (slots[i] == slot) return true;
        return false;
    }

    /// <summary>
    /// Decided? The host decides here as soon as the rule is fulfilled. Asked in the same way on every computer, so it
    /// survives a change of the host.
    /// </summary>
    /// <param name="ok">Is this claim any good? The host ignores what is not.</param>
    public Rec? Due(string key, By by = By.Any, Func<double[], int, bool>? ok = null)
    {
        var c = Crew;
        if (c.Rec(key) is { } known) return known;
        if (!c.Host) return null;
        if (ok is null)
        {
            if (c.Met(key, by) is not { } met) return null;
            c.Settle(key, met);
            return c.Rec(key);
        }
        var claims = c.Claims(key);
        for (var i = 0; i < claims.Count; i++)
        {
            var slot = claims[i];
            var v = c.Said(key, slot) ?? [];
            if (!ok(v, slot)) continue;
            c.Settle(key, new Rec(slot, v));
            return c.Rec(key);
        }
        return null;
    }

    /// <summary>Time is up: the host decides by what is there.</summary>
    private bool Force(string key, Func<double[]?>? fallback = null)
    {
        var c = Crew;
        if (!c.Host) return false;
        var claims = c.Claims(key);
        int? slot = claims.Count > 0 ? claims[0] : null;
        var v = slot is { } s ? c.Said(key, s) : fallback is null ? [] : fallback();
        if (v is null) return false;
        c.Settle(key, new Rec(slot ?? c.Me, v));
        return c.Rec(key) is not null;
    }

    /// <summary>I did it (movement, load in the hand).</summary>
    public bool Mine(string key) => Crew.Rec(key)?.Slot == Crew.Me;

    /// <summary>Waits until the host has decided the key, by the claims of <paramref name="by"/>, after the time by itself (fallback or no numbers).</summary>
    public GameTask<Rec> Confirm(string key, By by = By.Any, double timeout = double.PositiveInfinity, Func<double[]?>? fallback = null) =>
        Once(key, () => false, by, timeout, null, fallback);

    /// <summary>Condition fulfilled here → claim it; then wait until the host has decided.</summary>
    public async GameTask<Rec> Once(string key, Func<bool> condition, By by = By.Any, double timeout = double.PositiveInfinity,
        Func<double[]>? v = null, Func<double[]?>? fallback = null)
    {
        var said = false;
        double t = 0;
        await Until(() =>
        {
            if (Due(key, by) is not null) return true;
            if (!said && condition())
            {
                said = true;
                Crew.Claim(key, v?.Invoke() ?? []);
            }
            return (t += S.Dt) > timeout && Force(key, fallback);
        });
        return Crew.Rec(key) ?? new Rec(Crew.Me, []);
    }

    /// <summary>On the side and voluntary: does not hold up catching up, ends with the stage.</summary>
    public void Aside(string key, Func<bool> condition, Action<Rec> then, By by = By.Any, Func<double[]>? v = null) =>
        Aside(key, condition, r =>
        {
            then(r);
            return GameTask.Completed;
        }, by, v);

    /// <inheritdoc cref="Aside(string, Func{bool}, Action{Rec}, By, Func{double[]})"/>
    public void Aside(string key, Func<bool> condition, Func<Rec, GameTask> then, By by = By.Any, Func<double[]>? v = null)
    {
        _ = Run();

        async GameTask Run()
        {
            var said = false;
            try
            {
                await Until(() =>
                {
                    if (Fast) return false;
                    if (Due(key, by) is not null) return true;
                    if (!said && condition())
                    {
                        said = true;
                        Crew.Claim(key, v?.Invoke() ?? []);
                    }
                    return false;
                });
                await then(Crew.Rec(key)!);
            }
            catch (Exception e) when (e is not StageCancelled)
            {
                G.Warn($"Etappe, nebenher {key}", e);
            }
        }
    }

    /// <summary>A task that is awaited only later: if the stage is broken off before, that is no error.</summary>
    public T Bg<T>(T task) where T : GameTask
    {
        task.Finally(() => { });
        return task;
    }

    /// <summary>The host computes (again as long as it is null), all get the same numbers.</summary>
    /// <param name="ok">
    /// What another player reports as decided already after a change of the host counts only if it is possible; otherwise the
    /// new host computes itself.
    /// </param>
    public async GameTask<double[]> Decide(string key, Func<double[]?> compute, Func<double[], bool> ok, double timeout = double.PositiveInfinity)
    {
        var c = Crew;
        double t = 0;
        c.Guard(key, ok);
        await Until(() =>
        {
            if (c.Rec(key) is not null) return true;
            if (c.Host)
            {
                var v = compute() ?? ((t += S.Dt) > timeout ? [] : null);
                if (v is not null) c.Settle(key, new Rec(c.Me, v));
            }
            return c.Rec(key) is not null;
        });
        return c.Rec(key)?.V ?? [];
    }

    /// <summary>One moment for all (clock of the crew).</summary>
    public async GameTask<double> Stamp(string key, double inSeconds = 0)
    {
        var v = await Decide(key, () => [Crew.Now() + inSeconds], v => v.Length == 1 && Math.Abs(v[0] - Crew.Now() - inSeconds) < 40);
        return v.Length > 0 ? v[0] : Crew.Now();
    }

    /// <summary>A scene ends for all at once, even if a recording was loaded later for one; nobody gets a very short ending.</summary>
    public async GameTask EndAt(double end, double least)
    {
        await Delay(least);
        await Until(() => Crew.Now() >= end);
    }

    /// <summary>Who is on board? Once per stage and the same for all, so that nobody waits for the line of a person the host does not know.</summary>
    public async GameTask<Func<Who, bool>> Cast()
    {
        var v = await Decide("besetzung", () =>
        {
            var mask = 0;
            foreach (var m in Crew.Members) mask |= m.Lost ? 0 : 1 << (int)m.Who;
            return [mask];
        }, v => v.Length == 1 && double.IsInteger(v[0]) && v[0] > 0 && v[0] < 16);
        var on = v.Length > 0 ? (int)v[0] : 1;
        return who => (on & (1 << (int)who)) != 0;
    }

    /// <summary>Was decided and is not any more.</summary>
    public bool Revoked(string key)
    {
        var was = _had.Contains(key);
        var now = Crew.Rec(key) is not null;
        if (now) _had.Add(key);
        return was && !now;
    }

    /// <summary>
    /// Holding: the claim stands as long as the condition holds; all count for the bar, the count of the host decides.
    /// </summary>
    /// <param name="rate">So much faster it goes now (power given away).</param>
    /// <param name="see">Who sees the bar; otherwise all. What only the controls can do does not stand above the work of the others too.</param>
    public async GameTask Keep(string key, Func<bool> condition, double seconds, string label, By by = By.Any,
        double timeout = double.PositiveInfinity, double decay = 0.35, Func<double>? rate = null, Func<bool>? see = null)
    {
        var c = Crew;
        double p = 0, shown = -1, t = 0;
        var on = false;
        await Until(() =>
        {
            if (c.Rec(key) is not null) return true;
            var now = condition();
            var dt = S.Dt;
            if (now != on)
            {
                on = now;
                if (now) c.Claim(key);
                else c.Unclaim(key);
            }
            var met = c.Met(key, by);
            p = MathX.Clamp(p + (met is not null ? dt * (rate?.Invoke() ?? 1) : -dt * decay) / seconds, 0, 1);
            t += dt;
            if (see is not null && !see())
            {
                if (shown >= 0)
                {
                    shown = -1;
                    Ui?.Prompt("mission", null);
                }
            }
            else if (_lane is null or { Front: true })
            {
                var step = MathX.Round(p * 40);
                if (step != shown)
                {
                    shown = step;
                    Ui?.Prompt("mission", label, new PromptOpts(null, p));
                }
            }
            if (c.Host && (p >= 1 || t > timeout))
            {
                var claims = c.Claims(key);
                c.Settle(key, new Rec(met?.Slot ?? (claims.Count > 0 ? claims[0] : c.Me), []));
            }
            return c.Rec(key) is not null;
        });
        Ui?.Prompt("mission", null);
    }
}
