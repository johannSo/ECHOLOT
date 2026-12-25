using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Views and situations outside the usual: straight up and down, narrow and wide angles, a wide window, night, jumps in time,
/// ten frames per second, the edge of the solar system. Nothing may cause an error of the engine, and ground that is in view
/// must be there and lit. ECHOLOT_OUT=folder saves the pictures. Needs a display of 2700 x 1200.
/// </summary>
public sealed class OddViews : GroundCheck
{
    private readonly string _folder = OS.GetEnvironment("ECHOLOT_OUT");

    /// <summary>Mean and highest brightness 0…1 of what is on the screen after the view has settled.</summary>
    private async Task<(double Mean, double Highest)> Picture(string name, bool ground)
    {
        if (!await UntilReady(name, 25)) return (0, 0);
        for (var i = 0; i < 12; i++)
        {
            g.Pipeline.ResetExposure = true;
            await Frame();
        }
        using var picture = Root.GetViewport().GetTexture().GetImage();
        if (_folder.Length > 0) picture.SaveWebp($"{_folder}/odd-{name.Replace(' ', '-')}.webp", true, 0.9f);
        double sum = 0, highest = 0;
        var n = 0;
        for (var y = 4; y < picture.GetHeight(); y += 9)
        {
            for (var x = 4; x < picture.GetWidth(); x += 9, n++)
            {
                double v = picture.GetPixel(x, y).Luminance;
                sum += v;
                highest = Math.Max(highest, v);
            }
        }
        var tree = Surface.Terrain?.Tree;
        GD.Print($"info {name}: {picture.GetWidth()} x {picture.GetHeight()}, mean {sum / n:0.000}, highest {highest:0.00}, exposure {g.Pipeline.Exposure:0.0000}, {tree?.Drawn ?? 0} tiles");
        Expect(double.IsFinite(g.Pipeline.Exposure) && g.Pipeline.Exposure > 0, $"{name}: exposure {g.Pipeline.Exposure}");
        if (ground) Expect(tree is { Complete: true, Drawn: > 0 } && sum / n > 0.03, $"{name}: ground missing or black (mean {sum / n:0.000})");
        return (sum / n, highest);
    }

    protected override async Task Run()
    {
        var window = Root.GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(1280, 720);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Build();
        Look("moon", -5.7, 179.3, 2);
        await UntilReady("moon");
        foreach (var (name, pitch, fov, ground) in ((string, double, double, bool)[])
            [("down", -90, 62, true), ("up", 90, 62, false), ("narrow", -10, 30, true), ("wide", -10, 120, true), ("wide down", -90, 120, true)])
        {
            Look("moon", -5.7, 179.3, 2, 20, pitch);
            g.View.Fov = fov;
            await Picture(name, ground);
        }
        window.Size = new Vector2I(2560, 1080);
        foreach (var fov in (double[])[62, 120])
        {
            Look("moon", -5.7, 179.3, 2, 20, -10);
            g.View.Fov = fov;
            await Picture($"2560 {fov:0}", true);
        }
        window.Size = new Vector2I(1280, 720);
        g.View.Fov = 62;

        // Ten frames per second: one flight over the ground, 12 m per frame
        var forward = g.View.Quat;
        var holes = 0;
        for (var i = 0; i < 40; i++)
        {
            var up = g.View.Pos.Normalized();
            var way = (DVec3.UnitZ * -1).Rotate(forward);
            way = (way - up * way.Dot(up)).Normalized();
            var next = (g.View.Pos + way * 12).Normalized();
            g.View.Pos = next * (g.World.Ref.R + (g.Ground?.HeightAt(next) ?? 0) + 30);
            g.Step(0.1);
            await NextFrame();
            if (Surface.Terrain is { Tree.Complete: false }) holes++;
        }
        Expect(holes == 0, $"10 frames per second: holes in the ground in {holes} of 40 frames");

        // Night: half a lunar day later, in one jump, and back
        var day = g.World.Jd;
        g.World.Jd += 14.77;
        g.World.Update(0);
        await Picture("night", false);
        g.World.Jd = day;
        g.World.Update(0);
        await Picture("day again", true);

        // Far out: nothing but stars and distant bodies
        g.SetRef("pluto");
        g.View.Pos = new DVec3(3e12, 2e12, 1e12);
        g.World.Camera = g.View.Pos;
        await Picture("far out", false);
    }
}
