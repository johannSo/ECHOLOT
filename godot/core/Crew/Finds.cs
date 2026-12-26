using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>Where the heads have to look for a find, and what everybody reads afterwards.</summary>
public sealed record FindDef(FindId Id, string Body, LText Text);

/// <summary>
/// Port of src/crew/finds.ts: things to find on a cruise (CREW.md 5.7). The heads hear them faintly, the pilot sees who needs a
/// free view, the beams of all add up, and everybody reads the sentence. A find is remembered like every measurement
/// (<see cref="Scan.Done"/>), so it also belongs to those who join later and to the save.
/// </summary>
public sealed class Finds(GameCore g) : IFinds
{
    /// <summary>In the order of the story.</summary>
    public static readonly IReadOnlyList<FindDef> All =
    [
        new(FindId.FindErde, "earth", new("Die Polarlichter der Erde senden, stärker als jeder Radiosender. Am Boden merkt man nichts davon, die Lufthülle hält es ab.",
            "Earth's auroras transmit, more strongly than any radio station. On the ground you never notice, because the upper atmosphere blocks it.")),
        new(FindId.FindSonne, "sun", new("Das Radiorauschen der Sonne wurde 1942 entdeckt. Man hielt es zuerst für einen Störsender.",
            "The Sun's radio noise was discovered in 1942. At first it was taken for enemy jamming.")),
        new(FindId.FindLuecke, "earth", new("Erde und Mond. In die Lücke dazwischen passen im Mittel alle anderen Planeten, nebeneinander. Knapp.",
            "Earth and the Moon. On average, all the other planets would fit into the gap between them, side by side. Just about.")),
        new(FindId.FindJupiter, "jupiter", new("Jupiters Radioausbrüche wurden 1955 zufällig entdeckt. Der Mond Io löst viele davon aus.",
            "Jupiter's radio bursts were discovered by accident in 1955. Many of them are set off by its moon Io.")),
        new(FindId.FindSaturn, "saturn", new("Saturns Radiotakt sollte verraten, wie lang ein Tag dort dauert. Dann änderte sich der Takt. Der Tag nicht.",
            "Saturn's radio pulse was supposed to tell us how long a day lasts there. Then the pulse changed. The day didn't.")),
        new(FindId.FindUranus, "uranus", new("William Herschel fand Uranus 1781 von seinem Garten aus. Er hielt ihn für einen Kometen.",
            "William Herschel found Uranus in 1781, from his garden. He took it for a comet.")),
        new(FindId.FindNeptun, "neptune", new("Neptun wurde 1846 erst berechnet und dann gesehen. Seitdem hat er die Sonne noch keine zwei Mal umrundet.",
            "In 1846, Neptune was calculated first and seen afterwards. It hasn't been round the Sun twice since.")),
    ];

    /// <summary>Seconds of beam for one alone.</summary>
    private const double Need = 2;

    /// <summary>
    /// Angle up to which the beam of somebody else counts, rad: their view comes 0.3 s late, and the ship turns.
    /// </summary>
    private const double Near = 0.25;

    private readonly GameCore g = g;
    private double _left, _calm, _busy, _wait, _quiet;
    private GameTask<bool>? _done;
    private readonly List<(FindId Id, double T)> _words = [];
    /// <summary>I have switched the receiver on for this.</summary>
    private bool _listening;
    private bool _claimed;
    /// <summary>What has been read out or was known before; null = no journey.</summary>
    private HashSet<FindId>? _told;
    private readonly HashSet<FindId> _found = [];
    private int _known = -1;

    public string Name => "finds";
    public FindId? Current { get; private set; }

    /// <summary>Shared fill level, 0…1.</summary>
    public double Fill { get; private set; }

    private ICrew Crew => g.Crew!;
    private Scan? Scan => g.Get<Scan>("scan");
    private IStoryGoal? Story => g.Get<IStoryGoal>("story");

    public GameTask Init()
    {
        g.Events.On("story", _ => Stop());
        return GameTask.Completed;
    }

    public IReadOnlySet<FindId> Found
    {
        get
        {
            if (Scan?.Done is not { } done || done.Count == _known) return _found;
            _known = done.Count;
            _found.Clear();
            foreach (var f in All) if (done.Contains(f.Id.Id())) _found.Add(f.Id);
            return _found;
        }
    }

    /// <summary>True place of the target.</summary>
    private DVec3 At(FindId id)
    {
        var body = All[(int)id].Body;
        return g.World.Ref.Id == body ? DVec3.Zero : g.World.BodyPos(body);
    }

    public GameTask<bool> Start(FindId id, double seconds)
    {
        if (Found.Contains(id)) return GameTask.FromResult(true);
        if (Crew.Fast) return GameTask.FromResult(false);
        Stop();
        Current = id;
        Fill = 0;
        _left = seconds;
        _claimed = false;
        DVec3? Pos() => At(id);
        var label = new LText("Unbekanntes Signal", "Unknown signal");
        if (g.Get<Receiver>("receiver") is { } receiver) receiver.Extra = new SoundSource { Pos = Pos, Voices = 1, Strength = 0.75, Tone = true };
        Crew.Heads.Target(Pos, label);
        Scan?.Add(new ScanPoint
        {
            Id = id.Id(), Pos = Pos, Radius = Bodies.Get(All[(int)id].Body).R, Range = () => 1e14, Label = label.ToString, Log = "",
            Enabled = () => Crew.Heads is { On: true, Head: { } head } && Crew.Heads.Sees(At(id), head),
            // The fill level is shared, see Beams.
            Beam = _ => { },
            Fill = () => Fill,
        });
        return _done = new GameTask<bool>();
    }

    public void Stop() => End(false);

    private void End(bool ok)
    {
        if (Current is not { } id) return;
        Current = null;
        if (g.Get<Receiver>("receiver") is { } receiver)
        {
            receiver.Extra = null;
            if (_listening && receiver.On) receiver.Toggle(false);
        }
        _listening = false;
        Scan?.Remove(id.Id());
        Crew.Heads.Target(null);
        if (_claimed && !ok) Crew.Unclaim(id.Id());
        var done = _done;
        _done = null;
        done?.Resolve(ok);
    }

    public void Update(double dt)
    {
        if (dt <= 0) return;
        Speak(dt);
        if (Current is not { } find)
        {
            Roam(dt);
            return;
        }
        if (g.Mode is not ("cruise" or "flight"))
        {
            End(false);
            return;
        }
        var id = find.Id();
        if (Scan?.Has(id) == true)
        {
            End(true);
            return;
        }
        // The head listens by itself; whoever switches the receiver off has the last word.
        if (Crew.Heads.On && !_listening && g.Get<Receiver>("receiver") is { On: false } receiver)
        {
            _listening = true;
            receiver.Toggle(true);
        }
        var rate = Beams(find);
        Fill = Math.Min(1, Fill + dt * rate / Need);
        _busy = rate > 0 ? 1.5 : _busy - dt;
        _left -= dt;
        if (Fill >= 1 && !_claimed)
        {
            _claimed = true;
            _wait = 0;
            Crew.Claim(id);
        }
        if (Crew.Host && !Crew.Fast && Crew.Met(id) is { } rec) Crew.Settle(id, rec);
        if ((_claimed || Crew.Claims(id).Count > 0) && Decided(id, dt))
        {
            Scan?.Done.Add(id);
            g.Events.Emit("scanned", new Scanned(id, false));
            End(true);
            return;
        }
        if (_left <= 0 && _busy <= 0 && !_claimed) End(false);
    }

    /// <summary>The host has said so, or does not search any more: then it learns of it as of every measurement.</summary>
    private bool Decided(string id, double dt) => Crew.Rec(id) is not null || (_claimed && (_wait += dt) > 3);

    /// <summary>Beams that lie on it now, with the power given to them.</summary>
    private double Beams(FindId find)
    {
        var p = At(find);
        double rate = 0;
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (m.Lost || m.Body is not null || m.Station == Station.Pilot) continue;
            if (m.Me)
            {
                if (Scan is { Active: true, Current: { } c } && c.Id == find.Id()) rate += Crew.Heads.Boost("beam");
                continue;
            }
            if (Crew.Figure(m.Slot)?.Scanning != true || Crew.Heads.Pose(m.Slot) is not { } head) continue;
            if (new DVec3(0, 0, -1).Rotate(head.Quat).AngleTo(p - head.Pos) < Near) rate += Crew.Heads.Boost("beam", m.Slot);
        }
        return rate;
    }

    /// <summary>Sentences about new finds, as soon as nobody talks. What the save knew already is not read out.</summary>
    private void Speak(double dt)
    {
        var story = Story;
        if (story is not ({ Running: true } or { Done: true }))
        {
            _told = null;
            return;
        }
        var found = Found;
        if (_told is null || Crew.Fast)
        {
            _told ??= [];
            _told.Clear();
            foreach (var f in All) if (found.Contains(f.Id)) _told.Add(f.Id);
            _words.Clear();
            return;
        }
        if (found.Count != _told.Count) Tell(found);
        _calm = story.RadioBusy || Crew.Quiet ? 0 : _calm + dt;
        if (_words.Count == 0 || (_calm < 0.4 && g.Time - _words[0].T < 25)) return;
        var text = All[(int)_words[0].Id].Text;
        _words.RemoveAt(0);
        _calm = -4;
        g.Ui?.Notify(Loc.L($"Fund {found.Count} von {All.Count}. {text}", $"Find {found.Count} of {All.Count}. {text}"));
    }

    private void Tell(IReadOnlySet<FindId> found)
    {
        var log = g.Get<Logbook>("log");
        foreach (var f in All)
        {
            if (!found.Contains(f.Id) || !_told!.Add(f.Id)) continue;
            _words.Add((f.Id, g.Time));
            if (log?.Entry(f.Id.Id()) is not null) log.Unlock(f.Id.Id());
        }
    }

    /// <summary>
    /// Free exploration: whatever was missed on the way comes back on the next journey. Every computer arrives at the same find,
    /// for all know the same ones and fly the same flight.
    /// </summary>
    private void Roam(double dt)
    {
        if (Story is not { Done: true } story || g.Mode != "cruise" || g.Get<Cruise>("cruise") is not { Active: true } cruise || Crew.N < 2)
        {
            _quiet = 0;
            return;
        }
        _quiet = story.RadioBusy ? 0 : _quiet + dt;
        var left = cruise.Duration * (1 - cruise.Progress) - 2;
        if (_quiet < 3 || cruise.Progress < 0.08 || left < 6) return;
        _quiet = -1e9;
        foreach (var f in All)
        {
            if (Found.Contains(f.Id) || f.Body == cruise.Target?.Body) continue;
            _ = Start(f.Id, Math.Min(14, left));
            return;
        }
    }

    /// <summary>Talk, 9 s for each find and 9 s to breathe.</summary>
    public double CruiseSeconds(IReadOnlyList<string> lines, int finds)
    {
        double talk = 0;
        foreach (var id in lines) talk += Crew.Radio.Length(id) + 0.75;
        return talk + 9 * finds + 9;
    }
}

/// <summary>
/// Length of the recordings (src/story/durations.json). Stands here until the radio has a method of this name; that one is
/// then taken by itself, and this class can go.
/// </summary>
internal static class RadioLength
{
    private static readonly Dictionary<string, double[]> Seconds = WorldData.Read<Dictionary<string, double[]>>("durations-finds.json");

    /// <summary>Longest recording of this line in both languages and all versions, s.</summary>
    public static double Length(this Radio _, string id)
    {
        var most = Seconds.TryGetValue(id, out var own) ? own.Max() : 0;
        foreach (var l in Lines.OfCrew) if (l.For == id && Seconds.TryGetValue(l.Id, out var other)) most = Math.Max(most, other.Max());
        return Math.Max(0, most);
    }
}
