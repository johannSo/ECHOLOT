using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Loads models, releases them and loads them again at once, many times and several at a time, as places do that are left and
/// visited again. The engine must not hand out a scene that .NET is just letting go of on another thread (that crashed).
/// Works without graphics: godot --headless --path game -- --check ModelsReload
/// </summary>
public sealed class ModelsReload : Check
{
    private const int Rounds = 150;
    private static readonly string[] Paths = ["props/daedalus_station.glb", "props/dipole_antenna.glb", "props/horchposten.glb", "astronaut/scanner.glb"];

    protected override async Task Run()
    {
        var tasks = new TaskQueue { Unhandled = e => Fail(e.ToString()) };
        TaskQueue.Current = tasks;
        var loads = new List<GameTask>();
        for (var round = 0; round < Rounds && Failures == 0; round++)
        {
            loads.Clear();
            foreach (var path in Paths) loads.Add(LoadOnce(path));
            while (!loads.TrueForAll(l => l.IsDone))
            {
                await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
                tasks.Run();
            }
            if (round % 3 == 0) GC.Collect();
        }
    }

    private static async GameTask LoadOnce(string path)
    {
        var model = await Assets.Model(path);
        model.Free();
        Assets.Release(path);
    }
}
