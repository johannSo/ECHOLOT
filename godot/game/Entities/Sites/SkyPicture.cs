using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// The sky of a place as a small picture for reflections (class SkyMap in src/entities/sites/common.ts, shaders/sky_map.gdshaderinc).
/// The browser version lets the graphics card draw it; here <see cref="SkyMap"/> calculates it on a thread.
/// </summary>
public sealed class SkyPicture : IDisposable
{
    /// <summary>Calculated again when the sun has moved this far, as the cosine.</summary>
    private const double Same = 0.99998;

    private readonly SkyMap _map;
    private readonly DVec3 _origin;
    private readonly DQuat _place;
    private readonly ImageTexture _texture;
    private float[] _values;
    private DVec3 _sun;
    private bool _busy, _gone;

    /// <summary>Works on every thread.</summary>
    /// <param name="sun">Direction to the sun.</param>
    /// <param name="light">Sunlight above the air.</param>
    public SkyPicture(SkyMap map, in DVec3 origin, in DQuat place, in DVec3 sun, in DVec3 light)
    {
        (_map, _origin, _place, _sun) = (map, origin, place, sun);
        _values = map.Make(origin, place, sun, light);
        using var image = Draw(_values);
        _texture = ImageTexture.CreateFromImage(image);
    }

    private static Image Draw(float[] values)
    {
        var image = Image.CreateFromData(SkyMap.Width, SkyMap.Height, false, Image.Format.Rgbaf, MemoryMarshal.AsBytes(values.AsSpan()).ToArray());
        image.Convert(Image.Format.Rgbah);
        return image;
    }

    public void Apply(ShaderMaterial material)
    {
        material.SetShaderParameter("uSkyM", _texture);
        material.SetShaderParameter("uSkX", DVec3.UnitX.Rotate(_place).ToGodot());
        material.SetShaderParameter("uSkY", DVec3.UnitY.Rotate(_place).ToGodot());
        material.SetShaderParameter("uSkZ", DVec3.UnitZ.Rotate(_place).ToGodot());
    }

    /// <summary>Luminance in a direction: azimuth from north to the east, and height, in rad.</summary>
    public DVec3 At(double azimuth, double elevation) => SkyMap.At(_values, azimuth, elevation);

    /// <summary>Once per frame.</summary>
    public void Update(in DVec3 sun, in DVec3 light)
    {
        if (!_busy && sun.Dot(_sun) <= Same) Renew(sun, light);
    }

    private async void Renew(DVec3 sun, DVec3 light)
    {
        _busy = true;
        try
        {
            var (values, image) = await Assets.Run(() =>
            {
                var made = _map.Make(_origin, _place, sun, light);
                return (made, Draw(made));
            });
            using (image)
            {
                if (_gone) return;
                (_values, _sun) = (values, sun);
                _texture.Update(image);
            }
        }
        catch (StageCancelled)
        {
            // The session ends.
        }
        finally
        {
            _busy = false;
        }
    }

    public void Dispose()
    {
        _gone = true;
        _texture.Dispose();
    }
}
