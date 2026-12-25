using System.Text.Json.Serialization;
using Echolot.Core.Maths;

namespace Echolot.Core.Story;

/// <summary>
/// Port of the interface Goal in src/story/ctx.ts: the current aim in a form that display, map, autopilot and test bot
/// can read. A class and not a record on purpose: a new goal is a new object, also with the same contents, and
/// <see cref="Game.Guide"/> notices it by that.
/// </summary>
/// <remarks>
/// Kinds: wait, travel, land, exit, enter, walk, use, scan, align, thrust, alt, fly, aim, still, lampOff, lookDown,
/// receiver, dive, choice, liftoff, quiet; in co-op also key (press or hold the action Id) and tap (press in time).
/// </remarks>
public sealed class Goal
{
    public required string Kind { get; init; }
    /// <summary>True position, or null while not at that place.</summary>
    [JsonIgnore] public Func<DVec3?>? Pos { get; init; }
    /// <summary>Radius in m within which the goal counts as reached.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? R { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Body { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Place { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Id { get; init; }
    /// <summary>Range of heights in m for the kind alt.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Min { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Max { get; init; }
    /// <summary>The autopilot leads all the way to the goal, not only near it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Close { get; init; }
}
