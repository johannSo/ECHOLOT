namespace Echolot.Core;

/// <summary>Takes the place of the browser's localStorage. Keys stay the same as there.</summary>
public interface IStorage
{
    string? Get(string key);
    void Set(string key, string value);
    void Remove(string key);
}

public sealed class MemoryStorage : IStorage
{
    public Dictionary<string, string> Values { get; } = [];
    public string? Get(string key) => Values.GetValueOrDefault(key);
    public void Set(string key, string value) => Values[key] = value;
    public void Remove(string key) => Values.Remove(key);
}

/// <summary>One file per key. Writes go to a temporary file first, so a crash never leaves half a save game.</summary>
public sealed class FileStorage(string directory) : IStorage
{
    private string PathOf(string key) => Path.Combine(directory, key + ".json");

    public string? Get(string key)
    {
        try
        {
            return File.Exists(PathOf(key)) ? File.ReadAllText(PathOf(key)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Throws IOException or UnauthorizedAccessException if the disk is full or read-only; the old file survives.</summary>
    public void Set(string key, string value)
    {
        Directory.CreateDirectory(directory);
        var target = PathOf(key);
        var temporary = target + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
        {
            stream.Write(System.Text.Encoding.UTF8.GetBytes(value));
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, target, overwrite: true);
    }

    public void Remove(string key) => File.Delete(PathOf(key));
}
