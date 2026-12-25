using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Draws things for a few frames right in front of the camera, but too small to be seen. The engine and the driver compile
/// what a material needs when it is first drawn: up to a second, during which the picture stops. So this happens behind the
/// loading screen (src/render/warm.ts does the same in the browser version).
/// </summary>
public static class WarmUp
{
    private const int Frames = 3;

    /// <summary>Takes the nodes over and frees them afterwards; meshes and materials stay with their owners.</summary>
    public static async GameTask Draw(RenderHost host, params Node3D[] things)
    {
        var holder = new Node3D { Name = "WarmUp", Position = new Vector3(0, 0, -2), Scale = Vector3.One * 1e-4f };
        foreach (var thing in things)
        {
            thing.Visible = true;
            holder.AddChild(thing);
        }
        host.Camera.AddChild(holder);
        for (var i = 0; i < Frames; i++) await Assets.NextFrame();
        holder.QueueFree();
    }
}
