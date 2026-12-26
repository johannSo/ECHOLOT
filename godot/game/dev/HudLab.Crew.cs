using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Echolot.Core.World;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Dev;

/// <summary>States with a crew: three friends with games of their own, connected within the program.</summary>
public partial class HudLab
{
    private static readonly string[] CrewStates =
    [
        "together", "togetherno", "togetherhome", "togetherhub", "togetherfriend", "lobby", "lobbyguest", "crewhud", "crewask", "crewhead", "crewcruise", "crewice", "crewflash", "crewout", "crewdown", "crewwheel",
        "crewcover", "crewpause", "crewpage", "crewleave", "crewcontrols", "crewmap", "crewlog", "crewcredits", "crewend",
    ];
    private const string Code = "KRMRN";

    private LoopHub? _hub;
    private readonly List<GameCore> _friends = [];

    private Func<NetWay, INet> OpenNet => way => _hub is { } hub ? hub.Net() : Nets.OpenNet(way);

    /// <summary>Everything a crew works with. Without a picture and without sound.</summary>
    private static void AddRest(GameCore g)
    {
        g.Add(new Interact(g));
        g.Add(new Scan(g));
        g.Add(new Receiver(g));
        g.Add(new Machines(g));
        g.Add(new Posts(g));
        g.Add(new IceFight(g));
        g.Add(new Jolts(g));
        g.Add(new Storm(g));
    }

    private void AddFriend(string name, bool open)
    {
        var friend = new GameCore(new MemoryStorage(), (uint)(_friends.Count + 2)) { Warn = (what, e) => GD.PushError($"{name}: {what}: {e}") };
        friend.Add(new Cruise(friend));
        friend.Add(new Flight(friend));
        friend.Add(new Eva(friend));
        AddRest(friend);
        friend.Add(new Logbook(friend));
        friend.Add(new StorySystem(friend));
        TaskQueue.Current = friend.Tasks;
        _ = friend.Init();
        friend.SetMode("menu");
        _ = CrewSystem.Install(friend, _hub!.Net().Join(Code).Value, new JoinOptions(Code, name, open));
        friend.Tasks.Run();
        TaskQueue.Current = g.Tasks;
        _friends.Add(friend);
    }

    /// <summary>All games move; the own one completely, not only its interface.</summary>
    private void CrewFrame(double real)
    {
        _hub!.Tick(real);
        foreach (var friend in _friends) friend.Step(real);
        TaskQueue.Current = g.Tasks;
    }

    private void Frames(int count)
    {
        for (var i = 0; i < count; i++) Frame(1 / 30.0);
    }

    private ICrew Crew => g.Crew!;

    /// <summary>Four aboard, everybody with a card. The one here leads.</summary>
    private void Board()
    {
        _hub = new LoopHub();
        _ = CrewSystem.Install(g, _hub.Net().Join(Code).Value, new JoinOptions(Code, "Johanna", Open: true));
        g.Tasks.Run();
        Frames(20);
        foreach (var name in (string[])["Friedrich-Wilhelm", "Ada", "Ilse"]) AddFriend(name, false);
        Frames(60);
        Crew.Lobby.Pick(Who.Mika);
        for (var i = 0; i < 3; i++) _friends[i].Crew!.Lobby.Pick(CrewTables.Everybody.Where(w => w != Who.Mika).ElementAt(i));
        Frames(90);
        if (Crew.Members.Count(m => m.Picked) != 4) GD.PushError($"only {Crew.Members.Count(m => m.Picked)} of 4 have a card");
    }

    private void CrewState(string state)
    {
        string L(string de, string en) => Loc.L(de, en);
        var hud = (CrewHud?)g.Crew?.Ui;
        switch (state)
        {
            case "together" or "togetherno" or "togetherhome":
                _ui.OpenMainMenu();
                Choose("crew");
                if (state == "togetherhome") _ui.Boarding.GoHome(true);
                if (state == "togetherno")
                {
                    _ui.Boarding.Name.Put("Johanna");
                    _ui.Boarding.Open();
                }
                break;
            case "togetherhub" or "togetherfriend":
                // For the check without a mouse: there is a net, and with "friend" somebody has already opened a ship.
                _hub = new LoopHub();
                _ui.OpenMainMenu();
                if (state == "togetherhub") break;
                AddFriend("Ilse", true);
                Frames(20);
                _friends[0].Crew!.Lobby.Pick(Who.Mika);
                Choose("crew");
                _ui.Boarding.Name.Put("Johanna");
                break;
            case "lobby" or "lobbyguest":
                _hub = new LoopHub();
                _ui.OpenMainMenu();
                if (state == "lobbyguest")
                {
                    AddFriend("Ilse", true);
                    Frames(20);
                }
                Choose("crew");
                _ui.Boarding.Name.Put("Johanna");
                if (state == "lobby") _ui.Boarding.Open();
                else
                {
                    _ui.Boarding.Code.Put(Code);
                    _ui.Boarding.Join();
                }
                Frames(60);
                if (state == "lobby")
                {
                    JoinLobby();
                    g.Crew?.Lobby.Pick(Who.Mika);
                }
                else _friends[0].Crew!.Lobby.Pick(Who.Mika);
                Frames(60);
                break;
            default:
                Aboard(state, hud!, L);
                break;
        }
    }

    /// <summary>Two friends come into the lobby that has been opened here.</summary>
    internal void JoinLobby()
    {
        if (g.Crew is null)
        {
            GD.PushError("nobody is aboard: " + _ui.Boarding.Notice);
            return;
        }
        var code = g.Crew.Lobby.Code;
        foreach (var name in (string[])["Friedrich-Wilhelm", "Ada"])
        {
            var friend = new GameCore(new MemoryStorage(), (uint)(_friends.Count + 2)) { Warn = (what, e) => GD.PushError($"{name}: {what}: {e}") };
            friend.Add(new Flight(friend));
            friend.Add(new Eva(friend));
            friend.Add(new StorySystem(friend));
            TaskQueue.Current = friend.Tasks;
            _ = friend.Init();
            friend.SetMode("menu");
            _ = CrewSystem.Install(friend, _hub!.Net().Join(code).Value, new JoinOptions(code, name));
            friend.Tasks.Run();
            TaskQueue.Current = g.Tasks;
            _friends.Add(friend);
        }
        Frames(60);
        _friends[0].Crew!.Lobby.Pick(CrewTables.Everybody.First(w => w != Who.Mika));
        _friends[0].Crew!.Lobby.Ready(true);
    }

    /// <summary>The friends in the lobby take what is left, and are ready.</summary>
    internal void ReadyAll()
    {
        foreach (var friend in _friends)
        {
            if (!friend.Crew!.My.Picked) friend.Crew.Lobby.Pick(CrewTables.Everybody.First(w => g.Crew!.Members.All(m => !m.Picked || m.Who != w)));
            friend.Crew.Lobby.Ready(true);
            Frames(20);
        }
    }

    private void Aboard(string state, CrewHud hud, Func<string, string, string> L)
    {
        var s = g.Ship;
        g.Get<Flight>("flight")!.Cam = "chase";
        (s.Speed, s.Alt) = (12640, 4.31e5);
        switch (state)
        {
            case "crewhud":
                Ui.Objective(L("Fliege zum Mond", "Fly to the Moon"), L("M  Systemkarte öffnen, Ziel wählen. Danach T  Reiseflug.", "M  Open the system map, choose a destination. Then T  cruise."));
                Ui.Subtitle("falk", L("Kurz die Lage. Seit elf Tagen hört unser Teleskop auf der Mondrückseite etwas.", "Here is where we stand. For eleven days our telescope has been hearing something."), 9);
                hud.Role(L("Du hältst das Schiff ruhig", "You hold the ship steady"), L("Friedrich-Wilhelm peilt mit dem Mast.", "Friedrich-Wilhelm takes the bearing with the mast."));
                hud.Tasks(
                [
                    new CrewTask("a", L("Empfängerschrank öffnen", "Open the receiver cabinet"), true),
                    new CrewTask("b", L("Netz der Antenne spannen", "Stretch the net of the antenna"), false),
                    new CrewTask("c", L("Kabel vom Schiff holen", "Fetch the cable from the ship"), false),
                ]);
                hud.Vote(new CrewVote("skip", 1, 2, "Enter"));
                Ui.Notify(L("Ada ist an Bord", "Ada is aboard"));
                Crew.Pings.Phrase(1);
                _friends[0].Crew!.Pings.Phrase(3);
                break;
            case "crewask":
                _ = hud.Offer(new Offer("lab", L("Friedrich-Wilhelm möchte ans Steuer. Übergeben", "Friedrich-Wilhelm would like to fly. Hand over"), "F", 60, 0.6));
                hud.Count(7);
                Ui.Letterbox(true);
                break;
            case "crewhead" or "crewcruise":
                // A friend takes the controls, so that the seat at the belly is free for the one here.
                if (state == "crewcruise")
                {
                    s.Pos = new DVec3(0, 0, -7e6);
                    if (!g.Get<Cruise>("cruise")!.Start(new TravelTarget("jupiter"))) GD.PushError("cruise did not start");
                    Frames(60);
                }
                Crew.LeaveSeat();
                Frames(5);
                _friends[0].Crew!.TakeSeat();
                Frames(60);
                Crew.Heads.Go(Head.Belly);
                Frames(60);
                if (!Crew.Heads.On) GD.PushError("no head");
                break;
            case "crewice" or "crewflash":
                // Only who does not fly has time for it.
                Crew.LeaveSeat();
                Frames(5);
                _friends[0].Crew!.TakeSeat();
                Frames(60);
                Crew.Repair.Offer(state == "crewice" ? RepairKind.Eis : RepairKind.Blitz, [Crew.Me]);
                Frames(60);
                if (!((Repair)Crew.Repair).Shown) GD.PushError("nothing to repair");
                break;
            case "crewout" or "crewdown":
                Walking();
                Frames(10);
                var eva = g.Get<Eva>("eva")!;
                _friends[0].SetRef("moon");
                _friends[0].Ship.Pos = g.Ship.Pos;
                _friends[0].Ship.Landed = true;
                var other = _friends[0].Get<Eva>("eva")!;
                (other.Pos, other.O2, other.Active) = (eva.Pos + new DVec3(-6, 5, 0), 0.2, true);
                _friends[0].SetMode("eva");
                if (state == "crewdown") Crew.Help.Fall();
                Frames(30);
                break;
            case "crewwheel":
                GetViewport().PushInput(new InputEventKey { PhysicalKeycode = Key.Alt, Keycode = Key.Alt, Pressed = true });
                break;
            case "crewcover":
                hud.Join(new JoinStep("black"));
                hud.Join(new JoinStep("sofar",
                [
                    L("Ein Teleskop auf der Mondrückseite hat einen Rhythmus gehört, der nicht zu Jupiter gehört.", "A telescope on the far side of the Moon has heard a rhythm that does not belong to Jupiter."),
                    L("Auf dem Mars liegt der zweite Empfänger. Er hört dasselbe.", "The second receiver lies on Mars. It hears the same."),
                ]));
                break;
            case "crewpause" or "crewpage" or "crewleave" or "crewcontrols":
                _ui.OpenPause();
                Frames(5);
                if (state != "crewpause") Choose(state switch { "crewpage" => "crew", "crewleave" => "leave", _ => "controls" });
                break;
            case "crewmap":
                typeof(StorySystem).GetProperty(nameof(StorySystem.Done))!.SetValue(_story, true);
                _ui.OpenMap();
                ((MapScreen)_ui.TopScreen!).Map.Pick("jupiter");
                break;
            case "crewlog":
                foreach (var who in CrewTables.Everybody) g.Get<Scan>("scan")!.Done.Add(Finds.All[(int)who].Id.Id());
                LogPages.LastTab = LogTab.Places;
                _ui.OpenLog();
                break;
            case "crewcredits":
                _ = Ui.Credits();
                Frames(500);
                break;
            case "crewend":
                _story!.Flags["branch"] = "answer";
                foreach (var who in CrewTables.Everybody) Crew.Book.Hands[who] = (int)who % 2 == 0 ? "answer" : "listen";
                _ = Ui.Credits();
                Keys("Escape");
                g.Events.Emit("story", new StoryStep("free", "", ""));
                Frames(60);
                break;
        }
    }
}
