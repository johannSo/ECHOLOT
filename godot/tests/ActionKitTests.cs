using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests;

/// <summary>Port of tests/action_kit_check.ts: the bench itself, with what machines and storm build on.</summary>
public class ActionKitTests
{
    [Fact(DisplayName = "Strahl auf Gegner")]
    public void BeamReachesOpponent()
    {
        var b = OnFoot("candor");
        double n = 0;
        var p = Off(b, 12, 6, 1.5);
        b.Scan.Add(new ScanPoint { Id = "x", Pos = () => p, Radius = 0.4, Range = () => 8, Label = () => "Trichter", Log = "", Beam = dt => n += dt, Fill = () => n });
        b.Tick(1, () =>
        {
            LookAt(b, p);
            b.G.Input.Virtual["scan"] = 1;
            return false;
        });
        Assert.True(n > 0.8, $"The beam did not arrive: {n}");
    }

    [Fact(DisplayName = "Rückstoß")]
    public void Knock()
    {
        var b = OnFoot("candor");
        var eva = b.Eva;
        var start = eva.Pos;
        eva.Knock((start.Normalized() * 1.2).AddScaled(eva.Fwd, -3));
        double height = 0;
        b.Tick(1.5, () =>
        {
            height = Math.Max(height, eva.FootH);
            return false;
        });
        Assert.InRange(eva.Pos.DistanceTo(start), 1.2, 4);
        Assert.True(height > 0.1, $"height {height}");
    }
}
