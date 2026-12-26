using Echolot.Core.Maths;
using Echolot.Core.Ui;

namespace Echolot.Core.Game;

// Port of src/entities/cockpitScreens.ts: display 2, tanks, engines, cabin, power.
public sealed partial class CockpitPages
{
    private void SystemsPage(ShipTelemetry t)
    {
        var y0 = t.Sys;
        Head(Loc.L("SYSTEME", "SYSTEMS"), t.Warnings.Count > 0 ? Loc.L("WARNUNG", "WARNING") : "NORMAL", t.Warnings.Count > 0 ? Ink.Red : Ink.Ok);
        var fuel = MathX.Clamp(t.Fuel, 0, 1);
        var lift = y0.Lift > 0.02 && y0.Lift > y0.Thrust[1];
        var level = fuel < 0.1 ? Ink.Red : fuel < 0.25 ? Ink.Warn : Ink.Ok;

        // Tanks, pipes, engines
        Text("O₂", 52, 66, 21, Ink.Dim, TextAlign.Center);
        Text("CH₄", 128, 66, 21, Ink.Dim, TextAlign.Center);
        Bar(24, 84, 56, 132, y0.Lox, level);
        Bar(100, 84, 56, 132, y0.Ch4, level);
        Text(DisplayNumbers.Number(fuel * 100) + DisplayNumbers.Percent, 90, 240, 32, fuel < 0.25 ? level : Ink.White, TextAlign.Center, true);
        var pipe = y0.Thrust[1] > 0.01 ? Ink.Ok : Ink.Line;
        Line([156, 118, 204, 118, 204, 84, 236, 84], pipe, 4);
        Line([204, 118, 236, 118], pipe, 4);
        Line([204, 118, 204, 152, 236, 152], pipe, 4);
        for (var i = 0; i < 3; i++)
        {
            var y = 84 + i * 34;
            Shape([238, y - 7, 252, y - 5, 270, y - 13, 270, y + 13, 252, y + 5, 238, y + 7], y0.Thrust[i] > 0.01 ? Ink.Accent : Ink.Well);
            c.StrokeStyle = Ink.White;
            c.LineWidth = 2;
            c.Stroke();
            Text($"{Loc.L("TW", "ENG")} {i + 1}", 280, y, 20, Ink.Dim);
            Text(DisplayNumbers.Number(y0.Thrust[i] * 100) + DisplayNumbers.Percent, 430, y, 22, Ink.White, TextAlign.Right);
        }
        Text(lift ? Loc.L("HUB", "LIFT") : Loc.L("KAMMER", "CHAMBER"), 238, 196, 19, lift ? Ink.Accent : Ink.Dim);
        Text(DisplayNumbers.Number(lift ? y0.LiftChamber : y0.Chamber[1]) + " bar", 430, 196, 21, Ink.White, TextAlign.Right);
        Text(Loc.L("DÜSE", "NOZZLE"), 238, 226, 19, Ink.Dim);
        Text(DisplayNumbers.Thousands(lift ? y0.LiftT : y0.NozzleT) + " K", 430, 226, 21, Ink.White, TextAlign.Right);
        Line([440, 40, 440, 262, 0, 262], Ink.Faint);
        Line([440, 262, W, 262], Ink.Faint);

        Text(Loc.L("FAHRWERK", "LANDING GEAR"), 540, 64, 20, Ink.Dim, TextAlign.Center);
        c.BeginPath();
        c.MoveTo(540, 84);
        c.LineTo(558, 112);
        c.LineTo(562, 190);
        c.LineTo(552, 204);
        c.LineTo(528, 204);
        c.LineTo(518, 190);
        c.LineTo(522, 112);
        c.ClosePath();
        c.StrokeStyle = Ink.Line;
        c.LineWidth = 2;
        c.Stroke();
        var gear = t.Gear;
        var state = gear > 0.99 ? Ink.Ok : gear > 0.01 ? Ink.Warn : Ink.Faint;
        foreach (var (x, y) in ((double, double)[])[(504, 116), (576, 116), (496, 190), (584, 190)])
        {
            Line([540 + (x - 540) * 0.5, y, x, y], state, 4);
            if (gear > 0.99) Dot(x, y, 11, state);
            else Ring(x, y, 11, gear > 0.01 ? state : Ink.Line, 3);
        }
        Text(gear > 0.99 ? Loc.L("VERRIEGELT", "LOCKED") : gear > 0.01 ? Loc.L("FÄHRT", "MOVING") : Loc.L("EINGEFAHREN", "RETRACTED"), 540, 238, 21, gear > 0.01 ? state : Ink.White, TextAlign.Center);

        // Cabin, power, outside
        Line([217, 270, 217, H - 8], Ink.Faint);
        Line([427, 270, 427, H - 8], Ink.Faint);
        Text(Loc.L("KABINE", "CABIN"), 16, 284, 20, Ink.Dim);
        Row(16, 0, Loc.L("DRUCK", "PRESS"), DisplayNumbers.Number(y0.CabinP, 3), "bar");
        Row(16, 1, "O₂", DisplayNumbers.Number(y0.PpO2, 1), "kPa", y0.PpO2 < 17 ? Ink.Red : null);
        Row(16, 2, "TEMP", DisplayNumbers.Number(y0.CabinT, 1), "°C");
        Row(16, 3, "CO₂", DisplayNumbers.Number(y0.Co2, 2), "kPa", y0.Co2 > 0.7 ? Ink.Warn : null);
        Text(Loc.L("STROM", "POWER"), 226, 284, 20, Ink.Dim);
        Row(226, 0, "BUS A", DisplayNumbers.Number(y0.BusA, 1), "V");
        Row(226, 1, "BUS B", DisplayNumbers.Number(y0.BusB, 1), "V");
        Row(226, 2, Loc.L("LAST", "LOAD"), DisplayNumbers.Number(y0.Load, 1), "kW");
        Row(226, 3, Loc.L("AKKU", "BATT"), DisplayNumbers.Number(y0.Soc * 100), "%");
        Text(Loc.L("AUSSEN", "OUTSIDE"), 436, 284, 20, Ink.Dim);
        var pressure = t.Pressure <= 0 ? "0" : t.Pressure > 1e3 ? DisplayNumbers.Number(t.Pressure / 1e5, 2) : t.Pressure < 0.01 ? Loc.L("<0,01", "<0.01") : DisplayNumbers.Number(t.Pressure, t.Pressure < 10 ? 2 : 0);
        Row(436, 0, Loc.L("DRUCK", "PRESS"), pressure, t.Pressure > 1e3 ? "bar" : "Pa");
        Row(436, 1, "TEMP", DisplayNumbers.Thousands(t.OutsideTemp - 273.15), "°C");
        Row(436, 2, Loc.L("HÜLLE", "HULL"), DisplayNumbers.Thousands(t.HullTemp - 273.15), "°C", t.HullTemp > 1300 ? Ink.Red : t.HullTemp > 900 ? Ink.Warn : null);
        Row(436, 3, "g", DisplayNumbers.Number(t.Gravity, 2), "m/s²");

        void Bar(double x, double y, double w, double h, double v, Rgba color)
        {
            v = MathX.Clamp(v, 0, 1);
            Box(x, y, w, h, Ink.Line, Ink.Well);
            c.FillStyle = color;
            c.FillRect(x + 4, y + h - 4 - (h - 8) * v, w - 8, (h - 8) * v);
            for (var k = 1; k < 4; k++) Line([x, y + h * k / 4, x + 8, y + h * k / 4], Ink.Line);
        }

        void Row(double x, int i, string label, string value, string unit, Rgba? color = null)
        {
            var y = 320 + i * 40;
            Text(label, x, y, 20, Ink.Dim);
            Text(unit, x + 186, y, 18, Ink.Dim, TextAlign.Right);
            Fit(value, x + 180 - Measure(unit, 18), y, 25, 80, color, TextAlign.Right);
        }
    }
}
