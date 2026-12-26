using System.Text.Json;
using System.Text.Json.Nodes;

namespace Echolot.Core.Audio;

/// <summary>One file. The converted files hold exactly what sounds: Start is 0 and Samples is the length (tools/assets.mjs).</summary>
public record ClipDef
{
    public required string File { get; init; }
    public double Start { get; init; }
    public double End { get; init; }
    public double Dur { get; init; }
    public bool Loop { get; init; }
    public double Gain { get; init; } = 1;
    public int Samples { get; init; }
    /// <summary>Per channel the step Vorbis adds behind the jump back, see <see cref="Clip.Seam"/>.</summary>
    public float[]? Seam { get; init; }
}

public sealed record SfxDef : ClipDef
{
    public Category Bus { get; init; }
    public string Group { get; init; } = "";
}

public sealed record LayerDef : ClipDef
{
    public double Bars { get; init; }
}

/// <summary>A piece. Duck 0 = a loop or a scene of its own, otherwise the level to which a one-shot lowers the rest.</summary>
public sealed record MusicDef
{
    public bool Loop { get; init; }
    public int Bars { get; init; }
    public double Duck { get; init; }
    public Dictionary<string, ClipDef> Stems { get; init; } = [];
}

/// <summary>When the parts of the heartbeat fall within a bar (s).</summary>
public sealed record HeartbeatDef(double Lub, double Dub, double Third, double Deep);

/// <summary>assets/audio/manifest.json: every sound and piece of music by its id.</summary>
public sealed record AudioManifest
{
    /// <summary>Every piece runs at 75 beats per minute in 3/4: 2.4 s per bar = one heartbeat.</summary>
    public const double BarSeconds = 2.4;

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter<Category>() } };

    public double Bar { get; init; } = BarSeconds;
    public HeartbeatDef Heartbeat { get; init; } = new(0, 0.4, 1.6, 2);
    public Dictionary<string, MusicDef> Music { get; init; } = [];
    public Dictionary<string, LayerDef> Layers { get; init; } = [];
    public Dictionary<string, SfxDef> Sfx { get; init; } = [];
    /// <summary>Stem of an id → ids of its variants.</summary>
    public Dictionary<string, string[]> Variants { get; init; } = [];

    /// <summary>Length of a piece in bars, 0 if it does not exist.</summary>
    public int TrackBars(string id) => Music.TryGetValue(id, out var m) ? m.Bars : 0;

    public static AudioManifest Parse(string json)
    {
        var manifest = JsonSerializer.Deserialize<AudioManifest>(json, Options) ?? throw new InvalidDataException("audio manifest");
        if (manifest.Bar != BarSeconds) throw new InvalidDataException($"a bar of {manifest.Bar} s");
        return manifest;
    }
}

/// <summary>A line in assets/voice/index.json.</summary>
public sealed record VoiceDef(string File, double Duration, int Samples)
{
    public static Dictionary<string, VoiceDef> ParseIndex(string json) => JsonNode.Parse(json)!.AsObject().ToDictionary(
        e => e.Key, e => new VoiceDef((string)e.Value!["file"]!, (double)e.Value["duration"]!, (int?)e.Value["samples"] ?? 0));
}
