using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/render/plumes.ts without its shaders: plumes of Enceladus (four tiger stripes, curtains of ice), Io (umbrellas)
/// and Triton (dark columns of geysers with a flag in the wind). Which body is large enough, everything the shaders need,
/// density at the camera, exposure over bright moons, light of the polar night.
/// </summary>
/// <remarks>Names of the uniforms in brackets. The picture (PlumeStage) draws while <see cref="Body"/> is set. Places: <see cref="PlumeSources"/>.</remarks>
public sealed class Plumes(GameCore g) : IPlumes
{
    /// <summary>Direction of the wind on Triton (azimuth in rad).</summary>
    private const double WindAzimuth = 1.15;
    /// <summary>Exposure cap over the night side.</summary>
    private const double Night = 5.5;
    /// <summary>Particles near the camera, and the edge of their box in m.</summary>
    public const int FlurryCount = 1100;
    private const double FlurryBox = 70;

    private static readonly string[] Candidates = ["enceladus", "io", "triton"];

    private bool _toned;
    private readonly int[] _order = new int[6];
    private readonly double[] _distance = new double[6];

    public string Name => "plumes";
    /// <summary>Density at the camera, 0…1 (sound, particles, samples).</summary>
    public double Here { get; private set; }
    /// <summary>Body whose plumes are drawn in this frame, or null.</summary>
    public string? Body { get; private set; }

    /// <summary>uCamB and uSunB: camera in m and direction to the sun, on the axes of the body.</summary>
    public DVec3 Camera { get; private set; }
    public DVec3 Sun { get; private set; }
    /// <summary>uInvRot: from reference axes to those of the body.</summary>
    public DQuat Turn { get; private set; } = DQuat.Identity;
    /// <summary>uR in m.</summary>
    public double R { get; private set; } = 1;
    /// <summary>uE: sunlight at the body.</summary>
    public DVec3 Light { get; private set; }
    /// <summary>uH0: the camera is inside the plume, 0…1.</summary>
    public double Haze { get; private set; }
    /// <summary>The four sources on Io and Triton: direction (uSrcP.xyz), height in m (uSrcP.w), strength (uSrcK.x).</summary>
    public DVec3[] SourceDir { get; } = new DVec3[4];
    public double[] SourceHeight { get; } = new double[4];
    public double[] SourceK { get; } = new double[4];
    /// <summary>uWind on Triton. Zero until the first picture of Triton, as in the browser version.</summary>
    public DVec3[] Winds { get; } = new DVec3[4];
    public Flurry Flurry { get; } = new(FlurryBox);

    public DVec3 NearestJet(in DVec3 pos) => PlumeSources.NearestJet(pos);

    /// <summary>Density at a true position of the reference body.</summary>
    public double Density(in DVec3 pos) => g.World.Ref.Id switch
    {
        "enceladus" => PlumeSources.DensityOnEnceladus(pos),
        "io" => PlumeSources.DensityOnIo(pos),
        "triton" => PlumeSources.DensityOnTriton(pos, Winds),
        _ => 0,
    };

    public void Late(double dt)
    {
        var w = g.World;
        ToneFromOrbit();
        LightPolarNight();
        Here = 0;
        Flurry.Hide();
        Body = LargestBody();
        if (Body is not { } id) return;

        var body = Bodies.Get(id);
        var at = w.BodyPos(id);
        Turn = w.BodyQuat(id).Inverse();
        Camera = (w.Camera - at).Rotate(Turn);
        Sun = (w.BodyPos("sun") - at).Normalized().Rotate(Turn);
        R = body.R;
        var E = w.SunE(at);
        Light = new DVec3(E, E * 0.985, E * 0.955);
        Haze = 0;
        // The tone near the ground makes the picture brighter; the plume must not turn into milk.
        if (id == "enceladus") Light /= 1 + (g.Pipeline.SceneGain - 1) * (1 - MathX.Smoothstep(5e3, 6e4, Camera.Length - R));
        else PickSources(id);

        if (w.Ref.Id == id && Camera.Length < R * 1.6) Inside(id, dt);
    }

    /// <summary>The body with the largest disc on the screen: from 26 pixels, Triton from 500.</summary>
    private string? LargestBody()
    {
        var k = g.Pipeline.Height / Math.Tan(g.View.Fov * Math.PI / 360);
        double most = 26;
        string? found = null;
        foreach (var id in Candidates)
        {
            var pixels = Bodies.Get(id).R / (g.World.BodyPos(id) - g.World.Camera).Length * k;
            if (pixels <= most || (id == "triton" && pixels <= 500)) continue;
            most = pixels;
            found = id;
        }
        return found;
    }

    /// <summary>Io: the four nearest. Triton: all four with their wind.</summary>
    private void PickSources(string id)
    {
        var all = PlumeSources.Of(id);
        for (var i = 0; i < all.Count; i++)
        {
            var d = Camera.DistanceToSq(all[i].Dir * R);
            var at = i;
            for (; at > 0 && _distance[at - 1] > d; at--)
            {
                _distance[at] = _distance[at - 1];
                _order[at] = _order[at - 1];
            }
            _distance[at] = d;
            _order[at] = i;
        }
        for (var i = 0; i < 4; i++)
        {
            var s = all[id == "triton" ? i : _order[i]];
            SourceDir[i] = s.Dir;
            SourceHeight[i] = id == "io" ? s.H * 1e3 : 0;
            SourceK[i] = s.K;
            if (id != "triton") continue;
            var east = new DVec3(s.Dir.Z, 0, -s.Dir.X).Normalized();
            Winds[i] = (east * Math.Sin(WindAzimuth)).AddScaled(s.Dir.Cross(east), Math.Cos(WindAzimuth));
        }
    }

    private void Inside(string id, double dt)
    {
        var camera = g.World.Camera;
        Here = Density(camera);
        Haze = MathX.Saturate(Here * 2.2);
        if (Here <= 0.002) return;
        var luminance = (g.Light.Sun.X + g.Light.AmbientGround.X) * (id == "triton" ? 0.08 : 0.3) / Math.PI;
        var wind = camera.Normalized() * (id == "enceladus" ? 360 : id == "io" ? 500 : 60);
        var colour = id == "triton" ? new DVec3(1, 0.88, 0.78) : new DVec3(0.94, 0.98, 1);
        Flurry.Update(g, camera, Math.Min(0.7, Here * 1.6), luminance, wind, dt, colour, 0.7);
    }

    /// <summary>
    /// Bright icy moons from orbit: the tone for the ground would burn them out, so the exposure is capped where sunlit ice
    /// is at about 70 %. Against the light the night side stays dark, and the plumes carry the picture.
    /// </summary>
    private void ToneFromOrbit()
    {
        var pipeline = g.Pipeline;
        var id = g.World.Ref.Id;
        var on = false;
        if (id is "europa" or "enceladus" && g.Mode is "flight" or "cruise")
        {
            var camera = g.World.Camera;
            var h = camera.Length / Bodies.Get(id).R - 1;
            var lit = MathX.Smoothstep(-0.25, 0.2, camera.Normalized().Dot(g.World.BodyPos("sun").Normalized()));
            var far = 1 - MathX.Smoothstep(8, 20, h);
            var k = MathX.Smoothstep(0.03, 0.25, h) * far * lit;
            var white = pipeline.RefLum * pipeline.SceneGain;
            var night = id == "enceladus" && lit < 1 ? MathX.Smoothstep(0.3, 1, h) * far * (1 - lit) : 0;
            if (night > 0)
            {
                on = true;
                pipeline.ExpMax = Night / white * Math.Pow(30, 1 - night);
            }
            if (k > 0)
            {
                pipeline.ExpMax = Math.Min(on ? pipeline.ExpMax : 1e9, (id == "europa" ? 0.72 : 1.3) / white * Math.Pow(30, 1 - k));
                on = true;
            }
        }
        if (!on && _toned) pipeline.ExpMax = 1e9;
        _toned = on;
    }

    /// <summary>
    /// Polar night of Enceladus during the approach: the sunlit plumes light the south with a bluish glow, otherwise the tiger
    /// stripes could not be seen from above.
    /// </summary>
    private void LightPolarNight()
    {
        var w = g.World;
        if (w.Ref.Id != "enceladus" || g.Mode == "eva") return;
        var h = w.Camera.Length - w.Ref.R;
        var d = w.Camera.Normalized();
        var night = 1 - MathX.Smoothstep(-0.05, 0.3, d.Dot(w.BodyPos("sun").Normalized()));
        var south = MathX.Smoothstep(0.35, 0.8, -d.Rotate(w.BodyQuat("enceladus").Inverse()).Y);
        var k = night * south * MathX.Smoothstep(6e3, 3e4, h) * (1 - MathX.Smoothstep(5e5, 1.2e6, h));
        if (k <= 0) return;
        // Without shadow: the plumes rise out of it.
        var e = w.SunE(w.Camera) * 0.02 * k * (1 - 0.88 * MathX.Smoothstep(8e4, 2.5e5, h));
        var sky = g.Light.AmbientSky;
        g.Light.AmbientSky = new DVec3(sky.X * (1 - 0.4 * k) + e * 0.72, sky.Y + e * 0.95, sky.Z + e * 1.1);
    }
}
