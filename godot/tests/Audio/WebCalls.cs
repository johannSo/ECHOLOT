using System.Text.Json;
using Echolot.Core.Audio;

namespace Echolot.Tests.Audio;

/// <summary>Calls of the engine in the words of the browser version, to compare them with what was recorded there.</summary>
internal static class WebCalls
{
    /// <summary>SuitAir = suit_air.</summary>
    public static string Name(Enum value) => string.Concat(value.ToString().Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));

    public static (string, object)[] Of(in PlayOptions o) =>
    [
        .. Given(("gain", o.Gain), ("rate", o.Rate), ("pan", o.Pan), ("delay", o.Delay), ("at", o.At), ("lowpass", o.Lowpass), ("from", o.From)),
        .. o.Bus is { } bus ? [("bus", (object)Name(bus))] : Array.Empty<(string, object)>(),
    ];

    public static (string, object)[] Of(in MusicOptions o) =>
        [.. Given(("fade", o.Fade), ("from", o.From)), .. (o.Stems ?? new Dictionary<string, double>()).Select(s => ("stems." + s.Key, (object)s.Value))];

    public static (string, object)[] Of(in OneShotOptions o) => Given(("gain", o.Gain), ("from", o.From));

    private static (string, object)[] Given(params (string Name, double? Value)[] all) => [.. all.Where(x => x.Value is not null).Select(x => (x.Name, (object)x.Value!.Value))];

    public static bool Same(double want, double got) => Math.Abs(want - got) <= 1e-6 * Math.Max(1, Math.Abs(got));

    /// <summary>The first setting that is not the same, or null. want: an object (settings inside of settings count as "a.b") or null.</summary>
    public static string? Difference(JsonElement want, (string Name, object Value)[] got)
    {
        var all = new Dictionary<string, JsonElement>();
        if (want.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in want.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.Object) all[p.Name] = p.Value;
                else foreach (var q in p.Value.EnumerateObject()) all[$"{p.Name}.{q.Name}"] = q.Value;
            }
        }
        if (all.Count != got.Length) return "number of settings";
        foreach (var (name, value) in got)
        {
            if (!all.TryGetValue(name, out var o)) return name;
            var same = value is double d ? o.ValueKind == JsonValueKind.Number && Same(o.GetDouble(), d) : o.ValueKind == JsonValueKind.String && o.GetString() == (string)value;
            if (!same) return name;
        }
        return null;
    }
}
