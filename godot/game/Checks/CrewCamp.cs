using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World.Sites;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Conamara for a crew: as many capsules on the ice as are needed, each an obstacle with its anchors, a seat and a dome that closes
/// by itself. What the mission asks for (core/Story/Coop/M5.Capsule.cs) goes the same way here, through <see cref="SiteRef"/>.
/// </summary>
public sealed class CrewCamp : SitesCheck
{
    protected override async Task Run()
    {
        await Start("conamara");
        // Alone on the line: for the place it only counts that there is a crew.
        _ = CrewSystem.Install(g, new LoopHub().Net().Join("KRMRN").Value, new JoinOptions("KRMRN", "Johanna", Open: true));
        await Twice("conamara", ["landing", "capsule", "crack", "dicht_0", "capsule_1", "capsule_2", "capsule_3", "dicht_1", "dicht_2", "dicht_3"], Camp,
            away: site => site.Call("capsuleGone"), back: () => Expect(Shown() == 0, "the others are back after loading again"));
    }

    private Node3D Capsule(int i) => (Node3D)_host.FindChild("Capsule_" + i, true, false);

    private int Shown() => Enumerable.Range(1, 3).Count(i => Capsule(i).IsVisibleInTree());

    private float Dome(int i) => ((Node3D)Capsule(i).FindChild("Dome", true, false)).Rotation.X;

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++) await Frame(Dt);
    }

    private async Task Camp(ISite site)
    {
        Stand(site, "landing", default, "capsule_2");
        var story = new SiteRef(g, "conamara");
        story.Api("capsuleGone", false);
        story.Api("spare", 0);
        await Frames(3);
        Expect(Shown() == 0, "further capsules, though nobody needs them");
        var obstacles = Eva.Colliders.Count;
        story.Api("spare", 2);
        story.Api("openCapsule");
        await Frames(200);
        Expect(Shown() == 2 && Capsule(1).IsVisibleInTree() && Capsule(2).IsVisibleInTree(), $"{Shown()} further capsules instead of 2");
        Expect(Eva.Colliders.Count == obstacles + 2, "the further capsules are no obstacles");
        Expect(Math.Abs(Dome(1) - 1.25f) < 1e-4 && Math.Abs(Dome(2) - 1.25f) < 1e-4, "their domes are closed");
        AllocatesNothing("conamara with a crew");

        for (var i = 0; i < 4; i++)
        {
            var name = i == 0 ? "capsule" : "capsule_" + i;
            if (story.Api("seat", i) is not CapsuleSeat seat)
            {
                Fail("no seat in capsule " + i);
                continue;
            }
            Expect(seat.Pos.DistanceTo(site.Anchor(name)!.Value) < 3, $"seat {i} is not behind its anchor");
            Expect((seat.Look - seat.Pos).Dot(site.Anchor(name)!.Value - seat.Pos) > 0, $"seat {i} looks away from the way");
            if (i == 0) continue;
            var probe = new Node3D();
            _host.Place(probe, seat.Pos);
            Expect(Capsule(i).GlobalPosition.DistanceTo(probe.Position) < 0.01, $"capsule {i} is not drawn around its seat");
            probe.Free();
        }
        Expect(story.Api("seat", 4) is null, "there is a fifth capsule");
        Expect(story.At("capsule_3", 0, 0)()!.Value.DistanceTo(site.Anchor("capsule_3")!.Value) < 1e-6, "the mission does not find the anchor");

        story.Api("shut", 1);
        await Frames(120);
        Expect(Math.Abs(Dome(1)) < 1e-4 && Dome(2) > 1.2f, "the wrong dome closes");
        story.Api("capsuleGone", true);
        Expect(Shown() == 0 && Eva.Colliders.Count == obstacles - 1, "capsules stay behind on the ice");
        story.Api("capsuleGone", false);
        Expect(Shown() == 2, "the further capsules do not come back");
    }
}
