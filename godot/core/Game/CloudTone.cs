using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Brightness near worlds of clouds, the first lines of late() in src/render/clouds.ts: the meter aims at a middle grey, but
/// clouds should look almost white. Holds outside the clouds. Phase D: the system of the clouds itself takes over and adds
/// what changes inside them.
/// </summary>
public sealed class CloudTone(GameCore g) : IGameSystem
{
    private bool _biased;

    public string Name => "cloudTone";

    public void Late(double dt)
    {
        var body = g.World.Ref;
        var state = g.Pipeline;
        var far = g.World.Camera.Length - body.R;
        var approach = 1 - Math.Exp(-dt * 2);
        var clouds = body.Kind == "gas" || body.Id is "venus" or "earth";
        if (clouds && far < body.R * 12 && g.Mode != "menu")
        {
            _biased = true;
            var extra = body.Id switch
            {
                "earth" => 0.35 * MathX.Smoothstep(6e4, 2.5e5, far),
                "venus" => 0.75,
                _ => 1,
            };
            state.ExposureBias += (1 + extra - state.ExposureBias) * approach;
        }
        else if (_biased)
        {
            state.ExposureBias += (1 - state.ExposureBias) * approach;
            if (Math.Abs(state.ExposureBias - 1) >= 0.01) return;
            state.ExposureBias = 1;
            _biased = false;
        }
    }
}
