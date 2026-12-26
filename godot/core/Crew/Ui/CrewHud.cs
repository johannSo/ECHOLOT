using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>What stands behind the name of somebody who is not at a place on board.</summary>
public enum RowSign { None, Foot, Capsule }

/// <param name="Word">Where they are, or what is wrong.</param>
/// <param name="Key">Key of their place on board, "" without one.</param>
/// <param name="Gone">Pale: no connection, away or loading.</param>
/// <param name="Low">The air runs out.</param>
public readonly record struct CrewRow(bool Shown, string Name, string Word, string Key, RowSign Sign, string Color, bool Gone, bool Low, bool Me);

/// <summary>
/// Port of src/crew/ui/hud.ts without the drawing: strip of the crew, second line of the objective, tasks, votes, offers, countdown and the
/// black picture for whoever joins (CREW.md 10). The Godot side reads the properties and draws when <see cref="Version"/> has changed.
/// </summary>
public sealed class CrewHud(GameCore g) : ICrewUi
{
    /// <summary>Seconds the sentences "so far" stand at least, and the longest wait for a quiet moment.</summary>
    private const double Read = 9, Calm = 20;
    /// <summary>Seconds between two looks at the crew.</summary>
    private const double Look = 0.15;

    /// <summary>Action behind the key of an offer. On the gamepad it is A everywhere.</summary>
    private static readonly Dictionary<string, string> Actions = new()
    {
        ["F"] = "interact", ["1"] = "seat1", ["2"] = "seat2", ["3"] = "seat3", ["4"] = "seat4", ["T"] = "cruise",
        ["Enter"] = "skip", ["ENTER"] = "skip", ["K"] = "mark", ["U"] = "phrase", ["I"] = "group", ["V"] = "view",
    };

    private sealed class Ask(Offer offer)
    {
        public readonly Offer Offer = offer;
        public readonly GameTask<bool> Done = new();
        public double Left = offer.Sec, Held;
        /// <summary>The key has been free once since the offer appeared.</summary>
        public bool Armed;
    }

    private readonly List<Ask> _asks = [];
    private readonly Dictionary<string, Who> _did = [];
    private readonly CrewRow[] _rows = new CrewRow[CrewTables.Max];
    private bool _muted;
    private double _look = 1, _t;
    private int _lastCount = -1;

    public string Name => "crewui";

    private ICrew Crew => g.Crew!;
    private StorySystem? Story => g.Get<StorySystem>("story");

    public GameTask Init()
    {
        g.Events.On<PostEvent>("post", p =>
        {
            if (p.Kind == "placed") Note("post_" + p.Id);
        });
        g.Events.On<Scanned>("scanned", p =>
        {
            if (p.Id.StartsWith("find_", StringComparison.Ordinal)) Note(p.Id);
        });
        g.Ui?.SkipVotes(null);
        return GameTask.Completed;
    }

    /// <summary>Counts everything that has to be drawn again.</summary>
    public int Version { get; private set; }

    // ---------- Offers ----------

    public string? Asking => _asks.Count > 0 ? _asks[0].Offer.Id : null;

    public GameTask<bool> Offer(Offer offer)
    {
        Withdraw(offer.Id);
        var ask = new Ask(offer);
        _asks.Add(ask);
        return ask.Done;
    }

    public void Withdraw(string id)
    {
        for (var i = _asks.Count - 1; i >= 0; i--) if (_asks.Count > i && _asks[i].Offer.Id == id) End(_asks[i], false);
    }

    /// <summary>For the bots.</summary>
    public void Answer(bool yes)
    {
        if (_asks.Count > 0) End(_asks[0], yes);
    }

    private void End(Ask ask, bool yes)
    {
        if (!_asks.Remove(ask)) return;
        if (_asks.Count == 0) g.Ui?.Prompt("crew:ask", null);
        ask.Done.Resolve(yes);
    }

    public void Keys(double dt)
    {
        var ask = _asks.Count > 0 ? _asks[0] : null;
        var input = g.Input;
        if (_muted && (ask is null || input.Raw("interact") < 0.5))
        {
            _muted = false;
            input.Mute.Remove("interact");
        }
        if (ask is null || g.Get<Bot>("bot") is { Stopped: false } || g.Ui?.MenuOpen == true) return;
        var action = input.OnPad && ask.Offer.Key != "Enter" ? "interact" : Actions.GetValueOrDefault(ask.Offer.Key, "interact");
        if (input.Raw(action) <= 0.5)
        {
            ask.Armed = true;
            ask.Held = 0;
            return;
        }
        if (!ask.Armed) return;
        if (action == "interact")
        {
            _muted = true;
            input.Mute.Add("interact");
        }
        input.Take(action);
        ask.Held += dt;
        if (ask.Held >= (ask.Offer.Hold ?? 0)) End(ask, true);
    }

    // ---------- Votes, role, tasks ----------

    public void Vote(CrewVote? vote)
    {
        if (g.Ui is not { } ui) return;
        // Skipping a message stands behind its text, if there is one.
        var below = vote?.Id == "skip" && g.Settings.Subtitles;
        ui.SkipVotes(below ? Loc.L($"{vote!.Have} von {vote.Need}", $"{vote.Have} of {vote.Need}") : null);
        ui.Prompt("crew:vote",
            vote is null || below ? null
                : vote.Id == "cruise" ? Loc.L($"Flug abkürzen: {vote.Have} von {vote.Need}", $"Shorten the flight: {vote.Have} of {vote.Need}")
                : Loc.L($"Weiter: {vote.Have} von {vote.Need}", $"Next: {vote.Have} of {vote.Need}"),
            new PromptOpts(vote?.Key));
    }

    /// <summary>Own part in the common objective, null = none.</summary>
    public string? RoleText { get; private set; }
    public string RoleHint { get; private set; } = "";
    /// <summary>At most three, empty with less than two different ones.</summary>
    public IReadOnlyList<CrewTask> Jobs { get; private set; } = [];

    public void Role(string? text, string? hint = null)
    {
        text = string.IsNullOrEmpty(text) ? null : text;
        if (RoleText == text && (text is null || RoleHint == (hint ?? ""))) return;
        RoleText = text;
        if (text is not null) RoleHint = hint ?? "";
        Version++;
    }

    public void Tasks(IReadOnlyList<CrewTask> list)
    {
        // The same task at two places stands there once.
        var all = new List<CrewTask>();
        for (var i = 0; i < list.Count; i++)
        {
            var twice = false;
            for (var j = 0; j < list.Count; j++) twice |= list[j].Text == list[i].Text && ((list[i].Done && !list[j].Done) || (list[i].Done == list[j].Done && j < i));
            if (!twice) all.Add(list[i]);
        }
        if (all.Count < 2) all.Clear();
        if (all.Count > 3) all.RemoveRange(3, all.Count - 3);
        if (all.SequenceEqual(Jobs)) return;
        Jobs = all;
        Version++;
    }

    // ---------- Countdown ----------

    /// <summary>Seconds to the common launch, null = none.</summary>
    public int? Seconds { get; private set; }

    public void Count(double? seconds)
    {
        int? now = seconds is { } s ? (int)s : null;
        if (now is { } n && n != _lastCount) Crew.Sound.Crew(n <= 1 ? "tick_last" : "tick");
        _lastCount = now ?? -1;
        if (Seconds == now) return;
        Seconds = now;
        Version++;
    }

    // ---------- Joining ----------

    private JoinStep? _step;
    private double _coverAt, _readyAt = -1;
    private bool _skip;

    /// <summary>The black picture while the ship is being loaded.</summary>
    public bool Covered => _step is not null;
    /// <summary>The three sentences "so far", empty = none.</summary>
    public IReadOnlyList<string> SoFar { get; private set; } = [];
    public string CoverFoot { get; private set; } = "";

    public void Join(JoinStep? step)
    {
        Version++;
        if (step is null or { Kind: "done" })
        {
            _step = null;
            return;
        }
        _step = step;
        _coverAt = _t;
        _readyAt = -1;
        _skip = false;
        SoFar = step.Kind == "sofar" ? step.Text ?? [] : [];
        CoverFoot = Loc.L("Das Schiff wird geladen …", "Loading the ship …");
    }

    /// <summary>Takes the black picture away as soon as the ship stands and it is not a quiet moment for the others.</summary>
    private void Lift()
    {
        if (_step is not { } step) return;
        _skip |= g.Input.AnyPress;
        if (Crew.My.Loading || Story?.Recovering == true)
        {
            _readyAt = -1;
            return;
        }
        if (_readyAt < 0) _readyAt = _t;
        var quiet = Crew.At.Quiet || Crew.At.Rescue || Crew.Quiet || Story?.Cine == true;
        if (quiet && _t - _readyAt < Calm)
        {
            Foot(Loc.L("Gleich bist du dabei. Bei den anderen ist es gerade still.", "You're nearly there. It's a quiet moment for the others."));
            return;
        }
        if (_skip || _t - _coverAt > (step.Kind == "sofar" ? Read : 0)) Join(null);
        else Foot(Loc.L("Bereit. Eine Taste drücken, dann geht es weiter.", "Ready. Press any key to go on."));
    }

    private void Foot(string text)
    {
        if (CoverFoot == text) return;
        CoverFoot = text;
        Version++;
    }

    // ---------- Who has done it ----------

    private void Note(string key)
    {
        Who? who = Crew.My.Who;
        if (Crew.Rec(key) is { } rec)
        {
            who = null;
            foreach (var m in Crew.Members) if (m.Slot == rec.Slot) who = m.Who;
        }
        if (who is { } w) _did[key] = w;
    }

    public string? WhoDid(string key) => _did.TryGetValue(key, out var who) ? Crew.Who(who)?.Name ?? Crew.Book.Names.GetValueOrDefault(who) : null;

    // ---------- Strip of the crew ----------

    /// <summary>One line per person, in the order of the slots.</summary>
    public IReadOnlyList<CrewRow> Rows => _rows;
    public int Shown { get; private set; }

    public void Update(double dt)
    {
        _t += dt;
        for (var i = _asks.Count - 1; i >= 0; i--)
        {
            if (i >= _asks.Count) continue;
            var a = _asks[i];
            a.Left -= dt;
            if (a.Left <= 0) End(a, false);
        }
        if (g.Ui is not { } ui) return;
        Lift();
        if (_asks.Count > 0 && g.Mode is "flight" or "cruise" or "eva" or "dive" or "cinematic")
        {
            var ask = _asks[0];
            // Coarse steps: a new hint for every frame would be new work for every frame.
            var progress = ask.Offer.Hold is { } hold ? Math.Min(1, ask.Held / hold) : Math.Max(0, ask.Left / ask.Offer.Sec);
            ShowAsk(ui, ask, Math.Round(progress, 2));
        }
        else HideAsk(ui);
        _look += dt;
        if (_look < Look) return;
        _look = 0;
        Draw();
    }

    private Ask? _asked;
    private double _progress;

    private void ShowAsk(IUi ui, Ask ask, double progress)
    {
        if (_asked == ask && _progress == progress) return;
        (_asked, _progress) = (ask, progress);
        ui.Prompt("crew:ask", ask.Offer.Text, new PromptOpts(ask.Offer.Key, progress));
    }

    private void HideAsk(IUi ui)
    {
        if (_asked is null) return;
        _asked = null;
        ui.Prompt("crew:ask", null);
    }

    private void Draw()
    {
        var picked = 0;
        foreach (var m in Crew.Members) if (m.Picked) picked++;
        var on = !Crew.Quiet && picked > 1;
        var n = 0;
        if (on)
        {
            foreach (var m in Crew.Members)
            {
                if (!m.Picked || n >= _rows.Length) continue;
                Put(n++, RowOf(m));
            }
        }
        Shown = n;
        for (; n < _rows.Length; n++) Put(n, default);
    }

    private void Put(int i, in CrewRow row)
    {
        if (_rows[i] == row) return;
        _rows[i] = row;
        Version++;
    }

    /// <summary>One word per person, the most important thing first.</summary>
    private static CrewRow RowOf(Member m)
    {
        var outside = m.Body is not null;
        var capsule = m.Body?.Dive == true;
        var gone = m.Lost || m.Gap > CrewTime.Grey;
        var low = outside && !gone && m.O2 < 0.25;
        var (key, place) = m.Station switch
        {
            Station.Pilot => ("1", Loc.L("Steuer", "Flying")),
            Station.Mast => ("2", "Mast"),
            Station.Belly => ("3", Loc.L("Bauch", "Belly")),
            Station.Stern => ("4", Loc.L("Heck", "Stern")),
            Station.Down => ("!", Loc.L("keine Luft", "no air")),
            _ => ("", Loc.L("an Bord", "aboard")),
        };
        var word = gone ? Loc.L("keine Verbindung", "no connection")
            : m.Loading ? Loc.L("lädt", "loading")
            : m.Away ? Loc.L("kurz weg", "away")
            : m.Menu && !m.Me ? Loc.L("im Menü", "in the menu")
            : low ? Loc.L($"Luft {Percent(m)} %", $"Air {Percent(m)}%")
            : m.Station == Station.Down ? place
            : capsule ? Loc.L("Kapsel", "capsule")
            : outside ? Loc.L("draußen", "outside") : place;
        var walking = outside && m.Station != Station.Down;
        return new CrewRow(true, m.Name, word, walking ? "" : key, !walking ? RowSign.None : capsule ? RowSign.Capsule : RowSign.Foot,
            m.Color, gone || m.Away || m.Loading, low || m.Station == Station.Down, m.Me);
    }

    private static int Percent(Member m) => (int)Maths.MathX.Round(m.O2 * 100);
}
