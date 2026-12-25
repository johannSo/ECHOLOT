using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

public enum CreatureMood { Calm, Silent, Answer }

/// <summary>
/// Port of CreatureCtx in src/entities/creatures/types.ts: what every creature gets in every frame. All vectors are in the
/// axes of the creature's object.
/// </summary>
public sealed class CreatureContext
{
    /// <summary>Seconds, only ever growing.</summary>
    public double Time;
    /// <summary>Strength of the heartbeat now, 0…1: for reactions of the body without a wave.</summary>
    public double Pulse;
    /// <summary>Place within the beat, 0…1: drives travelling waves.</summary>
    public double BeatPhase;
    public DVec3 PlayerPos, LampPos, LampDir = -DVec3.UnitZ;
    public bool LampOn;
    public CreatureMood Mood;

    /// <summary>fill() in src/entities/cloudlife.ts.</summary>
    /// <param name="g">The game.</param>
    /// <param name="position">Where the object is, relative to the camera.</param>
    /// <param name="turn">Its orientation.</param>
    /// <param name="voices">How many voices the heartbeat has here.</param>
    /// <param name="player">Where the player is, relative to the camera.</param>
    public void Fill(GameCore g, in DVec3 position, in DQuat turn, int voices = 1, in DVec3 player = default)
    {
        Time = g.Time;
        Pulse = Rhythm.Pulse(Time, voices);
        BeatPhase = Rhythm.BeatPhase(Time);
        var back = turn.Inverse();
        PlayerPos = (player - position).Rotate(back);
        var lamp = g.Lamps[0];
        LampOn = lamp.Intensity > 0;
        LampPos = (lamp.Position - position).Rotate(back);
        LampDir = (lamp.Target - lamp.Position).Rotate(back).Normalized();
    }
}

/// <summary>
/// Water or haze in front of a creature (Medium in src/entities/creatures/flesh.ts): extinction per metre and light it adds.
/// Zero = off, the stages of the picture do it.
/// </summary>
public sealed class CreatureMedium
{
    public DVec3 Extinction, Inscatter;
}

/// <summary>What all creatures have in common for whoever draws them.</summary>
public interface ICreature : IDisposable
{
    void Update(double dt, CreatureContext context);
    /// <summary>The creature is gone: the picture frees its nodes.</summary>
    bool Gone { get; }
}
