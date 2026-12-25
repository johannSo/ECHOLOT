using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/render/sparks.ts without its shader: everything that glows at a prospector in one draw call: the measuring
/// beam, the glow around lamp, horn and scanner, and sparks. Used by <see cref="MachineSparks"/>.
/// </summary>
/// <remarks>Names of the uniforms in brackets. Places are relative to the camera, on reference axes, unless they are called true.</remarks>
public sealed class Sparks(GameCore g)
{
    /// <summary>Sparks per burst, bursts that may overlap, glows, pieces of the beam.</summary>
    public const int PerBurst = 44, BurstCount = 3, GlowCount = 3, BeamPieces = 12;
    public const int InstanceCount = GlowCount + BeamPieces + PerBurst * BurstCount;
    /// <summary>Length of a jam in s.</summary>
    private const double JamTime = 0.38;
    private const double Never = -100;

    private readonly DVec3[] _bursts = new DVec3[BurstCount];
    private readonly double[] _born = [Never, Never, Never];
    private double _jam, _power;

    /// <summary>Strength of the beam (phase G: weaker for friends).</summary>
    public double K { get; set; } = 1;
    public bool Visible { get; private set; }
    /// <summary>Clock of the sparks in s (uT).</summary>
    public double Time { get; private set; } = 100;
    /// <summary>Number of bursts so far.</summary>
    public int Bursts { get; private set; }

    /// <summary>uP, uC (colour and strength) and uS of the three glows: 0 lamp, 1 horn, 2 scanner.</summary>
    public DVec3[] GlowAt { get; } = new DVec3[GlowCount];
    public DVec3[] GlowColour { get; } = new DVec3[GlowCount];
    public double[] GlowLight { get; } = new double[GlowCount];
    public double[] GlowSize { get; } = new double[GlowCount];

    /// <summary>Ends of the beam (uA, uE).</summary>
    public DVec3 From { get; private set; }
    public DVec3 To { get; private set; }
    /// <summary>uBeam: strength, clock, charge of the machine, 1 = jammed.</summary>
    public double BeamLight { get; private set; }
    public double BeamClock { get; private set; }
    public double Charge { get; private set; }
    public bool Jammed { get; private set; }
    /// <summary>uBC: colour of the beam.</summary>
    public DVec3 Tint { get; private set; } = new(0.32, 0.86, 1);

    /// <summary>uO: places of the bursts; seconds since each of them (uT − uT0).</summary>
    public DVec3[] BurstAt { get; } = new DVec3[BurstCount];
    public double Age(int burst) => Time - _born[burst];
    internal double Born(int burst) => _born[burst];
    /// <summary>uUpA, uGrav, uSpark.</summary>
    public DVec3 Up { get; private set; } = DVec3.UnitY;
    public double Gravity { get; private set; } = 1.6;
    public double SparkLight { get; private set; }
    /// <summary>uPix: size of a pixel at a distance of 1 m.</summary>
    public double Pixel { get; private set; } = 0.001;

    /// <summary>Per instance four numbers (iA) and its kind (iK): 0 glow, 1 piece of the beam, 2 spark.</summary>
    public static (float[] Numbers, float[] Kinds) Instances()
    {
        var numbers = new float[InstanceCount * 4];
        var kinds = new float[InstanceCount];
        long seed = 991;
        float Roll()
        {
            seed = seed * 16807 % 2147483647;
            return (float)(seed / 2147483647.0);
        }
        for (var i = 0; i < InstanceCount; i++)
        {
            var kind = i < GlowCount ? 0 : i < GlowCount + BeamPieces ? 1 : 2;
            kinds[i] = kind;
            numbers[i * 4] = kind switch { 0 => i, 1 => i - GlowCount, _ => (i - GlowCount - BeamPieces) % BurstCount };
            if (kind < 2) continue;
            for (var n = 1; n < 4; n++) numbers[i * 4 + n] = Roll();
        }
        return (numbers, kinds);
    }

    /// <summary>Sparks fly from this true position.</summary>
    public void Burst(in DVec3 p)
    {
        var i = Bursts++ % BurstCount;
        _bursts[i] = p;
        _born[i] = Time;
    }

    /// <summary>The beam breaks down: overload.</summary>
    public void Broke() => _jam = JamTime;

    /// <summary>Glow i (0 lamp, 1 horn, 2 scanner): true position, colour, strength, size in m. Counts until Clear.</summary>
    public void Glow(int i, in DVec3 p, in DVec3 colour, double k, double size)
    {
        GlowAt[i] = p - g.World.Camera;
        GlowColour[i] = colour;
        GlowLight[i] = k * g.Pipeline.RefLum;
        GlowSize[i] = size;
    }

    public void Clear() => Array.Clear(GlowLight);

    /// <param name="dt">Game time since the last frame.</param>
    /// <param name="up">Straight up at the player.</param>
    /// <param name="gravity">In m/s².</param>
    /// <param name="on">The beam is on.</param>
    /// <param name="from">Its beginning, relative to the camera.</param>
    /// <param name="to">Its end, true position.</param>
    /// <param name="charge">Progress at the machine, 0…1.</param>
    public void Late(double dt, in DVec3 up, double gravity, bool on, in DVec3 from, in DVec3 to, double charge)
    {
        Time += dt;
        _jam = Math.Max(0, _jam - dt);
        _power += ((on ? 1 : 0) - _power) * (1 - Math.Exp(-(on ? 18 : 26) * dt));
        Jammed = _jam > 0;
        var lit = _power > 0.02 || Jammed;
        Visible = lit || AnySpark() || AnyGlow();
        if (!Visible) return;
        var luminance = g.Pipeline.RefLum;
        var camera = g.World.Camera;
        From = from;
        To = to - camera;
        BeamLight = lit ? (Jammed ? 2.2 * (_jam / JamTime) : 1.7 * _power) * luminance * K : 0;
        BeamClock = Time % 100;
        Charge = charge;
        Tint = Jammed ? new DVec3(1, 0.42, 0.14) : new DVec3(0.32, 0.86, 1);
        for (var i = 0; i < BurstCount; i++) BurstAt[i] = _bursts[i] - camera;
        Gravity = gravity;
        Up = up;
        SparkLight = luminance * 5;
        Pixel = 2 * Math.Tan(g.View.Fov * Math.PI / 360) / g.Pipeline.Height;
    }

    /// <summary>The picture knows the mouth of the scanner better (relative to the camera): moves beam and glow there.</summary>
    public void MoveMuzzle(in DVec3 from)
    {
        From = from;
        GlowAt[2] = from;
    }

    private bool AnySpark()
    {
        foreach (var born in _born) if (Time - born < 1.3) return true;
        return false;
    }

    private bool AnyGlow()
    {
        foreach (var light in GlowLight) if (light > 0) return true;
        return false;
    }
}
