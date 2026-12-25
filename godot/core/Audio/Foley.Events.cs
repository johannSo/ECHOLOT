using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>Single sounds of events.</summary>
public sealed partial class Foley
{
    /// <summary>The cabin wakes up or falls asleep.</summary>
    public void Boot(bool on, bool sound = true)
    {
        _powerTo = on ? 1 : 0;
        _powerRate = on ? 0.14 : 0.8;
        if (sound) One(on ? "spool_up" : "spool_down", on ? 0.8 : 0.5);
        else Power = _powerTo;
    }

    /// <summary>No power for so many seconds.</summary>
    public void Dark(double seconds) => _dead = Math.Max(_dead, seconds);

    /// <summary>Knocked over: the breath goes heavily for a while.</summary>
    public void Winded() => _effort = Math.Max(_effort, 0.85);

    /// <summary>Sound of a sole on this ground.</summary>
    public string Sole(Surface surface)
    {
        var body = g.World.Ref.Id;
        return surface switch
        {
            Surface.Metal => "step_rock",
            Surface.Ice or Surface.Snow => "step_ice",
            _ when body == "titan" => "step_titan",
            _ when body == "mars" && surface != Surface.Rock => "step_mars",
            Surface.Rock or Surface.Gravel => "step_rock",
            Surface.Sand => "step_sand",
            _ => "step_regolith",
        };
    }

    public void Step(StepEvent step)
    {
        var p = Pressure;
        var id = Sole(step.Surface);
        var metal = step.Surface == Surface.Metal;
        // In the vacuum only what wanders through sole, leg and suit arrives: a dull thump without crunching.
        double lowpass = p > 5e4 ? 6500 : p > 100 ? 1700 : 520, pan = step.Foot == Foot.L ? -0.14 : 0.14, k = step.Power;
        if (step.Kind == StepKind.Scuff)
        {
            One(id, 0.25 + 0.3 * k, Random(1, 1.2), lowpass, pan);
            return;
        }
        One(id, 0.35 + 0.75 * k, Random(0.93, 1.07), metal ? lowpass * 1.6 : lowpass, pan);
        if (step.Kind == StepKind.Jump) One("jump", 0.35 + 0.4 * k, Random(0.95, 1.05));
        else if (step.Kind == StepKind.Land) One("land", 0.2 + 0.8 * k, Random(0.94, 1.04), lowpass * 1.5);
        if (rng.Next() < 0.55 || k > 0.5) One("suit_cloth", 0.35 + 0.5 * k, Random(0.9, 1.1), Open, -pan);
        if (metal) One("switch", 0.25, 0.6, 1100, pan, null, Category.Suit);
    }

    /// <param name="v">m/s</param>
    public void Touchdown(double v, bool hard)
    {
        One("touchdown", Math.Min(1, 0.3 + v * 0.14), Random(0.96, 1.03));
        if (!hard) return;
        One("impact_hull", 0.45);
        _creakT = 0.4;
    }

    public void Crash()
    {
        One("impact_hull", 1.1, 0.95);
        _dead = 6;
    }

    /// <param name="d">m</param>
    public void Lightning(double d, double power)
    {
        if (d > 60000) return;
        One("impact_hull", Math.Min(0.8, (0.2 + 0.6 * MathX.Saturate(power)) / (1 + d / 9000)), Random(0.4, 0.6), 90 + 900 / (1 + d / 3000), Random(-0.5, 0.5), e.Now + Math.Min(12, d / 900), Category.Structure);
    }

    /// <summary>Sonar of the capsule; the echo of the nearest singer takes the time sound takes in water (1.48 km/s).</summary>
    /// <param name="d">m</param>
    public void Sonar(double d)
    {
        One("sonar_ping", 0.7);
        if (d < 900) One("sonar_ping", 0.3 / (1 + d / 120), 0.97, 1500, Random(-0.4, 0.4), e.Now + 0.05 + 2 * d / 1480);
    }

    /// <summary>Through the ice into the water.</summary>
    public void Breach()
    {
        One("bubbles", 1, 0.7);
        One("ice_crack_1", 0.8, 0.7, 2500, 0, null, Category.Water);
        One("impact_hull", 0.25, 0.7, 700, 0, null, Category.Water);
    }

    /// <summary>On the way up nothing melts any more.</summary>
    public void Ascend(bool on)
    {
        _rising = on;
        if (on) One("bubbles", 0.8, 0.85);
    }

    public void Scan(bool on) => _scanning = on;

    /// <summary>Melting down through the ice: the capsule is closed, but the dive has not begun yet.</summary>
    public void Descend(bool on) => _diving = on;
}
