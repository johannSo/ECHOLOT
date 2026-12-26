using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>Light from the surroundings on white and metal spheres against three.js (goldens/env.json).</summary>
public sealed class EnvMatchesThree : Check
{
    private const int Size = 64;
    /// <summary>Allowed deviation as a share of the value, or of half the brightest value of the sphere where it is darker:
    /// at the edge of the planet the light changes by a factor of a hundred, and the maps blur it a little differently.</summary>
    private const double Limit = 0.12;

    protected override async Task Run()
    {
        var golden = JsonNode.Parse(File.ReadAllText(ProjectSettings.GlobalizePath("res://") + "../goldens/env.json"))!;
        var environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, TonemapMode = Godot.Environment.ToneMapper.Linear };
        var g = new GameCore(new MemoryStorage(), 1);
        var sky = new EnvSky(g, environment);
        var view = new SubViewport { Size = new Vector2I(Size, Size), OwnWorld3D = true, UseHdr2D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        Root.AddChild(view);
        view.AddChild(new WorldEnvironment { Environment = environment });
        view.AddChild(new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 2, Current = true });
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/standard.gdshader") };
        view.AddChild(new MeshInstance3D { Mesh = FarMesh.Ball(256, 128), MaterialOverride = material, Position = new Vector3(0, 0, -5) });   // our shaders have the camera at 0

        double worst = 0;
        foreach (var (name, c) in golden["cases"]!.AsObject())
        {
            var l = g.Light;
            (l.AmbientSky, l.AmbientGround, l.Up, l.SunDir, l.Sun, l.PlanetCos) = (Vec(c!["sky"]!), Vec(c["ground"]!), Vec(c["up"]!), Vec(c["sun"]!), Vec(c["sunColor"]!), c["cos"]!.GetValue<double>());
            g.Pipeline.ResetExposure = true;
            sky.FrameDone(1);
            for (var m = 0; m < golden["materials"]!.AsArray().Count; m++)
            {
                double rough = golden["materials"]![m]![0]!.GetValue<double>(), metal = golden["materials"]![m]![1]!.GetValue<double>();
                material.SetShaderParameter("uRoughness", (float)rough);
                material.SetShaderParameter("uMetalness", (float)metal);
                await NextFrame(3);
                using var picture = view.GetTexture().GetImage();
                var line = "";
                var brightest = golden["points"]!.AsArray().Select((_, p) => Luminance(Vec(c["values"]![m]![p]!))).Max();
                for (var p = 0; p < golden["points"]!.AsArray().Count; p++)
                {
                    double x = golden["points"]![p]![0]!.GetValue<double>(), y = golden["points"]![p]![1]!.GetValue<double>();
                    // The reference counts rows from below
                    var ours = picture.GetPixel((int)Math.Floor((x + 1) / 2 * Size), Size - 1 - (int)Math.Floor((y + 1) / 2 * Size));
                    var web = Vec(c["values"]![m]![p]!);
                    double a = Luminance(web), b = Luminance(new DVec3(ours.R, ours.G, ours.B)), off = Math.Abs(b - a) / Math.Max(a, brightest / 2);
                    worst = Math.Max(worst, off);
                    line += $" {b / a:0.00}";
                    Expect(off <= Limit, $"{name}, roughness {rough}, metal {metal}, point {p}: {b:0.0000} instead of {a:0.0000}");
                }
                GD.Print($"  {name}, roughness {rough}, metal {metal}: Godot / three{line}");
            }
        }
        GD.Print($"  worst {100 * worst:0} %");
        Expect(sky.Updates == 2, "the map is made only when asked to");
        await Dimmed(g, sky, view, material);
        view.QueueFree();
    }

    /// <summary>In a cave the light from the surroundings grows weaker, on matt things as in mirrors.</summary>
    private async Task Dimmed(GameCore g, EnvSky sky, SubViewport view, ShaderMaterial material)
    {
        foreach (var metal in (float[])[0, 1])
        {
            material.SetShaderParameter("uMetalness", metal);
            double full = 0;
            // The map may be made while it is light and while it is dark, and used at another brightness.
            foreach (var (made, intensity) in ((bool, double)[])[(true, 1), (false, 0.25), (true, 0.25), (false, 1), (false, 0.02), (true, 0.02)])
            {
                sky.Intensity = intensity;
                g.Pipeline.ResetExposure = made;
                sky.FrameDone(0);
                await NextFrame(3);
                using var picture = view.GetTexture().GetImage();
                var c = picture.GetPixel(Size / 2, Size / 2);
                var light = Luminance(new DVec3(c.R, c.G, c.B));
                if (full == 0) full = light;
                var line = $"metal {metal}, intensity {intensity}, map {(made ? "made" : "kept")}: {light / full:0.0000} of the light";
                GD.Print("  " + line);
                Expect(Math.Abs(light / full / intensity - 1) < 0.04, line);
            }
        }
        sky.Intensity = 1;
    }

    private static double Luminance(in DVec3 c) => c.X * 0.2126 + c.Y * 0.7152 + c.Z * 0.0722;
    private static DVec3 Vec(JsonNode n) => new(n[0]!.GetValue<double>(), n[1]!.GetValue<double>(), n[2]!.GetValue<double>());
}
