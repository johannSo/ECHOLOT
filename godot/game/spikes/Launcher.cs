using Godot;

namespace Echolot.Game.Spikes;

/// <summary>Main scene of the measuring build: release builds do not accept a scene path, so "-- --spike s5" chooses it.</summary>
public partial class Launcher : Node
{
    public override void _Ready()
    {
        string[] a = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(a, "--spike");
        string name = i >= 0 && i + 1 < a.Length ? a[i + 1] : "bench";
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, $"res://spikes/{name}.tscn");
    }
}
