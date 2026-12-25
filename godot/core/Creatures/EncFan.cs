using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>Where a fan is rooted. Normal: out of the wall. Variant 0 or 1, null = in turn.</summary>
public readonly record struct FanPlacement(DVec3 Position, DVec3 Normal, double Size, int? Variant = null);

/// <summary>A net fan, one instance of the model.</summary>
public sealed class Fan
{
    public required DVec3 Pos { get; init; }
    public required DQuat Turn { get; init; }
    public required double Size { get; init; }
    public required int Variant { get; init; }
    /// <summary>aF: random number, phase of its sway in rad, delay of its beat in beats; the fourth number is Size.</summary>
    public required DVec3 Rhythm { get; init; }
    /// <summary>aN: normal of the wall in the axes of the fan.</summary>
    public required DVec3 Normal { get; init; }
    /// <summary>To the player, in m.</summary>
    public double Distance { get; internal set; }
}

/// <summary>
/// Port of src/entities/creatures/enc_fan.ts without its shaders: the fans of Enceladus, nets rooted in the ice walls of a
/// crevice, from which vapour streams. Four calls to draw. The scatter without given places is not used by the game and left out.
/// </summary>
public sealed class EncFan : ICreature
{
    /// <summary>How many voices their heartbeat has.</summary>
    public const int Voices = 2;

    private double _mood = 1;

    /// <summary>From the back to the front as seen by the player, because the nets are transparent.</summary>
    public Fan[] Fans { get; }
    /// <summary>uTime and uBeat.</summary>
    public double Time { get; private set; }
    public double Beat { get; private set; }
    /// <summary>uGlow.</summary>
    public double Glow { get; private set; } = 1;
    /// <summary>Overall brightness of the light, in units of the scene.</summary>
    public double Intensity { get; set; } = 1;
    /// <summary>A ball around all of them.</summary>
    public DVec3 Middle { get; }
    public double Reach { get; }
    public bool Gone { get; private set; }

    /// <param name="places">Where they are rooted.</param>
    /// <param name="flow">Direction of the stream of vapour.</param>
    /// <param name="seed">Of their random numbers.</param>
    public EncFan(IReadOnlyList<FanPlacement> places, in DVec3 flow, uint seed)
    {
        var random = new Rng(seed);
        var stream = flow.Normalized();
        DVec3 sum = default;
        foreach (var p in places) sum += p.Position;
        Middle = sum / Math.Max(1, places.Count);
        Fans = new Fan[places.Count];
        for (var i = 0; i < Fans.Length; i++)
        {
            var p = places[i];
            // It stands across the stream and is pushed over by it.
            var y = p.Normal.AddScaled(stream, 0.45 + 0.5 * random.Next()).Normalized();
            var z = stream.AddScaled(y, -stream.Dot(y));
            if (z.LengthSq < 0.01) z = DVec3.UnitX.AddScaled(y, -y.X);
            z = z.Normalized().RotateAxisAngle(y, (random.Next() - 0.5) * 1.3);
            var x = y.Cross(z);
            var pos = p.Position.AddScaled(p.Normal, -0.01 * p.Size);
            if (random.Next() < 0.5)
            {
                x = -x;
                z = -z;
            }
            var normal = new DVec3(x.Dot(p.Normal), y.Dot(p.Normal), z.Dot(p.Normal)).Normalized();
            double number = random.Next(), phase = random.Next() * 6.283, delay = 0.05 * random.Next() + 0.02 * p.Position.DistanceTo(Middle);
            Fans[i] = new Fan
            {
                Pos = pos, Turn = DQuat.FromBasis(x, y, z), Size = p.Size, Variant = p.Variant ?? i % 2, Rhythm = new DVec3(number, phase, delay), Normal = normal,
            };
            Reach = Math.Max(Reach, pos.DistanceTo(Middle) + p.Size * 1.2);
        }
    }

    /// <summary>Plates as obstacles, one per fan from this size on, thick enough to keep the camera out of the net.</summary>
    public MeshParts Boxes(double min)
    {
        var boxes = new MeshParts();
        foreach (var f in Fans)
        {
            if (f.Size < min) continue;
            var thin = 0.5 / f.Size;
            boxes.Box(new DVec3(0, 0.47, 0.02 * thin), 0.95, 0.86, thin, f.Pos, f.Turn, f.Size);
        }
        return boxes;
    }

    public void Update(double dt, CreatureContext context)
    {
        Time = context.Time;
        Beat = context.BeatPhase;
        var mood = context.Mood switch { CreatureMood.Silent => 0.12, CreatureMood.Answer => 1.7, _ => 1 };
        _mood += (mood - _mood) * 0.05;
        Glow = _mood * Intensity;
        foreach (var f in Fans) f.Distance = f.Pos.DistanceTo(context.PlayerPos);
        // They are almost in order already.
        for (var i = 1; i < Fans.Length; i++)
        {
            var f = Fans[i];
            var k = i;
            for (; k > 0 && Fans[k - 1].Distance < f.Distance; k--) Fans[k] = Fans[k - 1];
            Fans[k] = f;
        }
    }

    public void Dispose() => Gone = true;
}
