using System.Text.RegularExpressions;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Lake;
using Xunit;

namespace Echolot.Tests;

/// <summary>The numbers of a frame lie where shaders/water.gdshaderinc and speck.gdshaderinc read them.</summary>
public class LakeRowsTests
{
    private static float[] Row(LakeRows rows, int i) => rows.Values.AsSpan(i * 4, 4).ToArray();

    [Fact]
    public void LakeRows_LieWhereTheShadersReadThem()
    {
        var water = new DiveWater { Camera = new DVec3(1, 2, 3), Beat = 4, Nereus = new DVec3(5, 6, 7), Awake = 8, Trail = 0.5 };
        for (var i = 0; i < DiveWater.ShellCount; i++)
        {
            water.ShellPos[i] = new DVec3(i, 10, 20);
            water.ShellRadius[i] = 30 + i;
            water.ShellColor[i] = new DVec3(0.1, 0.2, i);
        }
        for (var i = 0; i < DiveWater.BioCount; i++)
        {
            water.BioPos[i] = new DVec3(40, i, 50);
            water.BioSize[i] = 60 + i;
            water.BioColor[i] = new DVec3(i, 0.3, 0.4);
        }
        var rows = new LakeRows();
        rows.Fill(water);

        Assert.Equal([1, 2, 3, 4], Row(rows, 0));
        Assert.Equal([5, 6, 7, 8], Row(rows, 1));
        Assert.Equal([2, 10, 20, 32], Row(rows, 4));
        Assert.Equal([0.1f, 0.2f, 0, 0.5f], Row(rows, 5));
        Assert.Equal([0.1f, 0.2f, 2, 0], Row(rows, 7));
        Assert.Equal([40, 7, 50, 67], Row(rows, 23));
        Assert.Equal([7, 0.3f, 0.4f, 0], Row(rows, 31));
    }

    [Fact]
    public void LakeRows_LightsAreDarkUnlessTheyAreOn()
    {
        var rows = new LakeRows();
        var light = new DiveLight(new DVec3(1, 0.5, 0.25), 16, 2) { Position = new DVec3(1, 2, 3), Intensity = 8 };
        rows.Light(LakeRows.Wreck, light, true);
        Assert.Equal([1, 2, 3, 16], Row(rows, 10));
        Assert.Equal([8, 4, 2, 2], Row(rows, 14));
        rows.Light(LakeRows.Wreck, light, false);
        Assert.Equal([0, 0, 0, 2], Row(rows, 14));
    }

    [Fact]
    public void LakeRows_FillAllocatesNothing()
    {
        var water = new DiveWater();
        var rows = new LakeRows();
        rows.Fill(water);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) rows.Fill(water);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    /// <summary>What stands in the shaders as constants is the same as in the simulation.</summary>
    [Fact]
    public void LakeShaders_HaveTheConstantsOfTheSimulation()
    {
        var folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "godot", "game", "shaders"))) folder = Path.GetDirectoryName(folder)!;
        string Read(string name) => File.ReadAllText(Path.Combine(folder, "godot", "game", "shaders", name));
        double[] Numbers(string file, string name) =>
            [.. Regex.Match(Read(file), $@"{name} = vec\d\(([^)]*)\)").Groups[1].Value.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture))];
        var loss = DiveWater.Extinction;
        Assert.Equal([loss.X, loss.Y, loss.Z], Numbers("water.gdshaderinc", "W_EXT"));
        Assert.Equal([DiveLayout.Nereus.X, DiveLayout.Nereus.Z], Numbers("ice_tile.gdshaderinc", "WRECK"));
    }
}
