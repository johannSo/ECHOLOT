using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// A part of the game, found by its name. Update simulates (exactly one system per frame writes the view), Late runs when
/// the camera is fixed, OnRef converts own state before the reference body changes.
/// </summary>
public interface IGameSystem
{
    string Name { get; }
    GameTask Init() => GameTask.Completed;
    void Update(double dt) { }
    void Late(double dt) { }
    void OnRef(string from, string to) { }
}

public interface ITerrain
{
    double HeightAt(in DVec3 dir);
    double Altitude(in DVec3 pos);
    DVec3 NormalAt(in DVec3 pos, double eps = 1);
    /// <summary>Tiles still to come.</summary>
    int Pending { get; }
    int Drawn { get; }
    bool NearReady { get; }
    double? SeaLevel { get; }
}

public sealed record PromptOpts(string? Key = null, double? Progress = null);

/// <param name="Pos">True position, or null while there is nothing to mark.</param>
/// <param name="Label">Text beside the marker.</param>
/// <param name="Kind">See <see cref="IUi"/>.</param>
/// <param name="MinDist">Hidden when closer than this, in m.</param>
/// <param name="Edge">Stays at the edge of the picture when outside; null = all kinds except "poi" and "life".</param>
/// <param name="Bare">Only a direction, without the distance.</param>
public sealed record MarkerDef(Func<DVec3?> Pos, string Label, string Kind, double MinDist = 0, bool? Edge = null, bool Bare = false);

public sealed record ChoiceOption(string Id, string Label, string? Detail = null);

/// <summary>What the story and the systems show. Kinds: objective markers "goal", "ship", "poi", "life", "target"; notes "info", "warn", "log".</summary>
public interface IUi : IGameSystem
{
    void Subtitle(string who, string text, double seconds);
    void Objective(string? text, string? hint = null);
    void Prompt(string id, string? text, PromptOpts? opts = null);
    void Marker(string id, MarkerDef? marker);
    void Notify(string text, string kind = "info");
    GameTask Title(string big, string? small = null, double seconds = 5);
    GameTask<string> Choice(string question, IReadOnlyList<ChoiceOption> options);
    GameTask Fade(double to, double seconds, DVec3? color = null);
    void Letterbox(bool on);
    void Hud(bool visible);
    GameTask Credits();
    void OpenMap();
    void OpenLog(string? id = null);
    bool MenuOpen { get; }
}

/// <summary>A loaded place. Quat turns local axes (X east, Y up, Z south) to reference axes.</summary>
public interface ISite
{
    Place Place { get; }
    DVec3 Origin { get; }
    DQuat Quat { get; }
    /// <summary>True position of a named point, or null.</summary>
    DVec3? Anchor(string name);
    /// <summary>Calls a method of the place by name; unknown names do nothing and return null.</summary>
    object? Call(string api, params object?[] args);
}

public interface ISites : IGameSystem
{
    /// <summary>Completes once the place is loaded. The same object survives unloading.</summary>
    GameTask<ISite> WhenReady(string placeId);
    ISite? Site(string placeId);
    /// <summary>How open the sky is above the player, 0…1: the smallest value of all loaded places (a cave closes it).</summary>
    double OpenSky => 1;
}

/// <summary>A walk the suit makes by itself (eva.goal). Whoever ends it resolves Done: true = arrived, false = given up.</summary>
public sealed class WalkGoal
{
    public DVec3 Pos;
    public bool Run;
    /// <summary>Distance in m at which the goal counts as reached.</summary>
    public double Stop = 1.2;
    /// <summary>Seconds since the start.</summary>
    public double T;
    public GameTask<bool> Done { get; } = new();
}

/// <summary>What the guide needs of the system "eva" (src/game/eva.ts).</summary>
public interface IEva : IGameSystem
{
    DVec3 Pos { get; }
    /// <summary>The controls are blocked by a sequence.</summary>
    bool Locked { get; }
    WalkGoal? Goal { get; set; }
    /// <summary>Point in front of the ladder at chest height.</summary>
    DVec3 HatchPos();
    /// <summary>Walks to a true position; the result is false if the walk was given up.</summary>
    GameTask<bool> GoTo(in DVec3 pos, bool run = false, double stop = 1.2);
    /// <summary>Cut to the foot of the ladder.</summary>
    GameTask ToLadder();
}

/// <summary>What the guide needs of the system "dive" (src/game/dive.ts).</summary>
public interface IDive : IGameSystem
{
    /// <summary>Position in the axes of the dive.</summary>
    DVec3 Pos { get; }
}

/// <summary>What ship and guide need of the system "story" (src/story/story.ts).</summary>
public interface IStoryGoal : IGameSystem
{
    /// <summary>Goal of the running stage.</summary>
    Goal Goal { get; }
    /// <summary>The same, or the way back if the player has left the place. Has to stay the same object while nothing changes.</summary>
    Goal ActiveGoal { get; }
    /// <summary>The sequence after a crash is running.</summary>
    bool Recovering { get; }
    bool Done { get; }
    bool Cine { get; }
    bool Choosing { get; }
    /// <summary>Name of the running mission ("m0" … "m9", "free"), or null.</summary>
    string? Step => null;
}

/// <summary>What the guide needs of the system "ice" (src/game/ice.ts).</summary>
public interface IIce : IGameSystem
{
    /// <summary>"aus", "läuft", "pause" or "fertig".</summary>
    string State { get; }
    /// <summary>Only the hull is protected, nothing is collected.</summary>
    bool Shield { get; }
    /// <summary>Switches the aiming autopilot on or off.</summary>
    void Assist();
}

/// <summary>What the guide needs of the system "posts" (src/game/posts.ts).</summary>
public interface IPosts : IGameSystem
{
    /// <summary>A post is being placed right now (placing is set).</summary>
    bool IsPlacing { get; }
}

/// <summary>What the guide needs of the system "machines" (src/game/machines.ts).</summary>
public interface IMachines : IGameSystem
{
    /// <summary>How close the fight is, 0…1.</summary>
    double Heat { get; }
}

/// <summary>Something that can be used with F. Pos gives the true position, or null while it does not exist.</summary>
public sealed record Interactable(string Id, Func<DVec3?> Pos, double Radius, Func<string> Label, Action Use)
{
    /// <summary>Seconds the key has to be held, 0 = a press is enough.</summary>
    public double Hold { get; init; }
    public IReadOnlyList<string> Modes { get; init; } = ["eva"];
    /// <summary>Works without looking at it.</summary>
    public bool Anywhere { get; init; }
    public Func<bool>? Enabled { get; init; }
}

/// <summary>What the suit needs of the system "interact" (src/game/interact.ts).</summary>
public interface IInteract : IGameSystem
{
    /// <summary>Adds a target; one with the same id is replaced.</summary>
    void Add(Interactable target);
}

/// <summary>What the figure needs of the system "scan" (src/game/scan.ts).</summary>
public interface IScan : IGameSystem
{
    /// <summary>The beam is on.</summary>
    bool Active { get; }
}

/// <summary>What the suit needs of the system "rocks" (src/render/rocks.ts).</summary>
public interface IRocks : IGameSystem
{
    /// <summary>Pushes an upright figure of this radius out of the rocks and takes the speed towards them away.</summary>
    void Push(ref DVec3 pos, ref DVec3 vel, in DVec3 up, double radius);
}

/// <summary>The renderer's part of a frame; null in tests without graphics.</summary>
public interface IFrameHost
{
    /// <summary>The camera is fixed: light, shadows. Runs before all Late.</summary>
    void CameraFixed(double real);
    /// <summary>After all Late: terrain, sky, picture.</summary>
    void FrameDone(double real);
}
