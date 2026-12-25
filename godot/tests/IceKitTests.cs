using System.Text.Json;
using Echolot.Core.World.Sites;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>Noises, generator and lumps of the ice sites against the browser version (goldens/icesites.json.gz).</summary>
public class IceKitTests
{
    private static readonly JsonElement Web = IceSites.Web.GetProperty("kit");

    [Fact]
    public void Generator_MatchesWeb()
    {
        var random = new IceRng(41);
        foreach (var w in Web.Items("random")) Assert.Equal(w.D(), random.Next());
    }

    [Fact]
    public void Noises_MatchWeb()
    {
        foreach (var q in Web.Items("noises"))
        {
            double x = q[0].D(), y = q[1].D(), z = q[2].D();
            double[] ours =
            [
                IceNoise.Noise(x, y, z), IceNoise.Fbm(x, y, z), IceNoise.Fbm(x, y, z, 3), IceNoise.Blocks(x, y, 7), IceNoise.Blocks(x, y, 101, 0.09),
                IceNoise.Blocks(x, y, 178, 0.22, 0.5), IceNoise.Smooth(2, -3, x),
            ];
            for (var i = 0; i < ours.Length; i++) Near(q[i + 3].D(), ours[i], 1e-12, 1, $"number {i} at {x} {y} {z}");
        }
    }

    [Fact]
    public void Lumps_MatchWeb()
    {
        foreach (var w in Web.Items("lumps"))
        {
            var o = w.Items("options").Select(e => e.GetDouble()).ToArray();
            var lump = IceNoise.Lump((int)o[0], o[1], (int)o[2], (int)o[3]);
            RockSites.Same(w, lump.Positions, lump.Indices, $"lump {o[0]}", 1e-6);
            RockSites.SameValues(w, "normal", lump.Normals, 3, 0, $"lump {o[0]}", 1e-5);
        }
    }
}
