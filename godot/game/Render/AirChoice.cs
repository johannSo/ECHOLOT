using Echolot.Core.Game;
using Echolot.Core.World;

namespace Echolot.Game.Render;

/// <summary>
/// Last part of Game.surfaceLogic in src/core/game.ts: sets GameCore.Atmos to the nearest body with air, up to 60 of its
/// radii away. It counts from the next frame on, as there.
/// </summary>
public sealed class AirChoice(GameCore g) : IRenderPart
{
    private static readonly BodyDef[] WithAir = [.. Bodies.All.Where(b => b.Atmo is not null)];
    private readonly Dictionary<string, Atmosphere> _known = [];
    private bool _settled;

    public void FrameDone(double real)
    {
        var before = g.Atmos;
        BodyDef? best = null;
        if (g.Mode != "dive")
        {
            var nearest = 60.0;
            foreach (var body in WithAir)
            {
                var distance = (g.World.BodyPos(body.Id) - g.World.Camera).Length / body.R;
                if (distance >= nearest) continue;
                nearest = distance;
                best = body;
            }
        }
        if (best is null) g.Atmos = null;
        else if (g.Atmos?.Body.Id != best.Id)
        {
            if (!_known.TryGetValue(best.Id, out var air)) _known[best.Id] = air = new Atmosphere(best);
            g.Atmos = air;
        }
        _settled = g.Atmos == before;
    }

    public bool Ready => _settled;
}
