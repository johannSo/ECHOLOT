using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// Keeps the edges of shadows still while the camera moves. Godot snaps each split of the sun's shadow to a grid of whole
/// texels that is fixed to the origin of the scene. Here the camera is the origin and the ground moves, so the grid would
/// slide over the ground. Therefore camera and ground stand beside the origin by <see cref="Shift"/>: the way of the camera
/// across the light, modulo the largest grid. All grids are whole parts of that (SurfaceRules.SplitEnds).
/// </summary>
public sealed class ShadowGrid
{
    private DVec3 _last;
    private double _x, _y;

    /// <summary>Where the camera has to stand in the scene, in m.</summary>
    public DVec3 Shift { get; private set; }

    /// <summary>
    /// The way is summed up from frame to frame: with the true position itself the slowly turning sun would pull the grid
    /// along by metres per second, because the centre of the body is so far away.
    /// </summary>
    /// <param name="camera">True position.</param>
    /// <param name="x">Axis of the shadow map across the light.</param>
    /// <param name="y">The other one.</param>
    /// <param name="unit">Grid of the largest split in m, 0 = no shadows.</param>
    public void Move(in DVec3 camera, in DVec3 x, in DVec3 y, double unit)
    {
        var way = camera - _last;
        _last = camera;
        if (unit <= 0)
        {
            _x = _y = 0;
            Shift = DVec3.Zero;
            return;
        }
        _x = Math.IEEERemainder(_x + way.Dot(x), unit);
        _y = Math.IEEERemainder(_y + way.Dot(y), unit);
        Shift = x * _x + y * _y;
    }

    /// <summary>Grid of a split: Godot snaps to two texels, and adds one on each side of a map.</summary>
    /// <param name="radius">Radius of the ball around the slice of the view.</param>
    /// <param name="mapSize">Longer edge of the split's map in texels.</param>
    public static double Unit(double radius, int mapSize) => 4 * radius / (mapSize - 2);
}
