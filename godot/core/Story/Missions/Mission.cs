using Echolot.Core.Game;

namespace Echolot.Core.Story.Missions;

/// <summary>Part of a mission, played by an async method.</summary>
/// <param name="Id">Name in the save game.</param>
/// <param name="Run">What happens.</param>
public sealed record Stage(string Id, Func<Ctx, GameTask> Run)
{
    /// <summary>Stage at which the game goes on after loading; null = this one.</summary>
    public string? Save { get; init; }
    /// <summary>False: not a point to save at.</summary>
    public bool Saves { get; init; } = true;
    /// <summary>The stage plays here: whoever flies away is shown the way back.</summary>
    public TravelTarget? At { get; init; }
    /// <summary>Id of the post that is set up in this stage: save games behind it get it as a gift.</summary>
    public string? Built { get; init; }
}

public sealed record Mission(string Id, LText Title, params Stage[] Stages)
{
    public string? Place { get; init; }
}

/// <summary>Port of src/story/missions/index.ts: the order of the story (PLAN §2).</summary>
public static class MissionList
{
    public static readonly IReadOnlyList<Mission> All =
    [
        Moon.M0, Moon.M1, InnerSystem.M2, InnerSystem.M3, Jupiter.M4, Jupiter.M5, Saturn.M6, Saturn.M7, Outer.M8, Outer.M9, Outer.M10,
    ];

    /// <summary>−1 if there is no such mission.</summary>
    public static int IndexOf(string? id)
    {
        for (var i = 0; i < All.Count; i++) if (All[i].Id == id) return i;
        return -1;
    }
}
