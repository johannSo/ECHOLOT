using Echolot.Core.Crew;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>A line on the radio or by the ship's computer. Who: falk, lot or johanna.</summary>
public sealed record Line(string Id, string Who, LText Text)
{
    /// <summary>Exists only in co-op (CREW.md 8.3).</summary>
    public bool Crew { get; init; }
    /// <summary>Id of the line it replaces.</summary>
    public string? For { get; init; }
    /// <summary>Only for this person.</summary>
    public Who? To { get; init; }
    /// <summary>For everybody but this person.</summary>
    public Who? Not { get; init; }
    /// <summary>Id of an existing English recording that is used for it.</summary>
    public string? EnVoice { get; init; }
}

/// <summary>Port of src/story/lines.ts. Source of voice and subtitles is src/story/lines.json (text = German, en = English), embedded unchanged.</summary>
public static class Lines
{
    private sealed record Raw(string Id, string Who, string Text, string En, int? Crew, string? For, string? To, string? Not, string? EnVoice);

    private static readonly Raw[] File = WorldData.Read<Raw[]>("lines.json");

    /// <summary>All lines of the solo game, in the order of the file.</summary>
    public static readonly IReadOnlyList<Line> All = [.. File.Where(l => l.Crew is null or 0).Select(Read)];

    /// <summary>Lines that exist only in co-op, in the order of the file.</summary>
    public static readonly IReadOnlyList<Line> OfCrew = [.. File.Where(l => l.Crew is not (null or 0)).Select(Read)];

    /// <summary>All ids in the order of the file: the index goes over the network, new lines only at the end.</summary>
    public static readonly IReadOnlyList<string> Ids = [.. File.Select(l => l.Id)];

    private static readonly Dictionary<string, Line> ById = All.ToDictionary(l => l.Id);
    private static readonly Dictionary<string, Line> CrewById = OfCrew.ToDictionary(l => l.Id);

    /// <summary>A line of the solo game.</summary>
    public static Line? Find(string id) => ById.GetValueOrDefault(id);

    /// <summary>A line that exists only in co-op.</summary>
    public static Line? FindCrew(string id) => CrewById.GetValueOrDefault(id);

    private static Line Read(Raw l) => new(l.Id, l.Who, new LText(l.Text, l.En))
    {
        Crew = l.Crew is not (null or 0), For = l.For, To = CrewTables.WhoOf(l.To), Not = CrewTables.WhoOf(l.Not), EnVoice = l.EnVoice,
    };
}
