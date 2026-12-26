using Echolot.Core.Creatures;
using Echolot.Game.Render.Creatures;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>Makes meshes while .NET collects without a pause: the engine must never read arrays that are freed already (Render/MeshArrays.cs).</summary>
public sealed class MeshesOutliveCollections : Check
{
    private const int Milliseconds = 5000;

    protected override async Task Run()
    {
        var parts = EuropaSinger.Coarse();
        int stop = 0, collections = 0, meshes = 0;
        var collector = new System.Threading.Thread(() =>
        {
            for (; Volatile.Read(ref stop) == 0; collections++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        });
        collector.Start();
        for (var end = Time.GetTicksMsec() + Milliseconds; Time.GetTicksMsec() < end;)
        {
            foreach (var part in parts.Values)
            {
                using var mesh = CreatureArt.Mesh(part);
                meshes++;
            }
        }
        Volatile.Write(ref stop, 1);
        collector.Join();
        GD.Print($"info {meshes} meshes during {collections} collections");
        await NextFrame();
    }
}
