using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story;

/// <summary>Port of src/story/radio.ts: radio and voice on board. A queue in which the story goes first, subtitles, voice, skipping.</summary>
public sealed partial class Radio(GameCore g)
{
    private sealed class Item
    {
        public required Line Line;
        /// <summary>The line as the story names it; in solo play that of Line.</summary>
        public required string Id;
        /// <summary>A casual remark, not part of the story.</summary>
        public bool Bark;
        /// <summary>Seconds of silence before it, and seconds until it is no longer worth saying.</summary>
        public double Wait, Ttl = 1e9;
        public GameTask? Done;

        // Crew: only for me, without the host; cannot be skipped; due for so many seconds; the click before a personal line is still to come.
        public bool Own, Firm, Click;
        public double Due;
    }

    private readonly List<Item> _queue = [];
    private readonly Dictionary<string, double> _cool = [];
    private Item? _current;
    private double _left, _gap, _held, _lastFalk = -1e9;
    private int _token;

    /// <summary>The key for skipping is held down: whole conversations run through, with their pauses.</summary>
    public bool Hurry => _held > 0.45;

    /// <summary>Lines heard so far, for the list of radio messages.</summary>
    public IdSet Heard { get; } = new();

    /// <summary>Somebody speaks or is about to (story).</summary>
    public bool Busy => _current is not null || StoryWaits();

    public Line? Current => _current?.Line;

    private StorySystem? Story => g.Get<StorySystem>("story");
    private ISound? Sound => g.Get<ISound>("sound");

    private bool StoryWaits()
    {
        foreach (var item in _queue) if (!item.Bark) return true;
        return false;
    }

    /// <summary>Lines of the story; done after the last one.</summary>
    public GameTask Say(params IReadOnlyList<string> ids)
    {
        if (g.Crew is { } crew && ids.Count > 0) return Tell(ids, false, crew);
        var done = new GameTask();
        if (ids.Count == 0) done.Resolve();
        else Sound?.PreloadVoice(ids);
        for (var i = 0; i < ids.Count; i++)
        {
            var last = i == ids.Count - 1;
            if (Lines.Find(ids[i]) is { } line)
            {
                _queue.Add(new Item { Line = line, Id = line.Id, Done = last ? done : null });
                continue;
            }
            g.Warn($"Zeile fehlt: {ids[i]}", null);
            if (last) done.Resolve();
        }
        return done;
    }

    /// <summary>Something casual: only when nothing else is going on; no longer said after a few seconds.</summary>
    public bool Bark(string id, double cooldown = 60, double ttl = 5, double wait = 0.6)
    {
        var crew = g.Crew;
        var own = crew is not null && (Pilot.Contains(id) || Helm.Contains(id));
        if (crew is not null && (own ? Pilot.Contains(id) && !crew.Pilot : !crew.Host)) return false;
        var line = crew is null ? Lines.Find(id) : Pick(id);
        if (line is null || Story?.Cine == true || (_cool.TryGetValue(id, out var until) && g.Time < until) || _current is not null || _queue.Count > 0) return false;
        _cool[id] = g.Time + cooldown;
        // Listen first whether the host is just beginning a line for all.
        var late = own && !crew!.Host ? 0.8 : 0;
        _queue.Add(new Item { Line = line, Id = id, Bark = true, Wait = wait + late, Ttl = ttl + late, Own = own });
        return true;
    }

    public void Update(double dt)
    {
        if (dt <= 0) return;
        if (g.Crew is { } crew)
        {
            Together(dt, crew);
            return;
        }
        var may = g.Ui?.MenuOpen != true && Story?.Choosing != true;
        _held = may && g.Input.Held("skip") > 0.3 ? _held + dt : 0;
        if (_current is not null)
        {
            _left -= dt;
            if (Hurry || (may && g.Input.Pressed("skip")))
            {
                Silence();
                _token++;
                _left = Math.Min(_left, 0);
                _gap = -0.3;
            }
            if (_left <= 0) Finish();
            return;
        }
        _gap = Math.Max(0, _gap - dt);
        DropBarks(dt);
        if (Hurry && _queue.Count > 0)
        {
            // Skipping a conversation: the lines count as heard without being spoken.
            var skipped = Take();
            if (!skipped.Bark)
            {
                Heard.Add(skipped.Line.Id);
                g.Events.Emit("say", new SayStart(skipped.Line.Id, skipped.Line.Who, 0.1));
            }
            _current = skipped;
            Finish();
            _gap = 0;
            return;
        }
        if (_gap > 0 || _queue.Count == 0) return;
        if (_queue[0] is { Bark: true, Wait: > 0 }) return;
        Begin(Take());
    }

    private Item Take()
    {
        var item = _queue[0];
        _queue.RemoveAt(0);
        return item;
    }

    private void DropBarks(double dt)
    {
        for (var i = _queue.Count - 1; i >= 0; i--)
        {
            var bark = _queue[i];
            if (!bark.Bark) continue;
            bark.Wait -= dt;
            bark.Ttl -= dt;
            if (bark.Ttl <= 0 || Story?.Cine == true || StoryWaits()) _queue.RemoveAt(i);
        }
    }

    private void Silence()
    {
        Sound?.StopVoice();
        g.Ui?.Subtitle("lot", "", 0);
    }

    private void Begin(Item item)
    {
        var line = item.Line;
        string text = line.Text;
        // Without a recording the length follows from the text.
        var estimate = text.Length / 14.0 + 1.1;
        var token = ++_token;
        _current = item;
        _left = estimate;
        var crew = g.Crew;
        if (crew is not null) Open(item, crew);
        if (!item.Bark) Heard.Add(item.Id);
        if (line.Who == "falk")
        {
            var delay = g.World.LightDelayToEarth(g.View.Pos);
            if (delay > 45 && g.Time - _lastFalk > 40)
            {
                g.Ui?.Notify(Loc.L($"Funkspruch aus Darmstadt · Laufzeit {Delay(delay)}", $"Radio message from Darmstadt · delay {Delay(delay)}"));
            }
            _lastFalk = g.Time + estimate;
        }
        if (crew is not null)
        {
            Speak(item, crew, token);
            return;
        }
        if (Sound?.Voice(line.Id) is { } voice)
        {
            voice.Finally(() =>
            {
                if (voice.Error is { } e) g.Warn($"voice {line.Id}", e);
                if (voice.IsFailed || voice.Value <= 0.3 || _token != token || _current != item) return;
                _left = voice.Value + 0.35;
                g.Ui?.Subtitle(line.Who, text, _left);
            });
        }
        g.Ui?.Subtitle(line.Who, text, _left);
        g.Events.Emit("say", new SayStart(line.Id, line.Who, _left));
    }

    private void Finish()
    {
        var c = _current!;
        _current = null;
        EndVote();
        var next = _queue.Count > 0 ? _queue[0] : null;
        _gap = _gap < 0 ? 0.15 : next?.Line.Who == c.Line.Who ? 0.35 : 0.75;
        g.Events.Emit("say:end", new IdEvent(c.Id));
        c.Done?.Resolve();
    }

    /// <summary>Drops everything (loading, giving up a stage). Whoever waits goes on.</summary>
    public void Clear()
    {
        var waiting = _queue.Select(i => i.Done).Append(_current?.Done).ToList();
        _queue.Clear();
        foreach (var done in waiting) done?.Resolve();
        if (_current is not null)
        {
            _current = null;
            Silence();
        }
        _gap = 0;
    }

    private static string Delay(double s)
    {
        if (s < 100) return $"{MathX.Round(s)}\u00a0s";
        if (s < 5400) return $"{MathX.Round(s / 60)}\u00a0min";
        return $"{Math.Floor(s / 3600)} h {MathX.Round(s % 3600 / 60):00} min";
    }
}
