using System.Text.Json;
using System.Text.Json.Nodes;

namespace Echolot.Tests;

/// <summary>Compares what a run on <see cref="StoryBench"/> sent, showed and saved with a run of the browser version.</summary>
internal static class StoryCompare
{
    /// <summary>Same entries in the same order, in the same tick, numbers within 1e-6 (positions 1 cm).</summary>
    /// <returns>How many are equal; fails the test at the first difference.</returns>
    public static string Lists(string list, JsonElement run, List<StoryBench.Entry> actual, int last = int.MaxValue)
    {
        var expected = run.Items(list).Where(e => e[0].GetInt32() <= last).ToList();
        for (var i = 0; i < Math.Max(expected.Count, actual.Count); i++)
        {
            var want = i < expected.Count ? expected[i].ToString() : "nothing";
            var got = i < actual.Count ? $"[{actual[i].Tick},\"{actual[i].Name}\",{actual[i].Data?.ToJsonString()}]" : "nothing";
            var why = i >= expected.Count || i >= actual.Count ? "missing" : Difference(expected[i], actual[i]);
            Assert.True(why is null, $"{list}[{i}] {why}\nweb  {want}\nport {got}");
        }
        return $"{list}: {expected.Count} equal";
    }

    private static string? Difference(JsonElement want, StoryBench.Entry got)
    {
        if (want[0].GetInt32() != got.Tick) return "tick";
        if (want[1].GetString() != got.Name) return "name";
        return Difference(want[2], got.Data, "");
    }

    private static string? Difference(JsonElement want, JsonNode? got, string path)
    {
        switch (want.ValueKind)
        {
            case JsonValueKind.Null:
                return got is null ? null : $"{path} is not null";
            case JsonValueKind.Number:
                if (got is not JsonValue || got.GetValueKind() != JsonValueKind.Number) return $"{path} is no number";
                double a = want.GetDouble(), b = got.GetValue<double>();
                return Math.Abs(a - b) <= (Math.Abs(a) > 1e3 ? 0.01 : 1e-6) ? null : $"{path} differs by {b - a}";
            case JsonValueKind.Array:
                // A call without its last arguments has their defaults.
                if (got is not JsonArray list || list.Count < want.GetArrayLength()) return $"{path} has another length";
                return want.EnumerateArray().Select((x, i) => Difference(x, list[i], $"{path}[{i}]")).FirstOrDefault(x => x is not null);
            case JsonValueKind.Object:
                if (got is not JsonObject o) return $"{path} is no object";
                var known = want.EnumerateObject().Where(p => p.Value.ValueKind != JsonValueKind.Null).ToDictionary(p => p.Name, p => p.Value);
                if (o.FirstOrDefault(p => !known.ContainsKey(p.Key)) is { Key: { } extra }) return $"{path}.{extra} is new";
                return known.Select(p => o[p.Key] is { } x ? Difference(p.Value, x, $"{path}.{p.Key}") : $"{path}.{p.Key} is missing").FirstOrDefault(x => x is not null);
            default:
                return want.ToString() == (got is JsonValue v && v.TryGetValue(out string? s) ? s : got?.ToString() is "true" ? "True" : got?.ToString() is "false" ? "False" : null)
                    ? null : $"{path} differs";
        }
    }
}
