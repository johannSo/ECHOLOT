using System.Text.Json;
using Echolot.Core.Crew;

namespace Echolot.Tests.Crew;

/// <summary>Reference data of the co-op part (godot/tools/goldens/crew.ts and wire.ts).</summary>
internal static class CrewGolden
{
    private static readonly Lazy<JsonElement> File = new(() => Golden.Load("crew"));

    public static JsonElement Part(string name) => File.Value.GetProperty(name);

    /// <summary>Text recorded as UTF-16 units, because half characters cannot be written in JSON for every reader.</summary>
    public static string Units(JsonElement e) => new([.. e.EnumerateArray().Select(c => (char)c.GetInt32())]);

    public static double[] Numbers(this JsonElement e) => [.. e.EnumerateArray().Select(x => x.GetDouble())];

    public static double? Maybe(this JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : e.GetDouble();

    public static ClockPair? Pair(this JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : new ClockPair(e[0].GetDouble(), e[1].GetDouble());

    public static Rec Rec(this JsonElement e) => new(e.GetProperty("slot").GetInt32(), e.GetProperty("v").Numbers());
}
