using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Crew;

/// <summary>
/// Port of the second half of src/crew/card.ts: saved journeys with crews, apart from the own one. The newest lies under NewestKey,
/// up to three with other crews under OthersKey: whoever flies along with friends does not lose their own.
/// </summary>
public sealed class CoopSaves(IStorage storage)
{
    public const string NewestKey = "echolot.coop.v1", OthersKey = "echolot.coop.v1.alt";
    private const string TestKey = NewestKey + ".t";
    private const int Keep = 3, IdLength = 8;

    private List<CoopFile> _memory = [];
    private bool? _stores;

    /// <summary>Can anything be saved here? Otherwise a journey only lasts until the game is closed.</summary>
    public bool CanStore => _stores ??= Try(() =>
    {
        storage.Set(TestKey, "1");
        storage.Remove(TestKey);
    });

    private static bool Try(Action write)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>All journeys with crews, the newest first.</summary>
    public IReadOnlyList<CoopFile> All()
    {
        var files = new List<CoopFile>(_memory);
        if (CanStore)
        {
            if (Sound(Parse(NewestKey)) is { } newest) files.Add(newest);
            if (Parse(OthersKey) is JsonArray others) files.AddRange(others.Select(Sound).OfType<CoopFile>());
        }
        return [.. files.DistinctBy(f => f.Id).OrderByDescending(f => f.At)];
    }

    /// <summary>This journey, otherwise the newest.</summary>
    public CoopFile? Load(string? id = null) => All().FirstOrDefault(f => string.IsNullOrEmpty(id) || f.Id == id);

    /// <summary>False = only in memory.</summary>
    public bool Store(CoopFile file)
    {
        if (CanStore && Try(() => Write(file)))
        {
            _memory.RemoveAll(f => f.Id == file.Id);
            return true;
        }
        _memory = [.. _memory.Where(f => f.Id != file.Id).Prepend(Copy(file)).Take(Keep + 1)];
        return false;
    }

    private void Write(CoopFile file)
    {
        // First the other journey out of the way, then write. If there are too many, the one with the shortest playing time goes.
        if (Sound(Parse(NewestKey)) is { } was && was.Id != file.Id)
        {
            var others = All().Where(f => f.Id != file.Id).ToList();
            while (others.Count > Keep) others.Remove(others.MinBy(f => f.Save.PlayTime)!);
            storage.Set(OthersKey, new JsonArray([.. others.Select(ToJson)]).ToJsonString());
        }
        storage.Set(NewestKey, ToJson(file).ToJsonString());
    }

    /// <summary>Copy of the solo journey, the original stays.</summary>
    public SaveFile? SoloCopy()
    {
        try
        {
            return SaveGame.Load(storage) is { } o && Good(o) ? SaveFile.Parse(o) : null;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private JsonNode? Parse(string key)
    {
        try
        {
            return storage.Get(key) is { Length: > 0 } text ? JsonNode.Parse(text) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Saved state with the fields that loading and the card need?</summary>
    private static bool Good(JsonObject save) =>
        save["v"].Number() == 1 && (save["done"].Flag() || MissionList.All.Any(m => m.Id == save["step"].Text())) && save["jd"].Number() is not null
        && save["ship"] is JsonObject ship && ship["pos"].Numbers(3) is not null && ship["quat"].Numbers(4) is not null && ship["ref"].Text() is not null;

    private static CoopFile? Sound(JsonNode? node)
    {
        try
        {
            if (node is not JsonObject f || f["v"].Number() != 1 || f["id"].Text() is not { Length: IdLength } id) return null;
            if (!id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9')) return null;
            if (f["save"] is not JsonObject save || !Good(save) || SaveFile.Parse(save) is not { } read) return null;
            return new CoopFile(id, f["at"].Number() ?? 0, f["key"].Text() ?? "", read with { Crew = read.Crew ?? Cards.NewBook() });
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            // For example the same field twice.
            return null;
        }
    }

    private static JsonObject ToJson(CoopFile f) => new() { ["v"] = 1, ["id"] = f.Id, ["at"] = f.At, ["key"] = f.Key, ["save"] = f.Save.ToJson() };

    /// <summary>What lies in memory must not change with the running game.</summary>
    private static CoopFile Copy(CoopFile f) => f with { Save = SaveFile.Parse(f.Save.ToJson()) ?? f.Save };
}
