using Echolot.Core.Game;

namespace Echolot.Core.Story.Missions;

/// <summary>Port of src/story/missions/inneres.ts, so far only the beginning.</summary>
public static class InnerSystem
{
    /// <summary>Venus: holding height, through the dark streaks, the first life.</summary>
    public static readonly Mission M2 = new("m2", new LText("Fäden", "Threads"),
        new Stage("anflug", Approach),
        // Phase C: wolken, probe. Until then the story waits here, so that a save game goes on at the right point later.
        new Stage("wolken", async c => await c.Until(() => false)) { At = new TravelTarget("venus") });

    private static async GameTask Approach(Ctx c)
    {
        await c.Travel("venus", null, Loc.L("Vergleichsmessung 1: Kurs auf die Venus", "Comparison reading 1: course for Venus"));
        c.Title(Loc.L("Fäden", "Threads"), Loc.L("Venus · Wolkenschicht", "Venus · Cloud layer"));
        await c.Say("m2_01");
    }
}
