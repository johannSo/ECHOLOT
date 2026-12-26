using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;
using Echolot.Core.Ui;
using Echolot.Core.World;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Dev;

/// <summary>What one of several games on this computer does, from the arguments after "--".</summary>
/// <param name="Folder">Shared by all of them: the first writes into the file "ship" where the others find it.</param>
/// <param name="Seat">0 opens the ship, all others go aboard it. Each has its save games in Folder/Seat.</param>
/// <param name="Relay">Address of a relay; null = at home, over the first game.</param>
/// <param name="From">Stage to begin with, for example m3/schuerfer. Only for seat 0.</param>
/// <param name="Bot">A bot plays instead of a person, and Folder/Seat/state tells what it sees. It stops when the file Folder/Seat/quit appears.</param>
/// <param name="Crew">Bot: so many have to be aboard before the ship casts off.</param>
public sealed record CrewWindowOptions(string Folder, int Seat, string? Relay, string? From, bool Bot, int Crew)
{
    private static readonly string[] Names = ["Johanna", "Ilse", "Friedrich", "Tove"];

    public string Own => Path.Combine(Folder, Seat.ToString(CultureInfo.InvariantCulture));
    public string ShipFile => Path.Combine(Folder, "ship");
    public string Name => Names[Seat];

    /// <summary>--crew folder [--seat 0…3] [--relay address] [--from stage] [--crew-bot players]; null = none of these.</summary>
    public static CrewWindowOptions? Parse(Func<string, string?> option)
    {
        if (option("--crew") is not { } folder) return null;
        var seat = Math.Clamp(int.Parse(option("--seat") ?? "0", CultureInfo.InvariantCulture), 0, CrewTables.Max - 1);
        var bots = option("--crew-bot");
        return new CrewWindowOptions(folder, seat, option("--relay"), option("--from"), bots is not null, int.Parse(bots ?? "1", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The save games of this window. The first one gets an own journey that has come as far as From, which the lobby then offers to copy;
    /// the ship in orbit around the Earth, because every stage leads by itself to where it is played.
    /// </summary>
    public IStorage Storage()
    {
        Directory.CreateDirectory(Own);
        var storage = new FileStorage(Own);
        if (From is null || Seat != 0) return storage;
        var at = From.Split('/');
        var mission = MissionList.IndexOf(at[0]) is var i && i >= 0 ? MissionList.All[i] : throw new ArgumentException($"No mission {at[0]}: {string.Join(' ', MissionList.All.Select(m => m.Id))}");
        if (at.Length > 1 && mission.Stages.All(s => s.Id != at[1])) throw new ArgumentException($"{at[0]} has no stage {at[1]}: {string.Join(' ', mission.Stages.Select(s => s.Id))}");
        var flags = new JsonObject();
        foreach (var before in MissionList.All.Take(i)) flags["done_" + before.Id] = true;
        var up = MathX.LatLonToDir(8, -166);
        var ship = new SavedShip("earth", up * (Bodies.Get("earth").R + 4.12e5), MathX.LookQuat(MathX.EastNorth(up).North, up), 1, 0, false, false);
        new SaveFile { Step = mission.Id, Stage = at.Length > 1 ? at[1] : mission.Stages[0].Id, Title = mission.Title, Flags = flags, Ship = ship }.Store(storage);
        return storage;
    }
}

/// <summary>
/// Takes one of several games on this computer through the pages a player would use: "Fly together", the name, opening or joining, the card.
/// Then a person goes on from the lobby, or a bot casts off and plays (godot/tools/crew.sh, godot/tools/crewgame.py).
/// </summary>
public sealed partial class CrewWindow(Func<GameSession> current, CrewWindowOptions o) : Node
{
    /// <summary>After the way back to the main menu it is another one.</summary>
    private GameSession Session => current();
    private enum Step { Menu, Ship, Aboard, Card, CastOff, Play }

    private Step _step;
    private double _t, _wait, _next;
    private GameCore G => Session.G;

    public override void _Ready() => GetWindow().Title = $"ECHOLOT {o.Seat + 1}: {o.Name}";

    public override void _Process(double delta)
    {
        _t += delta;
        if (o.Bot && File.Exists(Path.Combine(o.Own, "quit")))
        {
            File.Delete(Path.Combine(o.Own, "quit"));
            Session.Quit();
            return;
        }
        if (!Session.Loaded || _t < _wait) return;
        TaskQueue.Current = G.Tasks;
        switch (_step)
        {
            case Step.Menu: OpenPage(); break;
            case Step.Ship: GoAboard(); break;
            case Step.Aboard when G.Crew is not null: Arrived(); break;
            // The ship is not there yet, or somebody else has just taken over: once more.
            case Step.Aboard when !Session.Ui.Boarding.Busy: _step = Step.Ship; _wait = _t + 2; break;
            case Step.Card: TakeCard(); break;
            case Step.CastOff: CastOff(); break;
            case Step.Play when _t >= _next:
                _next = _t + 0.5;
                Tell();
                break;
        }
    }

    private void OpenPage()
    {
        if (Session.Ui.Booting || Session.Ui.TopScreen is not Shell shell) return;
        shell.Choose("crew");
        if (o.Relay is { } relay) G.Settings.Relay = relay;
        var page = Session.Ui.Boarding;
        page.GoHome(o.Relay is null);
        page.Name.Put(o.Name);
        _step = Step.Ship;
    }

    private void GoAboard()
    {
        var page = Session.Ui.Boarding;
        var open = o.Seat == 0 && !File.Exists(o.ShipFile);
        if (open) page.Open();
        else
        {
            if (!File.Exists(o.ShipFile) || File.ReadAllText(o.ShipFile).Split(' ') is not [var code, var address]) return;
            page.Code.Put(code);
            if (o.Relay is null) page.Address.Put(address);
            page.Join();
        }
        _step = Step.Aboard;
    }

    private void Arrived()
    {
        _step = Step.Card;
        if (File.Exists(o.ShipFile)) return;
        var address = Session.Memory.Net is HomeNet { Port: { } port } ? $"127.0.0.1:{port}" : "-";
        // Whole or not at all: the others look for it all the time.
        File.WriteAllText(o.ShipFile + ".new", $"{G.Crew!.Lobby.Code} {address}");
        File.Move(o.ShipFile + ".new", o.ShipFile);
    }

    private void TakeCard()
    {
        var crew = G.Crew!;
        if (crew.Lobby.Waiting) return;
        if (!crew.My.Picked)
        {
            crew.Lobby.Pick((Who)o.Seat);
            _wait = _t + 0.5;
            return;
        }
        if (o.From is not null && (Session.Ui.TopScreen as LobbyScreen)?.Model is { } lobby) lobby.Choose("solo");
        crew.Lobby.Ready(true);
        if (o.Bot) _step = Step.CastOff;
        else SetProcess(false);
    }

    private void CastOff()
    {
        var crew = G.Crew!;
        if (!crew.Lobby.Started)
        {
            if (crew.Host && crew.Members.Count(m => m.Picked && !m.Lost) >= o.Crew) crew.Lobby.CastOff(o.From is null ? Core.Crew.CastOff.New : Core.Crew.CastOff.Solo);
            return;
        }
        _ = new Bot(G, Session.Story).Run(new BotOptions { Fresh = false, Limit = 1e9 });
        _step = Step.Play;
    }

    /// <summary>What has to be the same for everybody after a while, and who does what.</summary>
    private void Tell()
    {
        var (crew, story) = (G.Crew, Session.Story);
        var state = new JsonObject
        {
            ["at"] = $"{story.Step}/{story.Stage?.Id}", ["no"] = crew?.At.No ?? -1, ["done"] = story.Done, ["mode"] = G.Mode, ["body"] = G.World.Ref.Id,
            ["host"] = crew?.Host == true, ["pilot"] = crew?.Pilot == true, ["slot"] = crew?.Me ?? -1, ["who"] = crew?.My.Who.ToString(),
            ["members"] = Texts(crew?.Members.Where(m => !m.Lost).Select(m => m.Name) ?? []),
            ["log"] = Texts(G.Get<Core.Story.Logbook>("log")!.List), ["scanned"] = Texts(G.Get<Scan>("scan")!.Done), ["heard"] = Texts(story.Radio.Heard),
            ["ship"] = new JsonArray(G.Ship.Pos.X, G.Ship.Pos.Y, G.Ship.Pos.Z), ["landed"] = G.Ship.Landed,
            ["flags"] = story.Flags.DeepClone(), ["t"] = Math.Round(G.Time, 1), ["fps"] = Engine.GetFramesPerSecond(),
            ["fade"] = Math.Round(G.Pipeline.Fade, 2), ["cam"] = G.Get<Flight>("flight")?.Cam, ["screen"] = Session.Ui.TopScreen?.GetType().Name,
            ["errors"] = Texts([.. Session.Failures, .. story.Errors]),
        };
        var file = Path.Combine(o.Own, "state");
        File.WriteAllText(file + ".new", state.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(file + ".new", file, true);
    }

    private static JsonArray Texts(IEnumerable<string> all) => [.. all.Select(x => (JsonNode)x)];
}
