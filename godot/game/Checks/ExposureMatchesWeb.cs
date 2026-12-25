using Godot;

namespace Echolot.Game.Checks;

/// <summary>The exposure our meter finds in the views from orbit, against the one the browser version found there: within 3 %.</summary>
public sealed class ExposureMatchesWeb : Check
{
    protected override async Task Run()
    {
        // Views whose picture is complete by now. Gas giants, plumes and terrain relief from orbit follow in phase D.
        string[] views = ["orbit_earth_day", "orbit_earth_limb", "titan_orbit"];
        var shot = new Shot(Root, []);
        await shot.Open();
        foreach (var name in views)
        {
            var (ours, web) = await shot.Measure(name);
            GD.Print($"  {name}: {ours:0.0000}, web {web:0.0000}, {100 * (ours / web - 1):+0.00;-0.00} %");
            Expect(Math.Abs(ours / web - 1) <= 0.03, $"{name}: exposure {ours} instead of {web}");
        }
        shot.Close();
    }
}
