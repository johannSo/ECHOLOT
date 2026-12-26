using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// The pictures of haze and clouds for materials that include behind_air.gdshaderinc: things that are drawn after both, but
/// stand behind them (rings, aurora, airglow). One for all of them. Has to be added to the host before those who use it, so
/// that it goes last.
/// </summary>
public sealed class AirVeil(RenderHost host) : IRenderPart, IDisposable
{
    /// <summary>shown: what the texture has. Its own property still returns the old one after it was set to nothing.</summary>
    private sealed class Picture
    {
        public readonly Texture2Drd Texture = new();
        private Rid _shown;

        public void Show(Rid wanted)
        {
            if (wanted == _shown) return;
            Texture.TextureRdRid = _shown = wanted;
        }
    }

    private readonly Picture _transmission = new(), _light = new(), _clouds = new(), _distance = new();

    public void Attach(ShaderMaterial material)
    {
        material.SetShaderParameter("uAirT", _transmission.Texture);
        material.SetShaderParameter("uAirL", _light.Texture);
        material.SetShaderParameter("uCloudL", _clouds.Texture);
        material.SetShaderParameter("uCloudD", _distance.Texture);
    }

    /// <summary>
    /// In every frame, also while nothing uses it: the stage of the air frees a replaced picture after a few frames. Never
    /// without a picture, because the engine then drops the texture the material knows, and never asks for it again.
    /// </summary>
    public void FrameDone(double real)
    {
        var post = host.Post;
        _transmission.Show(post.AirTransmission.IsValid ? post.AirTransmission : Gpu.White);
        _light.Show(post.AirLight.IsValid ? post.AirLight : Gpu.Black);
        _clouds.Show(post.CloudVeil.IsValid ? post.CloudVeil : Gpu.Black);
        _distance.Show(post.CloudDistance.IsValid ? post.CloudDistance : Gpu.White);
    }

    /// <summary>The pictures are about to be freed. Whoever shows them is hidden by now.</summary>
    public void Dispose()
    {
        _transmission.Show(default);
        _light.Show(default);
        _clouds.Show(default);
        _distance.Show(default);
    }
}
