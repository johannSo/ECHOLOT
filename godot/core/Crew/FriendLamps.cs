using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>A lamp of a friend: place relative to the camera, direction, and how strong it shines. Light 0 = off.</summary>
public struct FriendLamp
{
    public DVec3 Pos, Dir;
    public double Light;
}

/// <summary>
/// Port of the calculating part of src/crew/lamps.ts: light of the other lamps, without a third spotlight in the game. The picture
/// finds the ground from the depth and adds the cones, at night or below the ice; by day the pass is off.
/// </summary>
public sealed class FriendLamps(GameCore g)
{
    public const int MaxCones = 3, MaxGlows = 6;

    private int _cones, _glows;

    /// <summary>Something is to be drawn.</summary>
    public bool On { get; private set; }
    /// <summary>uP and uD: cones, light like the intensity of a spotlight.</summary>
    public FriendLamp[] Cones { get; } = new FriendLamp[MaxCones];
    /// <summary>uG and uGd: view into the glass, one per lens, light = luminance.</summary>
    public FriendLamp[] Glows { get; } = new FriendLamp[MaxGlows];
    /// <summary>uAlb: colour of the ground.</summary>
    public DVec3 Ground { get; set; } = new(0.12, 0.12, 0.12);
    /// <summary>uTint: colour of the light in the air or the water.</summary>
    public DVec3 Tint { get; set; } = new(1, 0.955, 0.88);
    /// <summary>uAbs: weakening per m.</summary>
    public DVec3 Absorb { get; set; }
    /// <summary>uAir: haze, dust or water in the cone.</summary>
    public double Air { get; set; }
    /// <summary>uCone: cosine at the edge of the cone, and from where on it has its full light.</summary>
    public (double Edge, double Full) Spread { get; init; } = (0.868, 0.991);
    /// <summary>uSkip: nearer than this nothing is lit, m (the own ship around the camera).</summary>
    public double Skip { get; set; }

    public void Clear()
    {
        _cones = _glows = 0;
        On = false;
        for (var i = 0; i < MaxCones; i++) Cones[i].Light = 0;
        for (var i = 0; i < MaxGlows; i++) Glows[i].Light = 0;
    }

    public void Cone(in DVec3 pos, in DVec3 dir, double light)
    {
        if (_cones >= MaxCones || light <= 0) return;
        Cones[_cones++] = new FriendLamp { Pos = pos, Dir = dir, Light = light };
        On = true;
    }

    public void Glow(in DVec3 pos, in DVec3 dir, double light)
    {
        if (_glows >= MaxGlows || light <= 0) return;
        Glows[_glows++] = new FriendLamp { Pos = pos, Dir = dir, Light = light };
        On = true;
    }

    /// <summary>On land: colour of the ground and haze of the body.</summary>
    public void Land(double skip)
    {
        var body = g.World.Ref;
        var tint = Looks.Get(body.Style ?? "ice").Tint;
        var pressure = body.Atmo?.P0 ?? 0;
        Ground = new DVec3(tint[0], tint[1], tint[2]);
        Tint = new DVec3(1, 0.955, 0.88);
        Absorb = DVec3.Zero;
        Air = pressure > 5e4 ? 0.012 : pressure > 50 ? 0.0022 : 0;
        Skip = skip;
    }
}
