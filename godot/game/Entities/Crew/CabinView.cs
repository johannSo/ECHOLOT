using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Sites;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Crew;

/// <summary>The others in the cabin and their folding seats (src/crew/cabincrew.ts). Where they sit is decided by <see cref="CabinCrew"/>.</summary>
public sealed class CabinView(GameCore g, ShipView ship, CrewModels models, Badges badges)
{
    /// <summary>Corners of a box around the spare suit on the second seat, axes of the cabin: with a crew somebody sits there.</summary>
    private static readonly Aabb SpareSuit = new(0.55f, -0.81f, 0.62f, 0.38f, 0.28f, 0.35f);

    private sealed class Mate
    {
        public required CrewFigure Figure;
        public required FigurePose Pose;
        /// <summary>Stands at the eye point of the seat.</summary>
        public required Node3D Root;
        public (DVec3 Left, DVec3 Right) Levers;
        public int Seat = -1;
        public double Shown;
    }

    private readonly Mate?[] _mates = new Mate?[CrewTables.Max];
    private readonly Node3D[] _seats = new Node3D[CabinCrew.Seats.Count];
    private readonly Mesh _cloth = FoldingSeat.Cloth().ToGodot(), _steel = FoldingSeat.Steel().ToGodot();
    private bool _fitted;

    public void Update(ICrew crew, CabinCrew cabin, double dt)
    {
        if (!ship.Cockpit.Root.Visible || ship.Cockpit.Rig is not { } rig) return;
        if (!_fitted) Fit(rig);
        for (var i = 0; i < crew.Members.Count; i++)
        {
            var m = crew.Members[i];
            if (!m.Me && m.Slot >= 0 && m.Slot < _mates.Length) Show(m, cabin.Shown(m.Slot), rig, dt);
        }
        for (var slot = 0; slot < _mates.Length; slot++)
            if (_mates[slot] is { } o && cabin.Shown(slot).Show <= 0 && o.Root.Visible) o.Root.Visible = false;
        for (var i = 1; i < _seats.Length; i++)
        {
            var used = cabin.Used(i);
            if (_seats[i].Visible != used) _seats[i].Visible = used;
        }
    }

    private void Show(Member m, CabinMate mate, CockpitRig rig, double dt)
    {
        ref var o = ref _mates[m.Slot];
        if (mate.Show <= 0)
        {
            if (o is not null) o.Shown = 0;
            return;
        }
        if (o is not null && o.Figure.Who != mate.Who)
        {
            rig.RemovePerson(o.Figure.Materials);
            o.Root.QueueFree();
            o = null;
        }
        o ??= Make(mate, rig);
        if (o.Seat != mate.Seat)
        {
            o.Seat = mate.Seat;
            o.Root.Position = CabinCrew.Seats[mate.Seat].Eye.ToGodot();
            o.Pose.Reset();
        }
        o.Pose.Far = mate.Far;
        o.Pose.Sit(mate.Yaw, mate.Pitch, ship.Cockpit.Felt, dt, mate.Seat == 0 ? o.Levers : null);
        o.Pose.Late(dt, null, mate.Show);
        o.Shown = mate.Show;
        o.Figure.Show(o.Pose, mate.Show, rig.ScreenShare);
        badges.Show(mate.Who, m.Name, m.O2);
        if (!o.Root.Visible) o.Root.Visible = true;
    }

    private Mate Make(CabinMate mate, CockpitRig rig)
    {
        var pose = new FigurePose(g, models.Model);
        var eye = pose.SeatedEyes();
        var figure = new CrewFigure(models, models.Model, mate.Who, true, badges.Picture(mate.Who));
        figure.Root.Position = (-eye).ToGodot();
        figure.Root.Visible = true;
        var root = new Node3D { Name = "mate" };
        root.AddChild(figure.Root);
        ship.Cockpit.Root.AddChild(root);
        rig.AddPerson(figure.Materials);
        return new Mate { Figure = figure, Pose = pose, Root = root, Levers = (CabinCrew.Levers.Left + eye, CabinCrew.Levers.Right + eye) };
    }

    // ---------- The cabin for several ----------

    /// <summary>The spare suit leaves the second seat, and three folding seats are added.</summary>
    private void Fit(CockpitRig rig)
    {
        _fitted = true;
        ship.Cockpit.Clear(SpareSuit);
        ShaderMaterial cloth = Stuff(new Vector4(0.075f, 0.085f, 0.09f, 1), 0.92f, 0), steel = Stuff(new Vector4(0.34f, 0.34f, 0.33f, 1), 0.45f, 0.7f);
        rig.AddPerson([cloth, steel]);
        for (var i = 1; i < _seats.Length; i++)
        {
            _seats[i] = Seat(cloth, steel);
            _seats[i].Position = CabinCrew.Seats[i].Eye.ToGodot();
            _seats[i].Visible = false;
            ship.Cockpit.Root.AddChild(_seats[i]);
        }
    }

    private static ShaderMaterial Stuff(Vector4 colour, float roughness, float metal)
    {
        var made = new ShaderMaterial { Shader = ModelMaterials.Shader("crew_cabin_seat") };
        made.SetShaderParameter(ModelMaterials.Color, colour);
        made.SetShaderParameter(ModelMaterials.Roughness, roughness);
        made.SetShaderParameter(ModelMaterials.Metalness, metal);
        return made;
    }

    private Node3D Seat(ShaderMaterial cloth, ShaderMaterial steel)
    {
        var seat = new Node3D { Name = "seat" };
        foreach (var (mesh, material) in new[] { (_cloth, cloth), (_steel, steel) })
            seat.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return seat;
    }

    /// <summary>For drawing it behind the loading screen (see WarmUp).</summary>
    public Node3D Sample()
    {
        var stuff = Stuff(Vector4.One, 1, 0);
        return Seat(stuff, stuff);
    }
}
