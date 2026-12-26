using Echolot.Core.Game;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m6.ts: the stages of mission m6 with several players.</summary>
internal static class M6
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages = [];
}
