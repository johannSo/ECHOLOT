using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Game.Checks;
using Echolot.Game.Entities;
using Echolot.Game.Entities.Scenery;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;
using Surface = Echolot.Game.Render.Surface;

namespace Echolot.Game;

/// <summary>
/// The only node with logic of its own: builds the game and calls its step once per frame.
/// Arguments after "--": --check Name (test, exit code 0 or 1), --shot view out.png (see Shot).
/// </summary>
public partial class Main : Node
{
    /// <summary>Frames to wait at most for the last answers of the GPU before quitting.</summary>
    private const int LastFrames = 10;

    private static RenderHost? _host;
    private GameSession? _session;

    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false;
        var args = OS.GetCmdlineUserArgs();
        if (Option(args, "--check") is { } check) RunCheck(check);
        else if (Option(args, "--shot") is not null) TakeShots(args);
        else Start();
    }

    private static string? Option(string[] args, string name, int offset = 1)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + offset < args.Length ? args[i + offset] : null;
    }

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest) return;
        _session?.Save();
        Quit(0);
    }

    /// <summary>The only way out: lets the GPU finish first.</summary>
    private async void Quit(int code)
    {
        if (_host is { } host)
        {
            host.Post.Measured.Stopped = true;
            for (var i = 0; i < LastFrames && !host.Post.Measured.Idle; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            host.Close();
        }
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
        _host = host;
        return host;
    }

    /// <summary>Systems that belong to the picture (ship, figure, rocks, places), in the order of src/main.ts.</summary>
    internal static void AddPictureSystems(Node parent, GameCore g, RenderHost host)
    {
        var pose = g.Add(new AstronautPose(g));
        var prints = g.Add(new Footprints(g));
        host.Add(g.Add(new Sites(g, host)));
        var astronaut = new Astronaut(g, host, pose);
        host.Add(astronaut);
        host.Add(new FootprintsView(g, host, prints));
        host.Add(new Things(g, host, astronaut, pose));
        host.Post.AddStage(VisorStage.Order, new VisorStage(g));
    }

    private void Start()
    {
        _session = new GameSession
        {
            Name = "Session",
            Storage = new FileStorage(OS.GetUserDataDir()),
            Leave = () => Callable.From(Restart).CallDeferred(),
            Quit = () =>
            {
                _session?.Save();
                Quit(0);
            },
        };
        AddChild(_session);
    }

    /// <summary>Back to the main menu: a new session. The old one has saved itself.</summary>
    private void Restart()
    {
        var old = _session!;
        RemoveChild(old);
        old.QueueFree();
        Start();
    }
}
