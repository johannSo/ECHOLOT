using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Game.Checks;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game;

/// <summary>
/// The only node with logic of its own: builds the game and calls its step once per frame.
/// Arguments after "--": --check Name (test, exit code 0 or 1), --shot view out.png (a view of goldens/views.json).
/// </summary>
public partial class Main : Node
{
    /// <summary>Longest time a frame may simulate, so that a hitch does not throw the ship through the ground.</summary>
    private const double LongestStep = 0.1, ShortestStep = 0.0005;

    private GameCore? g;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        if (Option(args, "--check") is { } check) RunCheck(check);
        else Start();
    }

    private static string? Option(string[] args, string name, int offset = 1)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + offset < args.Length ? args[i + offset] : null;
    }

    private async void RunCheck(string name) => GetTree().Quit(await Check.Execute(this, name));

    private void Start()
    {
        g = new GameCore(new FileStorage(OS.GetUserDataDir()), (uint)System.Random.Shared.Next())
        {
            Warn = (text, error) => GD.PushWarning($"{text}: {error}"),
        };
        var host = new RenderHost { Name = "World" };
        AddChild(host);
        host.Setup(g);
    }

    public override void _Process(double delta) => g?.Step(Math.Clamp(delta, ShortestStep, LongestStep));
}
