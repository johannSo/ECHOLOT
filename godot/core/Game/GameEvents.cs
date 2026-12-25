using System.Text.Json;
using System.Text.Json.Serialization;

namespace Echolot.Core.Game;

// Payloads of events. Property names are those of the browser version with a capital letter; in JSON they are the same.
// Events that carry a single value (gear, lights, floor, surfaceReady …) use double, bool or string directly.

public sealed record ModeChange(string From, string To);
public sealed record RefChange(string From, string To);
public sealed record IdEvent(string Id);
public sealed record StoryStep(string Step, string Stage, string Title);
public sealed record SayStart(string Id, string Who, double Duration, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text = null);
public sealed record ObjectiveChange(string? Text, string? Hint);
public sealed record Touchdown(double V, bool Hard);
public sealed record Bump(string Reason, double V);
public sealed record SpeedEvent(double V);
public sealed record TravelTarget(string Body, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Place = null);
public sealed record CruiseStart(string Body, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Place, double Days, double Distance);
/// <summary>Oxygen of the suit has fallen below 25 % (1), 12 % (2) or 5 % (3).</summary>
public sealed record OxygenEvent(int Level, double O2);
public sealed record Scanned(string Id, bool Life);
public sealed record SaveEvent(string Step, string? Stage);

public static class GameJson
{
    /// <summary>Writes payloads as the browser version would.</summary>
    public static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, IncludeFields = false };
}
