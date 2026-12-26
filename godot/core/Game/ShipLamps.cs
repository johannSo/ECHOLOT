using Echolot.Core.Crew;
using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of lamps() in src/entities/shipView.ts: what the ship does with the two lamps all scenes share (rules in
/// docs/ENGINE.md, "Lampen"), and the light mast on its back.
/// </summary>
/// <remarks>
/// Flying, both are the landing lights; seen from outside in the dark they light the hull from the fins, or stand on the
/// mast. On foot eva writes first (helmet), then this. Under the ice and in the mode cinematic nobody here touches them.
/// </remarks>
public sealed class ShipLamps(GameCore g)
{
    /// <summary>Flood lamps at the tips of the fins, in ship axes.</summary>
    public static readonly (DVec3 Pos, DVec3 Dir)[] Floods =
    [
        (new(-4.42, 1.66, 5.42), new DVec3(3.7, -1, -11).Normalized()),
        (new(4.42, 1.66, 5.42), new DVec3(-3.7, -1, -11).Normalized()),
    ];
    /// <summary>Telescopic mast: foot, axis, length of one of its three stages, direction of the light.</summary>
    public static readonly DVec3 MastFoot = new(-0.95, 1.62, 6.15), MastAxis = new DVec3(-0.05, 0.985, 0.16).Normalized(), MastDir = new DVec3(0.1, -0.5, -1).Normalized();
    public const double MastStage = 1.25;
    /// <summary>So far out the mast has to be for a sensor head to see over hull and fins.</summary>
    public const double Raised = 0.257;

    private static readonly DVec3 Warm = new(1, 0.965, 0.9);
    private static readonly DVec3 LandDir = new(0, -0.622, -0.783), LandDirInside = new(0, -0.40, -0.9165);

    /// <summary>The two landing lights in ship axes (light_land_0 and _1 of ship.glb).</summary>
    public DVec3 Land0 = new(-0.6192, -1.2094, -8.42), Land1 = new(0.6192, -1.2094, -8.42);
    /// <summary>Landing lights with their inertia, 0…1.</summary>
    public double Level { get; private set; }
    /// <summary>Brightness of the flood lamps, 0…1.</summary>
    public double Flood { get; private set; }
    /// <summary>Mast 0…1 extended.</summary>
    public double Mast { get => g.Ship.Mast; private set => g.Ship.Mast = value; }
    private double _mastTarget;

    /// <summary>Daylight at the ship, 0…1: how bright things that glow by themselves have to be.</summary>
    public static double Day(GameCore g)
    {
        var c = g.Light.Sun;
        return MathX.Clamp((c.X * 0.2126 + c.Y * 0.7152 + c.Z * 0.0722) / Math.Max(1e-9, g.Pipeline.RefLum) / 2, 0, 1);
    }

    /// <summary>Head of the mast in ship axes.</summary>
    public DVec3 MastHead => MastFoot.AddScaled(MastAxis, 0.77 + 3 * MastStage * 0.96 * MathX.Smoothstep(0, 1, Mast));

    /// <summary>Somebody of the crew sits at the head on the mast.</summary>
    private bool AtMast()
    {
        if (g.Crew is not { } crew) return false;
        foreach (var m in crew.Members) if (m is { Station: Station.Mast, Lost: false }) return true;
        return false;
    }

    /// <summary>Call in Late.</summary>
    /// <param name="ship">True position at which the ship is drawn.</param>
    /// <param name="power">Power on board, 0…1.</param>
    /// <param name="inside">The camera sits in the cockpit.</param>
    public void Update(double dt, in DVec3 ship, double power, bool inside)
    {
        var s = g.Ship;
        var l = g.Lamps;
        Mast += MathX.Clamp(_mastTarget - Mast, -dt / 3, dt / 3);
        Flood = 0;
        var dark = power * (1 - MathX.Smoothstep(0.04, 0.3, Day(g)));
        _mastTarget = s.Landed && s.Lights && dark > 0.3 && g.Mode is ("flight" or "eva") ? 1 : AtMast() ? Raised : 0;
        if (g.Mode is "dive" or "cinematic") return;
        Level = MathX.Damp(Level, s.Lights ? power : 0, 12, dt);
        if (g.Mode == "boot") return;
        if (g.Mode == "menu")
        {
            Title(ship);
            return;
        }

        var mastOn = MathX.Smoothstep(0.3, 1, Mast);
        var K = Math.Pow(Math.Max(1e-6, g.Light.SunRaw.X) / 10, 0.72);
        var on = Level > 0.01;
        // Flatter as seen from the cockpit, or the spot would lie below the desk.
        var dir = (inside && !s.Landed ? LandDirInside : LandDir).Rotate(s.Quat);
        var sin = Math.Max(0.12, -dir.Dot(s.Pos.Normalized()));
        var h = g.World.Ref.Landable && s.Alt < 3000 ? Math.Max(1.6, s.RadarAlt + 1.7) : 400;
        var d = MathX.Clamp(h / sin, 3, 160);
        var strength = MathX.Clamp(0.75 * d * d, 14, 9000) * K * Level;
        var middle = (Land0 + Land1) * 0.5;

        if (g.Mode == "eva")
        {
            var near = MathX.Saturate((90 - (ship - g.World.Camera).Length) / 30) * Level;
            if (near < 0.01) return;
            var mast = 110 * K * near * mastOn;
            if (l[0].Intensity > 1e-6)
            {
                // Both helmet lamps become one, the other one is the ship's.
                l[0].Intensity *= 1.8;
                l[0].Position = l[0].Position.Lerp(l[1].Position, 0.5);
                l[0].Target = l[0].Target.Lerp(l[1].Target, 0.5);
                if (mastOn > 0.5) Put(1, ship, MastHead, MastDir.Rotate(s.Quat), mast, 0.85, 0.9);
                else Put(1, ship, middle, dir, strength * 2 * near, 0.62, 0.8);
                return;
            }
            Put(0, ship, Land0, dir, strength * near, 0.55, 0.8);
            if (mastOn > 0.5) Put(1, ship, MastHead, MastDir.Rotate(s.Quat), mast, 0.85, 0.9);
            else Put(1, ship, Land1, dir, strength * near, 0.55, 0.8);
            return;
        }

        var high = h > 250 || !on;
        if (high && !inside && dark > 0.01)
        {
            // In the dark the ship stays readable.
            Flood = dark;
            for (var i = 0; i < 2; i++) Put(i, ship, Floods[i].Pos, Floods[i].Dir.Rotate(s.Quat), 26 * g.Pipeline.RefLum * dark, 0.8, 1);
        }
        else if (on && s.Landed && !inside && dark > 0.01)
        {
            Put(0, ship, middle, dir, strength * 1.6, 0.62, 0.8);
            Put(1, ship, MastHead, MastDir.Rotate(s.Quat), 90 * K * Level * dark * mastOn, 0.85, 0.9);
        }
        else if (on)
        {
            var side = new DVec3(0.12, 0, 0).Rotate(s.Quat);
            Put(0, ship, Land0, (dir - side).Normalized(), strength, 0.5, 0.75);
            Put(1, ship, Land1, (dir + side).Normalized(), strength, 0.5, 0.75);
        }
        else
        {
            l[0].Intensity = l[1].Intensity = 0;
        }
    }

    private void Put(int i, in DVec3 ship, in DVec3 local, in DVec3 dir, double intensity, double angle, double penumbra)
    {
        var lamp = g.Lamps[i];
        lamp.Color = Warm;
        lamp.Angle = angle;
        lamp.Penumbra = penumbra;
        lamp.Intensity = intensity;
        lamp.Position = local.Rotate(g.Ship.Quat) + ship - g.World.Camera;
        lamp.Target = lamp.Position.AddScaled(dir, 10);
    }

    /// <summary>Main menu: cool light from the front left and a weak one from the lower right, or the ship would be a hole in front of the sun.</summary>
    private void Title(in DVec3 ship)
    {
        Aim(0, ship, new(-20, 13, 20), 0.34, new(0.66, 0.8, 1));
        Aim(1, ship, new(24, -8, 4), 0.22, new(1, 0.72, 0.5));
    }

    private void Aim(int i, in DVec3 ship, in DVec3 from, double e, in DVec3 color)
    {
        var lamp = g.Lamps[i];
        var v = from.Rotate(g.View.Quat);
        lamp.Color = color;
        lamp.Angle = 0.75;
        lamp.Penumbra = 1;
        lamp.Intensity = e * g.Pipeline.RefLum * v.LengthSq;
        lamp.Target = ship - g.World.Camera;
        lamp.Position = lamp.Target + v;
    }
}
