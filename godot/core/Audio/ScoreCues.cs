using Echolot.Core.World;

namespace Echolot.Core.Audio;

/// <summary>What a moment of the story wants of the music (Dir in src/audio/score.ts). Everything left out follows from the place.</summary>
public sealed class Direction
{
    /// <summary>The piece follows from the place.</summary>
    public const string ByPlace = "";

    /// <summary>Piece; null = no music.</summary>
    public string? Music { get; init; } = ByPlace;
    /// <summary>0…1</summary>
    public double? Level { get; init; }
    /// <summary>0 dull … 1 open</summary>
    public double? Open { get; init; }
    /// <summary>s</summary>
    public double? Fade { get; init; }
    /// <summary>Scene that is played once.</summary>
    public string? Scene { get; init; }
    public double SceneGain { get; init; } = 1;
    /// <summary>After the scene.</summary>
    public Direction? Next { get; init; }
    public IReadOnlyDictionary<string, double>? Stems { get; init; }
    public double Awe { get; init; }
    public double Life { get; init; }
    /// <summary>Sounds of the surroundings, 0…1.</summary>
    public double Ambience { get; init; } = 1;
    /// <summary>Own heartbeat, whatever the Listener does.</summary>
    public (double Level, int Voices)? Heart { get; init; }
    /// <summary>Level of the heartbeat that is received (scenes bring their own).</summary>
    public double Received { get; init; } = 1;
    /// <summary>Nothing at all: no pulse and no layers either.</summary>
    public bool Silent { get; init; }
    /// <summary>One-shot above everything.</summary>
    public string? Hit { get; init; }
    /// <summary>Holds until this line has ended.</summary>
    public string? Until { get; init; }
    public double Womb { get; init; }
    public double Choir { get; init; }
    /// <summary>Lets a scene that is running play to its end.</summary>
    public bool Keep { get; init; }
    /// <summary>Without the breaks of free exploration.</summary>
    public bool Steady { get; init; }
}

/// <summary>The tables of the score: directions for the cues and stages of the story, and the piece of every world.</summary>
public static class ScoreCues
{
    private static readonly Direction Hush = new() { Music = null, Fade = 4 };
    private static readonly Direction Silence = new() { Music = null, Fade = 1.2, Ambience = 0.12, Silent = true };

    /// <summary>Null = back to the place.</summary>
    public static readonly IReadOnlyDictionary<string, Direction?> Cues = new Dictionary<string, Direction?>
    {
        ["new_game"] = new() { Music = null, Fade = 2, Womb = 1, Ambience = 0 },
        ["cockpit_off"] = new() { Music = null, Womb = 0.8, Ambience = 0.25 },
        ["cockpit_boot"] = new() { Music = "orbit_earth", Level = 0.4, Open = 0.42, Fade = 9.6, Steady = true },
        ["m0_free"] = new() { Music = "orbit_earth", Awe = 0.7 },

        ["m1_station"] = new() { Level = 0.6, Open = 0.6 },
        ["signal_first"] = new() { Music = null, Fade = 1.6, Ambience = 0.4 },
        ["m2_descent"] = new() { Awe = 0.5 },
        ["life_first"] = new() { Hit = "life_found", Level = 0.75, Life = 0.7 },
        ["m3_cave"] = new() { Level = 0.45, Open = 0.4 },
        ["life_mars"] = new() { Hit = "life_found", Level = 0.55, Open = 0.5, Life = 0.8 },
        ["bearing"] = new() { Music = null, Fade = 3.5, Ambience = 0.45, Until = "m3_07" },

        ["m4_descent"] = new() { Awe = 0.9 },
        ["life_jupiter"] = new() { Hit = "life_found", Level = 0.8, Life = 0.8, Awe = 0.4 },

        ["m5_descent"] = new() { Music = null, Fade = 5 },
        ["m5_water"] = new() { Music = "europa_dive", Level = 0.8, Open = 0.75, Fade = 7.2 },
        ["m5_singers"] = new() { Music = "europa_dive", Stems = Singer(1), Steady = true },
        ["m5_wreck"] = new() { Music = "europa_dive", Level = 0.13, Open = 0.35, Stems = Singer(0), Ambience = 0.6, Steady = true },
        ["m5_reveal"] = new() { Music = null, Fade = 3, Ambience = 0.45 },
        ["m5_johanna"] = new() { Music = null, Fade = 1.5, Ambience = 0.2, Received = 0.22, Heart = (0.16, 1) },
        ["m5_answer"] = new()
        {
            Music = null, Scene = "nereus_reveal", SceneGain = 1.4, Ambience = 0.35, Received = 0.3,
            Next = new() { Music = "europa_dive", Stems = Singer(0.8), Level = 0.7, Fade = 9.6 },
        },
        ["m5_surface"] = new() { Music = "europa_surface", Level = 0.5, Open = 0.6, Fade = 9.6 },

        ["m6_rings"] = new() { Awe = 1 },
        ["m6_plume"] = new() { Awe = 0.6 },
        ["m6_fans"] = new() { Level = 0.4, Open = 0.5, Life = 0.5 },
        ["m7_shore"] = new() { Music = "titan", Level = 0.65 },
        ["m7_silence"] = new() { Music = null, Fade = 2.5, Ambience = 0.5 },

        ["m8_silence"] = new() { Music = null, Fade = 4, Ambience = 0.14 },
        ["m8_echo"] = new() { Music = null, Ambience = 0.14 },
        ["m8_johanna"] = new() { Music = null, Ambience = 0.1, Until = "m8_06", Next = new() { Music = "uranus_silence", Fade = 9.6 } },

        ["m9_arrival"] = new() { Music = "triton_base", Awe = 0.4 },
        ["m9_dark"] = new() { Music = "triton_base", Level = 0.28, Open = 0.5, Steady = true },
        ["m9_choir"] = new() { Music = "triton_base", Level = 0.22, Open = 0.5, Choir = 1, Steady = true },
        ["m9_echo"] = new() { Music = "triton_base", Level = 0.9, Awe = 0.9, Choir = 0.8, Steady = true },
        ["m9_last"] = Silence,
        ["m9_answer"] = new() { Music = null, Scene = "triton_finale_answer", SceneGain = 1.25, Ambience = 0.4, Received = 0.4, Next = Hush },
        ["m9_listen"] = new() { Music = null, Scene = "triton_finale_listen", SceneGain = 1.25, Ambience = 0.45, Received = 0.5, Next = Hush },

        ["m10_home"] = new() { Music = "homecoming", Level = 0.75, Fade = 7.2, Steady = true },
        ["m10_earth"] = new() { Music = "homecoming", Awe = 0.6, Steady = true },
        ["m10_end"] = new() { Music = null, Fade = 8, Ambience = 0, Next = new() { Music = null, Scene = "credits", Ambience = 0 } },
        ["free"] = null,
        ["crash"] = new() { Music = null, Fade = 0.3, Ambience = 0.25, Hit = "crash" },
    };

    /// <summary>Directions a stage of the story needs from its beginning, also after loading; in all others the place decides again.</summary>
    public static readonly IReadOnlyDictionary<string, Direction> Stages = new Dictionary<string, Direction>
    {
        ["m8/brief"] = new() { Music = null, Ambience = 0.14, Fade = 2 },
        ["m9/wahl"] = Silence,
        ["m9/folge"] = Silence,
        ["m10/aufbruch"] = new() { Music = null, Keep = true },
        ["m10/erde"] = new() { Music = "homecoming", Steady = true },
        ["m1/signal"] = new() { Level = 0.35, Open = 0.4 },
    };

    private static Dictionary<string, double> Singer(double gain) => new() { ["singer"] = gain };

    private static string? OfWorld(string body) => body switch
    {
        "earth" => "orbit_earth",
        "moon" => "moon",
        "venus" => "venus",
        "mars" or "phobos" or "deimos" => "mars",
        "jupiter" => "jupiter",
        "europa" => "europa_surface",
        "saturn" or "enceladus" => "saturn_enceladus",
        "titan" => "titan",
        "uranus" => "uranus_silence",
        "neptune" or "triton" => "triton_base",
        "miranda" => "optional_worlds",
        _ => null,
    };

    /// <summary>Piece of a world; a moon without its own takes that of its planet.</summary>
    public static string TrackFor(string body)
    {
        var parent = Bodies.Find(body)?.Parent;
        return OfWorld(body) ?? (body != "sun" && parent is not (null or "sun" or "jupiter" or "earth") ? OfWorld(parent) : null) ?? "optional_worlds";
    }
}
