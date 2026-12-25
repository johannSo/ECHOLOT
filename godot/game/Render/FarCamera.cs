using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Perspective without a far plane; depth is near/z, 0 = infinity. Camera3D cannot do it: from far/near ≈ 2^24 on its far
/// plane rounds to zero and the renderer culls every object (spike S1). Side effect: Godot's own spotlights do not work,
/// the lamps are uniforms.
/// </summary>
public static class FarCamera
{
    /// <summary>Keeps the normal of the far plane from being zero: it becomes a side plane 1e17 m away. Not below 1e-18, which the engine squares in single precision.</summary>
    private const float Tilt = 1e-18f;

    /// <summary>
    /// Sets the projection and returns it. Call after every change of field of view, near plane or window size; never set
    /// Fov, Near or Far of the node, that would bring Godot's matrix back.
    /// </summary>
    public static Projection Apply(Camera3D camera, double fovDegrees, double near, Vector2 viewport)
    {
        var f = (float)(1 / Math.Tan(fovDegrees * Math.PI / 360));
        var p = new Projection(
            new Vector4(f * viewport.Y / viewport.X, 0, Tilt, 0),
            new Vector4(0, f, 0, 0),
            new Vector4(0, 0, -1, -1),
            new Vector4(0, 0, (float)(-2 * near), 0));
        RenderingServer.CameraSetXRProjections(camera.GetCameraRid(), [p], []);
        return p;
    }
}
