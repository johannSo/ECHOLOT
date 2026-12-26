using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The four places in the ice load, are taken down and load again (<see cref="SitesCheck"/>), with the hooks of the story:
/// the capsule goes and comes back with its obstacle, the fans are only drawn from inside of the crevice, the knocker beats
/// and is packed away, near rosettes of the choir turn into threads. A frame there allocates nothing.
/// </summary>
public sealed class IceSitesLoad : SitesCheck
{
    protected override async Task Run()
    {
        await Start("conamara");
        await Twice("conamara", ["landing", "capsule", "crack", "dicht_0"], Camp, away: site => site.Call("capsuleGone"), back: () =>
        {
            Expect(!Part("Dome").IsVisibleInTree() && Part("Rope").Visible, "the capsule is back after loading again");
            Expect(Eva.Colliders.Count == _obstacles - 1, "the capsule that has gone is an obstacle after loading again");
        });
        await Twice("damascus", ["landing", "crack", "fans"], Crevice);
        await Twice("verona", ["landing", "edge"], Cliff);
        await Twice("triton_feld", ["landing", "klareis", "klopfer", "geyser"], Lake, reach: 600,   // the geyser is half a kilometre away
            back: () => Expect(!Part("knocker").IsVisibleInTree(), "the knocker that was packed away is there after loading again"));
    }

    /// <summary>At the camp while the capsule hangs there.</summary>
    private int _obstacles;

    private Node3D Part(string name) => (Node3D)_host.FindChild(name, true, false);

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++) await Frame(Dt);
    }

    private async Task Camp(ISite site)
    {
        Stand(site, "landing", default, "capsule");
        site.Call("capsuleGone", false);
        await Frames(10);
        Expect(Part("Dome").Rotation.X == 0, "the dome is open before anybody opened it");
        _obstacles = Eva.Colliders.Count;
        site.Call("openCapsule");
        await Frames(200);
        Expect(Math.Abs(Part("Dome").Rotation.X - 1.25f) < 1e-4, $"the dome stands at {Part("Dome").Rotation.X}");
        AllocatesNothing("conamara");
        site.Call("capsuleGone");
        Expect(!Part("Dome").IsVisibleInTree() && Part("Rope").Visible, "the capsule is still there");
        Expect(Eva.Colliders.Count == _obstacles - 1, "the capsule that has gone is still an obstacle");
        site.Call("capsuleGone", false);
        Expect(Part("Dome").IsVisibleInTree() && !Part("Rope").Visible, "the capsule does not come back");
        Expect(Eva.Colliders.Count == _obstacles, "the capsule that came back is no obstacle");
    }

    private async Task Crevice(ISite site)
    {
        Stand(site, "landing", new DVec3(0, 0, 60), "crack");
        await Frames(5);
        Expect(!Shown("EncFan"), "the fans are drawn from outside");
        Stand(site, "fans", default, "fans");
        g.View.Quat = site.Quat;
        site.Call("pulse", 2);
        await Frames(60);
        Expect(Shown("EncFan"), "no fans");
        Expect(site.Call("fan", 0) is DVec3 at && at.DistanceTo(site.Anchor("fans")!.Value) < 20, "fan(0) is not at the pulpit");
        Expect(site.Call("fan", 99) is null, "there is a fan 99");
        AllocatesNothing("damascus");
        site.Call("pulse", 0);
    }

    private async Task Cliff(ISite site)
    {
        Stand(site, "landing", default, "edge");
        await Frames(30);
        Expect(Shown("Grains") && Shown("Veils"), "no ice dust");
        AllocatesNothing("verona");
    }

    private async Task Lake(ISite site)
    {
        var blows = 0;
        using var heard = new Heard(g, () => blows++);
        Stand(site, "klopfer", new DVec3(4, -1, 4), "klopfer");
        site.Call("mood", "answer");
        site.Call("wave");
        site.Call("knocker");
        await Frames(300);
        Expect(Part("knocker").IsVisibleInTree(), "no knocker");
        Expect(blows is 2 or 3, $"{blows} blows in 5 s");
        Expect(Shown("Far"), "no choir");
        Expect(Shown("Near0") || Shown("Near1") || Shown("Near2") || Shown("Near3"), "no threads up close");
        AllocatesNothing("triton_feld");
        site.Call("packKnocker");
        await Frames(80);
        Expect(!Part("knocker").IsVisibleInTree(), "the knocker is not packed away");
        site.Call("mood", "calm");
    }

    /// <summary>Counts the blows of the knocker.</summary>
    private sealed class Heard : IDisposable
    {
        private readonly Action _stop;

        public Heard(GameCore game, Action blow) => _stop = game.Events.On("knock", _ => blow());

        public void Dispose() => _stop();
    }
}
