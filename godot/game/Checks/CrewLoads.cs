using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;
using Echolot.Game.Entities;
using Echolot.Game.Entities.Crew;
using Echolot.Game.Entities.Gear;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The others are drawn where the core has them: on foot with marks, display, load and beam, and in the cabin on their seats. The own
/// suit carries the marks, too. Alone, nothing of it is loaded. Two games of one program, connected without a network.
/// </summary>
public sealed class CrewLoads : CrewCheck
{
    private sealed class Ball(double r) : ITerrain
    {
        public double HeightAt(in DVec3 dir) => 0;
        public double Altitude(in DVec3 pos) => pos.Length - r;
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized();
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }

    private RenderHost _host = null!;
    private Astronaut _astronaut = null!;
    private ShipView _ship = null!;
    private FriendsView _view = null!;
    private LightRingsView _rings = null!;
    /// <summary>Triangles of the canvas in the cabin while one is alone.</summary>
    private int _spare;

    protected override async Task Run()
    {
        g = Game(7, "own");
        _host = new RenderHost();
        Root.AddChild(_host);
        _host.Setup(g);
        TaskQueue.Current = g.Tasks;
        var pose = new AstronautPose(g);
        Systems(g, pose);
        _host.Add(_ship);
        _astronaut = new Astronaut(g, _host, pose);
        _host.Add(_astronaut);
        var things = new Things(g, _host, _astronaut, pose);
        _host.Add(things);
        _view = new FriendsView(g, _host, _astronaut, things, _ship);
        _host.Add(_view);
        _rings = new LightRingsView(g, _host);
        _host.Add(_rings);
        var stage = new FriendLampStage(g);
        _host.Post.AddStage(FriendLampStage.Order, stage);
        var ready = g.Init();
        await Until(() => ready.IsDone, "the picture does not load");
        var gear = things.Samples();
        await Until(() => gear.IsDone, "the things to carry do not load");
        g.SetMode("menu");
        await Frames(30);
        Expect(!_view.Loaded && !stage.Enabled, "alone the figures of the crew are loaded");
        Expect(Suit("suit_hard").ResourceName == "suit_hard" && Shader("suit_hard") == "suit", "alone the own suit has marks");

        _spare = Triangles();
        await Together();
        await OnFoot();
        await Rings(g.Get<Eva>("eva")!.Pos);
        await InTheCabin();

        Root.RemoveChild(_host);
        _host.Free();
        await NextFrame(3);
    }

    protected override void Body(GameCore g, AstronautPose pose)
    {
        g.Add(pose);
        _ship = g.Add(new ShipView(g, _host));
    }

    private async Task Together()
    {
        await Meet();
        await Until(() => _view.Loaded, "the figures do not load");
        await Until(() => Shader("suit_hard") == "crew_hard", "no marks on the own suit");
        await Frames(2);
        var (rings, wanted) = (Suit("suit_soft").GetShaderParameter("crRings").AsSingle(), (int)g.Crew!.My.Who + 1);
        Expect(rings == wanted, $"{g.Crew!.My.Who}'s band has {rings} rings");
        Expect(Custom(OwnMesh("suit_soft").Mesh), "the own suit does not know its rest pose");
    }

    private MeshInstance3D OwnMesh(string name) => (MeshInstance3D)_host.FindChild("Astronaut", true, false).FindChild(name, true, false);
    private ShaderMaterial Suit(string name) => (ShaderMaterial)OwnMesh(name).GetActiveMaterial(0);
    private string Shader(string name) => Suit(name).Shader.ResourcePath.GetFile().GetBaseName();
    private static bool Custom(Mesh mesh) => (mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Custom0].AsFloat32Array()?.Length ?? 0) > 0;

    // ---------- On foot ----------

    private async Task OnFoot()
    {
        var up = new DVec3(0.3, 0.6, 0.5).Normalized();
        var east = MathX.EastNorth(up).East;
        foreach (var (game, place) in new[] { (g, 0.0), (_friend, 5.0) })
        {
            In(game, () =>
            {
                game.SetRef("moon");
                (game.Terrain, game.SurfaceId, game.SurfaceReady) = (new Ball(game.World.Ref.R), "moon", true);
                var foot = (up * game.World.Ref.R).AddScaled(east, place).Normalized() * game.World.Ref.R;
                (game.Ship.Pos, game.Ship.Landed) = (foot.AddScaled(east, 40), true);
                var eva = game.Get<Eva>("eva")!;
                (eva.Pos, eva.Active) = (foot, true);
                game.SetMode("eva");
            });
        }
        await Frames(90);
        var member = g.Crew!.Members.First(m => !m.Me);
        Expect(member.Body is not null, "the friend has no body here");
        var root = _host.FindChild("friend_robin", true, false) as Node3D;
        if (root is null || g.Crew.Figures is not Figures figures || figures.All[(int)Who.Robin] is not { } friend)
        {
            Fail("the friend is not drawn");
            return;
        }
        Expect(friend.Visible && root.Visible, "the friend is not to be seen");
        Expect(Far(root, friend.Pose.Pos) < 1e-3, "the friend is not where the core has them");
        var hard = (MeshInstance3D)root.FindChild("suit_hard", true, false);
        Expect(Custom(hard.Mesh), "the suit does not know its rest pose");
        Expect(root.FindChild("shadow", true, false) is MeshInstance3D { Skin: not null }, "the friend casts no shadow");
        RestPose(root, friend.Pose);
        Expect(((ShaderMaterial)hard.MaterialOverride).GetShaderParameter("crRings").AsSingle() == 2, "Robin's band has not two rings");
        Expect((_host.FindChild("friend_kim", true, false)) is null, "somebody is drawn who is not there");
        Allocations("friend on foot", Draw);

        await Load("antenne", root, true);
        await Load(null, root, false);
    }

    /// <summary>A circle of light on the ground: as wide as the story wants it, brighter with somebody in it, gone with the choice.</summary>
    private async Task Rings(DVec3 at)
    {
        var ring = new LightRing(g, () => at, 3, new DVec3(1, 0.42, 0.1));
        await Frames(2);
        Expect(_host.FindChild("light_ring", true, false) is null, "a circle that has not been laid down is drawn");
        for (var i = 0; i < 60; i++)
        {
            ring.Update(Dt, 1);
            await Frames(1);
        }
        if (_host.FindChild("light_ring", true, false) is not MeshInstance3D node)
        {
            Fail("no circle of light");
            return;
        }
        Expect(node.Visible && Far(node, at) < 1e-3, "the circle is not where the story has laid it");
        var size = node.GetAabb().Size;
        Expect(size.Length() > 6.2f && size.Length() < 12, $"the circle is {size} large");
        var material = (ShaderMaterial)node.MaterialOverride;
        Expect(material.GetShaderParameter("uC").AsVector3().IsEqualApprox(new Vector3(1, 0.42f, 0.1f)), "the circle has another colour");
        Expect(material.GetShaderParameter("uL").AsSingle() > 0 && material.GetShaderParameter("uW").AsSingle() > 0.4f, "the circle does not shine");
        Allocations("circle of light", () =>
        {
            ring.Update(Dt, 2);
            ((IRenderPart)_rings).FrameDone(Dt);
        });
        for (var i = 0; i < 120; i++) ring.Update(Dt, 0, false);
        await Frames(1);
        Expect(!node.Visible, "the circle does not fade");
        ring.Dispose();
        await Frames(1);
        Expect(!GodotObject.IsInstanceValid(node), "the circle stays behind");
    }

    /// <summary>The friend takes something into the left hand, or puts it down.</summary>
    private async Task Load(string? kind, Node3D root, bool there)
    {
        var carry = _friend.Get<StorySystem>("story")!.Carry;
        if (kind is null) carry.Drop();
        else carry.Take(kind);
        await Frames(20);
        var held = root.FindChild("Held_antenne*", true, false) is not null;
        Expect(held == there, there ? "no antenna in the hand" : "the antenna stays in the hand");
    }

    /// <summary>Carried back by the head, the face lies in the rest pose again: only so the light in the visor falls on it.</summary>
    private void RestPose(Node3D root, FigurePose pose)
    {
        var rig = (Skeleton3D)root.FindChild("Skeleton3D", true, false);
        var head = rig.FindBone("head");
        Expect(rig.GetBoneGlobalRest(head).Origin.Y is > 1.4f and < 1.8f, $"head at {rig.GetBoneGlobalRest(head).Origin}");
        var bones = rig.GetBoneCount();
        foreach (var name in new[] { "suit_soft", "suit_hard", "shadow" })
        {
            var skin = ((MeshInstance3D)root.FindChild(name, true, false)).Skin;
            for (var i = 0; i < skin.GetBindCount(); i++)
            {
                var known = skin.GetBindName(i).IsEmpty ? skin.GetBindBone(i) is var b && b >= 0 && b < bones : rig.FindBone(skin.GetBindName(i)) >= 0;
                if (!known) Fail($"{name}: joint {skin.GetBindName(i)} is unknown");
            }
        }
        Expect(pose.Model.Names.Contains("head"), "no head");
    }

    private double Far(Node3D node, in DVec3 place)
    {
        var probe = new Node3D();
        _host.Place(probe, place);
        var far = node.Position.DistanceTo(probe.Position);
        probe.Free();
        return far;
    }

    private void Draw() => ((IRenderPart)_view).FrameDone(Dt);

    // ---------- Cabin ----------

    private async Task InTheCabin()
    {
        foreach (var game in (GameCore[])[g, _friend])
        {
            In(game, () =>
            {
                game.Get<Eva>("eva")!.Active = false;
                game.Get<Flight>("flight")!.Cam = "cockpit";
                game.SetMode("flight");
            });
        }
        await Frames(120);
        Expect(_ship.Cockpit.Root.Visible, "we do not sit in the cabin");
        var mate = _ship.Cockpit.Root.FindChild("mate_robin", true, false) as Node3D;
        if (mate is null)
        {
            Fail("nobody sits beside us");
            return;
        }
        var shown = ((CabinCrew)g.Crew!.Cabin).Shown(g.Crew.Members.First(m => !m.Me).Slot);
        Expect(mate.IsVisibleInTree() && shown.Show > 0.99, "the friend in the cabin is not to be seen");
        Expect(((Node3D)mate.GetParent()).Position.DistanceTo(CabinCrew.Seats[shown.Seat].Eye.ToGodot()) < 1e-4, "the friend sits somewhere else");
        var eyes = (Skeleton3D)mate.FindChild("Skeleton3D", true, false);
        Expect(eyes.FindBone("head") >= 0, "no head");
        Expect(Triangles() < _spare, "the spare suit still lies on the second seat");
        GD.Print($"info canvas of the cabin: {_spare} triangles alone, {Triangles()} with a crew");
        Expect(_ship.Cockpit.Root.GetChildren().Count(n => n is Node3D { Visible: true } && n.Name.ToString().StartsWith("seat")) == (shown.Seat > 0 ? 1 : 0), "wrong number of folding seats");
        Allocations("friend in the cabin", Draw);
    }

    private int Triangles() => ((MeshInstance3D)_ship.Cockpit.Root.FindChild("cabin_canvas", true, false)).Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Index].AsInt32Array().Length / 3;
}
