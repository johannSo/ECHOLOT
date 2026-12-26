using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities;
using Echolot.Game.Entities.Crew;
using Echolot.Game.Entities.Lake;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// A friend below the ice of Europa: the capsule is drawn where the core has it, with a position light in the colour of the
/// suit and headlights, was prepared behind the black picture and allocates nothing per frame. Alone, no such capsule exists.
/// </summary>
public sealed class CrewDives : CrewCheck
{
    private RenderHost _host = null!;
    private Dive _dive = null!, _other = null!;

    protected override async Task Run()
    {
        g = Game(7, "own");
        g.Settings.Quality = "niedrig";
        _host = new RenderHost();
        Root.AddChild(_host);
        _host.Setup(g);
        TaskQueue.Current = g.Tasks;
        Systems(g, new AstronautPose(g));
        var ready = g.Init();
        await Until(() => ready.IsDone, "the game does not start");

        await Alone();
        await Meet();
        await Together();

        Root.RemoveChild(_host);
        _host.Free();
        await NextFrame(3);
    }

    protected override void Systems(GameCore g, AstronautPose? pose)
    {
        base.Systems(g, pose);
        if (pose is null) _other = g.Add(new Dive(g, GameSession.LoadIce));
        else _dive = GameSession.AddDive(g, _host);
    }

    private static void OnTheIce(GameCore game)
    {
        game.SetRef("europa");
        game.Ship.Landed = true;
        game.SetMode("eva");
        game.View.Pos = new DVec3(0, game.World.Ref.R + 2, 0);
    }

    /// <summary>Below the ice, where nothing is told yet.</summary>
    private async Task Down(GameCore game, Dive dive)
    {
        GameTask? begin = null;
        In(game, () =>
        {
            OnTheIce(game);
            begin = dive.Begin();
        });
        await Until(() => dive.Phase == DivePhase.Water, "not in the water", 6000);
        Expect(!begin!.IsFailed, "the way down failed");
    }

    /// <summary>Back on the ice at once, and away from Europa.</summary>
    private async Task Leave()
    {
        In(g, () =>
        {
            g.SetMode("eva");
            g.SetRef("ganymede");
        });
        await Frames(20);
        In(g, () => g.SetMode("menu"));
    }

    private Node3D? Boat(int slot) => _host.FindChild("capsule_of_" + slot, true, false) as Node3D;

    private async Task Alone()
    {
        await Down(g, _dive);
        Expect(_host.FindChildren("capsule_of_*", nameof(Node3D), true, false).Count == 0, "alone there are capsules of others");
        Expect(_host.Post.Only is not null && !_host.Post.AndThen!.Enabled, "alone the light of the others is calculated");
        await Leave();
        Expect(!_dive.Ready, "the lake is still loaded");
    }

    private async Task Together()
    {
        var slot = _friend.Crew!.Me;
        await Down(_friend, _other);
        var way = Down(g, _dive);
        // Behind the black picture everything is drawn once, also what nobody has met yet.
        var warmed = false;
        while (!way.IsCompleted)
        {
            await NextFrame();
            warmed |= _dive.Phase != DivePhase.Water && Boat(slot) is { } early && early.IsVisibleInTree();
        }
        await way;
        Expect(warmed, "the capsule of the friend was not drawn while the picture was black");
        Expect(_host.FindChildren("capsule_of_*", nameof(Node3D), true, false).Count == CrewTables.Max - 1, "not a capsule for every other seat");

        // Beside the way, 14 m ahead, looking to one side.
        var at = DiveLayout.Stage + new DVec3(5, DiveLayout.RY, -14);
        for (var i = 0; i < 150; i++)
        {
            _dive.Put(DiveLayout.Stage + new DVec3(0, DiveLayout.RY, 0), 0);
            _other.Put(at, -Math.PI / 2);
            await Frames(1);
        }
        var capsules = (Capsules)g.Crew!.Capsules;
        if (capsules.Shown(slot) is not { On: true } view || Boat(slot) is not { } boat)
        {
            Fail("the friend is not to be seen below the ice");
            return;
        }
        Expect(boat.IsVisibleInTree(), "the capsule of the friend is not drawn");
        Expect(view.P.DistanceTo(at - new DVec3(0, DiveLayout.RY, 0)) < 1.5, $"the friend is at {view.P}");
        var probe = new Node3D();
        _host.Place(probe, view.P + new DVec3(0, DiveLayout.RY, 0));
        Expect(boat.Position.DistanceTo(probe.Position) < 1e-3, "the capsule is not where the core has it");
        probe.Free();
        var ahead = -boat.Basis.Z;
        Expect(ahead.AngleTo(new DVec3(0, 0, -1).Rotate(_other.Quat).ToGodot()) < 0.05f, $"the capsule looks to {ahead}");
        for (var other = 0; other < CrewTables.Max; other++)
            if (other != slot && Boat(other) is { } none) Expect(!none.Visible, $"a capsule of seat {other}, which is empty");

        var mark = Shown(boat, "position_light");
        var colour = CrewModels.Linear(g.Crew.Members.First(m => m.Slot == slot).Color);
        Expect(mark.Length() > 0 && mark.Normalized().DistanceTo(colour.Normalized()) < 1e-3, $"the position light is {mark}, the suit {colour}");
        Expect(Shown(boat, "lamp_lenses").Z > 1, "the lenses are dark");
        Expect(boat.FindChildren("shadow", nameof(MeshInstance3D), true, false).Count == 2, "hull and position light do not cast shadows");
        Expect(capsules.Lamps.On && capsules.Lamps.Cones[0].Light > 100, "the headlights do not shine");
        Expect(_host.Post.AndThen is FriendLampStage { Enabled: true }, "the light of the headlights is not calculated");
        var scene = (IRenderPart)_dive.Scene!;
        Allocations("friend below the ice", () => scene.FrameDone(0));

        In(_friend, () => _friend.SetMode("eva"));
        await Frames(120);
        Expect(!boat.Visible && !capsules.Lamps.On, "the friend has gone up and is still drawn");
        await Leave();
        Expect(_host.FindChildren("capsule_of_*", nameof(Node3D), true, false).Count == 0, "capsules of the others are left");
    }

    /// <summary>What the material of a part shines with.</summary>
    private static Vector3 Shown(Node3D boat, string part) =>
        ((ShaderMaterial)((MeshInstance3D)boat.FindChild(part, true, false)).MaterialOverride).GetShaderParameter(ModelMaterials.Emissive).AsVector3();
}
