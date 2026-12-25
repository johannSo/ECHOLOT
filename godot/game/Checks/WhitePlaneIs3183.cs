using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Plan, rendering rule 3: a white surface that faces the sun (10 at 1 AU) shows 10 / pi = 3.183, in its shadow 0, in every
/// split of the shadows and at every quality level. Also that a surface in low sun has no stripes from its own shadow.
/// </summary>
public sealed class WhitePlaneIs3183 : Check
{
    /// <summary>
    /// 10 / pi without the 4 % that the skin of a surface without metal keeps from the inside, and with the hundredth it
    /// reflects itself (0.04 / 4): stdLit in standard.gdshaderinc, as in three.js r188.
    /// </summary>
    private const float Wanted = 10 / MathF.PI * 0.97f, LowSun = 0.12f;
    private const int Size = 256;

    protected override async Task Run()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.View.Fov = 60;
        g.View.Near = 0.05;
        g.SurfaceId = g.World.Ref.Id;
        g.Terrain = new Flat();
        g.View.Pos = new DVec3(0, g.World.Ref.R + 2, 0);

        var view = new SubViewport { Size = new Vector2I(Size, Size), OwnWorld3D = true, UseHdr2D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        Root.AddChild(view);
        view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, TonemapMode = Godot.Environment.ToneMapper.Linear, AmbientLightSource = Godot.Environment.AmbientSource.Disabled },
        });
        var camera = new Camera3D { Current = true };
        view.AddChild(camera);
        FarCamera.Apply(camera, g.View.Fov, g.View.Near, new Vector2(Size, Size));
        var sun = new DirectionalLight3D { ShadowEnabled = true, LightAngularDistance = 0, LightEnergy = 10 / MathF.PI };
        view.AddChild(sun);
        RenderingServer.GlobalShaderParameterSet("uSunColor", new Vector3(10, 10, 10));

        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/standard.gdshader") };
        var plane = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = material };
        var caster = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One }, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly };
        view.AddChild(plane);
        view.AddChild(caster);
        foreach (var quality in new[] { "niedrig", "mittel", "hoch" })
        {
            g.Settings.Quality = quality;
            view.Msaa3D = QualityTier.Of(g.Settings).Msaa switch { 4 => Viewport.Msaa.Msaa4X, 2 => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Disabled };
            var tier = QualityTier.Of(g.Settings);
            RenderingServer.DirectionalShadowAtlasSetSize(tier.Shadow * 2, false);
            var ends = new double[ShadowSplits.Max];
            ends = ends[..SurfaceRules.SplitEnds(g, tier, 1, ends)];
            SunShadows.Configure(sun, ends, g.View.Near);
            GD.Print($"  {quality}: splits end at {string.Join(", ", ends.Select(e => $"{e:0.0}"))} m");
            var begin = 0f;
            foreach (float end in ends)
            {
                // A plane across the view in the middle of the split, half of it behind a caster
                var z = (begin + end) / 2;
                begin = end;
                sun.Quaternion = Quaternion.Identity;
                plane.Transform = new Transform3D(Basis.FromScale(new Vector3(3 * z, 3 * z, 1)), new Vector3(0, 0, -z));
                caster.Transform = new Transform3D(Basis.FromScale(new Vector3(z, z, 1)), new Vector3(-z / 2, 0, -z * 0.9f));
                await NextFrame(3);
                using (var picture = view.GetTexture().GetImage())
                {
                    Near(Wanted, picture.GetPixel(Size * 3 / 4, Size / 2).G, 0.01, $"{quality}, lit at {z:0.0} m");
                    Near(0, picture.GetPixel(Size / 4, Size / 2).G, 0.001, $"{quality}, shadow at {z:0.0} m");
                }
                // Sun close to the plane: every pixel lit evenly
                caster.Visible = false;
                sun.Quaternion = new Quaternion(Vector3.Up, MathF.PI / 2 - LowSun);
                await NextFrame(3);
                using (var picture = view.GetTexture().GetImage())
                {
                    float lowest = 1e9f, highest = 0;
                    for (var y = 40; y < Size - 40; y += 3)
                    {
                        for (var x = 40; x < Size - 40; x += 3)
                        {
                            var v = picture.GetPixel(x, y).G;
                            (lowest, highest) = (Math.Min(lowest, v), Math.Max(highest, v));
                        }
                    }
                    Expect(lowest > 0.9f * highest && highest > 0.8f * Wanted * MathF.Sin(LowSun), $"{quality}, low sun at {z:0.0} m: stripes, {lowest:0.000} to {highest:0.000}");
                }
                caster.Visible = true;
            }
        }
        view.QueueFree();
    }

    private sealed class Flat : ITerrain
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
