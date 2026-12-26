using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Crew;

/// <summary>
/// Draws the crew: the others on foot (src/crew/figures.ts) with display, load and beam, those who sit in the cabin with their folding
/// seats (src/crew/cabincrew.ts), and the marks on the own suit. Without a crew it loads nothing and does nothing.
/// </summary>
public sealed class FriendsView(GameCore game, RenderHost host, Astronaut astronaut, Things things, ShipView ship) : IRenderPart, IDisposable
{
    private sealed class Shown(CrewFigure figure)
    {
        public readonly CrewFigure Figure = figure;
        public int Carry;
        public SparksMesh? Ray;
    }

    private readonly GameCore g = game;
    private readonly Shown?[] _friends = new Shown?[CrewTables.Max];
    private CrewModels? _models;
    private Badges? _badges;
    private CabinView? _cabin;
    private bool _loading;

    /// <summary>For checks: the figures are loaded.</summary>
    internal bool Loaded => _models is not null;

    void IRenderPart.FrameDone(double real)
    {
        if (g.Crew is not { } crew) return;
        astronaut.Wear(crew.My.Who, g.Pipeline.RefLum * 0.75);
        if (_models is null)
        {
            Load(crew);
            return;
        }
        _badges!.Collect();
        if (crew.Figures is Figures figures)
            for (var i = 0; i < figures.All.Count; i++) if (figures.All[i] is { } friend) Show(friend);
        if (crew.Cabin is CabinCrew cabin) _cabin!.Update(crew, cabin, g.Paused ? 0 : real);
    }

    private async void Load(ICrew crew)
    {
        if (_loading) return;
        _loading = true;
        try
        {
            var models = await CrewModels.Load();
            _badges = new Badges(host);
            _cabin = new CabinView(g, ship, models, _badges);
            // Compiled in the lobby, and not when the first of them comes into sight.
            await WarmUp.Draw(host, Sample(models, false), Sample(models, true), _cabin.Sample());
            _models = models;
            (crew.Figures as Figures)?.Load(models.Model, models.Scanner is not null);
        }
        catch (Exception e)
        {
            g.Warn("figures of the crew", e);
        }
    }

    private Node3D Sample(CrewModels models, bool cabin) => new CrewFigure(models, models.Model, Who.Robin, cabin, _badges!.Picture(Who.Robin)).Root;

    // ---------- On foot ----------

    private void Show(Friend friend)
    {
        ref var shown = ref _friends[(int)friend.Who];
        if (friend.Visible && shown is null)
        {
            shown = new Shown(new CrewFigure(_models!, friend.Pose.Model, friend.Who, false, _badges!.Picture(friend.Who)));
            host.AddChild(shown.Figure.Root);
        }
        if (shown is null) return;
        Beam(friend, shown);
        var root = shown.Figure.Root;
        if (root.Visible != friend.Visible) root.Visible = friend.Visible;
        if (!friend.Visible) return;
        var pose = friend.Pose;
        host.Place(root, pose.Pos, pose.Quat);
        shown.Figure.Show(pose, friend.Seen);
        if (pose.DisplayVisible) _badges!.Show(friend.Who, friend.Name, friend.O2);
        Load(friend, shown);
        shown.Figure.PlaceCargo(pose);
    }

    /// <summary>What hangs in the left hand.</summary>
    private void Load(Friend friend, Shown shown)
    {
        if (friend.Carry == shown.Carry) return;
        Node3D? thing = null;
        if (friend.Carry > 0 && friend.Carry < CrewTables.Carry.Count && CrewTables.Carry[friend.Carry] is { } kind)
        {
            thing = things.InHand(kind, out var folding);
            if (thing is null) return;   // not loaded yet: once more in the next frame
            folding?.SetShaderParameter(Things.Fold, 1f);
        }
        shown.Carry = friend.Carry;
        shown.Figure.Cargo = thing;
    }

    private void Beam(Friend friend, Shown shown)
    {
        if (friend.Ray is not { } ray) return;
        if (shown.Ray is null)
        {
            shown.Ray = new SparksMesh();
            host.AddChild(shown.Ray.Node);
        }
        if (shown.Ray.Show(ray.Visible && friend.Seen > 0 && g.Mode != "dive")) shown.Ray.Write(ray);
    }

    public void Dispose()
    {
        foreach (var shown in _friends) shown?.Ray?.Dispose();
        _models?.Free();
    }
}
