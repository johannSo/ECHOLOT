using System.Diagnostics;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Ui;

namespace Echolot.Core.Crew;

/// <summary>
/// Port of Boarding and CrewPane in src/crew/ui/lobby.ts, without the drawing: page "Fly together" of the main menu with name, way, code
/// and address, opening a ship and going aboard one (CREW.md 2.3). Nothing is connected before the player presses one of the two buttons.
/// </summary>
/// <remarks>
/// In place of the ways of the browser there are two: over the internet with only the code, and at home with address and code. Links do not
/// exist; an address copied from the browser version carries its code.
/// </remarks>
public sealed class Boarding
{
    public const string NameKey = "echolot.crew.name", WayKey = "echolot.crew.way";
    private const int MaxName = 24, MaxAddress = 60;
    /// <summary>Seconds until the page says something: a refusal, or that nobody is there.</summary>
    private const double SayStop = 1.5, SayNobody = 8, SayAway = 3.5;
    /// <summary>So long whoever wants to open the ship again waits while others of the crew are choosing a new host.</summary>
    private const double Choosing = 14;

    private readonly GameCore g;
    private readonly CrewMemory _memory;
    private readonly Func<NetWay, INet> _open;
    private readonly Func<double> _real;

    /// <summary>Another attempt has begun, or the page is closed: everything older ends.</summary>
    private int _run;
    private ILink? _link;
    private bool _gone;
    private double _since;
    /// <summary>After so many seconds this game opens the ship itself again; 0 = never.</summary>
    private double _own;
    private NetWay _way = new Online();
    /// <summary>Nobody was under this code.</summary>
    private string _free = "";

    /// <param name="open">Another way to the net (tests).</param>
    /// <param name="real">Clock in s that runs on while the game stands still (tests).</param>
    public Boarding(GameCore game, CrewMemory memory, Func<NetWay, INet>? open = null, Func<double>? real = null)
    {
        g = game;
        _memory = memory;
        _open = open ?? Nets.OpenNet;
        _real = real ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        Name = new TextInput(Read(NameKey) ?? "", MaxName);
        Code = new TextInput("", 5, CleanCode, Nets.Alphabet);
        Address = new TextInput("", MaxAddress, TakeAddress, "0123456789.:");
        AtHome = Read(WayKey) == "home";
        if (memory.Berth is { } berth)
        {
            Code.Put(berth.Code);
            AtHome = berth.Way is Home;
            if (berth.Way is Home { Address: { } at }) Address.Put(at.ToString());
        }
        Name.Changed += Tell;
        Code.Changed += Tell;
        Address.Changed += Tell;
    }

    public TextInput Name { get; }
    public TextInput Code { get; }
    /// <summary>Only at home: address of whoever opened the ship.</summary>
    public TextInput Address { get; }
    public bool AtHome { get; private set; }
    public Notice Notice { get; private set; }
    /// <summary>The notice is a refusal, not just news.</summary>
    public bool Warns { get; private set; }
    /// <summary>What stands in the way, for the button "At home" and for tests; null = nothing.</summary>
    public Stop? Stopped { get; private set; }
    public bool Busy { get; private set; }
    public bool CanOpen => !Busy;
    public bool CanJoin => !Busy && Nets.IsCode(Code.Text) && (!AtHome || Address.Text.Length > 0);
    /// <summary>Over the internet it does not work right now: the page offers to try it at home.</summary>
    public bool OffersHome => !AtHome && Stopped is Stop.NotSetUp or Stop.NoRelay;
    /// <summary>Something on the page looks different now.</summary>
    public event Action? Changed;
    /// <summary>The player is in the room: the lobby follows.</summary>
    public event Action<CrewSystem>? Aboard;
    /// <summary>This field is missing: the keys belong there.</summary>
    public event Action<TextInput>? Wants;
    public CrewSystem? Crew { get; private set; }

    // ---------- Texts ----------

    /// <summary>What the others need, below the page.</summary>
    public string WayText => AtHome
        ? Loc.L("Alle müssen im selben Netz sein. Steht das Schiff bereit, siehst du seine Adresse und den Code für die anderen.",
            "Everyone has to be on the same network. Once the ship is open, you see its address and the code for the others.")
        : Loc.L("Die anderen brauchen nur den Code, egal wo sie sind.", "The others only need the code, wherever they are.");

    // ---------- Fields ----------

    private string? Read(string key)
    {
        try
        {
            return g.Storage.Get(key);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Store(string key, string value)
    {
        try
        {
            g.Storage.Set(key, value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Then it is asked for again next time.
        }
    }

    private static string CleanCode(string text)
    {
        if (HomeAddress.Parse(text, out var code) is not null && code is not null) return code;
        return new string([.. text.ToUpperInvariant().Where(Nets.Alphabet.Contains)]);
    }

    /// <summary>A pasted link of the browser version brings its code along.</summary>
    private string TakeAddress(string text)
    {
        var plain = text.Trim();
        if (HomeAddress.Parse(plain, out var code) is not { } at || code is null) return plain;
        Code.Put(code);
        return at.ToString();
    }

    public void GoHome(bool home)
    {
        if (home == AtHome) return;
        Cancel();
        AtHome = home;
        Store(WayKey, home ? "home" : "online");
        Say(null);
    }

    private void Tell() => Changed?.Invoke();

    private void Say(Notice? notice, bool warns = false, Stop? stop = null)
    {
        Notice = notice ?? default;
        Warns = warns;
        Stopped = stop;
        Tell();
    }

    private void StopAt(Stop stop)
    {
        if (Stopped != stop) Say(Stops.Text(stop), true, stop);
    }

    /// <summary>The name, otherwise the request for one. Nobody can type with a gamepad.</summary>
    private string? Who()
    {
        var name = Check.CleanName(Name.Text);
        if (name is null && g.Input.OnPad) Name.Put(name = Loc.L("Gast ", "Guest ") + (2 + (int)(g.Rng.Next() * 98)));
        if (name is null)
        {
            Say(new Notice(Loc.L("Wie heißt du? Ein Vorname reicht.", "What is your name? A first name will do.")), true);
            Wants?.Invoke(Name);
        }
        return name;
    }

    // ---------- Opening and going aboard ----------

    /// <summary>After the page has been opened: goes back at once if this game was aboard a ship.</summary>
    public void Begin()
    {
        if (_memory.Berth is { } t && Check.CleanName(Name.Text) is not null) Join(t.Host ? 4 + t.Slot : t.Started ? 10 + 3 * t.Slot : 0);
    }

    private NetWay Way(bool opening)
    {
        if (!AtHome) return new Online(g.Settings.Relay);
        return opening || Address.Text.Length == 0 ? new Home() : new Home(HomeAddress.Parse(Address.Text, out _));
    }

    /// <summary>
    /// Opens a ship. If nobody was under the code that has been entered, it keeps this one, so that what the others were told stays valid.
    /// </summary>
    public void Open() => Open("");

    private void Open(string again)
    {
        if (Who() is not { } name || (Busy && again.Length == 0)) return;
        var run = Cancel();
        Busy = true;
        Say(new Notice(Loc.L("Das Schiff wird bereitgestellt …", "Opening the ship …")));
        var code = again.Length > 0 ? again : _free == Code.Text && Nets.IsCode(_free) ? _free : Nets.NewCode();
        _ = Opening(run, code, name);
    }

    private async GameTask Opening(int run, string code, string name)
    {
        var way = Way(true);
        var link = await Dial(run, way, code);
        if (link is null) return;
        await Enter(link, _memory.Berth is { } old && old.Code == code ? old with { Way = way, Host = true } : new Berth(code, way, Host: true), name, true);
    }

    /// <summary>Goes aboard. First it looks whether somebody waits there.</summary>
    public void Join() => Join(0);

    private void Join(double own)
    {
        if (Who() is not { } name || Busy) return;
        if (!Nets.IsCode(Code.Text))
        {
            Say(new Notice(Loc.L("Ein Code hat fünf Zeichen, zum Beispiel AB3CD.", "A code has five characters, for example AB3CD.")), true);
            Wants?.Invoke(Code);
            return;
        }
        var way = own > 0 && _memory.Berth is { } berth ? berth.Way : Way(false);
        if (AtHome && way is Home { Address: null } && own == 0)
        {
            Say(new Notice(
                Address.Text.Length == 0 ? Loc.L("Zu Hause brauchst du auch die Adresse des Schiffs.", "At home you also need the address of the ship.")
                    : Loc.L("Das ist keine Adresse in eurem Netz.", "That is not an address on your network."),
                Loc.L("Sie steht bei der Person, die es bereitgestellt hat, zum Beispiel 192.168.1.20.", "The person who opened it can see it, for example 192.168.1.20.")), true);
            return;
        }
        var run = Cancel();
        Busy = true;
        Say(new Notice(Loc.L("Du gehst an Bord …", "Going aboard …")));
        _ = Joining(run, way, Code.Text, name, own);
    }

    private string _joinName = "", _joinCode = "";

    private async GameTask Joining(int run, NetWay way, string code, string name, double own)
    {
        var link = await Dial(run, way, code);
        if (link is null) return;
        (_link, _gone, _since, _own, _way, _joinName, _joinCode) = (link, false, _real(), own, way, name, code);
        link.OnEnd(_ => _gone |= _link == link);
    }

    private async GameTask<ILink?> Dial(int run, NetWay way, string code)
    {
        try
        {
            var link = await _memory.Open(way, _open).Join(code);
            if (run == _run) return link;
            link.Leave();
        }
        catch (JoinRefused e)
        {
            if (run != _run) return null;
            Busy = false;
            StopAt(e.Why switch
            {
                JoinFail.NotSetUp => Stop.NotSetUp,
                JoinFail.TooOften => Stop.TooOften,
                JoinFail.Refused => Stop.Full,
                _ => way switch { Online => Stop.NoRelay, Home { Address: null } => Stop.NotOpened, _ => Stop.NoShip },
            });
            _memory.Close();
        }
        return null;
    }

    /// <summary>Every frame while the page is open: looks into the room before anything is set up.</summary>
    public void Tick()
    {
        if (_link is not { } link) return;
        var peers = link.Peers();
        var see = Look(peers);
        var t = _real() - _since;
        if (see.Ship)
        {
            _link = null;
            _ = Enter(link, _memory.Berth is { } old && old.Code == _joinCode ? old with { Way = _way } : new Berth(_joinCode, _way), _joinName, false);
            return;
        }
        if (_gone)
        {
            _link = null;
            Busy = false;
            StopAt(_way is Online ? Stop.NoRelay : Stop.NoShip);
            return;
        }
        if (_own > 0 && see.Why is null)
        {
            if (t > SayAway && Stopped is null && !_away)
            {
                _away = true;
                Say(new Notice(Loc.L("Euer Schiff ist gerade nicht da.", "Your ship is not there right now."),
                    Loc.L("Kommt es nicht zurück, wird es gleich wieder bereitgestellt. Eure Reise ist gespeichert.",
                        "If it does not come back, it will be opened again in a moment. Your journey is saved.")));
            }
            if (t > (see.Crew ? Math.Max(_own, Choosing) : _own)) Again();
            return;
        }
        if (!(see.Why is null ? t > SayNobody : t > SayStop)) return;
        if (see.Why is null) _free = _joinCode;
        // It goes on by itself as soon as something changes; until then the buttons work again.
        Busy = false;
        StopAt(see.Why ?? Stop.Nobody);
    }

    private bool _away;

    /// <summary>Opens the ship of this berth again. At somebody else's address only they can.</summary>
    private void Again()
    {
        if (_way is Home { Address: not null })
        {
            _own = 0;
            return;
        }
        Open(_joinCode);
    }

    private readonly record struct Sight(bool Ship, Stop? Why, bool Crew);

    /// <summary>What a look into the room shows: a ship to board, or why not. Neither = nobody yet.</summary>
    private Sight Look(IReadOnlyList<PeerInfo> peers)
    {
        VersionInfo? other = null;
        Roster? host = null;
        var crew = false;
        foreach (var p in peers)
        {
            if (p.Me || Check.Version(p.Data) is not { } version) continue;
            if (!version.Same)
            {
                other = version;
                continue;
            }
            // Just leaving. It may even be this game itself, before it started anew.
            if (Check.Hello(p.Data) is { Bye: true }) continue;
            crew = true;
            if (Check.Claim(p.Data) is not { } claim || Array.IndexOf(claim.Peers, p.Id) < 0) continue;
            if (host is null || (claim.Started != host.Started ? claim.Started : claim.Epoch > host.Epoch)) host = claim;
        }
        if (host is null) return new Sight(false, other is { } o ? Stops.Of(o) : null, crew);
        if (Read(Session.KeyName) is { } key)
        {
            var mark = Marks.MarkOf(key);
            if (Array.IndexOf(host.Marks, mark) >= 0) return new Sight(true, null, true);
            if (Array.IndexOf(host.Banned, mark) >= 0) return new Sight(false, Stop.Removed, true);
        }
        if (host.Locked) return new Sight(false, Stop.Locked, true);
        foreach (var id in host.Peers) if (id is null || !peers.Any(p => !p.Me && p.Id == id)) return new Sight(true, null, true);
        return new Sight(false, Stop.Full, true);
    }

    private async GameTask Enter(ILink link, Berth berth, string name, bool open)
    {
        Store(NameKey, name);
        var crew = Crew = await CrewSystem.Install(g, link, new JoinOptions(berth.Code, name, open));
        _memory.Keep(berth);
        // After every change of host and when casting off: whoever leads now opens the ship again after a new start.
        g.Events.On<CrewEvent>("crew", e =>
        {
            if (e.Kind == "host") Remember();
        });
        Close();
        Aboard?.Invoke(crew);
    }

    /// <summary>Writes down the own part in the ship. Whoever has left stays outside.</summary>
    public void Remember()
    {
        if (Crew is not { } c || _memory.Berth is not { } berth || berth.Code != c.Lobby.Code) return;
        _memory.Keep(berth with { Host = c.Host, Started = c.Lobby.Started, Slot = c.Me });
    }

    /// <summary>Ends whatever is under way and returns the number of the next attempt.</summary>
    private int Cancel()
    {
        var link = _link;
        _link = null;
        _away = false;
        link?.Leave();
        Busy = false;
        return ++_run;
    }

    /// <summary>The page is closed.</summary>
    public void Close()
    {
        Cancel();
        if (Crew is null) _memory.Close();
    }

    // ---------- For the lobby ----------

    /// <summary>Own addresses for the others, the likeliest first; empty if this game does not carry the connection.</summary>
    public IReadOnlyList<(string Name, HomeAddress Address)> Addresses => (_memory.Net as HomeNet)?.Addresses ?? [];
    /// <summary>This computer carries the connection.</summary>
    public bool Carries => _memory.Net is HomeNet;
    /// <summary>Address of the ship at home, as somebody else has entered it.</summary>
    public string? ShipAddress => _memory.Berth?.Way is Home { Address: { } at } ? at.ToString() : null;
    public bool OverInternet => _memory.Berth?.Way is Online;
}
