using Echolot.Core.Maths;

namespace Echolot.Core.Game;

// Port of src/game/shipSystems.ts

/// <summary>
/// Small model of the systems on board: tanks, power, cabin air, engine temperatures. All instruments read from here and
/// nothing is random. Orders of magnitude from ISS and Orion documents (cabin 34 m³, one person: 0.84 kg O₂ and 1.0 kg
/// CO₂ per day, 100 W of heat), 28 V DC on two buses.
/// </summary>
/// <remarks>Not a system of its own: the ship's view owns it and calls Update once per frame.</remarks>
public sealed class ShipSystems(GameCore g)
{
    private const double Boltzmann = 5.67e-8, Emissivity = 0.85;

    /// <summary>Fuel in kg with full tanks, oxygen to methane 3.6.</summary>
    public const double FullLox = 18200, FullCh4 = 5055;
    public double Lox = 1, Ch4 = 1;

    /// <summary>Cabin: pressure in bar, partial pressures in kPa, °C, percent.</summary>
    public double CabinP = 1.013, PpO2 = 21.2, Co2 = 0.31, CabinT = 21.4, Humidity = 45;

    /// <summary>Volts of the two buses, load in kW, battery 0…1, reactor in kW.</summary>
    public double BusA = 28.2, BusB = 28.1, Load = 3.4, Soc = 0.97, Gen = 6;

    /// <summary>Per main engine: chamber pressure in bar and thrust 0…1; the lift engines together.</summary>
    public readonly double[] Chamber = new double[3], Thrust = new double[3];
    public double Lift, LiftChamber;
    /// <summary>Wall temperature of the nozzles in K.</summary>
    public double NozzleT = 280, LiftT = 280;

    /// <summary>Heat flux at the stagnation point in W/m², outer skin in K.</summary>
    public double HeatFlux, HullT = 260;

    private double _bed, _gearLoad, _lastGear = -1;

    /// <param name="power">Cabin power 0…1.</param>
    /// <param name="receiver">The listener is switched on.</param>
    public void Update(double dt, double power, bool receiver)
    {
        if (dt <= 0) return;
        var s = g.Ship;
        if (_lastGear < 0)
        {
            _lastGear = s.Gear;
            HullT = Radiative();
        }
        var h = Math.Min(dt, 0.1);

        // One level for both tanks; methane runs slightly behind because of the reserve for the control jets.
        Lox = s.Fuel;
        Ch4 = s.Fuel > 0 ? MathX.Clamp(s.Fuel * 0.985 + 0.015, 0, 1) : 0;

        Engines(s, h);

        // Skin: balance of friction, sun and radiation; the thin tiles react within seconds.
        HeatFlux = s.HeatFlux;
        var balance = Radiative();
        HullT += (balance - HullT) * (1 - Math.Exp(-h / (balance > HullT ? 1.6 : 4.5)));

        Power(s, h, power, receiver);
        Cabin(h, power);
    }

    private void Engines(ShipState s, double h)
    {
        // The turbopumps take time; the middle engine leads, the outer ones follow slightly later.
        for (var i = 0; i < 3; i++)
        {
            double t = Thrust[i], want = s.ThrMain;
            var k = want > t ? 7.5 - Math.Abs(i - 1) * 1.1 : 9;
            Thrust[i] = t + (want - t) * (1 - Math.Exp(-k * h));
            if (Thrust[i] < 0.002 && want == 0) Thrust[i] = 0;
            Chamber[i] = Thrust[i] > 0.01 ? 18 + 100 * Thrust[i] : Chamber[i] * Math.Exp(-6 * h);
        }
        Lift += (s.ThrLift - Lift) * (1 - Math.Exp(-9 * h));
        LiftChamber = Lift > 0.01 ? 9 + 46 * Lift : LiftChamber * Math.Exp(-6 * h);
        NozzleT = NozzleHeat(NozzleT, Thrust[1], 1480, s.OutsideTemp, h);
        LiftT = NozzleHeat(LiftT, Lift, 1390, s.OutsideTemp, h);
    }

    private static double NozzleHeat(double t, double thrust, double max, double outside, double h)
    {
        var ambient = Math.Max(80, Math.Min(700, outside));
        if (thrust <= 0.01) return t - (3.2e-11 * (Math.Pow(t, 4) - Math.Pow(ambient, 4)) + 0.004 * (t - ambient)) * h;
        var target = ambient + (max - ambient) * Math.Pow(thrust, 0.35);
        return t + (target - t) * (1 - Math.Exp(-h / 2.8));
    }

    private void Power(ShipState s, double h, double power, bool receiver)
    {
        const double fan = 0.35;
        var gearMoves = Math.Abs(s.Gear - _lastGear) > 1e-6;
        _lastGear = s.Gear;
        _gearLoad += ((gearMoves ? 2.4 : 0) - _gearLoad) * (1 - Math.Exp(-5 * h));
        var heater = MathX.Clamp((255 - s.OutsideTemp) / 200, 0, 1) * 0.9;
        var want = power < 0.03
            ? 0.4
            : 0.9 + 1.15 * power + fan + heater + (s.Lights ? 1.2 : 0) + _gearLoad + (receiver ? 0.32 : 0)
              + 1.9 * Math.Max(Thrust[1], Lift) + 0.5 * Math.Min(1, s.Rcs.Length + s.RcsRot.Length);
        Load += (want - Load) * (1 - Math.Exp(-3 * h));
        var over = Load - Gen;
        Soc = MathX.Clamp(Soc + -over * h / (3600 * 48), 0.05, 1);
        var volts = 27.1 + 1.55 * Soc;
        BusA = volts - Load * 0.062 - _gearLoad * 0.11;
        BusB = volts - Load * 0.051 - (receiver ? 0.05 : 0);
    }

    private void Cabin(double h, double power)
    {
        // Breathing against two adsorber beds in turn (10 min), the valve holds 1013 hPa.
        _bed = (_bed + h / 600) % 1;
        var scrub = 0.00118 * Co2 * (1.25 - 0.55 * _bed) * (power > 0.03 ? 1 : 0.1);
        const double breath = 4.0e-4;
        Co2 = MathX.Clamp(Co2 + (breath - scrub) * h, 0.05, 6);
        PpO2 += (-4.6e-4 + MathX.Clamp((21.25 - PpO2) * 0.05, 0, 0.01)) * h;
        CabinP += (MathX.Clamp((1.0135 - CabinP) * 0.02, -1e-4, 4e-4) - 1.1e-8) * h;

        // Heat of the devices, sun through the windows and the hull; the radiator holds 21.5 °C.
        var solar = g.World.SunE() * 0.0011;
        var gain = 0.0014 * Load + solar + (HullT - 290) * 6e-6;
        var cool = MathX.Clamp((CabinT - 20.9) * 0.012, 0, 0.09);
        CabinT += (gain - cool - (CabinT < 20.4 ? -0.01 : 0)) * h * 0.4;
    }

    /// <summary>Temperature at which the skin in the wind radiates as much as it receives.</summary>
    private double Radiative()
    {
        var s = g.Ship;
        var sun = g.World.SunE() * 136.1;
        var air = Boltzmann * Emissivity * Math.Pow(Math.Max(3, s.OutsideTemp), 4) * (s.Pressure > 50 ? 1 : 0.35);
        return Math.Pow((s.HeatFlux * 0.9 + 0.3 * sun * 0.4 + air) / (Boltzmann * Emissivity), 0.25);
    }
}
