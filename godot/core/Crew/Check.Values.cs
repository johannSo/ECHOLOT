using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

public static partial class Check
{
    /// <summary>Greatest whole number that is accepted, 2^40.</summary>
    private const double MaxWhole = 1099511627776;

    /// <summary>Something in the packet is not allowed. Never leaves this class.</summary>
    private sealed class BadPacket : Exception;

    /// <summary>Null instead of an exception, whatever the packet holds.</summary>
    private static T? Safely<T>(Func<T?> read) where T : class
    {
        try
        {
            return read();
        }
        catch (Exception e) when (e is BadPacket or ArgumentException or InvalidOperationException)
        {
            // JsonObject only notices when it is read that a field stands there twice (ArgumentException) or that a name holds half a
            // character (InvalidOperationException).
            return null;
        }
    }

    private static void Must([DoesNotReturnIf(false)] bool ok)
    {
        if (!ok) throw new BadPacket();
    }

    private static T Must<T>(T? value) where T : class => value ?? throw new BadPacket();

    /// <summary>Also refuses what is no number.</summary>
    private static double Number(JsonNode? x, double min = -1e300, double max = 1e300) =>
        JsJson.Number(x) is { } n && n >= min && n <= max ? n : throw new BadPacket();

    private static long Whole(JsonNode? x, double min = 0, double max = MaxWhole)
    {
        var n = Number(x, min, max);
        Must(double.IsInteger(n));
        return (long)n;
    }

    private static int Small(JsonNode? x, int min = 0, int max = int.MaxValue) => (int)Whole(x, min, max);

    /// <summary>Written instead of a text or a list that is missing.</summary>
    private static bool IsZero(JsonNode? x) => JsJson.Number(x) == 0;

    /// <summary>1 to max characters.</summary>
    private static string Text(JsonNode? x, int max) => JsJson.Text(x) is { Length: > 0 } text && text.Length <= max ? text : throw new BadPacket();

    private static JsonArray Items(JsonNode? x, int min, int? max = null) => x is JsonArray a && a.Count >= min && a.Count <= (max ?? min) ? a : throw new BadPacket();

    private static JsonObject Fields(JsonNode? x, int max) => x is JsonObject o && o.Count <= max ? o : throw new BadPacket();

    private static string Body(JsonNode? x)
    {
        var id = Text(x, MaxPeer);
        Must(Bodies.Find(id) is not null);
        return id;
    }

    /// <summary>True position in the axes of a body: not deep inside, not further than the solar system reaches.</summary>
    private static void MustBeNear(in DVec3 pos, string body, double max = 1e13)
    {
        var l = pos.Length;
        Must(l >= 0.9 * Bodies.Get(body).R && l <= max);
    }
}
