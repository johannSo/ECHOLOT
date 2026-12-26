using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>Port of src/game/shipState.ts: state of the Kormoran in reference axes.</summary>
public sealed class ShipState
{
    public DVec3 Pos = new(0, 0, 6.8e6);
    public DVec3 Vel;
    public DQuat Quat = DQuat.Identity;
    /// <summary>Turning rate in ship axes, rad/s.</summary>
    public DVec3 Rate;

    public double Fuel = 0.92, Throttle;
    /// <summary>0 retracted … 1 locked.</summary>
    public double Gear, GearTarget;
    public bool Lights, Landed, Decoupled;
    /// <summary>Light mast 0…1 extended; the lamps move it.</summary>
    public double Mast;
    /// <summary>Airlock, 0…1.</summary>
    public double Hatch, HatchTarget;

    /// <summary>Engine power 0…1, main and lift; attitude jets in ship axes.</summary>
    public double ThrMain, ThrLift;
    public DVec3 Rcs, RcsRot;

    // Derived readings.
    public double Alt, RadarAlt, VSpeed, HSpeed, Speed, GLoad, Warp = 1, Pressure, OutsideTemp = 3, Slope;
    public readonly List<string> Warnings = [];
    public double HullHeat;
    /// <summary>Heat flux at the stagnation point, W/m².</summary>
    public double HeatFlux;

    /// <summary>Height of the origin above the plane of the feet (from ship.glb), and the feet in ship axes.</summary>
    public double FootY = -3;
    public DVec3[] Feet = [new(-2.72, -3, -5.45), new(2.72, -3, -5.45), new(-3.72, -3, 5.7), new(3.72, -3, 5.7)];
}
