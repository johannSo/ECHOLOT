using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Port of the api and of late() in src/entities/sites/damascus.ts: light in the crevice, and the beat of the colony.</summary>
public sealed class DamascusLife(GameCore g)
{
    /// <summary>Middle of the colony below the edge, in m.</summary>
    private const double Depth = 10.2;

    private double _voices, _boost;

    public CreatureContext Context { get; } = new();
    /// <summary>uLum: light that seeps in from above. The eye gets used to the dark in the ice only on the way down.</summary>
    public double Light { get; private set; }
    /// <summary>uPu: reflection of the colony on walls and vapour.</summary>
    public double Glow { get; private set; }
    /// <summary>How clearly the colony beats for the story, 0…1.</summary>
    public double Boost => _boost;
    /// <summary>From outside the fans cannot be seen.</summary>
    public bool FansVisible { get; private set; }

    /// <summary>The colony clearly beats with so many voices; 0 = rest.</summary>
    public void Pulse(double voices) => _voices = voices;

    public void Late(double dt, DamascusPlan plan, EncFan fans)
    {
        var eye = plan.ToLocal(g.View.Pos);
        // White balance of the polar night: to the yellowish light of Saturn comes the blue-white of the sunlit fountain,
        // or clean snow would look like concrete.
        var sky = g.Light.AmbientSky;
        double k = MathX.Clamp((38000 - eye.Length) / 20000, 0, 1), mean = sky.X * 0.3 + sky.Y * 0.55 + sky.Z * 0.15;
        g.Light.AmbientSky = new DVec3(sky.X + (mean * 0.84 - sky.X) * k, sky.Y + (mean * 1.05 - sky.Y) * k, sky.Z + (mean * 1.17 - sky.Z) * k);

        var reference = g.Pipeline.RefLum;
        var down = MathX.Clamp((plan.Colony.Y + Depth - eye.Y) / 5, 0, 1);
        Light = reference * (0.22 + 0.44 * down);
        _boost = MathX.Damp(_boost, _voices > 0 ? 1 : 0, 1.2, dt);
        var pulse = Rhythm.Pulse(g.Time, (int)Math.Max(1, _voices));
        Glow = 0.10 + pulse * (0.35 + 1.15 * _boost);
        FansVisible = eye.DistanceToSq(plan.Colony) < 2500;
        fans.Intensity = reference * (1.6 + 2.2 * _boost);
        var player = g.Mode == "eva" && g.Get<Eva>("eva") is { Active: true } eva ? eva.Pos : g.View.Pos;
        Context.Fill(g, plan.Origin - g.World.Camera, plan.Quat, EncFan.Voices, player - g.World.Camera);
        fans.Update(dt, Context);
    }
}
