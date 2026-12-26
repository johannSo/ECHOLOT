using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>Tables of the state card. Places in them go over the network: extend only at the end.</summary>
public static partial class Wire
{
    private sealed record LogId(string Id);

    /// <summary>All entries of the logbook, those that only exist in co-op behind the others.</summary>
    public static readonly IReadOnlyList<string> Logs =
        [.. LogEntries.All.Select(e => e.Id).Concat(WorldData.Read<LogId[]>("crewlog.json").Select(e => e.Id)).Distinct()];

    /// <summary>Measured things and, with a dot in front, entries of the logbook.</summary>
    private static readonly string[] More = [.. Scans.All, .. Logs.Select(i => "." + i)];

    public static readonly IReadOnlyList<string> Posts =
        ["moon", "mercury", "mars", "io", "europa", "ganymede", "callisto", "enceladus", "titan", "miranda", "triton"];

    public static readonly IReadOnlyList<string> Props = ["quelle", "antenne", "batterie"];

    public static readonly IReadOnlyList<string> Letters = ["m8_05", "m8_r2", "m8_k2", "m8_s2"];

    /// <summary>Switches of the save game, 0 or 1.</summary>
    public static readonly IReadOnlyList<string> Flags =
    [
        "bearing", "silent", "bark_struck", "bark_jam", "free_b1", "free_b2", "seen_mercury", "seen_io", "seen_ganymede", "seen_callisto", "seen_miranda",
        "done_m0", "done_m1", "done_m2", "done_m3", "done_m4", "done_m5", "done_m6", "done_m7", "done_m8", "done_m9", "done_m10",
    ];

    /// <summary>Small numbers of the save game, and the greatest value of each.</summary>
    public static readonly IReadOnlyList<(string Name, int Max)> Counts = [("ring_ok", 9), ("voices", 9), ("probe", 100)];

    /// <summary>The decision on Triton.</summary>
    internal static readonly IReadOnlyList<string> Branches = ["answer", "listen"];

    /// <summary>What JavaScript takes for true: neither 0 nor an empty text, false or missing.</summary>
    internal static bool Truthy(JsonNode? node) => node switch
    {
        null => false,
        JsonValue v when v.GetValueKind() is JsonValueKind.True or JsonValueKind.False => v.GetValueKind() == JsonValueKind.True,
        JsonValue v => JsJson.Number(v) is { } x ? x != 0 && !double.IsNaN(x) : JsJson.Text(v) != "",
        _ => true,
    };
}
