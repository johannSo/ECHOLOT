using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>Sizes of a kind of post, in m and s.</summary>
/// <param name="Foot">Radius of the circle its feet stand on.</param>
/// <param name="Slope">Steepest ground (tan).</param>
/// <param name="High">Height of its hull.</param>
/// <param name="Radius">Radius of its hull.</param>
/// <param name="Ahead">Distance of the preview from the player.</param>
/// <param name="Build">Time it takes to set up.</param>
public readonly record struct PostSize(double Foot, double Slope, double High, double Radius, double Ahead, double Build);

/// <summary>Numbers and texts of src/game/posts.ts.</summary>
public static class PostRules
{
    private static readonly PostSize Antenna = new(0.4, 0.21, 2, 0.3, 3, 1.6);
    private static readonly PostSize Post = new(0.62, 0.21, 2.2, 0.42, 3.2, 1.6);
    private static readonly PostSize Mast = new(0.5, 0.13, 5.5, 0.36, 4.4, 1.9);

    /// <summary>The worlds that get a post.</summary>
    public static readonly string[] Worlds = ["moon", "mercury", "mars", "io", "europa", "ganymede", "callisto", "enceladus", "titan", "miranda", "triton"];

    /// <summary>Distance to the ship.</summary>
    public const double Ship = 14;
    /// <summary>Unevenness under the feet that is still allowed.</summary>
    public const double Rough = 0.09;
    /// <summary>Seconds the key has to be held.</summary>
    public const double Hold = 1.2;
    /// <summary>Posts closer than Near are loaded, farther than Far unloaded.</summary>
    public const double Near = 700, Far = 900;

    /// <summary>Landing places that are not at the origin of their site: metres to the north (until the scene is loaded).</summary>
    public static double LandingNorth(string place) => place switch { "daedalus" => -90, "triton_feld" => -80, _ => 0 };

    public static PostSize Size(string kind) => kind switch { "antenne" => Antenna, "mast" => Mast, _ => Post };

    public static string KindOf(string world) => world switch { "moon" => "antenne", "titan" => "mast", _ => "posten" };

    public static string SetUp(string kind) => kind switch
    {
        "antenne" => Loc.L("Antenne aufstellen", "Set up the antenna"),
        "mast" => Loc.L("Mast aufstellen", "Set up the mast"),
        _ => Loc.L("Horchposten aufstellen", "Set up the listening post"),
    };

    /// <summary>Reception by the distance from the best place: to be heard from 35 m on, clear on the last metres.</summary>
    public static double Loud(double d) => 0.07 + 0.93 * Math.Exp(-Math.Pow(d / 11, 1.15));

    /// <summary>Horizontal distance.</summary>
    public static double Flat(in DVec3 a, in DVec3 b)
    {
        var l = b.Length;
        var d = a - b;
        var v = d.Dot(b) / (l == 0 ? 1 : l);
        return Math.Sqrt(Math.Max(0, d.LengthSq - v * v));
    }

    /// <summary>Horizontal distance of b from the line between player and preview: never grows while somebody walks towards it.</summary>
    public static double FromWay(in DVec3 b, in DVec3 player, in DVec3 preview, in DVec3 up)
    {
        var s = preview - player;
        var d = b - player;
        s = s.AddScaled(up, -s.Dot(up));
        d = d.AddScaled(up, -d.Dot(up));
        return d.AddScaled(s, -MathX.Clamp(d.Dot(s) / (s.LengthSq == 0 ? 1 : s.LengthSq), 0, 1)).Length;
    }
}
