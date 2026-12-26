using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render;

/// <summary>Hands the light of the frame to the global uniforms of shaders/globals.gdshaderinc.</summary>
public sealed class SceneGlobals
{
    // Kept: turning strings into names on every call costs six times as much as the call.
    private static readonly StringName Time = "uTime", SunDir = "uSunDir", SunColor = "uSunColor", SunRaw = "uSunRaw", AmbSky = "uAmbSky",
        AmbGround = "uAmbGround", Shine = "uShine", Up = "uUp", Planet = "uPlanet", RefLum = "uRefLum";
    private static readonly StringName[] LampPos = ["uLampPos0", "uLampPos1"], LampDir = ["uLampDir0", "uLampDir1"], LampCol = ["uLampCol0", "uLampCol1"], LampCos = ["uLampCos0", "uLampCos1"];

    private DVec3 _sun, _sky, _ground;

    /// <summary>uTime in s. Runs on while the game is paused, as in the browser version.</summary>
    public double Seconds { get; set; }

    public void Update(GameCore g)
    {
        var l = g.Light;
        Set(Time, (float)Seconds);
        Set(SunDir, l.SunDir.ToGodot());
        Set(SunColor, l.Sun.ToGodot());
        Set(SunRaw, l.SunRaw.ToGodot());
        Set(AmbSky, l.AmbientSky.ToGodot());
        Set(AmbGround, l.AmbientGround.ToGodot());
        var shine = l.ShineDir.ToGodot();
        Set(Shine, new Vector4(shine.X, shine.Y, shine.Z, (float)l.ShineShare));
        Set(Up, l.Up.ToGodot());
        var planet = l.Planet.ToGodot();
        Set(Planet, new Vector4(planet.X, planet.Y, planet.Z, (float)g.World.Ref.R));
        Set(RefLum, (float)g.Pipeline.RefLum);
        (_sun, _sky, _ground) = (l.Sun, l.AmbientSky, l.AmbientGround);
    }

    /// <summary>
    /// After all Late: some of them change the light of this frame (gust front, flash of lightning, light of the plumes in the
    /// polar night). In the browser version they wrote into the uniforms themselves.
    /// </summary>
    public void UpdateLight(GameCore g)
    {
        var l = g.Light;
        if (l.Sun != _sun) Set(SunColor, (_sun = l.Sun).ToGodot());
        if (l.AmbientSky != _sky) Set(AmbSky, (_sky = l.AmbientSky).ToGodot());
        if (l.AmbientGround != _ground) Set(AmbGround, (_ground = l.AmbientGround).ToGodot());
    }

    /// <summary>After all Late: that is where the lamps are placed.</summary>
    public void UpdateLamps(GameCore g)
    {
        for (var i = 0; i < 2; i++)
        {
            var lamp = g.Lamps[i];
            Set(LampPos[i], lamp.Position.ToGodot());
            Set(LampDir[i], (lamp.Target - lamp.Position).Normalized().ToGodot());
            Set(LampCol[i], (lamp.Color * lamp.Intensity).ToGodot());
            Set(LampCos[i], new Vector2((float)Math.Cos(lamp.Angle * (1 - lamp.Penumbra)), (float)Math.Cos(lamp.Angle)));
        }
    }

    private static void Set(StringName name, Variant value) => RenderingServer.GlobalShaderParameterSet(name, value);
}
