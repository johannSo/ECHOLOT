using System.Runtime.CompilerServices;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>Where a job is done: at the controls, at a sensor head, on foot, in the capsule.</summary>
public enum JobAt { Pilot, Head, Foot, Dive }

public sealed record JobMark(Func<DVec3?> Pos, string Label, string Kind = "target", double Min = 0, bool Bare = false);

/// <summary>
/// Own work beside the story (CREW.md 6.1): voluntary, only for this player, without a key. It stands in the objective
/// as long as the story wants nothing of them, and vanishes as soon as it wants something.
/// </summary>
/// <remarks>
/// Missions change what <see cref="Jobs"/> makes: <c>Look(…) with { Nr = [1], When = … }</c>. What a builder itself needs
/// sits beside it (Gate, OnBegin, OnEnd, OnDone) and stays. Two jobs are the same only if they are the same object.
/// </remarks>
public sealed record Job
{
    public required string Id { get; init; }
    public JobAt At { get; init; } = JobAt.Head;
    /// <summary>For which heads first (0, 1, 2), on foot and in the capsule for which rank (0 to 3); the others get it when they are done with their own.</summary>
    public IReadOnlyList<int>? Nr { get; init; }
    /// <summary>Only for these, never for others.</summary>
    public bool Only { get; init; }
    public Txt Text { get; init; }
    public Txt Hint { get; init; }
    public required Goal Goal { get; init; }
    public JobMark? Mark { get; init; }
    /// <summary>Makes sense now?</summary>
    public Func<bool>? When { get; init; }
    /// <summary>More important than the order.</summary>
    public bool First { get; init; }
    /// <summary>For those named (Nr) also while the story shows a goal that somebody else fulfils.</summary>
    public bool Over { get; init; }
    /// <summary>Per frame, as long as it is shown; done from 1 on.</summary>
    public required Func<double, double> Step { get; init; }
    /// <summary>A bar with this label.</summary>
    public string? Bar { get; init; }
    public Action? Begin { get; init; }
    public Action? End { get; init; }
    public Action? Done { get; init; }
    /// <summary>A sentence about it, as soon as nobody speaks.</summary>
    public Func<string?>? Word { get; init; }
    /// <summary>Offered again after so many seconds.</summary>
    public double? Again { get; init; }
    /// <summary>Only if there is nothing else at all.</summary>
    public bool Last { get; init; }
    /// <summary>Only after so many seconds without own work.</summary>
    public double Lull { get; init; }

    // What the builder needs itself; asked after When.
    internal Func<bool>? Gate { get; init; }
    internal Func<bool>? Urgent { get; init; }
    internal Action? OnBegin { get; init; }
    internal Action? OnEnd { get; init; }
    internal Action? OnDone { get; init; }

    internal bool Ready => When?.Invoke() != false && Gate?.Invoke() != false;
    internal bool IsFirst => First || Urgent?.Invoke() == true;

    internal bool IsFor(int nr)
    {
        if (Nr is null) return true;
        for (var i = 0; i < Nr.Count; i++) if (Nr[i] == nr) return true;
        return false;
    }

    public bool Equals(Job? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}

/// <summary>What this player has found already in this session: nobody looks for the same point twice.</summary>
internal sealed class JobMemory
{
    /// <summary>Bodies, and jobs that are offered only once.</summary>
    public HashSet<string> Seen { get; } = [];
    /// <summary>How often each star has been found.</summary>
    public Dictionary<int, int> Stars { get; } = [];
    public int LastStar { get; set; } = -1;
    /// <summary>What has been measured in the clouds of Venus; what somebody did not manage in one stage is offered again in the next.</summary>
    public HashSet<string> Measured { get; } = [];
}

/// <summary>
/// Port of src/story/crew/jobs.ts: own work beside the story, and what it is built of. Meant for <c>using static</c>.
/// </summary>
public static partial class Jobs
{
    // ---------- What one sees ----------

    /// <summary>Angle between the middle of the picture and a place (off).</summary>
    public static double Off(CrewCtx c, DVec3? p) =>
        p is { } to ? new DVec3(0, 0, -1).Rotate(c.G.View.Quat).AngleTo(to - c.G.View.Pos) : Math.PI;

    /// <summary>Is the own body in front of it (hidden)?</summary>
    public static bool Hidden(CrewCtx c, DVec3? p)
    {
        if (p is not { } to) return true;
        // The body itself.
        if (to.LengthSq < 1) return false;
        var r = c.G.World.Ref.R * 0.998;
        var from = c.G.View.Pos;
        var d = to - from;
        var l = d.Length;
        d /= l > 0 ? l : 1;
        var t = -from.Dot(d);
        return t > 0 && t < l && from.AddScaled(d, t).Length < r;
    }

    /// <summary>
    /// Is the sky dark enough for planets and stars (sky)? Not inside an atmosphere and below clouds; k = share of its
    /// height from which on it works. The trace above Triton does not count, the clouds of Venus very much do.
    /// </summary>
    public static bool Sky(CrewCtx c, double k = 0.35)
    {
        var g = c.G;
        return g.Mode == "cruise" || g.World.Ref.Atmo is not { } a || (a.Rayleigh[2] < 1e-7 && a.P0 < 10) || g.Ship.Alt > a.Top * k;
    }

    /// <summary>Can this player see the place from their seat at all (sees)? At the controls only through the window, at the heads through one of the three.</summary>
    public static bool Sees(CrewCtx c, DVec3? p)
    {
        var g = c.G;
        var s = g.Ship;
        if (p is not { } to || Hidden(c, p)) return false;
        if (c.Out || g.Mode is "dive" or "eva") return true;
        if (!c.Crew.Pilot) return c.Crew.Heads.Seer(to) is not null;
        if (g.Mode == "flight" && !s.Landed) return true;
        var d = (to - s.Pos).Normalized().Rotate(s.Quat.Inverse());
        // Further down is the console.
        return Math.Abs(Math.Atan2(d.X, -d.Z)) < 1.3 && d.Y > -0.13 && d.Y < 0.5;
    }

    /// <summary>True position of a body; the body one is at stands in the origin.</summary>
    private static DVec3 Body(CrewCtx c, string id) => c.G.World.Ref.Id == id ? DVec3.Zero : c.G.World.BodyPos(id);

    /// <summary>Fill level that grows while something is held in the middle and falls more slowly.</summary>
    internal static double Fill(double p, bool on, double dt, double seconds) => MathX.Clamp(p + (on ? dt : -dt * 0.4) / seconds, 0, 1);

    // ---------- Building blocks ----------

    /// <summary>Holding a place in the middle of the picture, so many seconds in sum (look).</summary>
    /// <param name="label">Name of its marker; null = none.</param>
    /// <param name="once">Only once in this session.</param>
    public static Job Look(CrewCtx c, string id, Func<DVec3?> pos, Txt text, double sec = 1.5, double r = 0.1, string? label = null, bool once = false)
    {
        double p = 0;
        return new Job
        {
            Id = id, Text = text, Hint = Loc.L("MAUS  umsehen", "MOUSE  look around"),
            Goal = new Goal { Kind = "aim", Id = id, Pos = pos, R = r },
            Bar = Loc.L("In der Mitte halten", "Keep it centred"),
            Mark = label is null ? null : new JobMark(pos, label),
            Step = dt => p = Fill(p, Off(c, pos()) < r, dt, sec),
            Gate = () => !(once && c.S.JobMemory.Seen.Contains(id)),
            OnDone = () =>
            {
                p = 0;
                if (once) c.S.JobMemory.Seen.Add(id);
            },
        };
    }

    /// <summary>A key (key): pressed once, or held so many seconds.</summary>
    /// <param name="act">Name of the action (<see cref="GameInput.Bindings"/>).</param>
    /// <param name="pos">Only while one looks there.</param>
    /// <param name="ok">Done as soon as this holds, instead of by pressing.</param>
    public static Job Key(CrewCtx c, string id, string act, Txt text, Txt hint, double held = 0, Func<DVec3?>? pos = null, double r = 0.12, Func<bool>? ok = null)
    {
        var input = c.G.Input;
        double p = 0;
        return new Job
        {
            Id = id, Text = text, Hint = hint,
            Goal = new Goal { Kind = "key", Id = act, Min = held, Pos = pos, R = r },
            Step = dt =>
            {
                if (ok?.Invoke() == true) return 1;
                var on = c.Ui?.MenuOpen != true && (pos is null || Off(c, pos()) < r);
                if (held > 0) return p = MathX.Clamp(p + (on && input.Held(act) > 0.5 ? dt : -dt) / held, 0, 1);
                return ok is null && on && input.Pressed(act) ? 1 : 0;
            },
            // The next time from the beginning.
            OnDone = () => p = 0,
        };
    }
}
