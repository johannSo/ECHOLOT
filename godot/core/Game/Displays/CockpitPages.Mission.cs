using Echolot.Core.Ui;

namespace Echolot.Core.Game;

// Port of src/entities/cockpitScreens.ts: display 4, objective, pilot, last radio message.
public sealed partial class CockpitPages
{
    private void MissionPage(ShipTelemetry t)
    {
        Head("MISSION", $"{Loc.L("TAG", "DAY")} {t.MissionDay}", Ink.White);
        Fit(t.MissionDate.ToUpperInvariant(), 16, 74, 34, 390);
        Text(Loc.L("BORDZEIT UTC", "SHIP'S TIME UTC"), 16, 106, 18, Ink.Dim);

        // Time of the light: a dot travels to Earth
        const double x0 = 24, x1 = 392, y = 148;
        c.SetLineDash(4, 8);
        Line([x0, y, x1, y], Ink.Line);
        c.SetLineDash();
        Dot(x0, y, 10, Ink.Sky);
        Shape([x1 + 12, y, x1 - 7, y - 8, x1 - 7, y + 8], Ink.Accent);
        Dot(x1 - (x1 - x0) * (_time / 6 % 1), y, 4, Ink.White);
        Text(Loc.L("ERDE", "EARTH"), 16, 176, 18, Ink.Dim);
        var delay = t.LightDelay < 1 ? "<1 s" : t.LightDelay < 90 ? DisplayNumbers.Number(t.LightDelay, 1) + " s" : DisplayNumbers.Duration(t.LightDelay) + (t.LightDelay >= 3600 ? "" : " min");
        Text($"{Loc.L("FUNK EINFACH", "RADIO ONE-WAY")} {delay}", 402, 176, 20, Ink.White, TextAlign.Right);

        // Pilot
        Line([424, 40, 424, 194], Ink.Faint);
        Text(Loc.L("PULS", "PULSE"), 440, 64, 19, Ink.Dim);
        Text(DisplayNumbers.Number(t.HeartRate), 626, 70, 38, Ink.White, TextAlign.Right, true);
        c.BeginPath();
        for (var i = 0; i <= 92; i++)
        {
            var q = (_beat - (92 - i) / 46.0) % 1;
            var u = q < 0 ? q + 1 : q;
            var wave = 5 * Bump(u, 0.18, 0.03) - 7 * Bump(u, 0.275, 0.01) + 34 * Bump(u, 0.3, 0.013) - 11 * Bump(u, 0.33, 0.013) + 8 * Bump(u, 0.52, 0.05);
            c.LineTo(438 + i * 2.03, 134 - wave);
        }
        c.StrokeStyle = Ink.Ok;
        c.LineWidth = 3;
        c.Stroke();
        Text("O₂", 440, 174, 19, Ink.Dim);
        Text(DisplayNumbers.Number(t.O2 > 1.5 ? t.O2 : t.O2 * 100) + DisplayNumbers.Percent, 626, 174, 24, Ink.White, TextAlign.Right);

        // Objective
        Line([0, 194, W, 194], Ink.Faint);
        Text(Loc.L("AUFTRAG", "OBJECTIVE"), 16, 216, 19, Ink.Accent);
        var objective = _objective.Length > 0 ? _objective : Loc.L("Kein aktiver Auftrag. Freies Erkunden.", "No active objective. Free exploration.");
        var lines = Wrap(objective, 604, 31, 3, true);
        for (var i = 0; i < lines.Count; i++) Text(lines[i], 16, 248 + i * 36, 31, Ink.White, TextAlign.Left, true);
        if (_hint.Length > 0 && lines.Count < 3) Text(Wrap(_hint, 604, 22, 1)[0], 16, 250 + lines.Count * 36, 22, Ink.Dim);

        // Last radio message
        Line([0, 358, W, 358], Ink.Faint);
        Text(Loc.L("FUNK", "RADIO"), 16, 380, 19, Ink.Dim);
        if (_radioText.Length > 0)
        {
            Text(_radioWho.ToUpperInvariant(), 84, 380, 20, Ink.Warn);
            var message = Wrap(_radioText, 604, 22, 4);
            for (var i = 0; i < message.Count; i++) Text(message[i], 16, 406 + i * 24.5, 22, Rgba.Hex("cfc8b8"));
        }
        else
        {
            Text(Loc.L("KEINE NACHRICHT", "NO MESSAGE"), 84, 380, 20, Ink.Line);
        }

        static double Bump(double x, double at, double width) => Math.Exp(-((x - at) / width) * ((x - at) / width));
    }

    private List<string> Wrap(string text, double width, double size, int most, bool bold = false)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length > 0 ? line + " " + word : word;
            if (line.Length > 0 && Measure(longer, size, bold) > width)
            {
                lines.Add(line);
                line = word;
            }
            else
            {
                line = longer;
            }
        }
        if (line.Length > 0 || lines.Count == 0) lines.Add(line);
        if (lines.Count <= most) return lines;
        lines.RemoveRange(most, lines.Count - most);
        var last = lines[^1];
        while (last.Contains(' ') && Measure(last + " …", size, bold) > width) last = last[..last.LastIndexOf(' ')];
        lines[^1] = last + " …";
        return lines;
    }
}
