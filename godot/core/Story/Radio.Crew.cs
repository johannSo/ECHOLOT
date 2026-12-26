using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.World;

namespace Echolot.Core.Story;

// Crew: common beginning of a line, own version of it, vote on skipping (CREW.md 3.8).
public sealed partial class Radio
{
    /// <summary>What only the pilot hears, or only the own helmet; the host decides about everything else.</summary>
    private static readonly HashSet<string> Pilot =
        ["bark_fast", "bark_slope", "bark_gear", "bark_gas", "bark_venus", "bark_sun", "bark_earth", "bark_fuel"];
    private static readonly HashSet<string> Helm =
    [
        "bark_scan", "bark_scan2", "bark_scan_life", "bark_far", "bark_o2", "bark_hatch", "bark_eva", "bark_jump", "bark_photo", "bark_struck",
        "bark_jam", "bark_c_down",
    ];

    /// <summary>Here the moment after the last word belongs to the story (common ignition): no reverberation, no waiting for the other language.</summary>
    private static readonly HashSet<string> Sharp = ["m0_c3"];

    /// <summary>Cannot be skipped when heard for the first time.</summary>
    private static readonly HashSet<string> Always = ["m5_12", "m5_13", "m5_14", "m5_15", "m5_16", "m5_17", "m9_06"];

    /// <summary>Two lines the crew tells only after the one with the higher number: if the host is there, they are still to come.</summary>
    private static readonly Dictionary<string, string> After = new() { ["m2_06"] = "m2_07", ["m3_06"] = "m3_07" };

    /// <summary>Length of every recording in s: German, English.</summary>
    private static readonly Dictionary<string, double[]> Durations = WorldData.Read<Dictionary<string, double[]>>("durations.json");
    private static readonly Dictionary<string, int> Number = Lines.Ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);

    private readonly HashSet<string> _missed = [];
    /// <summary>Number I gave last (host); last one seen; the one the current line belongs to, 0 = none yet.</summary>
    private int _seq, _seen = -1, _mine;
    /// <summary>Votes shown.</summary>
    private int _have, _need;
    private bool _voted;

    /// <summary>Version of this line for me: the crew's stand-in whose To and Not fit, otherwise the line itself.</summary>
    public Line? Pick(string id)
    {
        if (g.Crew is not { } crew) return Lines.Find(id);
        var me = crew.My.Who;
        foreach (var l in Lines.OfCrew) if (l.For == id && (l.To is null || l.To == me) && l.Not != me) return l;
        return Lines.Find(id) ?? Lines.FindCrew(id);
    }

    /// <summary>Longest recording of this line in all languages and versions, s.</summary>
    public double Length(string id)
    {
        double most = 0;
        Longest(id, ref most);
        if (g.Crew is not null) foreach (var l in Lines.OfCrew) if (l.For == id) Longest(l.Id, ref most);
        return most;
    }

    private static void Longest(string id, ref double most)
    {
        if (Durations.TryGetValue(id, out var seconds)) foreach (var s in seconds) most = Math.Max(most, s);
    }

    /// <summary>Recording of this line.</summary>
    private static string File(Line line) => Loc.En && line.EnVoice is { } voice ? voice : line.Id;

    /// <summary>Personal lines: without the host, skipping them concerns only me.</summary>
    public GameTask Aside(IReadOnlyList<string> ids) => ids.Count > 0 && g.Crew is { } crew ? Tell(ids, true, crew) : GameTask.Completed;

    /// <summary>The host says it to all who hear nothing just now (accident, somebody goes or comes).</summary>
    public void Shout(string id)
    {
        if (g.Crew is { Host: true } && Pick(id) is { } line) _queue.Add(new Item { Line = line, Id = id, Bark = true, Wait = 0.3, Ttl = 20 });
    }

    /// <summary>Fetches recordings beforehand: in a quiet scene nobody shall wait for their connection.</summary>
    public void Ready(IEnumerable<string> ids) => Sound?.PreloadVoice([.. ids.Select(Pick).OfType<Line>().Select(File)]);

    private GameTask Tell(IReadOnlyList<string> ids, bool own, ICrew crew)
    {
        var open = new List<string>(ids.Count);
        foreach (var id in ids) if (!(crew.Fast && Past(id, own, crew))) open.Add(id);
        if (open.Count == 0) return GameTask.Completed;
        Ready(open);
        var done = new GameTask();
        for (var i = 0; i < open.Count; i++)
        {
            var last = i == open.Count - 1;
            if (Pick(open[i]) is { } line)
            {
                _queue.Add(new Item { Line = line, Id = open[i], Own = own, Done = last ? done : null, Click = own && i == 0 });
                continue;
            }
            g.Warn($"Zeile fehlt: {open[i]}", null);
            if (last) done.Resolve();
        }
        return done;
    }

    /// <summary>
    /// Catching up: has the host left this line behind already? With the one that is running, or one the host still has to
    /// come to, catching up ends.
    /// </summary>
    private bool Past(string id, bool own, ICrew crew)
    {
        if (own) return true;
        var l = crew.Feed(Feeds.Spoken);
        if (l is { Bark: true }) l = null;
        var now = l is not null && l.Id == id && crew.Now() - l.T0 < Length(id);
        if (!now && (Heard.Contains(id) || (l is not null && Behind(id, l.Id))))
        {
            Heard.Add(id);
            _missed.Add(id);
            g.Events.Emit("say:end", new IdEvent(id));
            return true;
        }
        crew.Fast = false;
        return false;
    }

    /// <summary>Lies this line of the story before the other one in the same mission?</summary>
    private static bool Behind(string id, string other) =>
        Number.GetValueOrDefault(other, -1) > Number.GetValueOrDefault(id, -1) && After.GetValueOrDefault(id) != other
        && Lines.Find(id) is not null && Lines.Find(other) is not null && id.Split('_')[0] == other.Split('_')[0];

    private void Together(double dt, ICrew crew)
    {
        var l = crew.Feed(Feeds.Spoken);
        var now = crew.Now();
        var press = g.Ui?.MenuOpen != true && Story?.Choosing != true && g.Input.Pressed("skip");
        var fresh = false;
        if (l is not null && l.Seq != _seen)
        {
            fresh = _seen >= 0 || now - l.T0 < 3;
            _seen = l.Seq;
        }
        if (_current is { } c)
        {
            _left -= dt;
            if (!c.Own && !crew.Host && l is not null && l.Id == c.Id) _mine = l.Seq;
            if (c.Own ? press : Vote(c, press, crew)) Cut();
            // The host is far ahead; what ends in a moment may finish.
            else if (!crew.Host && !c.Own && _left > 1.3 && l is { Bark: false } && l.Id != c.Id && now - l.T0 > 4 && Waiting(l.Id) >= 0) Cut();
            if (_left <= 0) Finish();
            return;
        }
        _gap = Math.Max(0, _gap - dt);
        DropBarks(dt);
        if (!crew.Host && l is not null && Named(l, fresh, crew)) return;
        if (_gap > 0 || _queue.Count == 0) return;
        var next = _queue[0];
        if (next is { Bark: true, Wait: > 0 }) return;
        if (!crew.Host && Hold(next, l, now, dt)) return;
        if (next.Click)
        {
            // A soft click: this is only for you.
            next.Click = false;
            if (!crew.Lobby.SameRoom)
            {
                crew.Sound.Crew("private");
                _gap = 0.35;
                return;
            }
        }
        Begin(Take());
    }

    /// <summary>Place of a line for all in the queue, −1 = it is not there.</summary>
    private int Waiting(string id)
    {
        for (var i = 0; i < _queue.Count; i++) if (_queue[i] is { Own: false, Bark: false } item && item.Id == id) return i;
        return -1;
    }

    /// <summary>The host names a line: now, even if another one still stands in front here.</summary>
    private bool Named(SpokenPacket l, bool fresh, ICrew crew)
    {
        var k = l.Seq != _mine && !l.Bark ? Waiting(l.Id) : -1;
        if (k >= 0)
        {
            var item = _queue[k];
            _queue.RemoveAt(k);
            _mine = l.Seq;
            Begin(item);
            return true;
        }
        if (!fresh || _queue.Count > 0) return false;
        // Whoever is behind may still be in the quiet scene: no calls there.
        var wanted = l.Bark ? !crew.Quiet && Story is null or { Barks.Hush: 0, Cine: false } : _missed.Contains(l.Id);
        if (!wanted || Pick(l.Id) is not { } line) return false;
        _mine = l.Seq;
        Begin(new Item { Line = line, Id = l.Id, Bark = l.Bark, Ttl = 9 });
        return true;
    }

    /// <summary>Whoever is not the host: does this line have to wait for the host?</summary>
    private bool Hold(Item next, SpokenPacket? l, double now, double dt)
    {
        if (next.Own)
        {
            // A line for all is just beginning: remarks wait or lapse.
            return next.Bark && l is { Bark: false } && !Heard.Contains(l.Id) && now < l.T0 + Length(l.Id);
        }
        if (next.Bark) return false;
        // Wait at most 1.5 s for the host; if it still speaks another line, as long as that one.
        var talks = l is { Bark: false } && now < l.T0 + Length(l.Id) + 1;
        next.Due += talks ? dt * 0.125 : dt;
        if (next.Due < 1.5) return true;
        _mine = 0;
        return false;
    }

    /// <summary>A line begins: the host names it to all.</summary>
    private void Open(Item item, ICrew crew)
    {
        _voted = false;
        item.Firm = Always.Contains(item.Id) && !Heard.Contains(item.Id);
        if (!crew.Host || item.Own) return;
        // The number may come from another player: it goes round instead of overflowing. 0 means "none".
        _seq = Math.Max(_seq, crew.Feed(Feeds.Spoken)?.Seq ?? 0) % SpokenPacket.MaxSeq + 1;
        _mine = _seq;
        crew.Put(Feeds.Spoken, new SpokenPacket(_seq, item.Id, crew.Now(), item.Bark));
    }

    /// <summary>
    /// Voice and subtitles. Its place in the conversation is as long as the longest recording among the languages, at most
    /// 3 s longer than the own one.
    /// </summary>
    private void Speak(Item item, ICrew crew, int token)
    {
        var line = item.Line;
        string text = line.Text;
        var known = Durations.TryGetValue(line.Id, out var seconds) ? seconds[Loc.En ? 1 : 0] : _left;
        var sharp = Sharp.Contains(item.Id);
        _left = Slot(known);
        g.Ui?.Subtitle(line.Who, text, known + 0.35);
        var began = g.Time;
        if (!(item.Own && crew.Lobby.SameRoom) && Sound?.Voice(File(line)) is { } voice)
        {
            voice.Finally(() =>
            {
                if (voice.Error is { } e) g.Warn($"voice {line.Id}", e);
                if (voice.IsFailed || voice.Value <= 0.3 || _token != token || _current != item) return;
                // It may have been loaded only now: never cut off the own recording.
                _left = Math.Max(voice.Value + (sharp ? 0.03 : 0.35), Slot(voice.Value) - (g.Time - began));
                g.Ui?.Subtitle(line.Who, text, voice.Value + 0.35);
            });
        }
        g.Events.Emit("say", new SayStart(item.Id, line.Who, _left, text));

        double Slot(double own)
        {
            if (sharp) return own;
            return (item.Own || item.Bark ? own : Math.Max(own, Math.Min(Length(item.Id), own + 3))) + 0.35;
        }
    }

    /// <summary>Do more than half of the active players want to go on?</summary>
    private bool Vote(Item c, bool press, ICrew crew)
    {
        if (c.Firm) return false;
        var s = _mine;
        if (s == 0) return press && crew.Active.Count < 2;
        if (press) crew.Signal(Signal.Skip, s);
        var votes = crew.Signals(Signal.Skip);
        var have = 0;
        foreach (var m in crew.Active) if (votes.TryGetValue(m.Slot, out var v) && v.Length > 0 && v[0] == s) have++;
        var need = (crew.Active.Count >> 1) + 1;
        if (have >= need) return true;
        // Somebody may leave during the vote: then fewer are needed.
        if (_voted ? have == _have && need == _need : have == 0) return false;
        (_have, _need) = (have, need);
        _voted = have > 0;
        crew.Ui.Vote(have > 0 ? new CrewVote("skip", have, need, "Enter") : null);
        return false;
    }

    private void Cut()
    {
        Silence();
        _token++;
        _left = 0;
        _gap = -0.3;
        EndVote();
    }

    private void EndVote()
    {
        if (!_voted) return;
        _voted = false;
        g.Crew?.Ui.Vote(null);
    }
}
