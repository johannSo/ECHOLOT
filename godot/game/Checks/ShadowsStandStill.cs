using System.Globalization;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Edges of shadows keep their place on the ground while the camera moves in small steps. The camera looks straight down on
/// level ground and moves by whole pixels, so the way can be taken out exactly: what then still changes is crawling. Once
/// per split; for comparison the same without ShadowGrid. Averages over 5 x 5 pixels, because the engine turns the pattern
/// of its shadow filter from pixel to pixel of the screen. Needs a display larger than the window (tools/checks.sh has one). ECHOLOT_OUT=folder saves pictures of the changes.
/// </summary>
public sealed class ShadowsStandStill : GroundCheck
{
    private const int Frames = 16, StepX = 5, StepY = 2, Width = 1280, Height = 720;

    protected override async Task Run()
    {
        var folder = OS.GetEnvironment("ECHOLOT_OUT");
        var window = Root.GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(Width, Height);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        for (var i = 0; i < 60 && window.GetTexture().GetSize() != new Vector2(Width, Height); i++) await NextFrame();
        Expect(window.GetTexture().GetSize() == new Vector2(Width, Height), $"the picture has {window.GetTexture().GetSize()} pixels");
        Build();
        g.Settings.Grain = false;
        g.Terrain = new Level();
        g.SurfaceId = "moon";
        g.SurfaceReady = true;
        Look("moon", 10, 20, 0);
        var up = g.View.Pos.Normalized();
        var (east, north) = MathX.EastNorth(up);
        var origin = up * g.World.Ref.R;
        g.View.Quat = MathX.LookQuat(-up, north);
        var white = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/standard.gdshader") };
        var ground = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = white };
        var post = new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One }, MaterialOverride = white };
        Host.AddChild(ground);
        Host.AddChild(post);
        var shadows = Host.Part<SunShadows>();
        foreach (var quality in (string[])["mittel", "niedrig"])
        {
            g.Settings.Quality = quality;
            foreach (var height in quality == "mittel" ? (double[])[2.5, 25, 180, 800] : [2.5, 60])
            {
                // Size of a pixel on the ground
                var pixel = 2 * height * Math.Tan(g.View.Fov * Math.PI / 360) / Height;
                double[] changed = new double[2];
                for (var still = 0; still < 2; still++)
                {
                    shadows.Still = still == 1;
                    var views = new List<byte[]>();
                    for (var i = -12; i < Frames; i++)
                    {
                        g.View.Pos = g.World.Camera = origin + up * height + east * (i * StepX * pixel) + north * (i * StepY * pixel);
                        var turn = MathX.LookQuat(-up, north);
                        ground.Scale = post.Scale = Vector3.One;
                        g.Step(1 / 60.0);
                        Host.Place(ground, origin, turn);
                        Host.Place(post, origin + up * (height * 0.12) + east * (height * 0.2), DQuat.FromAxisAngle(up, 0.35) * turn);
                        ground.Scale = new Vector3(1, 1, 1) * (float)(height * 4);
                        post.Scale = new Vector3(0.12f, 0.12f, 0.24f) * (float)height;
                        await NextFrame();
                        if (i < 0) continue;
                        using var picture = Root.GetViewport().GetTexture().GetImage();
                        if (picture.GetSize() != new Vector2I(Width, Height)) throw new InvalidOperationException($"the picture has {picture.GetSize()} pixels");
                        picture.Convert(Image.Format.L8);
                        views.Add(picture.GetData());
                    }
                    changed[still] = Compare(views, folder.Length == 0 ? null : $"{folder}/crawl-{quality}-{height.ToString(CultureInfo.InvariantCulture)}-{(still == 1 ? "still" : "before")}.png");
                }
                GD.Print(string.Create(CultureInfo.InvariantCulture, $"info {quality}, {height} m up, step {StepX * pixel * 100:0.0} cm: change of the pixels at the edges from frame to frame {changed[0]:0.0} % without the grid, {changed[1]:0.0} % with it"));
                // With the coarsest filter ("niedrig") more of its pattern is left.
                Expect(changed[1] < (quality == "niedrig" ? 2.5 : 1) && changed[1] < changed[0] / 3, $"{quality}, {height} m: edges crawl ({changed[1]:0.0} %)");
            }
        }
    }

    /// <summary>Mean change per frame of the pixels at an edge in percent of the full contrast, the way of the camera taken out.</summary>
    private static double Compare(List<byte[]> views, string? file)
    {
        // Only the shadow on the ground: the sides of the post move against it.
        const int margin = 120, left = 880;
        int mostY = (Frames - 1) * StepY;
        for (var i = 0; i < views.Count; i++) views[i] = Smooth(views[i]);
        var changes = Image.CreateEmpty(Width, Height, false, Image.Format.L8);
        double sum = 0, lowest = 255, highest = 0;
        var edges = 0;
        for (var y = margin; y < Height - margin - mostY; y++)
        {
            for (var x = left; x < Width - margin; x++)
            {
                int low = 255, high = 0, before = -1;
                double change = 0;
                for (var i = 0; i < Frames; i++)
                {
                    // East is to the right and north up, so the ground moves to the left and down.
                    int v = views[i][(y + i * StepY) * Width + x - i * StepX];
                    (low, high) = (Math.Min(low, v), Math.Max(high, v));
                    if (before >= 0) change += Math.Abs(v - before);
                    before = v;
                }
                (lowest, highest) = (Math.Min(lowest, low), Math.Max(highest, high));
                changes.SetPixel(x, y, Color.Color8((byte)(high - low), 0, 0));
                // An edge is where the neighbourhood in the first picture is neither lit nor dark throughout.
                int near = 255, far = 0;
                for (var k = -2; k <= 2; k++)
                {
                    foreach (var o in (ReadOnlySpan<int>)[y * Width + x + k, (y + k) * Width + x]) (near, far) = (Math.Min(near, views[0][o]), Math.Max(far, views[0][o]));
                }
                if (far - near < 40) continue;
                edges++;
                sum += change / (Frames - 1);
            }
        }
        if (file is not null) changes.SavePng(file);
        return edges < 200 ? 100 : 100 * sum / edges / Math.Max(1, highest - lowest);
    }

    private static byte[] Smooth(byte[] from)
    {
        var to = new byte[from.Length];
        for (var y = 2; y < Height - 2; y++)
        {
            for (var x = 2; x < Width - 2; x++)
            {
                var sum = 12;
                for (var j = -2; j <= 2; j++) for (var i = -2; i <= 2; i++) sum += from[(y + j) * Width + x + i];
                to[y * Width + x] = (byte)(sum / 25);
            }
        }
        return to;
    }

    private sealed class Level : ITerrain
    {
        public double HeightAt(in DVec3 dir) => 0;
        public double Altitude(in DVec3 pos) => 2;
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized();
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }
}
