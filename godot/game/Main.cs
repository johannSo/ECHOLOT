using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Game.Checks;
using Echolot.Game.Entities;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game;

/// <summary>
/// The only node with logic of its own: builds the game and calls its step once per frame.
/// Arguments after "--": --check Name (test, exit code 0 or 1), --shot view out.png (see Shot).
/// </summary>
public partial class Main : Node
{
    /// <summary>Longest time a frame may simulate, so that a hitch does not throw the ship through the ground.</summary>
    private const double LongestStep = 0.1, ShortestStep = 0.0005;

    /// <summary>Frames to wait at most for the last answers of the GPU before quitting.</summary>
    private const int LastFrames = 10;

    private static RenderHost? _host;
    private GameCore? g;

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
        if (what == NotificationWMCloseRequest) Quit(0);
    }

    /// <summary>The only way out: lets the GPU finish first.</summary>
    private async void Quit(int code)
    {
        if (_host is { } host)
        {
            host.Post.Measured.Stopped = true;
            for (var i = 0; i < LastFrames && !host.Post.Measured.Idle; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            // Nothing may be drawn with the textures that go now.
            host.Visible = false;
            host.Post.Close();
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

    /// <summary>
    /// The whole picture of a game. New parts are added here; they run in this order. Some are systems of the game as well:
    /// add the simulation (flight, eva …) before calling this, and call GameCore.Init afterwards.
    /// </summary>
    internal static RenderHost BuildPicture(Node parent, GameCore g)
    {
        var host = new RenderHost { Name = "World" };
        parent.AddChild(host);
        host.Setup(g);
        host.Add(new AirChoice(g));
        host.Add(g.Add(new ShipView(g, host)));
        _host = host;
        return host;
    }

    private void Start()
    {
        g = new GameCore(new FileStorage(OS.GetUserDataDir()), (uint)System.Random.Shared.Next())
        {
            Warn = (text, error) => GD.PushWarning($"{text}: {error}"),
        };
        g.Add(new Flight(g));
        BuildPicture(this, g);
        _ = g.Init();
    }

    public override void _Process(double delta) => g?.Step(Math.Clamp(delta, ShortestStep, LongestStep));
}
