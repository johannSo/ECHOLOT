using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Port of update() and late() in src/entities/sites/candor.ts: how the veil answers, and how dark it is where the player stands.</summary>
public sealed class CandorLife(GameCore g)
{
    /// <summary>Further away the shadow maps no longer reach, and the veil would lie in the sun.</summary>
    private const double Seen = 45;

    /// <summary>Seconds during which the veil still answers, even if the lamp does not hit it.</summary>
    private double _boost;

    public CreatureContext Context { get; } = new();
    /// <summary>Share of the sky at the player, 0…1.</summary>
    public double Indoor { get; private set; } = 1;
    public bool FilmVisible { get; private set; }

    /// <summary>The veil clearly draws back.</summary>
    public void React() => _boost = 9;

    public void Update(double dt) => _boost = Math.Max(0, _boost - dt);

    public void Late(double dt, CandorPlan plan, MarsMat film)
    {
        var walks = g.Mode == "eva";
        var player = walks && g.Get<Eva>("eva") is { Active: true } eva ? eva.Pos : g.View.Pos;
        var here = plan.ToLocal(player);
        if (walks) here.Y += 1.3;
        Indoor = Math.Max(0.02, plan.Volume.Open(here));
        var middle = plan.Film.Middle;
        FilmVisible = here.DistanceToSq(middle) < Seen * Seen;
        if (!FilmVisible) return;

        var c = Context;
        c.Fill(g, plan.Origin - g.World.Camera, plan.Quat, 1, player - g.World.Camera);
        if (_boost > 0)
        {
            // A light that is only imagined sweeps over the whole veil.
            var outwards = plan.Film.Out;
            var s = Math.Sin(_boost * 1.4) * 0.95;
            c.LampOn = true;
            c.LampPos = middle.AddScaled(outwards, 2.35) + new DVec3(outwards.Z * s, 0, -outwards.X * s);
            c.LampDir = -outwards;
        }
        film.Update(_boost > 0 ? dt * 6 : dt, c);
    }

    /// <summary>The place was taken down.</summary>
    public void Clear()
    {
        Indoor = 1;
        FilmVisible = false;
    }
}
