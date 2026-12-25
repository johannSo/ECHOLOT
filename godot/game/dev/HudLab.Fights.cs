using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Echolot.Core.World;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Dev;

/// <summary>The displays of the capsule and of the fights, with numbers instead of the real systems.</summary>
public partial class HudLab
{
    private void Diving()
    {
        Capsule(2834, 2911);
        g.SetMode("dive");
        Ui.Objective(Loc.L("Folge dem Puls", "Follow the pulse"));
        Ui.Subtitle("lot", Loc.L("Kurs liegt an. Zeitraffer läuft.", "Course is set. Time-lapse running."), 9);
        Listen("jupiter");
    }

    private Dive Capsule(double depth, double floor)
    {
        var dive = g.Add(new Dive(g, () => throw new InvalidOperationException("no ice in the test bench")));
        Give(dive, nameof(Dive.Depth), depth);
        Give(dive, nameof(Dive.FloorDepth), floor);
        Give(dive, nameof(Dive.Quat), DQuat.FromAxisAngle(DVec3.UnitY, -1.1));
        return dive;
    }

    /// <summary>Only the dive itself sets its properties.</summary>
    private static void Give(Dive dive, string property, object value) => typeof(Dive).GetProperty(property)!.SetValue(dive, value);

    /// <summary>Two prospectors: one in the beam, one that has been hit twice; the key for the jump glows.</summary>
    private void Fighting()
    {
        Walking();
        DVec3 At(double x, double y, double z) => g.View.Pos + new DVec3(x, y, -z).Rotate(g.View.Quat);
        Ring("a", At(-0.8, -0.2, 6), new MarkerGauge(0.62, true, 1, 3, 0.35));
        Ring("b", At(6, 0.4, 14), new MarkerGauge(0, false, 2, 3, 0.35));
        Ring("c", At(90, 0, 5), new MarkerGauge(0, false, 0, 3, 0.35));
        Ui.Prompt("machine", Loc.L("Springen!", "Jump!"), new PromptOpts("LEER") { Hot = true });
        Ui.Prompt("t", Loc.L("Messen: Mond", "Scan: Moon"), new PromptOpts("R", 0.6));

        void Ring(string id, DVec3 at, MarkerGauge gauge)
        {
            DVec3? pos = at;
            Ui.Marker(id, new MarkerDef(() => pos, Loc.L("Schürfer", "Prospector"), "gauge") { Gauge = () => gauge });
        }
    }

    /// <summary>Stands for the fight with the ice.</summary>
    private sealed class Sampler(DVec3 aim, DVec3 piece) : IIce, IIceDisplay
    {
        public string Name => "ice";
        public string State => "läuft";
        public bool Shield => false;
        public void Assist() { }
        public string? Label { get; } = Loc.L("Eisprobe 46 %", "Ice sample 46%");
        public string Note { get; } = Loc.L("Treffer, 6 % verloren", "Hit, 6% lost");
        public double Sample => 0.46;
        public (DVec3 Pos, double R, double Crack)? Grip => (piece, 9, 0.55);

        public double Ring(out DVec3 at)
        {
            at = aim;
            return 26;
        }
    }

    private void InTheIce(bool outside)
    {
        g.Get<Flight>("flight")!.Cam = outside ? "chase" : "cockpit";
        DVec3 At(double x, double y, double z) => g.View.Pos + new DVec3(x, y, -z).Rotate(g.View.Quat);
        g.Add(new Sampler(At(0, 0, 160), At(-9, 7, 150)));
        Ui.Objective(Loc.L("Sammle eine Probe im Eis", "Collect a sample in the ice"), Loc.L("R  auf das Eis halten   ·   T  Automatik zielt", "R  hold on the ice   ·   T  autopilot aims"));
        Ui.Subtitle("lot", Loc.L("Es werden weniger. Gleich sind wir durch.", "There are fewer of them now. We're nearly through."), 9);
    }
}
