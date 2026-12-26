using System.Text.Json.Nodes;

namespace Echolot.Core.Crew;

/// <summary>Who sent a packet, by own knowledge and never by what they say.</summary>
/// <param name="Slot">Null = without a slot so far.</param>
/// <param name="Seat">Valid number of the seat if they have the pilot's seat, otherwise null.</param>
/// <param name="Owns">Computes this machine.</param>
public readonly record struct From(int? Slot, bool Host, int? Seat, Func<string, bool> Owns);

public readonly record struct VersionInfo(double Proto, string Hash, bool Same);

/// <summary>TODO: port of src/crew/check.ts. Everything received is hostile until it has come through here (CREW.md 3.4).</summary>
public static partial class Check
{
    /// <summary>Index of free exploration in `s`.</summary>
    public const int Free = 11;
    /// <summary>At most so many open claims per player, and decisions per stage.</summary>
    public const int Claims = 8, Done = 24;

    /// <summary>Name of a key: 1 to 20 of a-z, 0-9 and _, and harmless in the browser version too, where it names a field of an ordinary object.</summary>
    public static bool KeyOk(string? key)
    {
        if (key is not { Length: >= 1 and <= 20 } || key.StartsWith("__", StringComparison.Ordinal)) return false;
        foreach (var c in key) if (c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return false;
        return true;
    }

    /// <summary>Claim to be the host: anybody may send it, the session decides whether it counts.</summary>
    public static Roster? Claim(JsonObject? raw) => throw new NotImplementedException();
    /// <summary>Version of the sender, even if nothing else can be read; null = has not introduced themselves yet.</summary>
    public static VersionInfo? Version(JsonObject? raw) => throw new NotImplementedException();
    public static Hello? Hello(JsonObject? raw) => throw new NotImplementedException();
    /// <summary>Null = bad packet (counts against the sender). Parts this sender may not send fall away silently.</summary>
    public static Packet? Packet(JsonNode? raw, From from) => throw new NotImplementedException();
    public static string? CleanName(string? text) => throw new NotImplementedException();
    /// <summary>Six hex digits over everything that has to be the same for all, the same value as in the browser version.</summary>
    public static string ContentHash => throw new NotImplementedException();
    /// <summary>Body on which a machine of the table stands.</summary>
    public static readonly IReadOnlyDictionary<string, string> MachineBody = new Dictionary<string, string>
    {
        ["moon"] = "moon", ["mars"] = "mars", ["callisto"] = "callisto", ["ganymede"] = "ganymede", ["zwei"] = "mars",
    };
}
