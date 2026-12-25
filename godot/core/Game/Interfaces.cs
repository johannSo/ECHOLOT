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

/// <summary>What guide, story and the things to use need of the system "eva" (src/game/eva.ts).</summary>
public interface IEva : IGameSystem
{
    /// <summary>The player is outside.</summary>
    bool Active { get; }
    DVec3 Pos { get; }
    /// <summary>True position of the eyes.</summary>
    DVec3 Eye { get; }
    /// <summary>Stands or slides on the ground.</summary>
    bool Grounded { get; }
    /// <summary>Seconds until the jump leaves the ground, negative = none.</summary>
    double JumpT { get; }
    bool Lamp { get; set; }
    /// <summary>The lamp switches itself in the dark, until somebody presses the key.</summary>
    bool LampAuto { get; set; }
    /// <summary>Animation that is playing once, or null.</summary>
    string? Clip { get; }
    /// <summary>Plays an animation once; blocks the controls until it is done.</summary>
    GameTask PlayClip(string name);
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

/// <summary>What a listening post sounds like while its place is being searched.</summary>
public sealed record PostSound(int Voices, bool Tone = false);

/// <summary>Order to place a post by ear. Kinds: antenne, posten, mast.</summary>
/// <param name="Id">Name of the post in the save game.</param>
/// <param name="Body">World it stands on.</param>
/// <param name="Kind">Model and size.</param>
/// <param name="Best">Best place (true position), or null while there is none.</param>
/// <param name="Sound">What the Listener plays.</param>
/// <param name="Accept">So close to the best place it may be put down, in m.</param>
public sealed record PostOrder(string Id, string Body, string Kind, Func<DVec3?> Best, PostSound Sound, double Accept = 4);

/// <summary>A post that is being placed.</summary>
public interface IPlacing
{
    string Id { get; }
    string Kind { get; }
    bool Done { get; }
    /// <summary>How clear the reception is, 0…1.</summary>
    double Level { get; }
    /// <summary>Why it cannot stand here, or null = it can.</summary>
    string? Word { get; }
    /// <summary>Too close to the ship: no preview.</summary>
    bool Close { get; }
    DVec3 Pos { get; }
    void Cancel();
}

/// <summary>What guide and story need of the system "posts" (src/game/posts.ts, phase C).</summary>
public interface IPosts : IGameSystem
{
    IPlacing? Placing { get; }
    /// <summary>A post is being placed right now (placing is set).</summary>
    bool IsPlacing => Placing is not null;
    int Count { get; }
    int Total { get; }
    bool Has(string id);
    /// <summary>True position of the foot; null on another world.</summary>
    DVec3? At(string id);
    /// <summary>For old saves: the post counts as placed.</summary>
    void Grant(string id);
    /// <summary>A good, level place around a point. May be asked every frame.</summary>
    DVec3? Spot(in DVec3 center, int seed = 0, double near = 15, double far = 35);
    IPlacing Place(PostOrder order);
    /// <summary>Free exploration: this world still lacks a post.</summary>
    IPlacing? Offer(string body);
}

/// <summary>Order for a prospector (mining robot).</summary>
/// <param name="Id">Name in the save game.</param>
/// <param name="Body">World it stands on.</param>
/// <param name="Need">Hits that shut it down.</param>
/// <param name="Fixed">Cannot drive.</param>
/// <param name="Near">Wakes by itself when the player is closer than this, in m; null = only when called.</param>
/// <param name="At">Wanted place (true position).</param>
/// <param name="Wait">Awake but neither driving nor striking while this is true.</param>
public sealed record MachineOrder(string Id, string Body, int Need, bool Fixed = false, double? Near = null, Func<DVec3?>? At = null, Func<bool>? Wait = null);

/// <summary>A prospector, as the story sees it.</summary>
public interface IMachine
{
    string Id { get; }
    DVec3 Pos { get; }
    /// <summary>True position of the mouth of the horn.</summary>
    DVec3 Horn { get; }
    bool Off { get; }
    bool Awake { get; }
    /// <summary>The horn is open: the beam works.</summary>
    bool Open { get; }
    /// <summary>A ring of dust is on its way.</summary>
    bool Rolling { get; }
    /// <summary>Stands in the terrain; before that Pos is only the wanted place.</summary>
    bool Placed { get; }
    /// <summary>The battery is still in; is saved.</summary>
    bool Battery { get; set; }
    /// <summary>One sentence about what it is doing, for the line of keys.</summary>
    string Hint { get; }
}

/// <summary>What guide and story need of the system "machines" (src/game/machines.ts, phase C).</summary>
public interface IMachines : IGameSystem
{
    /// <summary>How close the fight is, 0…1.</summary>
    double Heat { get; }
    /// <summary>The one the player is dealing with.</summary>
    IMachine? Active { get; }
    /// <summary>Jumping now clears the ring.</summary>
    bool Dodge { get; }
    /// <summary>Orders a machine; one from the save game stands where it stood.</summary>
    IMachine Spawn(MachineOrder order);
    IMachine? Get(string id);
    void Remove(string id);
    void Wake(string id);
}

/// <summary>Cloud worlds: their scenes serve as places (system "clouds", phase D).</summary>
public interface IClouds : IGameSystem
{
    ISite? Scene(string id);
}

/// <summary>What the story needs of the picture of the ship (system "shipView").</summary>
public interface IShipView : IGameSystem
{
    /// <summary>Electric power on board, 0…1; values in between show the self-test of the screens.</summary>
    void Power(double k);
}

/// <summary>What radio and receiver need of the sound (system "sound").</summary>
public interface ISound : IGameSystem
{
    void PreloadVoice(IReadOnlyList<string> ids);
    /// <summary>Speaks a line. The result comes when it starts: its length in s, or 0 if there is no recording.</summary>
    GameTask<double> Voice(string id);
    void StopVoice();
    /// <summary>One heartbeat in the Listener.</summary>
    void Pulse(int voices, double level);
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
