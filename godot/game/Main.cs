using System.Globalization;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Game.Checks;
using Echolot.Game.Dev;
using Echolot.Game.Entities;
using Echolot.Game.Entities.Crew;
using Echolot.Game.Entities.Gear;
using Echolot.Game.Entities.Scenery;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Echolot.Game.Render.Post;
using Godot;
using Surface = Echolot.Game.Render.Surface;
using CrewMemory = Echolot.Core.Crew.CrewMemory;

namespace Echolot.Game;

/// <summary>
/// The only node with logic of its own: builds the game and calls its step once per frame.
/// Arguments after "--": --check Name (test, exit code 0 or 1), --shot view out.png (see Shot),
/// --autoplay normal|auto|ruhig|eilig [--from m1/anflug] [--until m2] [--speed 4] [--watch] [--pictures folder] (the bot plays, exit code 0 = without
/// errors; --watch lists long frames and compiled pipelines),
/// --crew folder [--seat 0…3] [--from stage] (one of several games on this computer, goes aboard by itself; see tools/crew.sh and CrewWindow),
/// --perf (frame times, see Perf), --quit-after seconds (closes the window like Alt+F4, see tools/quit.sh).
/// </summary>
public partial class Main : Node
{
    /// <summary>Longest time to wait for the last answers of the GPU and for loading threads before quitting, in ms.</summary>
    private const ulong LongestWait = 900;

    private static RenderHost? _host;
    private GameSession? _session;
    /// <summary>The ship one belongs to, for the way back aboard.</summary>
    private readonly CrewMemory _memory = new();
    private bool _quitting;

    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false;
        var args = OS.GetCmdlineUserArgs();
        if (Option(args, "--check") is { } check) RunCheck(check);
        else if (Option(args, "--shot") is not null) TakeShots(args);
        else if (Option(args, "--autoplay") is { } style) RunBot(style, args);
        else if (Array.IndexOf(args, "--perf") >= 0) RunPerf(args);
        else if (CrewWindowOptions.Parse(name => Option(args, name)) is { } crew) RunCrew(crew);
        else if (Option(args, "--quit-after") is { } seconds) QuitAfter(double.Parse(seconds, CultureInfo.InvariantCulture));
        else Start(new FileStorage(OS.GetUserDataDir()));
    }

    private static string? Option(string[] args, string name, int offset = 1)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + offset < args.Length ? args[i + offset] : null;
    }

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest) return;
        SaveAndQuit();
    }

    private void SaveAndQuit()
    {
        if (_quitting) return;
        try
        {
            _session?.Save();
        }
        catch (Exception e)
        {
            GD.PushError("saving: " + e);
        }
        try
        {
            _session?.Goodbye();
        }
        catch (Exception e)
        {
            GD.PushError("leaving the crew: " + e);
        }
        Quit(0);
    }

    /// <summary>The only way out: lets the GPU finish first.</summary>
    private async void Quit(int code)
    {
        if (_quitting) return;
        _quitting = true;
        LastResort.Arm(code);
        try
        {
            Assets.Stopping = true;
            _session?.Stop(); // no further step may touch what is freed below
            var start = Time.GetTicksMsec();
            if (_host is { } host)
            {
                host.Post.Measured.Stopped = true;
                while (!(host.Post.Measured.Idle && Assets.AllEnded) && Time.GetTicksMsec() - start < LongestWait) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                host.Close();
            }
            Gpu.Shutdown();
        }
        catch (Exception e)
        {
            GD.PushError("quitting: " + e); // the window has to close anyway
        }
        LastResort.Leave(code);
        GetTree().Quit(code);
    }

    private async void RunCheck(string name) => Quit(await Check.Execute(this, name));

    private async void TakeShots(string[] args)
    {
        var code = 1;
        try
        {
            code = await new Shot(this, args).Run();
        }
        catch (Exception e)
        {
            GD.Print("FAILED ", e);
        }
        Quit(code);
    }

    /// <summary>The whole picture of a game. New parts are added here; they run in this order.</summary>
    internal static RenderHost BuildPicture(Node parent, GameCore g)
    {
        var host = new RenderHost { Name = "World" };
        parent.AddChild(host);
        host.Setup(g);
        host.Add(new AirChoice(g));
        var shadows = new SunShadows(g, host);
        host.Add(shadows);
        var surface = new Surface(g, host, shadows);
        host.Add(surface);
        host.Add(g.Add(new Rocks(g, host, surface, shadows)));
        var stars = new StarSky(g);
        host.Add(stars);
        host.Post.AddStage(-10, stars);
        var clouds = g.Add(new Clouds(g, Tiles.ForProcessor, () => host.Seconds));
        var cloudStage = new CloudStage(g, host, clouds);
        host.Add(cloudStage);
        host.Post.AddStage(CloudStage.Order, cloudStage);
        host.Add(new AirVeil(host));
        host.Add(new SunView(g, host));
        var bodies = new FarBodies(g, host);
        bodies.SetView("earth", new EarthView(g, host));
        g.Add(new GasSystem(g, host, bodies));
        AddWeather(g, host);
        host.Add(bodies);
        host.Add(host.Sky = new EnvSky(g, host.Environment));
        _host = host;
        return host;
    }

    /// <summary>Plumes, the gust front of Titan, particles, lightning and ice.</summary>
    private static void AddWeather(GameCore g, RenderHost host)
    {
        var plumes = g.Add(new Plumes(g));
        host.Post.AddStage(PlumeStage.Order, new PlumeStage(g, plumes));
        var squall = new SquallStage(g);
        host.Add(squall);
        host.Post.AddStage(SquallStage.Order, squall);
        var flurry = new FlurryView(host, plumes.Flurry, Plumes.FlurryCount);
        host.Add(flurry);
        host.Add(new FlurryView(host, g.Get<Clouds>("clouds")!.Flurry, Clouds.FlurryCount));
        var bolt = new BoltView(g, host);
        host.Add(bolt);
        var ice = new IceView(g, host);
        host.Add(ice);
        g.Add(new WeatherWarmUp(host, "weatherWarmUp", () => [flurry.Sample(), bolt.Sample(), .. ice.Samples()]));
    }

    /// <summary>Systems that belong to the picture (ship, figure, rocks, places), in the order of src/main.ts.</summary>
    internal static void AddPictureSystems(Node parent, GameCore g, RenderHost host)
    {
        g.Add(new GroundWarmUp(g, host));
        g.Add(new BodyWarmUp(host));
        var pose = g.Add(new AstronautPose(g));
        var prints = g.Add(new Footprints(g));
        host.Add(g.Add(new Sites(g, host)));
        var cloudLife = new CloudLifeView(g, host);
        g.Add(cloudLife.Life);
        host.Add(cloudLife);
        g.Add(new CreatureWarmUp(cloudLife));
        var ship = g.Add(new ShipView(g, host));
        host.Add(ship);
        var astronaut = new Astronaut(g, host, pose);
        host.Add(astronaut);
        host.Add(new FootprintsView(g, host, prints));
        var things = new Things(g, host, astronaut, pose);
        host.Add(things);
        var sparks = g.Add(new MachineSparks(g));
        var machines = new MachineSparksView(host, sparks, astronaut);
        host.Add(machines);
        var prospectors = new ProspectorsView(g, host, sparks);
        host.Add(prospectors);
        g.Add(new GearWarmUp(host, things, prospectors));
        g.Add(new WeatherWarmUp(host, "machineWarmUp", machines.Samples));
        host.Add(new FriendsView(g, host, astronaut, things, ship));
        host.Add(new LightRingsView(g, host));
        host.Post.AddStage(FriendLampStage.Order, new FriendLampStage(g));
        host.Post.AddStage(VisorStage.Order, new VisorStage(g));
        host.Add(new LabelsView(g));
    }

    private async void QuitAfter(double seconds)
    {
        Start(new MemoryStorage());
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
        GD.Print("closing");
        GetTree().Root.PropagateNotification((int)NotificationWMCloseRequest);
    }

    private void Start(IStorage storage)
    {
        _session = new GameSession
        {
            Name = "Session",
            Storage = storage,
            Leave = () => Callable.From(Restart).CallDeferred(),
            Quit = SaveAndQuit,
            Memory = _memory,
        };
        AddChild(_session);
    }

    private void RunCrew(CrewWindowOptions options)
    {
        // Without a screen a window has 64 × 64 pixels, and the credits would roll for half an hour.
        if (DisplayServer.GetName() == "headless") GetWindow().Size = new Vector2I(1280, 720);
        Start(options.Storage());
        AddChild(new CrewWindow(() => _session!, options));
    }

    private async void RunPerf(string[] args)
    {
        _session = new GameSession { Name = "Session", Storage = new MemoryStorage(), Seed = 12345, Leave = () => { }, Quit = () => { }, Manual = true, Autoplay = new BotOptions { Fresh = false } };
        AddChild(_session);
        var code = 1;
        try
        {
            while (!_session.Loaded)
            {
                _session.G.Step(1e-9);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await new Perf(_session, args).Run();
            code = 0;
        }
        catch (Exception e)
        {
            GD.Print("FAILED ", e);
        }
        Quit(code);
    }

    private void RunBot(string style, string[] args)
    {
        var from = (Option(args, "--from") ?? "").Split('/');
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        var errors = new ErrorCounter();
        OS.AddLogger(errors);
        FrameWatch? watch = null;
        _session = new GameSession
        {
            Name = "Session",
            Storage = new MemoryStorage(),
            Seed = 12345,
            Leave = () => { },
            Quit = () => { },
            Autoplay = new BotOptions
            {
                Style = style,
                From = from[0].Length > 0 ? from[0] : null,
                Stage = from.Length > 1 ? from[1] : null,
                Until = Option(args, "--until") ?? "m2",
            },
            BotSpeed = int.Parse(Option(args, "--speed") ?? "1"),
            Pictures = Option(args, "--pictures"),
            BotDone = result =>
            {
                foreach (var note in result.Log) GD.Print($"{note.T,8:0.0}  {note.Kind} {note.What} {note.More}");
                foreach (var error in result.Errors) GD.Print("ERROR IN STORY ", error);
                watch?.Summary();
                var failures = _session!.Failures;
                foreach (var failure in failures) GD.Print("ERROR ", failure);
                GD.Print($"{result.Result} after {result.T / 60:0.0} min of play, {errors.Count} errors of the engine {errors.First}");
                Quit(result.Result == "ok" && result.Errors.Count == 0 && errors.Count == 0 && failures.Count == 0 ? 0 : 1);
            },
        };
        AddChild(_session);
        if (Array.IndexOf(args, "--watch") >= 0) AddChild(watch = new FrameWatch(_session));
    }

    /// <summary>Back to the main menu: a new session. The old one has saved itself.</summary>
    private void Restart()
    {
        var old = _session!;
        RemoveChild(old);
        old.QueueFree();
        Start(old.Storage);
    }
}
