using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/render/flurry.ts: particles near the camera (ice crystals, droplets) in a box around it that wraps around.
/// They draw streaks according to the speed against the camera and the exposure time. Used by the plumes and the clouds.
/// </summary>
/// <remarks>The picture draws <see cref="Lines"/> once and hands over the properties; names of the uniforms in brackets.</remarks>
public sealed class Flurry(double box = 64)
{
    private DVec3 _drift, _last;
    private bool _has;

    /// <summary>Edge of the box in m (uB).</summary>
    public double Box { get; } = box;
    public bool Visible { get; private set; }
    /// <summary>Where the camera is in the box, 0…1 on every axis (uOff).</summary>
    public DVec3 Offset { get; private set; }
    /// <summary>Length and direction of the streaks in m (uVel).</summary>
    public DVec3 Streak { get; private set; }
    /// <summary>Luminance (uK).</summary>
    public double Light { get; private set; }
    /// <summary>uCol.</summary>
    public DVec3 Colour { get; private set; } = DVec3.One;
    /// <summary>Particles closer than this in m are not drawn: none in the cockpit (uMin).</summary>
    public double Nearest { get; private set; }

    /// <summary>Lines with a point at each end: three numbers per point in 0…1, and which end it is (aEnd).</summary>
    public static (float[] Points, float[] Ends) Lines(int count)
    {
        var points = new float[count * 6];
        var ends = new float[count * 2];
        long seed = 12345;
        for (var i = 0; i < count; i++)
        {
            for (var axis = 0; axis < 3; axis++)
            {
                seed = seed * 16807 % 2147483647;
                points[i * 6 + axis] = points[i * 6 + 3 + axis] = (float)(seed / 2147483647.0);
            }
            ends[i * 2 + 1] = 1;
        }
        return (points, ends);
    }

    /// <param name="g">The game.</param>
    /// <param name="camera">True position of the camera.</param>
    /// <param name="amount">0…1.</param>
    /// <param name="luminance">Luminance of a particle.</param>
    /// <param name="wind">Movement of the particles in m/s, reference axes.</param>
    /// <param name="dt">Game time since the last frame.</param>
    /// <param name="colour">Linear RGB.</param>
    /// <param name="longest">Greatest length of a streak in m.</param>
    public void Update(GameCore g, in DVec3 camera, double amount, double luminance, in DVec3 wind, double dt, in DVec3 colour, double longest = 2.2)
    {
        Visible = amount > 0.004;
        var speed = _has && dt > 1e-5 ? (camera - _last) / dt - wind : DVec3.Zero;
        _last = camera;
        _has = Visible;
        if (!Visible) return;
        _drift = _drift.AddScaled(wind, dt);
        Offset = new DVec3(Wrap(camera.X - _drift.X), Wrap(camera.Y - _drift.Y), Wrap(camera.Z - _drift.Z));
        Streak = speed * (-1.0 / 250);
        if (Streak.Length > longest) Streak = Streak.WithLength(longest);
        Light = luminance * Math.Min(1, amount * 1.4);
        Colour = colour;
        Nearest = g.Mode == "flight" && g.Get<Flight>("flight")?.Cam == "cockpit" ? 7 : 2.5;
    }

    /// <summary>Nothing to be seen in this frame.</summary>
    public void Hide() => Visible = false;

    private double Wrap(double x)
    {
        var q = x / Box;
        return q - Math.Floor(q);
    }
}
