using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

// Port of the interfaces of the parts in src/crew/types.ts (CREW.md 14.4). Reached as g.Crew.<Name>.

/// <summary>True position and attitude of a head.</summary>
public readonly record struct HeadPose(DVec3 Pos, DQuat Quat);

/// <summary>The three sensor heads (system "heads").</summary>
public interface IHeads : IGameSystem
{
    /// <summary>I sit at a head and see its picture.</summary>
    bool On { get; }
    /// <summary>View from the own seat in the cabin (true) or through the head.</summary>
    bool Cabin { get; }
    void Seat(bool on);
    /// <summary>True place the head follows by itself; null = by hand.</summary>
    DVec3? Chase { get; set; }
    /// <summary>Null = this player sits at no head.</summary>
    HeadPose? Pose(int slot);
    /// <summary>Factor by power given away: beam of this player, cooling, speed limit; 1 = none. what: "beam", "cool" or "speed".</summary>
    double Boost(string what, int? slot = null);
    /// <summary>A free view is wanted: ring at the pilot, even if only this computer sets it.</summary>
    void Target(Func<DVec3?>? pos, string? label = null);
    /// <summary>My head, also while I look into the cabin.</summary>
    Head? Head { get; }
    void Go(Head head);
    /// <summary>Switches the picture: short fade, new exposure.</summary>
    void Cut();
    /// <summary>Would this head see the place if it were turned there?</summary>
    bool Sees(in DVec3 p, Head head);
    /// <summary>A head that sees the place, the own one first.</summary>
    Head? Seer(in DVec3 p);
    /// <summary>The heads do nothing for a while (ignition, quiet scenes).</summary>
    bool Locked { get; set; }
}

/// <summary>Who sits where (system "seats").</summary>
public interface ISeats : IGameSystem
{
    /// <summary>A change is allowed now (CREW.md 5.6).</summary>
    bool Free { get; }
    /// <summary>Asks for the pilot's seat.</summary>
    void Wish();
    /// <summary>After a mission: the next one flies unless somebody objects.</summary>
    GameTask Rotate();
}

/// <summary>Things to find on a cruise (system "finds").</summary>
public interface IFinds : IGameSystem
{
    IReadOnlySet<FindId> Found { get; }
    FindId? Current { get; }
    /// <summary>Completes when it is found or the time is up.</summary>
    GameTask<bool> Start(FindId id, double seconds);
    void Stop();
    /// <summary>Length of a cruise that has room for talk and finds.</summary>
    double CruiseSeconds(IReadOnlyList<string> lines, int finds);
}

/// <summary>Chosen landing place (system "mark").</summary>
public interface IMark : IGameSystem
{
    Func<DVec3?>? Landing();
    /// <summary>Mark of a head on the ground; false = does not count as a landing place.</summary>
    bool Take(int from, in DVec3 pos);
    void Clear();
}

/// <summary>Figures of the others (system "figures").</summary>
public interface IFigures : IGameSystem
{
    /// <summary>The figure of this player is shown, and its foot is here (true position); null = not shown.</summary>
    DVec3? At(int slot);
    /// <summary>Plays an animation once (kneel, use).</summary>
    void Play(int slot, string clip);
    /// <summary>How much of it is to be seen, 0…1: it fades out in front of the camera.</summary>
    double Clear(int slot) => 1;
}

/// <summary>The others in the cabin (system "cabincrew").</summary>
public interface ICabinCrew : IGameSystem
{
    /// <summary>Eye point of this slot in the axes of the ship.</summary>
    DVec3 Eye(int slot);
    /// <summary>Head of a friend in the cabin, true position; null = not to be seen now.</summary>
    DVec3? HeadOf(int slot) => null;
}

/// <summary>Name labels (system "tags").</summary>
public interface ITags : IGameSystem
{
    /// <summary>Reception shown of this player, 0…1.</summary>
    double Level(int slot);
    /// <summary>The label lights up: this player has just set a mark.</summary>
    void Tap(int slot) { }
    /// <summary>A phrase stands below the name for a while.</summary>
    void Say(int slot, string text) { }
}

/// <summary>Marks and phrases (system "pings").</summary>
public interface IPings : IGameSystem
{
    /// <summary>Sets a mark where I look.</summary>
    void Mark();
    /// <summary>One of the eight phrases, 0 to 7.</summary>
    void Phrase(int i);
}

/// <summary>Lying without air, help, catching up with the group (system "help").</summary>
public interface IHelp : IGameSystem
{
    /// <summary>I lie without air.</summary>
    bool Down { get; }
    /// <summary>The air is gone (called by the walk): true = I lie and wait for friends, false = fetch me at once as in solo play.</summary>
    bool Fall();
    /// <summary>Lies on the ground now, knocked over or without air.</summary>
    bool Fallen(int slot);
    /// <summary>Catches up with the group (key I); false = not possible now.</summary>
    bool Join();
}

/// <summary>Capsules of the others in the dive (system "capsules").</summary>
public interface ICapsules : IGameSystem
{
    /// <summary>The capsule of this player is shown, and it is here (axes of the dive); null = not shown.</summary>
    DVec3? At(int slot);
    /// <summary>Lets all capsules drift onto an arc around center; null lets them go.</summary>
    void Arc(DVec3? center, double radius = 0);
    /// <summary>Way to a capsule in the beam, at most max: lamps dim in front of friends as in front of the ice.</summary>
    double Ahead(in DVec3 from, in DVec3 dir, double max);
    /// <summary>Brightens the dimmed lights of a capsule in the quiet picture for some seconds.</summary>
    void Lift(int slot, double seconds);
    /// <summary>The own capsule has come to this place on the arc.</summary>
    bool Settled { get; }
}

/// <summary>Fights against machines together (system "brawl").</summary>
public interface IBrawl : IGameSystem
{
    /// <summary>Whom the machine hunts.</summary>
    int? Target(string id);
    /// <summary>I compute this machine.</summary>
    bool Owns(string id);
    /// <summary>Shared fill level 0…1.</summary>
    double Fill(string id);
    /// <summary>What I would best do now; null = alone or too far away.</summary>
    Part? Part(string id);
    /// <summary>Sentence about the phase for the line of keys, with my role.</summary>
    string Hint(IMachine machine);

    // For Machines, per frame and machine

    void Sync(Prospector x, double dt, bool here);
    bool Live(Prospector x);
    void Step(Prospector x, double dt, Eva eva);
    /// <summary>Distance of the nearest one outside.</summary>
    double Close(Prospector x);
    /// <summary>May I wake it? Otherwise it asks the owner.</summary>
    bool Start(Prospector x);
    /// <summary>The own beam is on it.</summary>
    void Shoot(Prospector x, double dt);
    /// <summary>Knocked over: the own share is gone.</summary>
    void Spill();
    string Label(Prospector x);
}

/// <summary>Beam of somebody else in the fight against the ice.</summary>
/// <param name="From">Origin relative to the ship, reference axes.</param>
public readonly record struct IceRay(DVec3 From, IcePiece To);

/// <summary>One line of the plan of the ice fight: moment in s, big piece.</summary>
public readonly record struct IceWave(double At, bool Big);

/// <summary>The fight against the ice together (system "icecrew").</summary>
public interface IIceCrew : IGameSystem
{
    /// <summary>Head nobody sits at, if I share mine with somebody before me.</summary>
    Head? Free { get; }
    /// <summary>My part of the sky as a line below the task; null = I sit at no head.</summary>
    string? Sky();
    /// <summary>Shared fill level of piece 1 to 6.</summary>
    double Fill(int slot);

    // For IceFight

    IReadOnlyList<IceWave> Plan { get; }
    IReadOnlyList<IceRay> Rays { get; }
    /// <summary>Where my beam comes from; null = bow.</summary>
    DVec3? Muzzle { get; }
    void Begin(IceFight fight);
    void Step(IceFight fight, double dt);
    void Shoot(IceFight fight, IcePiece piece, double dt);
    string Where(IcePiece piece);
    string? Hint(IceFight fight);
}

/// <summary>Mast and ropes in the storm on Titan (system "ropes").</summary>
public interface IRopes : IGameSystem
{
    /// <summary>The rope that creaks.</summary>
    int? Creak { get; }
    void Tighten(int i);
    /// <summary>Somebody holds the mast at its foot.</summary>
    bool Steady { get; }
    /// <summary>So many raise it now.</summary>
    int Hands { get; }

    // For the story: my place, my task; null = nothing

    Goal? Goal();
    string? Text();
    string? Hint();

    // For Storm

    void Begin();
    bool Sync(Storm storm, double dt);
    void Rule(Storm storm, double a, double dt);
    double Stir(int k);
}

/// <summary>Moment of the stroke in a small repair.</summary>
/// <param name="Off">Seconds until the stroke.</param>
/// <param name="Held">Held so long already, s.</param>
public readonly record struct RepairMark(double Off, double Held);

/// <summary>Small repairs in time with the beat (system "repair").</summary>
public interface IRepair : IGameSystem
{
    void Offer(RepairKind kind, IReadOnlyList<int> slots);
    bool Busy { get; }
    /// <summary>Null = nothing to do.</summary>
    RepairMark? Mark { get; }
    /// <summary>Reads the key before everybody else does.</summary>
    void Keys(double dt);
}

/// <summary>An offer above the subtitles.</summary>
/// <param name="Key">Action to press.</param>
/// <param name="Sec">Seconds it stands.</param>
/// <param name="Hold">Seconds the key has to be held; null = press once.</param>
public sealed record Offer(string Id, string Text, string Key, double Sec, double? Hold = null);

/// <summary>One line of the list of tasks (Task in types.ts).</summary>
public sealed record CrewTask(string Id, string Text, bool Done, Goal? Goal = null);

/// <summary>Kind: "black", "sofar" (with the story so far) or "done".</summary>
public sealed record JoinStep(string Kind, IReadOnlyList<string>? Text = null);

public sealed record CrewVote(string Id, int Have, int Need, string Key);

/// <summary>What the crew sees in addition on the display (system "crewui").</summary>
public interface ICrewUi : IGameSystem
{
    /// <summary>Id of the open offer.</summary>
    string? Asking { get; }
    /// <summary>One at a time; false = expired.</summary>
    GameTask<bool> Offer(Offer offer);
    void Withdraw(string id);
    /// <summary>Answers the open offer as if the player had pressed its key (for the bot).</summary>
    void Answer(bool yes) { }
    /// <summary>Vote "1 of 2 · Enter"; null hides it.</summary>
    void Vote(CrewVote? vote);
    void Role(string? text, string? hint = null);
    void Tasks(IReadOnlyList<CrewTask> list);
    void Count(double? seconds);
    void Join(JoinStep? step);
    /// <summary>Name of whoever decided this key ("post_mars", "find_erde"), as far as this computer has seen it in this session.</summary>
    string? WhoDid(string key);
    /// <summary>Reads the keys of offers and votes before everybody else does.</summary>
    void Keys(double dt);
}

/// <summary>
/// Sounds of the crew (system "crewsound"). Names: join, leave, mark, vote, ready, offer, tick, tick_last, power_give, power_get,
/// repair_hit, repair_miss, creak, line_noise, line_clear, tap, pulse, help, air, private, phrase_0 to phrase_7.
/// </summary>
public interface ICrewSound : IGameSystem
{
    /// <summary>pos = true place (direction, distance), from = by whom: everybody has their own voice in the beat.</summary>
    void Crew(string name, DVec3? pos = null, int? from = null);
    /// <summary>Shared ignition: so many hold.</summary>
    void Ignition(int holding);
    /// <summary>Complete silence is wanted (m9, listening): steps and signals keep quiet as well.</summary>
    bool Hush { get; }
}
