using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>A line on the radio or by the ship's computer. Who: falk, lot or johanna.</summary>
public sealed record Line(string Id, string Who, LText Text);

/// <summary>Port of src/story/lines.ts. Source of voice and subtitles is src/story/lines.json (text = German, en = English), embedded unchanged.</summary>
public static class Lines
{
    private sealed record Raw(string Id, string Who, string Text, string En, int? Crew);

    /// <summary>All lines of the solo game, in the order of the file.</summary>
    // Phase G: lines with "crew" exist only in co-op (for, to, not, enVoice).
    public static readonly IReadOnlyList<Line> All =
        [.. WorldData.Read<Raw[]>("lines.json").Where(l => l.Crew is null or 0).Select(l => new Line(l.Id, l.Who, new LText(l.Text, l.En)))];

    private static readonly Dictionary<string, Line> ById = All.ToDictionary(l => l.Id);

    public static Line? Find(string id) => ById.GetValueOrDefault(id);
}
