using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>Thunderstorms deep in the clouds of Jupiter and Saturn: several strokes per flash, often and visible from afar at night, rare by day.</summary>
public sealed partial class Clouds
{
    /// <summary>A flash glows for so long in s.</summary>
    private const double FlashTime = 1.1;

    private readonly CloudFlash[] _flashes = [new(), new()];
    private double _flashIn = 4;

    public IReadOnlyList<CloudFlash> Flashes => _flashes;
    /// <summary>How often lightning strikes, 1 = as the time of day has it.</summary>
    public double Storm { get; set; } = 1;

    private static double Hit(double t, double at, double fall) => t < at ? 0 : Math.Exp(-(t - at) * fall);

    private static void Flicker(CloudFlash f, double dt)
    {
        f.T += dt;
        double t = f.T, s = f.Seed;
        f.W = t > FlashTime ? 0 : f.Amp * (Math.Exp(-t * 16) + 0.7 * Hit(t, 0.09 + 0.08 * s, 20) + 0.9 * Hit(t, 0.24 + 0.14 * s, 13) + 0.45 * Hit(t, 0.52 + 0.2 * s, 9));
    }

    /// <param name="dt">Game time since the last frame.</param>
    /// <param name="mu">Cosine of the sun's angle to the zenith.</param>
    /// <param name="E">Sunlight without air.</param>
    /// <param name="id">Reference body.</param>
    private void Lightning(double dt, double mu, double E, string id)
    {
        foreach (var flash in _flashes) Flicker(flash, dt);
        if (id is not ("jupiter" or "saturn") || Altitude >= 3e5 || dt <= 0) return;
        _flashIn -= dt * Storm;
        if (_flashIn > 0) return;
        var f = _flashes[0].T > _flashes[1].T ? _flashes[0] : _flashes[1];
        if (f.T < FlashTime)
        {
            _flashIn = 0.3;
            return;
        }
        var night = 1 - MathX.Smoothstep(-0.12, 0.12, mu) > 0.5;
        if (night)
        {
            var r = g.Rng.Next();
            _flashIn = 0.7 + 4.2 * r * r;
        }
        else
        {
            _flashIn = 7 + 14 * g.Rng.Next();
        }
        f.Pos = WhereItStrikes();
        f.T = 0;
        f.Seed = g.Rng.Next();
        f.Amp = E * (night ? 0.12 : 0.2) * (0.5 + g.Rng.Next());
        g.Events.Emit("lightning", new LightningEvent(f.Pos.DistanceTo(g.World.Camera), f.Amp / E));
    }

    /// <summary>The cloudiest of five places in front of the camera.</summary>
    private DVec3 WhereItStrikes()
    {
        var camera = g.World.Camera;
        var look = (-DVec3.UnitZ).Rotate(g.View.Quat);
        var ahead = Math.Atan2(look.Dot(_north), look.Dot(_east));
        var R = camera.Length - Altitude;
        DVec3 found = default;
        var best = -1.0;
        for (var i = 0; i < 5; i++)
        {
            var a = ahead + (g.Rng.Next() - 0.5) * 2.4;
            var d = 3.5e4 + 1.7e5 * Math.Pow(g.Rng.Next(), 1.5);
            var h = -22e3 + 24e3 * g.Rng.Next();
            // Counted from the eye: on a flattened ball the vertical does not point to the centre.
            var at = camera.AddScaled(_up, h - Altitude - d * d / (2 * R)).AddScaled(_east, Math.Cos(a) * d).AddScaled(_north, Math.Sin(a) * d);
            var quality = Math.Min(Density(at), 0.8) + g.Rng.Next() * 0.2;
            if (quality <= best) continue;
            best = quality;
            found = at;
        }
        return found;
    }
}
