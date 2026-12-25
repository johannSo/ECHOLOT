using System.Text.Json;
using System.Text.Json.Serialization;
using Echolot.Core.Maths;

namespace Echolot.Core.Game;

// Payloads of events. Property names are those of the browser version with a capital letter; in JSON they are the same.
// Events that carry a single value (gear, lights, floor, surfaceReady …) use double, bool or string directly.

public sealed record ModeChange(string From, string To);
public sealed record RefChange(string From, string To);
public sealed record IdEvent(string Id);
/// <summary>"photo": a picture has been saved. Size in bytes.</summary>
public sealed record PhotoTaken(long Size);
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
public sealed record SaveEvent(string Step, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Stage);
public sealed record HoldEvent(string Id, double Progress);
/// <summary>Beam on or off (scan:start, scan:stop); Id is null without a target.</summary>
public sealed record BeamEvent(string? Id);
public sealed record LogUnlocked(string Id, string Title, bool First);
/// <summary>Something is carried ("take") or put down ("set").</summary>
public sealed record PropEvent(string Kind, string N, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Id = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DVec3? Pos = null);
/// <summary>Listening post: "start", "placed", "taken" or "moved" (then with From; Alone = without what hangs on its cable).</summary>
public sealed record PostEvent(string Id, string Kind, DVec3? Pos, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DVec3? From = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Alone = false);
/// <summary>Prospector: wake, drive, anchor, blow, ring, listen, close, hit, off, struck, jam.</summary>
public sealed record MachineEvent(string Id, string Kind, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? N, DVec3 Pos);
/// <summary>A stroke of lightning in m from the camera; Near = beside the ship (src/game/jolts.ts).</summary>
public sealed record LightningEvent(double Distance, double Power, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Near = false);
/// <summary>The N-th close stroke since Jolts.Arm.</summary>
public sealed record JoltEvent(int N);
/// <summary>Fight with the ice: spawn, crack, break, hit (then with Calm), wave (N = its number), done (Sample = how full).</summary>
public sealed record IceEvent(
    string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Big = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DVec3? Pos = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? N = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Sample = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Calm = null);
/// <summary>Gust front on Titan: start, anchor (N), front, creak, fall (N = the anchor that was missing), impact, over, raise.</summary>
public sealed record StormEvent(string Kind, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? N = null);
/// <summary>One beat of the rhythm in the Listener.</summary>
public sealed record PulseEvent(int Voices, double Level, bool Omni);

public static class GameJson
{
    /// <summary>Writes payloads as the browser version would.</summary>
    public static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, IncludeFields = false };
}

/// <summary>"dive:ping": distance to the nearest singer in m.</summary>
public sealed record DivePingEvent(double D);
/// <summary>"dive:answer": where the answer comes from, in the local axes of the dive.</summary>
public sealed record DiveAnswerEvent(DVec3 Pos);
/// <summary>"dive:wave": number of the wave from the wreck.</summary>
public sealed record DiveWaveEvent(int N);
/// <summary>"knock": the hammer of the knocker on Triton hits the ice at this place.</summary>
public sealed record KnockEvent(DVec3 Pos);
