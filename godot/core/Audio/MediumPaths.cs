namespace Echolot.Core.Audio;

/// <summary>Way of a category through a medium: level, lowpass (Hz), conduction through bones at 140 Hz (dB), share of the room.</summary>
public readonly record struct MediumPath(double Gain, double Lowpass, double Bone, double Room);

/// <summary>Port of MEDIA in src/audio/AudioEngine.ts.</summary>
public static class MediumPaths
{
    /// <summary>A lowpass this high lets everything through.</summary>
    public const double Open = 20000;

    private static readonly MediumPath Ui = new(1, Open, 0, 0), Rx = new(1, Open, 0, 0);

    /// <summary>Order of the paths as in <see cref="Category"/>: structure, cabin, air, ground, suit, water, ui, radio, signal.</summary>
    private static readonly Dictionary<Medium, (SpaceId Space, MediumPath[] Paths)> Media = new()
    {
        // Cabin: the ship's structure in full, the air outside only dull through the hull, the suit open on its hook
        [Medium.Cabin] = (SpaceId.Cabin, [new(1, Open, 0, 0.14), new(1, Open, 0, 0.22), new(0.62, 950, 2, 0.1), new(0.55, 380, 3, 0.1), new(0.8, 9000, 0, 0.2), new(0.5, 700, 2, 0), Ui, Rx, Rx]),
        // From outside: nothing is to be heard in a vacuum. One stays in the ship by ear, one door further away
        [Medium.ChaseVacuum] = (SpaceId.Cabin, [new(0.62, 520, 3, 0.1), new(0.3, 420, 0, 0.1), new(0, 300, 0, 0), new(0.3, 300, 3, 0.05), new(0, 500, 0, 0), new(0, 300, 0, 0), Ui, Rx, Rx]),
        [Medium.ChaseAir] = (SpaceId.Open, [new(0.75, 1500, 2, 0.12), new(0.12, 420, 0, 0), new(1, 9000, 0, 0.12), new(0.3, 300, 3, 0), new(0, 500, 0, 0), new(0, 300, 0, 0), Ui, Rx, Rx]),
        // Vacuum: there is no sound in air. Of the ship only a rest through ground and boots, the suit in full from inside
        [Medium.SuitVacuum] = (SpaceId.Helmet, [new(0.22, 210, 6, 0), new(0, 300, 0, 0), new(0, 200, 0, 0), new(1, 640, 4, 0.12), new(1, Open, 0, 0.2), new(0, 300, 0, 0), new(0.9, 9000, 0, 0.05), Rx, Rx]),
        // Atmosphere: air outside through the helmet; SetMedium gives its cut-off frequency and level
        [Medium.SuitAir] = (SpaceId.Helmet, [new(0.5, 900, 3, 0), new(0, 300, 0, 0), new(1, 4200, 1, 0.1), new(0.7, 520, 3, 0.06), new(0.85, Open, 0, 0.18), new(0.7, 3000, 0, 0), new(0.9, 9000, 0, 0.05), Rx, Rx]),
        // Capsule: water carries everything, high tones muffled, the shell rings
        [Medium.Water] = (SpaceId.Water, [new(0.8, 1400, 2, 0.35), new(0.6, Open, 0, 0.05), new(0, 300, 0, 0), new(0, 300, 0, 0), new(0.5, 6000, 0, 0.05), new(1, 6500, 0, 0.3), Ui, Rx, Rx]),
        [Medium.Menu] = (SpaceId.None, [new(0, 200, 0, 0), new(0, 200, 0, 0), new(0, 200, 0, 0), new(0, 200, 0, 0), new(0, 200, 0, 0), new(0, 200, 0, 0), Ui, new(0, Open, 0, 0), new(0, Open, 0, 0)]),
    };

    public static SpaceId SpaceOf(Medium m) => Media[m].Space;
    public static MediumPath Of(Medium m, Category k) => Media[m].Paths[(int)k];

    /// <summary>The name in the browser version and the recordings: "suit_air".</summary>
    public static string IdOf(Medium m) => m switch
    {
        Medium.ChaseVacuum => "chase_vacuum",
        Medium.ChaseAir => "chase_air",
        Medium.SuitVacuum => "suit_vacuum",
        Medium.SuitAir => "suit_air",
        _ => m.ToString().ToLowerInvariant(),
    };
}
