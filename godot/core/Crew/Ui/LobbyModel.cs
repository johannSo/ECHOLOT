using System.Diagnostics;
using System.Globalization;
using Echolot.Core.Game;
using Echolot.Core.Story.Coop;
using Echolot.Core.Story.Missions;
using Echolot.Core.Ui;
using How = Echolot.Core.Crew.CastOff;
using Texts = Echolot.Core.Crew.Stops;
using Why = Echolot.Core.Crew.Stop;

namespace Echolot.Core.Crew;

/// <param name="On">Somebody is there: the lamp is lit.</param>
/// <param name="State">What the person is doing, empty for a free seat.</param>
public readonly record struct LobbySeat(bool On, bool Me, string Name, string Lang, string State, bool Ready, bool CanRemove);

public readonly record struct LobbyCard(Who Who, string State, bool Mine, bool Disabled);

/// <param name="Id">"new", "crew:" with the number of the journey, or "solo".</param>
public sealed record LobbyTrip(string Id, string Label, string Detail);

/// <param name="Bright">Stands out: the next thing to do.</param>
public readonly record struct LobbyButton(bool Shown, bool Disabled, string Label, bool Bright);

/// <summary>Where the keys are to go next.</summary>
public enum LobbyStep { Stay, FreeCard, Ready }

/// <summary>
/// Port of LobbyScreen in src/crew/ui/lobby.ts without the drawing: who is there, the cards, the journey and casting off (CREW.md 2.5 to
/// 2.7). <see cref="Refresh"/> brings everything up to date; the picture only shows it.
/// </summary>
public sealed class LobbyModel
{
    /// <summary>After so many seconds without a visitor the firewall is mentioned.</summary>
    private const double Alone = 60;

    private readonly GameCore g;
    private readonly Boarding _boarding;
    private readonly CrewMemory _memory;
    private readonly Func<double> _real;
    private readonly double _born;
    private bool _roomAsked, _leaving, _begun, _chose;

    public LobbyModel(GameCore game, Boarding boarding, CrewMemory memory, Func<double>? real = null)
    {
        g = game;
        _boarding = boarding;
        _memory = memory;
        _real = real ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        _born = _real();
        Crew = boarding.Crew ?? throw new InvalidOperationException("Nobody is aboard");
        Trips = FindTrips();
        Trip = Trips.FirstOrDefault(t => t.Id.StartsWith("crew:", StringComparison.Ordinal))?.Id ?? "new";
        if (Crew.Host) Pick(Who.Mika);
        // The main menu showed the ship from outside.
        if (g.Get<Flight>("flight") is { } flight) flight.Cam = "cockpit";
        Refresh();
    }

    public CrewSystem Crew { get; }
    private ILobby Lobby => Crew.Lobby;

    public static string Title => Loc.L("Die Kormoran wartet", "The Kormoran is waiting");
    public static string WhoAreYou => Loc.L("Wer bist du?", "Who are you?");
    public static string WhichJourney => Loc.L("Welche Reise?", "Which journey?");
    public static string Small => Loc.L("Die Aufgaben an Bord könnt ihr jederzeit tauschen. Wer ihr seid, bleibt.", "You can swap jobs on board at any time. Who you are stays the same.")
        + " " + Loc.L("Kopfhörer empfohlen: Manche Sätze hört nur eine Person.", "Headphones recommended: some lines are heard by one person only.")
        + " " + Loc.L("Die Geschichte ist für drei gemacht und geht zu zweit und zu viert.", "The story is made for three, and works for two and four.");
    /// <summary>Only if nothing can be saved on this computer.</summary>
    public string Forgets => Lobby.Memory ? Loc.L("Hier lässt sich nichts speichern. Die Reise geht nur bis zum Schließen des Spiels.", "Nothing can be saved here. The journey lasts until you close the game.") : "";
    public static string AskRoomText => Loc.L("Sitzt ihr im selben Raum?", "Are you in the same room?");
    public static string TryAgain => Loc.L("Noch einmal versuchen", "Try again");
    public static string ToMenu => Loc.L("Zum Hauptmenü", "To main menu");

    // ---------- What the page shows ----------

    /// <summary>I decide on the journey, or will in a second.</summary>
    public bool Lead => Crew.Host || (Crew.Session.Lead && !Lobby.Started);
    public string Code => Lobby.Code;
    public LobbySeat[] Seats { get; } = new LobbySeat[CrewTables.Max];
    public LobbyCard[] Cards { get; } = new LobbyCard[CrewTables.Everybody.Count];
    public IReadOnlyList<LobbyTrip> Trips { get; }
    public string Trip { get; private set; }
    public LobbyButton Go { get; private set; }
    public LobbyButton Ready { get; private set; }
    public Notice Notice { get; private set; }
    /// <summary>"Mika has to be on board: that's you now."</summary>
    public string MikaNote { get; private set; } = "";
    public bool SameRoom => Lobby.SameRoom;
    public bool Locked => Lobby.Locked;
    /// <summary>The question whether all sit in the same room.</summary>
    public bool AsksRoom { get; private set; }
    /// <summary>Not aboard, or not yet: this page alone, null = the lobby.</summary>
    public Notice? Over { get; private set; }
    /// <summary>Why; null while going aboard.</summary>
    public Stop? Stopped { get; private set; }
    /// <summary>How the others get here, from top to bottom.</summary>
    public IReadOnlyList<string> Help { get; private set; } = [];
    /// <summary>Addresses at home, the likeliest first.</summary>
    public IReadOnlyList<(string Name, string Address)> Addresses { get; private set; } = [];
    /// <summary>Highlight "copy code": alone the next thing is to fetch the others.</summary>
    public bool CopyBright { get; private set; }
    /// <summary>The journey has begun: the page fades out.</summary>
    public bool Begun => _begun;
    /// <summary>Counts what can be seen on the page.</summary>
    public int Version { get; private set; }

    private int _seen;

    /// <summary>Everything up to date. Call it a few times per second.</summary>
    public void Refresh()
    {
        if (g.Mode != "menu")
        {
            Begin();
            return;
        }
        var me = Crew.My;
        var lead = Lead;
        var started = Lobby.Started;
        var others = Others();
        var alone = others.Count == 0;
        for (var s = 0; s < Seats.Length; s++) Seats[s] = SeatOf(s, lead, started);
        for (var i = 0; i < Cards.Length; i++) Cards[i] = CardOf(CrewTables.Everybody[i], started);
        if (lead && !me.Ready && me.Picked) Lobby.Ready(true);
        var all = me.Picked && others.TrueForAll(m => m.Ready && m.Picked);
        var solo = lead && alone && !Trip.StartsWith("crew", StringComparison.Ordinal);
        Go = new LobbyButton(lead && !started, !all, solo ? Loc.L("Allein losfliegen", "Fly alone") : Loc.L("Ablegen", "Cast off"), all && !alone);
        CopyBright = lead && alone && !started;
        Ready = new LobbyButton(!lead && !started, !me.Picked, me.Ready ? Loc.L("Doch noch nicht", "Not yet after all") : Loc.L("Bereit", "Ready"), me.Picked && !me.Ready);
        Notice = new Notice(Say(lead, started, all, others),
            !lead || !alone || started || !me.Picked ? ""
                : solo ? Loc.L("Allein ist es die normale Reise, ohne dieses Schiff.", "Alone, it is the normal journey, without this ship.")
                : Loc.L("Die anderen können auch unterwegs dazukommen.", "The others can also join on the way."));
        MikaNote = lead && !started && !alone && all && !Crew.Members.Any(m => m.Picked && m.Who == Who.Mika)
            ? Loc.L("Mika muss an Bord sein: Das bist jetzt du.", "Mika has to be on board: that's you now.") : "";
        AsksRoom = lead && !_roomAsked && !alone && !_boarding.OverInternet;
        Ways(lead, alone);
        Refusals();
        var look = new HashCode();
        foreach (var seat in Seats) look.Add(seat);
        foreach (var card in Cards) look.Add(card);
        look.Add(Go);
        look.Add(Ready);
        look.Add(Notice);
        look.Add(MikaNote);
        look.Add((SameRoom, Locked, AsksRoom, Over, CopyBright, lead, Trip));
        foreach (var text in Help) look.Add(text);
        foreach (var address in Addresses) look.Add(address);
        var seen = look.ToHashCode();
        if (seen == _seen) return;
        _seen = seen;
        Version++;
    }

    private List<Member> Others() => [.. Crew.Members.Where(m => !m.Me && !m.Lost)];

    private LobbySeat SeatOf(int slot, bool lead, bool started)
    {
        var m = !Lobby.Waiting || lead ? Crew.Members.FirstOrDefault(x => x.Slot == slot && !x.Lost) : null;
        if (m is null) return new LobbySeat(false, false, Loc.L("Platz frei", "Free seat"), "", "", false, false);
        var ready = m.Ready || (m.Me && lead && m.Picked);
        var state = m.Loading ? Loc.L("Lädt …", "Loading …")
            : m.Gap > CrewTime.Grey ? Loc.L("Keine Verbindung", "No connection")
            : started ? Loc.L("An Bord", "Aboard")
            : ready ? Loc.L("Bereit", "Ready")
            : m.Picked ? CrewTables.FullName[(int)m.Who] : Loc.L("Sucht sich aus", "Choosing");
        return new LobbySeat(true, m.Me, m.Name, m.Lang.ToString().ToUpperInvariant(), state, ready, lead && !m.Me);
    }

    private LobbyCard CardOf(Who who, bool started)
    {
        var m = Crew.Members.FirstOrDefault(x => x.Picked && x.Who == who && !x.Lost);
        var gone = started ? Crew.Members.FirstOrDefault(x => x.Picked && x.Who == who && x.Lost) : null;
        var mine = m?.Me == true;
        var state = mine ? Loc.L("Du", "You") : m is not null ? m.Name : gone is not null ? Loc.L($"{gone.Name}, gerade weg", $"{gone.Name}, away") : Loc.L("Frei", "Free");
        return new LobbyCard(who, state, mine, (m is not null && !mine) || gone is not null || (started && Crew.My.Picked));
    }

    private string Say(bool lead, bool started, bool all, List<Member> others)
    {
        var me = Crew.My;
        if (started)
        {
            return me.Picked ? Loc.L("Es geht los …", "Here we go …")
                : Loc.L("Die Reise läuft schon. Such dir eine freie Karte aus, dann bist du an Bord.", "The journey is under way. Choose a free card and you're aboard.");
        }
        if (!me.Picked) return Loc.L("Such dir eine freie Karte aus.", "Choose a free card.");
        var wait = string.Join(", ", others.Where(m => !m.Ready || !m.Picked).Select(m => m.Name));
        var notReady = Loc.L($"Noch nicht bereit: {wait}", $"Not ready yet: {wait}");
        if (lead)
        {
            if (others.Count > 0) return all ? Loc.L("Alle sind bereit.", "Everyone is ready.") : notReady;
            return _boarding.OverInternet ? Loc.L("Schick den anderen den Code. Dann erscheinen sie hier.", "Send the others the code. Then they appear here.")
                : Loc.L("Schick den anderen die Adresse und den Code. Dann erscheinen sie hier.", "Send the others the address and the code. Then they appear here.");
        }
        if (!me.Ready) return Loc.L("Sag Bescheid, wenn du bereit bist.", "Say when you're ready.");
        if (wait.Length > 0) return notReady;
        var host = Crew.Members.FirstOrDefault(m => m.Slot == Crew.Session.HostSlot)?.Name;
        return host is not null && host != me.Name ? Loc.L($"Alle sind bereit. {host} legt gleich ab.", $"Everyone is ready. {host} is about to cast off.")
            : Loc.L("Alle sind bereit. Gleich geht es los.", "Everyone is ready. Off we go in a moment.");
    }

    /// <summary>How the others get here.</summary>
    private void Ways(bool lead, bool alone)
    {
        if (_boarding.OverInternet)
        {
            Addresses = [];
            Help = [Loc.L("Die anderen wählen „Gemeinsam fliegen“ und geben diesen Code ein.", "The others choose “Fly together” and enter this code.")];
            return;
        }
        if (!_boarding.Carries)
        {
            Addresses = _boarding.ShipAddress is { } at ? [("", at)] : [];
            Help = [];
            return;
        }
        Addresses = [.. _boarding.Addresses.Select(a => (a.Name, a.Address.ToString()))];
        if (Addresses.Count == 0)
        {
            Help = [Loc.L("Dieser Computer hat gerade keine Adresse, unter der andere ihn finden. Ist er mit eurem Netz verbunden?", "This computer has no address right now where others could find it. Is it connected to your network?")];
            return;
        }
        var help = new List<string>
        {
            Loc.L("Die anderen wählen „Gemeinsam fliegen“, dann „Zu Hause“, und geben Adresse und Code ein.", "The others choose “Fly together”, then “At home”, and enter the address and the code."),
        };
        if (lead)
        {
            help.Add(Loc.L("Dieser Computer trägt die Verbindung. Bitte nicht zuklappen.", "This computer carries the connection. Please don't close it."));
            if (alone && _real() - _born > Alone)
            {
                help.Add(Loc.L("Noch niemand da? Meist fragt die Firewall auf diesem Rechner nach: ECHOLOT im privaten Netz erlauben.",
                    "Nobody here yet? Usually the firewall on this computer is asking: allow ECHOLOT on private networks."));
            }
        }
        Help = help;
    }

    private void Refusals()
    {
        var refused = Lobby.Refused;
        if (refused is null)
        {
            Stopped = null;
            Over = Lobby.Waiting && !Lead ? new Notice(Loc.L("Du gehst an Bord …", "Going aboard …")) : null;
            return;
        }
        Stopped = refused switch
        {
            Refusal.Full => Why.Full,
            Refusal.Locked => Why.Locked,
            Refusal.Removed => Why.Removed,
            Refusal.Asleep => Why.Asleep,
            Refusal.Version => Crew.Session.Stranger is { } other ? Texts.Of(other) : Why.Outdated,
            Refusal.Gone => Crew.Session.Out ? Why.Gone : Why.Nobody,
            _ => throw new InvalidOperationException(refused.ToString()),
        };
        Over = Texts.Text(Stopped.Value);
    }

    // ---------- What the player does ----------

    public void Pick(Who who)
    {
        var me = Crew.My;
        if (Crew.Members.Any(m => m.Picked && m.Who == who && !m.Me)) return;
        if (me.Picked && me.Who == who && !Lead)
        {
            Lobby.Ready(false);
            Lobby.Pick(null);
        }
        else
        {
            Lobby.Pick(who);
            _chose = true;
        }
        Crew.Sound.Crew("tick");
    }

    public void Kick(int slot) => Lobby.Kick(slot);
    public void ToggleReady() => Lobby.Ready(!Crew.My.Ready);

    public void Room(bool on)
    {
        _roomAsked = true;
        Lobby.Room(on);
    }

    public void Lock(bool on) => Lobby.Lock(on);

    public void Choose(string trip)
    {
        if (Trips.Any(t => t.Id == trip)) Trip = trip;
    }

    /// <summary>Alone it is the normal journey: the game starts anew without a crew, and the main menu begins it by itself.</summary>
    public void CastOff()
    {
        if (_leaving || !Go.Shown || Go.Disabled) return;
        var (how, id) = Trip.Split(':') is [var a, var b] ? (a, b) : (Trip, null);
        if (Others().Count == 0 && how != "crew")
        {
            _leaving = true;
            _memory.Alone = how == "solo" ? Solo.Continue : Solo.New;
            _memory.Forget();
            Crew.Leave();
            return;
        }
        Lobby.CastOff(how switch { "crew" => How.Crew, "solo" => How.Solo, _ => How.New }, id);
    }

    public void Quit()
    {
        if (_leaving) return;
        _leaving = true;
        _memory.Forget();
        Crew.Leave();
    }

    /// <summary>Leaves this session and comes back with the next one, on the same seat.</summary>
    public void Again()
    {
        if (_leaving) return;
        _leaving = true;
        Crew.Leave();
    }

    /// <summary>
    /// Keyboard and gamepad: something is always chosen, first a free card, then "ready". Whoever has gone elsewhere stays there.
    /// </summary>
    /// <param name="lost">The keys are on nothing, or on something that cannot be chosen any more.</param>
    /// <param name="onCard">The keys are on a card.</param>
    public LobbyStep Guide(bool lost, bool onCard)
    {
        if (Lead || Lobby.Waiting || Lobby.Started) return LobbyStep.Stay;
        if (!Crew.My.Picked) return lost ? LobbyStep.FreeCard : LobbyStep.Stay;
        var go = _chose && (lost || onCard);
        _chose = false;
        return go ? LobbyStep.Ready : LobbyStep.Stay;
    }

    // ---------- The journey ----------

    private List<LobbyTrip> FindTrips()
    {
        var all = new List<LobbyTrip> { new("new", Loc.L("Neue Reise", "New journey"), Loc.L("Von vorn, am ersten März 2080", "From the start, on the first of March 2080")) };
        var i = 0;
        foreach (var j in Lobby.Journeys())
        {
            all.Add(new LobbyTrip("crew:" + j.Id, i++ > 0 ? Loc.L("Eine ältere Reise fortsetzen", "Continue an older journey") : Loc.L("Reise der Mannschaft fortsetzen", "Continue the crew's journey"),
                Join(j.Title, Day(j.Date), string.Join(", ", j.Names))));
        }
        if (Crew.Session.Saves.SoloCopy() is { } solo)
        {
            var at = MissionList.IndexOf(solo.Step);
            var title = solo.Done ? Loc.L("Freies Erkunden", "Free exploration") : at < 0 ? "" : (string)MissionList.All[at].Title;
            all.Add(new LobbyTrip("solo", Loc.L("Meine Reise mitnehmen", "Bring my journey"), Join(title, Day(solo.Date), Loc.L("deine eigene bleibt erhalten", "your own stays as it is"))));
        }
        return all;
    }

    private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => p.Length > 0));

    private static string Day(string date) =>
        DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
            ? Fmt.Date((d - DateTime.UnixEpoch).TotalDays + 2440587.5) : "";

    /// <summary>The journey has begun: for all when the host casts off, for somebody who joins once the ship is there.</summary>
    private void Begin()
    {
        if (_begun) return;
        _begun = true;
        Version++;
        _boarding.Remember();
        // The renderer itself takes back what the main menu does to the sun.
        g.Pipeline.ExposureBias = 1;
        g.Pipeline.ResetExposure = true;
        if (!Crew.My.Loading) return;
        var mission = Crew.Loads ?? (Crew.At.I < MissionList.All.Count ? MissionList.All[Crew.At.I].Id : "");
        Crew.Ui.Join(Sofar.All.TryGetValue(mission, out var text) ? new JoinStep("sofar", [.. text.Select(t => (string)t)]) : new JoinStep("black"));
    }
}
