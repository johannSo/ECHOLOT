using Echolot.Core.Game;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/index.ts: how every stage plays with several players. One table per mission; all stages of
/// <see cref="Missions.MissionList"/> have to be there, in the same order (a test checks it).
/// </summary>
public static class CrewStages
{
    /// <summary>By "mission/stage", for example "m3/posten". (CREW in the browser version.)</summary>
    public static readonly IReadOnlyDictionary<string, Func<CrewCtx, GameTask>> All = new OrderedDictionary<string, Func<CrewCtx, GameTask>>(
        new[]
        {
            ("m0", M0.Stages), ("m1", M1.Stages), ("m2", M2.Stages), ("m3", M3.Stages), ("m4", M4.Stages), ("m5", M5.Stages),
            ("m6", M6.Stages), ("m7", M7.Stages), ("m8", M8.Stages), ("m9", M9.Stages), ("m10", M10.Stages),
        }.SelectMany(m => m.Item2.Select(s => KeyValuePair.Create($"{m.Item1}/{s.Stage}", s.Run))));

    /// <summary>Names in the order of the browser version; part of the content hash.</summary>
    public static readonly IReadOnlyList<string> Names =
        [.. Missions.MissionList.All.SelectMany(m => m.Stages.Select(s => $"{m.Id}/{s.Id}"))];
}
