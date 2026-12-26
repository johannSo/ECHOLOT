using System.Text;
using Echolot.Core.Crew;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

/// <summary>What a round checks while it runs, and what it tells when something is wrong.</summary>
internal sealed partial class Round
{
    private sealed record Difference(double Limit, string Text, double Since, bool Told);

    private readonly Dictionary<string, Difference> _differences = [];
    private double _odd, _dead;

    /// <summary>Host and pilot know the state of the ship; whoever is just loading does not.</summary>
    private bool Settled(Mate c)
    {
        var s = c.Crew.Session;
        return !c.Gone && !c.Frozen && !Apart(c) && s.Begun && !s.Loading && !s.Out && s.Entered > 0 && !c.Story.Recovering;
    }

    /// <summary>Counts how long it has been so; true once, when the limit is passed.</summary>
    private static bool Passed(ref double time, bool on, double limit)
    {
        var before = time;
        time = on ? time + Dt : 0;
        return time > limit && before <= limit;
    }

    /// <summary>What may never be, in every frame (13.3).</summary>
    private void Sane()
    {
        var pilot = Pilot;
        foreach (var c in All)
        {
            if (c.Gone || c.Frozen) continue;
            var now = c.Crew.Now();
            if (c.Crew.Session.Begun && now < c.Clock - 0.5) Bad("clock", $"{c.Describe()}: the clock of the crew falls by {c.Clock - now:F1} s");
            c.Clock = now;
            // What another one shows of the ship may only lag behind the real one by the time of the packets.
            if (Passed(ref c.Astray, pilot is not null && c != pilot && Settled(c) && Settled(pilot) && Astray(c, pilot), 3))
                Bad("ship", $"{c.Describe()} shows the ship wrongly for 3 s: {Where(c)}, pilot {Where(pilot!)}, {c.G.Ship.Pos.DistanceTo(pilot!.G.Ship.Pos):F1} m");
        }
        var h = Host;
        var odd = h is not null && pilot is not null && pilot != h && Settled(h) && Settled(pilot) && Odd(h, pilot);
        if (Passed(ref _odd, odd, 8)) Bad("ship", $"The pilot {pilot!.Describe()} is at {Where(pilot)}, the host at {Where(h!)}");
        bool started = false, running = false;
        foreach (var c in All)
        {
            if (c.Gone || c.Frozen) continue;
            started |= c.Crew.Lobby.Started;
            running |= c.Story.Running || c.Story.Done;
        }
        if (Passed(ref _dead, started && !running, 30)) Bad("start", "cast off, but for 30 s the story has been running for nobody");
    }

    private static string Where(Mate c) => $"{c.G.Mode} {c.G.World.Ref.Id}{(c.G.Ship.Landed ? " landed" : "")}";

    private static bool Astray(Mate c, Mate pilot)
    {
        var (g, p) = (c.G, pilot.G);
        if (p.Mode == "cruise" || g.Mode == "cruise") return p.Mode != g.Mode;
        return g.World.Ref.Id != p.World.Ref.Id || g.Ship.Pos.DistanceTo(p.Ship.Pos) > Math.Max(200, p.Ship.Vel.Length * 0.6);
    }

    private static bool Odd(Mate h, Mate p)
    {
        if (h.G.Mode == "cruise" || p.G.Mode == "cruise") return h.G.Mode != p.G.Mode;
        return h.G.World.Ref.Id != p.G.World.Ref.Id || h.G.Ship.Landed != p.G.Ship.Landed;
    }

    /// <summary>Four times a second.</summary>
    private void Look()
    {
        if (Host is { } h)
        {
            var stage = h.Story.Done ? "free/" : h.Story.Running || h.Story.Stage is not null ? $"{h.Story.Step}/{h.Story.Stage?.Id}" : "";
            if (stage != "" && stage != Stage)
            {
                var from = Stage;
                Path.Add((T, stage));
                Stage = stage;
                Since = T;
                OnStage?.Invoke(stage, from);
            }
        }
        foreach (var c in Here) if (!c.Frozen) Meter(c);
        Even();
        foreach (var c in Here)
        {
            // The first start is the journey itself.
            for (var i = Math.Max(1, c.Plays); i < c.Watch.Plays.Count; i++)
            {
                var at = $"{c.Watch.Plays[i].Step}/{c.Watch.Plays[i].Stage}";
                Note($"{c.Describe()} starts again at {at}");
                if (!Trouble) Bad("catching up", $"{c.Describe()} starts again in a calm net: {at}");
            }
            c.Plays = c.Watch.Plays.Count;
            foreach (var e in c.Story.Errors) Bad("stage", $"{c.Describe()}: {e}");
            for (; c.Errors < c.C.Errors.Count; c.Errors++)
            {
                var e = c.C.Errors[c.Errors];
                if (!e.StartsWith("Mission ")) Bad("exception", $"{c.Describe()}: {e}");
            }
        }
        if (Hub.Max > Wire.Cap) Bad("packet", $"{Hub.Max} bytes");
        if (Hub.Touched) Bad("packet", "somebody has changed a received packet");
    }

    /// <summary>Meter for idle time (13.4).</summary>
    private void Meter(Mate c)
    {
        var (m, story, idle) = (c.Crew.My, c.Story, c.Idle);
        var off = !story.Running || story.Recovering || c.Crew.Quiet || c.Crew.At.Quiet || m.Away || m.Lost || m.Loading || m.Station == Station.Down || c.Crew.Fast;
        var use = off ? "quiet" : Useful.Of(c.C, c.Watch);
        var kind = use?.Split(' ')[0] ?? "nothing";
        idle.Did[kind] = idle.Did.GetValueOrDefault(kind) + 0.25;
        if (use is not null)
        {
            idle.Close();
            return;
        }
        if (idle.Gap == 0)
        {
            idle.At = $"{story.Step}/{story.Stage?.Id}";
            idle.From = T;
            idle.How = $"{c.G.Mode} {m.Station} goal {story.ActiveGoal.Kind}{(story.Radio.Busy ? " radio" : "")}{(story.Cine ? " wide" : "")}";
        }
        idle.Gap += 0.25;
    }

    /// <summary>Compares the state of all: a difference that stays too long is an error.</summary>
    public void Even(bool end = false)
    {
        var all = Here.FindAll(c => !c.Frozen && !Apart(c) && T - c.Joined > 30 && (c.Story.Running || c.Story.Done));
        if (all.Count < 2)
        {
            _differences.Clear();
            return;
        }
        var states = all.ConvertAll(c => new CrewState(c.C));
        var found = new Dictionary<string, (double Limit, string Text)>();
        void Differ(string key, double limit, string text) => found[key] = (Trouble ? 2 * limit : limit, text);

        Union("log", 25, s => s.Log);
        Union("measured", 12, s => s.Scanned);
        Union("heard", 45, s => s.Heard);
        var host = Math.Max(0, all.FindIndex(c => c == Host));
        for (var i = 0; i < all.Count; i++) if (i != host) Compare(all[i], states[i], states[host], Differ);

        foreach (var key in _differences.Keys.ToArray()) if (!found.ContainsKey(key)) _differences.Remove(key);
        foreach (var (key, d) in found)
        {
            var before = _differences.GetValueOrDefault(key);
            var since = before?.Since ?? T;
            var told = before?.Told ?? false;
            if (!told && (end || T - since > d.Limit))
            {
                told = true;
                Bad("differs", $"{d.Text} (for {T - since:F1} s)");
            }
            _differences[key] = new Difference(d.Limit, d.Text, since, told);
        }

        void Union(string what, double limit, Func<CrewState, HashSet<string>> of)
        {
            foreach (var x in states.SelectMany(of).ToHashSet())
            {
                for (var i = 0; i < all.Count; i++)
                {
                    if (of(states[i]).Contains(x)) continue;
                    // Mika has kept it to themself.
                    if (x == "pers_johanna_brief" && !all[i].Crew.Book.Shared.Contains("m8_05")) continue;
                    Differ($"{what}:{x}:{all[i].I}", limit, $"{what}: {x} is missing at {all[i].Describe()}");
                }
            }
        }
    }

    private static void Compare(Mate c, CrewState s, CrewState r, Action<string, double, string> differ)
    {
        var p = c.Describe();
        if (s.At != r.At || s.Run != r.Run)
        {
            // Done, waits at the gate for the host: after separate lines that one may be a conversation behind.
            var gate = s.Run == r.Run && c.Crew.Session.GatesWaiting > 0;
            differ($"{(gate ? "gate" : "at")}:{c.I}", gate ? 15 : 8, $"{p} is at {s.At} (run {s.Run}), the host at {r.At} (run {r.Run})");
        }
        Entries("flag", 12, s.Flags, r.Flags);
        Entries("kind", 8, s.Kinds, r.Kinds);
        foreach (var (key, at) in s.Places)
            if (r.Places.TryGetValue(key, out var other) && at.DistanceTo(other) is > 0.01 and var d) differ($"place:{key}:{c.I}", 6, $"{key}: {d:F3} m apart ({p})");
        if (s.Ref != r.Ref) differ($"ref:{c.I}", 15, $"{p} is at {s.Ref}, the host at {r.Ref}");
        else if (s.Landed != r.Landed) differ($"landed:{c.I}", 10, $"landed: {p} {s.Landed}, host {r.Landed}");
        else if (s.Landed && s.Ship.DistanceTo(r.Ship) is > 0.5 and var off) differ($"ship:{c.I}", 6, $"The ship stands {off:F2} m aside ({p})");
        if (s.Mode != "cruise" && r.Mode != "cruise" && Math.Abs(s.Jd - r.Jd) * 86400 > 10)
            differ($"jd:{c.I}", 15, $"Date: {p} {(s.Jd - r.Jd) * 86400:F0} s beside the host");

        void Entries(string what, double limit, IDictionary<string, string> mine, IDictionary<string, string> theirs)
        {
            foreach (var key in mine.Keys.Union(theirs.Keys).ToArray())
            {
                mine.TryGetValue(key, out var a);
                theirs.TryGetValue(key, out var b);
                if (a != b) differ($"{what}:{key}:{c.I}", limit, $"{key}: {p} {a ?? "-"}, host {b ?? "-"}");
            }
        }
    }

    /// <summary>
    /// No line cuts off another: only whoever skips does not hear it to the end. Not for runs with trouble, where the host may be further on.
    /// </summary>
    public void Uncut()
    {
        foreach (var c in All)
        {
            var voices = c.Voices;
            foreach (var x in voices.Cut) if (x.Rest > 0.15) Bad("voice", $"{c.Describe()}: {x.Id} ends {x.Rest:F1} s too early, {x.By} ({x.T:F1} s)");
            // Ignition comes with the last word of the own recording.
            if (!voices.Over.TryGetValue("m0_c3", out var end)) continue;
            if (voices.Fire.Count == 0) Bad("ignition", $"{c.Describe()}: none");
            else if (Math.Abs(voices.Fire[0] - end) >= 0.15) Bad("ignition", $"{c.Describe()}: {voices.Fire[0] - end:F2} s after the end of the recording");
        }
    }

    /// <summary>Where it is stuck.</summary>
    public string Cause()
    {
        var text = new StringBuilder();
        text.AppendLine($"Host {Host?.Describe() ?? "-"}, stage {Stage} for {T - Since:F1} s, time {T:F1} s, net {Hub.Sent} packets, {Hub.Lost} lost, at most {Hub.Max} bytes");
        foreach (var c in Here)
        {
            var (story, crew, goal) = (c.Story, c.Crew, c.Story.ActiveGoal);
            var way = goal.Pos?.Invoke() is { } p ? $"{p.DistanceTo(c.G.Get<Core.Game.Interact>("interact")!.PlayerPos()):F1} m" : "";
            text.AppendLine($"  {c.Describe()} {c.Player.Style}{(c.Frozen ? " frozen" : "")}: {story.Step}/{story.Stage?.Id} run {crew.At.No}{(crew.Host ? " HOST" : "")}"
                + $"{(crew.Pilot ? " PILOT" : "")}, "
                + $"{c.G.Mode}/{crew.My.Station}, goal {goal.Kind} {goal.Id} {way}, \"{c.Watch.Objective.Text} | {c.Watch.Objective.Hint}\"");
            var claimed = string.Join(' ', crew.Members.SelectMany(m => crew.Keys.Open(m.Slot).Keys.Select(key => $"{key}[{m.Slot}]")));
            var done = string.Join(' ', crew.Keys.Done.Select(x => $"{x.Key}<-{x.Value.Slot}"));
            var last = string.Join(' ', c.Watch.Spoken.TakeLast(6).Select(x => x.Id));
            text.AppendLine($"      claimed {claimed}; decided {done}; radio {story.Radio.Current?.Id ?? "-"}; air {c.C.Bench.Eva.O2:F2}; last {last}");
            if (c.C.Errors.Count > 0) text.AppendLine("      errors: " + string.Join(" | ", c.C.Errors.TakeLast(2)));
        }
        return text.ToString();
    }

    /// <summary>Longest idle times and what each one had to do.</summary>
    public string Report()
    {
        var text = new StringBuilder();
        foreach (var c in All)
        {
            c.Idle.Close();
            var top = c.Idle.Top.OrderByDescending(x => x.Length).Take(6).Select(x => $"{x.At} {x.Length:F1} s [{x.How}]");
            var sum = Math.Max(c.Idle.Did.Values.Sum(), 0.25);
            var did = c.Idle.Did.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {100 * x.Value / sum:F0} %");
            text.AppendLine($"  {c.Describe()} {c.Player.Style}: longest idle {c.Idle.Top.Select(x => x.Length).DefaultIfEmpty().Max():F1} s; {string.Join("; ", top)}");
            text.AppendLine($"      {string.Join(", ", did)}; finds: {string.Join(' ', c.C.Bench.Scan.Done.Where(x => x.StartsWith("find_")))}");
        }
        return text.ToString();
    }
}
