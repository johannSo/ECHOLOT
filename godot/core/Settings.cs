using System.Text.Json;
using System.Text.Json.Nodes;

namespace Echolot.Core;

/// <summary>Port of src/core/settings.ts. Field names in the file are those of the browser version.</summary>
public sealed class Settings
{
    public const string Key = "echolot.settings.v1";
    public const string LangKey = "echolot.lang";
    /// <summary>Longest address of a relay.</summary>
    public const int MaxRelay = 200;

    /// <summary>"niedrig", "mittel" or "hoch".</summary>
    public string Quality { get; set; } = "mittel";
    public double Resolution { get; set; } = 1;
    public bool DynamicRes { get; set; } = true;
    public double Master { get; set; } = 0.9;
    public double Music { get; set; } = 0.7;
    public double Sfx { get; set; } = 0.8;
    public double Voice { get; set; } = 1;
    public bool Subtitles { get; set; } = true;
    public double Sensitivity { get; set; } = 1;
    public bool InvertY { get; set; }
    public double Fov { get; set; } = 62;
    public bool Grain { get; set; } = true;
    /// <summary>Address of the relay for playing together; empty = the built-in one (Nets.BuiltInRelay). Not in the browser version.</summary>
    public string Relay { get; set; } = "";
    /// <summary>"normal", or "ruhig": everything appears, nothing harms.</summary>
    public string Resist { get; set; } = "normal";

    /// <summary>Reads each field on its own: a missing, broken or nonsensical one keeps its default.</summary>
    public static Settings Load(IStorage storage)
    {
        var s = new Settings();
        JsonObject? o;
        try
        {
            o = JsonNode.Parse(storage.Get(Key) ?? "{}") as JsonObject;
        }
        catch (JsonException)
        {
            return s;
        }
        if (o is null) return s;
        try
        {
            s.Read(o);
        }
        catch (ArgumentException)
        {
            // The same field twice: what has been read until then counts.
        }
        return s;
    }

    private void Read(JsonObject o)
    {
        var s = this;
        s.Quality = OneOf(o, "quality", s.Quality, "niedrig", "mittel", "hoch");
        s.Resolution = Number(o, "resolution", s.Resolution, 0.25, 2);
        s.DynamicRes = Flag(o, "dynamicRes", s.DynamicRes);
        s.Master = Number(o, "master", s.Master, 0, 1);
        s.Music = Number(o, "music", s.Music, 0, 1);
        s.Sfx = Number(o, "sfx", s.Sfx, 0, 1);
        s.Voice = Number(o, "voice", s.Voice, 0, 1);
        s.Subtitles = Flag(o, "subtitles", s.Subtitles);
        s.Sensitivity = Number(o, "sensitivity", s.Sensitivity, 0.05, 10);
        s.InvertY = Flag(o, "invertY", s.InvertY);
        s.Fov = Number(o, "fov", s.Fov, 30, 120);
        s.Grain = Flag(o, "grain", s.Grain);
        s.Resist = OneOf(o, "resist", s.Resist, "normal", "ruhig");
        if (o["relay"] is JsonValue v && v.TryGetValue(out string? relay) && relay is { Length: <= MaxRelay }) s.Relay = relay;
    }

    /// <summary>Remembers the language. Returns false if the disk refuses.</summary>
    public static bool StoreLanguage(IStorage storage) => SaveGame.TrySet(storage, LangKey, Loc.Code);

    /// <summary>Returns false if the disk refuses; the game goes on with the settings in memory.</summary>
    public bool Store(IStorage storage)
    {
        var o = new JsonObject
        {
            ["quality"] = Quality, ["resolution"] = Resolution, ["dynamicRes"] = DynamicRes, ["master"] = Master, ["music"] = Music,
            ["sfx"] = Sfx, ["voice"] = Voice, ["subtitles"] = Subtitles, ["sensitivity"] = Sensitivity, ["invertY"] = InvertY,
            ["fov"] = Fov, ["grain"] = Grain, ["resist"] = Resist,
        };
        if (Relay.Length > 0) o["relay"] = Relay;
        return SaveGame.TrySet(storage, Key, o.ToJsonString());
    }

    private static double Number(JsonObject o, string key, double fallback, double min, double max) =>
        o[key] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out double d) && d >= min && d <= max ? d : fallback;

    private static bool Flag(JsonObject o, string key, bool fallback) => o[key] is JsonValue v && v.TryGetValue(out bool b) ? b : fallback;

    private static string OneOf(JsonObject o, string key, string fallback, params ReadOnlySpan<string> allowed)
    {
        if (o[key] is JsonValue v && v.TryGetValue(out string? text) && text is not null)
        {
            foreach (var a in allowed) if (a == text) return text;
        }
        return fallback;
    }
}

/// <summary>The save game as JSON text under one key. Its contents belong to the story.</summary>
public static class SaveGame
{
    public const string Key = "echolot.save.v1";

    public static JsonObject? Load(IStorage storage)
    {
        try
        {
            return storage.Get(Key) is { Length: > 0 } text ? JsonNode.Parse(text) as JsonObject : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool Store(IStorage storage, JsonObject save) => TrySet(storage, Key, save.ToJsonString());

    public static void Clear(IStorage storage)
    {
        try
        {
            storage.Remove(Key);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A read-only disk keeps the old save; nothing to be done here.
        }
    }

    internal static bool TrySet(IStorage storage, string key, string value)
    {
        try
        {
            storage.Set(key, value);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
