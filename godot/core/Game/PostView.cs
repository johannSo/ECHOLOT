using System.Text.Json.Nodes;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// A post that stands near the camera (View in src/game/posts.ts): its place, its collider and how far it has been set up.
/// </summary>
/// <remarks>
/// The picture draws the node Kind of props/horchposten.glb at <see cref="Foot"/> with <see cref="Turn"/>; while
/// <see cref="Build"/> is below 1, <see cref="Shape"/> says how it is folded. The lamp shines with <see cref="Lamp"/>;
/// antenna and mast bring none of their own (<see cref="PostShape.LampAt"/>) and have none at all while they are set up.
/// </remarks>
public sealed class PostView
{
    internal PostView(string id, JsonObject record, string kind, in DVec3 pos, in DQuat quat, double build)
    {
        var size = PostRules.Size(kind);
        (Id, Record, Kind, Pos, Quat, Build) = (id, record, kind, pos, quat, build);
        var hull = new MeshParts().Cylinder(new DVec3(0, size.High / 2, 0), DQuat.Identity, size.Radius * 0.8, size.Radius, size.High, 10).BuildAlone();
        Solid = new Collider(hull, pos, quat);
    }

    public string Id { get; }
    /// <summary>antenne, posten or mast.</summary>
    public string Kind { get; }
    /// <summary>True place in the terrain and orientation while it stands.</summary>
    public DVec3 Pos { get; }
    public DQuat Quat { get; }
    /// <summary>0 = in the hand … 1 = set up.</summary>
    public double Build { get; internal set; }
    /// <summary>It is being taken down.</summary>
    public bool Leaving { get; internal set; }
    /// <summary>Additional turn around the foot (true axes): a falling mast. Null = stands.</summary>
    public DQuat? Tilt { get; internal set; }
    /// <summary>Lifts the foot, in m.</summary>
    public double Lift { get; internal set; }

    /// <summary>True position of the foot in the picture.</summary>
    public DVec3 Foot => Lift == 0 ? Pos : Pos.AddScaled(Pos.Normalized(), Lift);
    /// <summary>Orientation in the picture.</summary>
    public DQuat Turn => Tilt is { } tilt ? tilt * Quat : Quat;
    public PostShape Shape => PostShape.Of(Kind, Build, Leaving);

    /// <summary>Strength of the green lamp, 0…1.6: it beats with the heart once the post is up.</summary>
    public double Lamp(double time)
    {
        if (Build < 1) return 0;
        var beat = Rhythm.Pulse(time);
        return beat * beat * 1.6;
    }

    internal JsonObject Record { get; }
    internal Collider Solid { get; }
    internal RockCircle? Circle;
}

/// <summary>How a post is folded while it is set up or taken down (pose in src/game/posts.ts), in time with the sound post_set.</summary>
/// <param name="Legs">0 = folded … 1 = legs set.</param>
/// <param name="Tube">0 = pushed together … 1 = pulled out.</param>
/// <param name="Lean">Turn of the whole model around its X axis (rad).</param>
/// <param name="Rise">Its height above the foot in m.</param>
public readonly record struct PostShape(double Legs, double Tube, double Lean, double Rise)
{
    private static readonly (double R, double Y, double Angle, (double X, double Z)[] At) Arm = (0.07, 1.76, 0.876, Directions(45, 135, 225, 315));
    private static readonly (double R, double Y, double Angle, (double X, double Z)[] At) Leg = (0.03, 0.62, 0.223, Directions(-90, 30, 150));

    public static readonly PostShape Standing = new(1, 1, 0, 0);

    /// <summary>
    /// Setting the legs (0…0.4 s), pulling out the tube (0.55…0.97 s), locking; at 1.55 s it answers with its lamp. Taking
    /// down the other way round.
    /// </summary>
    public static PostShape Of(string kind, double build, bool leaving)
    {
        if (build >= 1) return Standing;
        var t = build * PostRules.Size(kind).Build;
        var legs = leaving ? MathX.Smoothstep(0.15, 0.7, t) : MathX.Smoothstep(0, 0.42, t);
        var tube = kind == "mast" ? MathX.Smoothstep(0.35, 1.6, t) : leaving ? MathX.Smoothstep(0.95, 1.4, t) : MathX.Smoothstep(0.55, 0.97, t);
        return kind == "posten"
            ? new PostShape(legs, tube, 0, 1.137 * Math.Cos(0.505 - 0.46 * (1 - legs)) - 0.995)
            : new PostShape(legs, tube, -0.55 * (1 - legs), 0);
    }

    /// <summary>Lamp of the models without one of their own: head of the antenna, transmitter box of the mast.</summary>
    public static DVec3? LampAt(string kind) => kind switch { "antenne" => new DVec3(0, 1.87, 0), "mast" => new DVec3(0.045, 1.638, -0.125), _ => null };

    /// <summary>Where a vertex of the model at rest is in this shape.</summary>
    public DVec3 Bend(string kind, in DVec3 rest)
    {
        if (kind == "antenne") return Fold(rest, 1 - Tube, 1 - Legs);
        double y = rest.Y, r = MathX.Hypot(rest.X, rest.Z), q = r;
        if (kind == "mast")
        {
            if (y > 0.13) y = 0.13 + (y - 0.13) * (0.22 + 0.78 * Tube);
        }
        else if (y < 1.03 && r > 0.045 && Math.Abs(r - 0.07 - (1.02 - y) * 0.553) < 0.09)
        {
            // The legs swing around their joint at the head.
            double fold = 0.46 * (1 - Legs), c = Math.Cos(fold), n = Math.Sin(fold), u = r - 0.07, w = y - 1.02;
            q = 0.07 + u * c + w * n;
            y = 1.02 + w * c - u * n;
        }
        else if (y > 1.3)
        {
            y = 1.3 + (y - 1.3) * (0.2 + 0.8 * Tube);
            if (r > 0.04) q = r * (0.2 + 0.8 * Tube);
        }
        return q == r ? new DVec3(rest.X, y, rest.Z) : new DVec3(rest.X * (q / r), y, rest.Z * (q / r));
    }

    /// <summary>
    /// Port of foldAntenna in src/entities/antenna.ts: a vertex of the antenna for the Moon, four dipole arms folded to the
    /// mast and three struts to the plate; 0 = open … 1 = at the mast.
    /// </summary>
    public static DVec3 Fold(in DVec3 rest, double arms, double legs)
    {
        var (x, y, z) = (rest.X, rest.Y, rest.Z);
        var r = MathX.Hypot(x, z);
        var arm = y > 0.95 && r > 0.088 && (y > 1.42 || r > 0.3);
        if (!arm && (y > 0.6 || r < 0.04)) return rest;
        var joint = arm ? Arm : Leg;
        double c = 1, s = 0, u = -9;
        foreach (var d in joint.At)
        {
            var q = x * d.X + z * d.Z;
            if (!(q > u)) continue;
            u = q;
            (c, s) = d;
        }
        var w = z * c - x * s;
        // Plate and cable stay.
        if (!arm && (Math.Abs(w) > 0.055 || Math.Abs(u - 0.03 - (0.62 - y) * 0.627) > 0.065)) return rest;
        var t = joint.Angle * (arm ? arms : legs);
        double cos = Math.Cos(t), sin = Math.Sin(t), du = u - joint.R, dy = y - joint.Y, p = joint.R + du * cos + dy * sin;
        return new DVec3(p * c - w * s, joint.Y - du * sin + dy * cos, p * s + w * c);
    }

    private static (double X, double Z)[] Directions(params double[] degrees) =>
        [.. degrees.Select(d => (Math.Cos(d * Math.PI / 180), Math.Sin(d * Math.PI / 180)))];
}
