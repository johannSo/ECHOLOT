using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Light at the camera as linear RGB, the uniforms of src/render/shared.ts with the same meaning. Written by
/// <see cref="Lighting"/> once per frame, when the camera is fixed.
/// </summary>
public sealed class SceneLight
{
    /// <summary>uSunDir: direction to the sun, seen from the camera.</summary>
    public DVec3 SunDir = DVec3.UnitY;
    /// <summary>uSunColor and uSunRaw: sunlight at the camera, and the same without air in between.</summary>
    public DVec3 Sun = new(10, 10, 10), SunRaw = new(10, 10, 10);
    /// <summary>uAmbSky and uAmbGround: diffuse light from the sky, and from the ground or planet below.</summary>
    public DVec3 AmbientSky, AmbientGround;
    /// <summary>uShine: direction of the parent body and its share of the light from the sky, 0…1.</summary>
    public DVec3 ShineDir = DVec3.UnitY;
    public double ShineShare;
    /// <summary>uUp.</summary>
    public DVec3 Up = DVec3.UnitY;
    /// <summary>uPlanet: centre of the reference body relative to the camera; its radius is World.Ref.R.</summary>
    public DVec3 Planet;
    /// <summary>Cosine of the angle between straight down and the horizon.</summary>
    public double PlanetCos;
    /// <summary>0 if cockpit or terrain hide the sun; set by whoever knows.</summary>
    public double SunOcclusion = 1;
}

/// <summary>Port of Game.lighting in src/core/game.ts.</summary>
public static class Lighting
{
    private static double Square(double x) => x * x;
    private static double Highest(double[] c) => Math.Max(c[0], Math.Max(c[1], c[2]));

    public static void Update(GameCore g)
    {
        var w = g.World;
        var light = g.Light;
        var body = w.Ref;
        var camera = w.Camera;
        var r = camera.Length;
        var up = camera / Math.Max(r, 1);
        var toSun = w.BodyPos("sun") - camera;
        var sunDistance = toSun.Length;
        toSun /= sunDistance;
        var E = w.SunE(camera);
        var raw = new DVec3(E, E * 0.985, E * 0.955);
        if (body.Id == "titan")
        {
            // Below the haze the light is orange (Huygens); from space the colour is right already.
            var k = 1 - 0.28 * (1 - MathX.Smoothstep(1.2e5, 4e5, r - body.R));
            raw.Y *= k;
            raw.Z *= k;
        }
        light.SunDir = toSun;
        light.Up = up;
        light.Planet = -camera;

        var eclipse = Eclipse(w, toSun, sunDistance);
        raw *= Math.Max(eclipse, 1e-4);
        double altitude = Math.Max(0, r - g.EllipsoidRadius(camera)), mu = up.Dot(toSun);
        var cosHorizon = Math.Sqrt(Math.Max(0, 1 - Square(body.R / Math.Max(r, body.R))));
        DVec3 sun, sky;
        if (g.Atmos is { } air && air.Body.Id == body.Id)
        {
            sun = air.SunTransmittance(altitude, mu) * raw;
            sky = air.SkyIrradiance(altitude, mu) * raw;
        }
        else
        {
            sun = raw * MathX.Smoothstep(-cosHorizon - 0.004, -cosHorizon + 0.004, mu);
            sky = DVec3.Zero;
        }

        // Light from the parent body (earthshine) and from the ground.
        light.ShineShare = 0;
        if (body.Parent is { } parentId && parentId != "sun")
        {
            var before = sky.Y;
            var parent = Bodies.Get(parentId);
            var o = w.BodyPos(parentId) - camera;
            var d = o.Length;
            o /= d;
            var phase = 0.5 - 0.5 * o.Dot(toSun);
            var e = parent.GeoAlbedo * Square(parent.R / d) * phase * w.SunE() * MathX.Saturate(up.Dot(o) * 1.5 + 0.35);
            sky += new DVec3(parent.Albedo[0], parent.Albedo[1], parent.Albedo[2]) * (e / Highest(parent.Albedo));
            light.ShineDir = o;
            light.ShineShare = sky.Y > 0 ? 1 - before / sky.Y : 0;
        }
        double near = Square(body.R / Math.Max(r, body.R)), lit = Math.Max(0, mu + 0.08) / 1.08;
        var albedo = body.Kind == "star" ? DVec3.Zero : new DVec3(body.Albedo[0], body.Albedo[1], body.Albedo[2]);
        var ground = albedo * (raw * lit + sky) * near;
        // Starlight: nothing is entirely black.
        var floor = E * 0.00025;
        light.AmbientSky = sky + new DVec3(floor, floor, floor * 1.1);
        light.AmbientGround = ground + new DVec3(floor, floor, floor) * 0.5;
        light.Sun = sun;
        light.SunRaw = raw;
        light.PlanetCos = cosHorizon;
        g.Pipeline.RefLum = Math.Max(1e-6, E * 0.3);

        // How much of the disc of the sun is to be seen, for the flare.
        var visible = r > 1 ? MathX.Smoothstep(-cosHorizon - 0.002, -cosHorizon + 0.003, mu) * eclipse : 1;
        if (g.Atmos is not null) visible *= Math.Min(1, (sun.X + sun.Y + sun.Z) / Math.Max(1e-9, raw.X + raw.Y + raw.Z));
        g.Pipeline.SunVisible = visible * light.SunOcclusion;
    }

    /// <summary>Share of the sun that parent body and moon leave free.</summary>
    private static double Eclipse(WorldModel w, in DVec3 toSun, double sunDistance)
    {
        double free = 1;
        if (w.Ref.Parent is { } parent && parent != "sun") free *= Shadow(w, parent, toSun, sunDistance);
        if (w.Ref.Id == "earth") free *= Shadow(w, "moon", toSun, sunDistance);
        return free;
    }

    private static double Shadow(WorldModel w, string id, in DVec3 toSun, double sunDistance)
    {
        var o = w.BodyPos(id) - w.Camera;
        var along = o.Dot(toSun);
        if (along <= 0) return 1;
        double beside = (o - toSun * along).Length, R = Bodies.Get(id).R, penumbra = along * 0.00465 * (1.496e11 / sunDistance);
        return MathX.Smoothstep(R - penumbra, R + penumbra, beside);
    }
}
