using Echolot.Core.Game;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/index.ts: how every stage plays with several players. One table per mission; all stages of
/// <see cref="Missions.MissionList"/> have to be there, in the same order (a test checks it).
/// </summary>
public static class CrewStages
{
    /// <summary>TODO: the tables of the missions m0 to m10, "m3/posten" by name.</summary>
    public static readonly IReadOnlyDictionary<string, Func<CrewCtx, GameTask>> All = new Dictionary<string, Func<CrewCtx, GameTask>>();

    /// <summary>Names in the order of the browser version; part of the content hash.</summary>
    public static readonly IReadOnlyList<string> Names =
        [.. Missions.MissionList.All.SelectMany(m => m.Stages.Select(s => $"{m.Id}/{s.Id}"))];
}
