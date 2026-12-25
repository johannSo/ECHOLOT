using Godot;

namespace Echolot.Game.Spikes;

/// <summary>
/// Perspective without a far plane. Camera3D cannot do it: from far/near ≈ 2^24 on (far > 840 km for near = 5 cm) its
/// far plane rounds to the zero plane, and the renderer then culls every object.
/// </summary>
public static class FarCamera
{
    /// <summary>
    /// Tilts the far plane by nothing measurable, but keeps its normal from being zero: it becomes a side plane 1e17 m away.
    /// Must be ≥ 1e-18, because the engine squares it in single precision.
    /// </summary>
    private const float Tilt = 1e-18f;

    /// <summary>Call after every change of field of view or window size. Afterwards leave Fov, Near and Far of the node alone.</summary>
    public static Projection Apply(Camera3D cam, float fovDeg, float near, Vector2 viewport)
    {
        float f = 1 / MathF.Tan(float.DegreesToRadians(fovDeg) / 2);
        var p = new Projection(
            new Vector4(f * viewport.Y / viewport.X, 0, Tilt, 0),
            new Vector4(0, f, 0, 0),
            new Vector4(0, 0, -1, -1),
            new Vector4(0, 0, -2 * near, 0));
        RenderingServer.CameraSetXRProjections(cam.GetCameraRid(), [p], []);
        return p;
    }
}
