using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// The part of src/render/squall.ts that needs no graphics card: the gust front as a band in space, at right angles to the
/// wind. The picture (passes of the front and of the rain) and the methane sea, which reflects the wall, read it.
/// </summary>
/// <remarks>Names of the uniforms in brackets. While <see cref="Enabled"/> is false there is nothing to draw.</remarks>
public sealed class Squall(GameCore g)
{
    /// <summary>Edge of the box of drops around the camera in m (uB.x).</summary>
    public const double DropBox = 15;

    private DVec3 _last;
    private bool _has;
    private double _run;

    public bool Enabled { get; private set; }
    /// <summary>Distance of the front to the middle in m, along the wind.</summary>
    public double Front { get; internal set; } = 900;
    /// <summary>Strength, rain and spray, 0…1.</summary>
    public double K { get; internal set; }
    public double Rain { get; internal set; }
    public double Spray { get; internal set; }
    /// <summary>Wind at the ground in m/s, and depth of the band in m.</summary>
    public double Wind { get; internal set; }
    public double Length { get; internal set; } = 264;
    /// <summary>How dark it is at the camera, 0…1.</summary>
    public double Dark { get; private set; }

    /// <summary>Direction of the wind, horizontal at the camera (uSqW), and across it (uSqX).</summary>
    public DVec3 W { get; private set; } = DVec3.UnitX;
    public DVec3 X { get; private set; } = DVec3.UnitZ;
    /// <summary>uSqA.x: front ahead of the camera in m; negative = the camera is in the storm.</summary>
    public double Ahead { get; private set; } = 1e4;
    /// <summary>uSqA.y: height of the camera above the methane.</summary>
    public double Height { get; private set; } = 2;
    /// <summary>uSqA.z: strength, 0 = nothing.</summary>
    public double Strength { get; private set; }
    /// <summary>uSqC: mean luminance in the haze.</summary>
    public DVec3 Color { get; private set; }
    /// <summary>uSqT: seconds in the storm, position of the camera across, strength of the spray, way of the spray.</summary>
    public (double Seconds, double Across, double Spray, double Way) T { get; private set; }
    /// <summary>uSqS: direction to the sun along W and X.</summary>
    public (double Along, double Across) Sun { get; private set; }
    /// <summary>Way of the drops, and their speed against the camera (uVel).</summary>
    public DVec3 Drift { get; private set; }
    public DVec3 DropSpeed { get; private set; }

    /// <summary>mid: the mast; wind: its direction, both true. sea: radius of the surface of the methane.</summary>
    internal void Update(in DVec3 mid, in DVec3 wind, double sea, double dt)
    {
        var camera = g.World.Camera;
        var light = g.Light;
        var up = light.Up;
        var from = camera - mid;
        W = wind.AddScaled(up, -wind.Dot(up)).Normalized();
        X = up.Cross(W);
        Sun = (light.SunDir.Dot(W), light.SunDir.Dot(X));
        var s = from.Dot(W) + Front;
        Ahead = s;
        Height = Math.Max(0.5, camera.Length - sea);
        Strength = K;
        _run += Wind * dt;
        T = (T.Seconds + dt, from.Dot(X), Spray * K, from.Dot(W) - _run);
        var c = light.AmbientSky.AddScaled(light.Sun, Math.Max(0, up.Dot(light.SunDir)) * 0.6) * 0.24;
        Color = new DVec3(c.X, c.Y * 0.76, c.Z * 0.47);
        Dark = (0.6 * MathX.Smoothstep(560, 90, s) + 0.4 * MathX.Smoothstep(130, -30, s)) * MathX.Smoothstep(-Length - 25, -Length + 90, s) * K;
        Enabled = K > 0.002;

        // Rain falls with 1.6 m/s; streaks come from the movement against the camera.
        var speed = _has && dt > 1e-5 ? (camera - _last) / -dt : DVec3.Zero;
        if (speed.LengthSq > 900) speed = DVec3.Zero;
        _last = camera;
        _has = true;
        var fall = (wind * Wind).AddScaled(up, -1.6);
        Drift = Drift.AddScaled(fall, dt);
        DropSpeed = speed + fall;
    }

    /// <summary>uOff: where the camera is in the box of drops, 0…1 on every axis.</summary>
    public DVec3 DropOffset
    {
        get
        {
            var p = (g.World.Camera - Drift) / DropBox;
            return new DVec3(p.X - Math.Floor(p.X), p.Y - Math.Floor(p.Y), p.Z - Math.Floor(p.Z));
        }
    }

    internal void Reset()
    {
        Enabled = false;
        K = Strength = 0;
        T = default;
        _run = 0;
        _has = false;
        Drift = DVec3.Zero;
    }
}
