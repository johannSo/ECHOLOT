using System.Diagnostics;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Twenty changes of the window size and of the quality level leave no textures behind. Also prints how long the frame after
/// a step of the dynamic resolution takes.
/// </summary>
public sealed class PictureSizesDoNotLeak : Check
{
    protected override async Task Run()
    {
        var shot = new Shot(Root, []);
        await shot.Open();
        await shot.Measure("orbit_earth_limb");
        var window = Root.GetWindow();
        var size = window.Size;
        var before = await Memory(shot);
        for (var i = 0; i < 20; i++)
        {
            window.Size = i % 2 == 0 ? new Vector2I(960 + 16 * i, 600) : size;
            shot.Game.Settings.Quality = i % 3 == 0 ? "niedrig" : "mittel";
            for (var k = 0; k < 3; k++) await shot.Step();
        }
        window.Size = size;
        shot.Game.Settings.Quality = "mittel";
        var after = await Memory(shot);
        GD.Print($"  textures {before / 1048576.0:0.0} MB before, {after / 1048576.0:0.0} MB after 20 changes");
        Expect(after <= before + 1048576, "textures were left behind");

        // Steps of the dynamic resolution
        var longest = 0.0;
        var clock = new Stopwatch();
        foreach (var scale in new[] { 0.85, 0.7, 0.55, 0.7, 0.85, 1 })
        {
            shot.Game.Settings.Resolution = scale;
            for (var k = 0; k < 4; k++)
            {
                clock.Restart();
                shot.Game.Step(1 / 60.0);
                RenderingServer.ForceDraw(false);
                longest = Math.Max(longest, clock.Elapsed.TotalMilliseconds);
            }
        }
        GD.Print($"  longest frame around a change of resolution: {longest:0.0} ms on the processor");
        Expect(longest < 25, $"a change of resolution takes {longest:0.0} ms");
        shot.Close();
    }

    private static async Task<ulong> Memory(Shot shot)
    {
        for (var i = 0; i < 6; i++) await shot.Step();
        return Gpu.Rd.GetMemoryUsage(RenderingDevice.MemoryType.Textures);
    }
}
