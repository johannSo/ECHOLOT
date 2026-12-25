using System.Text.Json;

namespace Echolot.Core.World;

/// <summary>Reads the tables that tools/worlddata.mjs exports from the browser version.</summary>
internal static class WorldData
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static T Read<T>(string name)
    {
        using var stream = typeof(WorldData).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not embedded");
        return JsonSerializer.Deserialize<T>(stream, Options) ?? throw new InvalidOperationException($"{name} is empty");
    }
}
