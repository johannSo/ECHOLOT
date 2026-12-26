using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Compiles what distant balls, worlds of clouds, rings, auroras, the corona of the sun and the dust ring of the prospectors
/// need behind the loading screen (see WarmUp), and not when the first of them comes into view. The samples have no extent, so nothing can be seen of them.
/// </summary>
public sealed class BodyWarmUp(RenderHost host) : IGameSystem
{
    private static readonly string[] Shaders = ["gas", "gas_rings", "gas_uv", "gas_cirrus", "rings_solid", "rings_soft", "aurora", "airglow", "earth"];

    public string Name => "bodyWarmUp";

    public async GameTask Init()
    {
        var point = FarMesh.Build((new float[9], [0, 1, 2]));
        List<Node3D> samples = [.. Shaders.Select(s => FarMesh.Create(s, point, FarMesh.Material(s)))];
        samples.Add(FarMesh.Create("body", FarMesh.Ball(4, 2), FarMesh.Material("body")));
        samples.Add(FarMesh.Create("sun_halo", new QuadMesh(), FarMesh.Material("sun_halo")));
        // Without time and radius their vertex shaders put every point outside the picture or in one place.
        samples.Add(FarMesh.Create("dust_ring", DustRingView.WallMesh(), FarMesh.Material("dust_ring")));
        samples.Add(FarMesh.Create("dust_grains", DustRingView.GrainMesh(), FarMesh.Material("dust_grains")));
        await WarmUp.Draw(host, [.. samples]);
    }
}
