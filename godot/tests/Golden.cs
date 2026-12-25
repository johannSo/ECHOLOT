using System.IO.Compression;
using System.Text.Json;
using Echolot.Core.Maths;

namespace Echolot.Tests;

/// <summary>Reads reference data recorded from the browser version (godot/goldens).</summary>
public static class Golden
{
    public static readonly string Root = FindRoot();

    /// <summary>From the place of this source file, so it also works with --artifacts-path outside the repository.</summary>
    private static string FindRoot([System.Runtime.CompilerServices.CallerFilePath] string file = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", ".."));

    public static string PathOf(params string[] parts) => Path.Combine([Root, "godot", .. parts]);

    /// <summary>Loads name.json or name.json.gz.</summary>
    public static JsonElement Load(string name)
    {
        var plain = PathOf("goldens", name + ".json");
        if (File.Exists(plain)) return JsonDocument.Parse(File.ReadAllBytes(plain)).RootElement;
        using var zipped = new GZipStream(File.OpenRead(plain + ".gz"), CompressionMode.Decompress);
        return JsonDocument.Parse(zipped).RootElement;
    }

    public static double D(this JsonElement e) => e.GetDouble();
    public static double D(this JsonElement e, string key) => e.GetProperty(key).GetDouble();
    public static string S(this JsonElement e, string key) => e.GetProperty(key).GetString()!;
    public static DVec3 V(this JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());
    public static DVec3 V(this JsonElement e, string key) => e.GetProperty(key).V();
    public static DQuat Q(this JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble());
    public static DQuat Q(this JsonElement e, string key) => e.GetProperty(key).Q();
    public static IEnumerable<JsonElement> Items(this JsonElement e, string key) => e.GetProperty(key).EnumerateArray();

    /// <summary>Relative error, measured against the longer of the expected value and the given scale.</summary>
    public static void Near(double expected, double actual, double relative = 1e-12, double scale = 1, string what = "") =>
        Assert.True(Math.Abs(expected - actual) <= relative * Math.Max(Math.Abs(expected), scale), $"{what}: expected {expected:R}, got {actual:R}");

    public static void Near(in DVec3 expected, in DVec3 actual, double relative = 1e-12, double scale = 1, string what = "") =>
        Assert.True((expected - actual).Length <= relative * Math.Max(expected.Length, scale), $"{what}: expected {expected}, got {actual}");

    public static void Near(in DQuat expected, in DQuat actual, double tolerance = 1e-12, string what = "")
    {
        double x = expected.X - actual.X, y = expected.Y - actual.Y, z = expected.Z - actual.Z, w = expected.W - actual.W;
        Assert.True(Math.Sqrt(x * x + y * y + z * z + w * w) <= tolerance, $"{what}: expected {expected}, got {actual}");
    }
}

/// <summary>Tests that switch the game language must not run beside others.</summary>
[CollectionDefinition("Language", DisableParallelization = true)]
public class LanguageCollection;
