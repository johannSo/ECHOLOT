using Echolot.Core.Game;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m0.ts: the stages of mission m0 with several players.</summary>
internal static class M0
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages = [];
}
