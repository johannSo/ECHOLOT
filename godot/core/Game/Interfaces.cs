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
    /// <summary>Share 0…1 of the sun that distant mountains leave free at a true position (dust ring, own light of places).</summary>
    double SunLit(in DVec3 pos) => 1;
}

public sealed record PromptOpts(string? Key = null, double? Progress = null)
{
    /// <summary>Now is the moment: the line stands out.</summary>
    public bool Hot { get; init; }
    /// <summary>Stands there also in a wide picture, while the rest of the display is hidden.</summary>
    public bool Film { get; init; }
}

/// <param name="Pos">True position, or null while there is nothing to mark.</param>
/// <param name="Label">Text beside the marker.</param>
/// <param name="Kind">See <see cref="IUi"/>.</param>
/// <param name="MinDist">Hidden when closer than this, in m.</param>
/// <param name="Edge">Stays at the edge of the picture when outside; null = all kinds except "poi" and "life".</param>
/// <param name="Bare">Only a direction, without the distance.</param>
public sealed record MarkerDef(Func<DVec3?> Pos, string Label, string Kind, double MinDist = 0, bool? Edge = null, bool Bare = false)
{
    /// <summary>A label that changes, instead of Label. Asked every frame: return finished texts, build none.</summary>
    public Func<string>? Caption { get; init; }
    /// <summary>Kind "gauge": what the ring around the place shows now.</summary>
    public Func<MarkerGauge>? Gauge { get; init; }
    /// <summary>Kind "crew": colour of the person, "#rrggbb".</summary>
    public string? Color { get; init; }
    public string Text => Caption?.Invoke() ?? Label;
    /// <summary>Stays at the edge of the picture when the place is outside.</summary>
    public bool AtEdge => Edge ?? Kind is not ("poi" or "life");
}

/// <summary>Ring around a marker of the kind "gauge" (Gauge in src/ui/markers.ts).</summary>
/// <param name="P">How far the beam has got, 0…1.</param>
/// <param name="On">The beam works now.</param>
/// <param name="N">Hits so far, and Of = needed ones.</param>
/// <param name="R">Radius of the target in m.</param>
public readonly record struct MarkerGauge(double P, bool On, int N, int Of, double R);

public sealed record ChoiceOption(string Id, string Label, string? Detail = null);

/// <summary>What the story and the systems show. Kinds: objective markers "goal", "ship", "poi", "life", "target"; notes "info", "warn", "log".</summary>
public interface IUi : IGameSystem
{
    void Subtitle(string who, string text, double seconds);
    void Objective(string? text, string? hint = null);
    void Prompt(string id, string? text, PromptOpts? opts = null);
    /// <summary>With a crew: how many want to hear the rest no longer, "1 of 2"; null = nobody.</summary>
    void SkipVotes(string? votes) { }
    void Marker(string id, MarkerDef? marker);
    void Notify(string text, string kind = "info");
    GameTask Title(string big, string? small = null, double seconds = 5);
    GameTask<string> Choice(string question, IReadOnlyList<ChoiceOption> options);
    /// <summary>Takes an option of the open choice, as if the player had clicked it (for the bot).</summary>
    void Pick(string id) { }
    /// <summary>All markers that are set now, also those whose place is not known at the moment (for the bot).</summary>
    IEnumerable<MarkerDef> Markers => [];
    GameTask Fade(double to, double seconds, DVec3? color = null);
    void Letterbox(bool on);
    void Hud(bool visible);
    GameTask Credits();
    void OpenMap();
    void OpenLog(string? id = null);
    bool MenuOpen { get; }
    /// <summary>A subtitle stands in the picture.</summary>
    bool Talking => false;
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
    /// <summary>Climbs aboard, from wherever the player stands.</summary>
    GameTask Enter() => GameTask.Completed;
    /// <summary>Is just getting in or out.</summary>
    bool Busy => false;
}

/// <summary>What guide, bot and story need of the system "dive" (src/game/dive.ts): the world below the ice of Europa.</summary>
public interface IDive : IGameSystem
{
    /// <summary>Position in the axes of the dive.</summary>
    DVec3 Pos { get; }
    DVec3 Vel => DVec3.Zero;
    DQuat Quat => DQuat.Identity;
    bool Lamp
    {
        get => false;
        set { }
    }
    /// <summary>The capsule is on its way or in the water.</summary>
    bool Active => false;
    /// <summary>The descent; completes when the capsule can be steered.</summary>
    GameTask Begin() => GameTask.Completed;
    /// <summary>Co-op: the same, and afterwards the player stands there; null = where they are now.</summary>
    GameTask Begin(DVec3? from) => Begin();
    /// <summary>Is just melting its way down.</summary>
    bool Descends => false;
    /// <summary>Water below the capsule, in m.</summary>
    double FloorDistance => 0;
    /// <summary>Middle of a singer, in the axes of the dive.</summary>
    DVec3? SingerAt(int i) => null;
    /// <summary>The singers answer with light, after so many seconds.</summary>
    void Answer(double delay) { }
    /// <summary>The way back up; completes when the player stands on the ice again.</summary>
    GameTask End() => GameTask.Completed;
    /// <summary>Places in the axes of the dive: graze, singer, nereus, shaft. Some of them move.</summary>
    DVec3? Anchor(string name) => null;
    /// <summary>Sends out a sonar ping.</summary>
    void Ping() { }
    /// <summary>Methods of the scene by name: approach, procession, lightNereus (on), reveal. Unknown names do nothing.</summary>
    object? Call(string api, params object?[] args) => null;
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
    /// <summary>Somebody is talking on the radio, or a line is waiting.</summary>
    bool RadioBusy => false;
    /// <summary>What the script wants to be looked at now (true position; lookPos in the browser version), or null.</summary>
    DVec3? LookAt => null;

    // For the parts of the crew (src/crew)

    /// <summary>A story is being played, also while it is loading a stage.</summary>
    bool Running => false;
    /// <summary>Where the ship shall land.</summary>
    Func<DVec3?>? LandTarget => null;
    /// <summary>Id of the place the crew has to land at (landPlace in src/story/story.ts), or null.</summary>
    string? LandPlace => null;
    /// <summary>Seconds the story has been waiting for a ship that gets no closer to its target (bord.stuck).</summary>
    double Stuck => 0;
}

/// <summary>What guide, bot and story need of the system "ice" (src/game/ice.ts).</summary>
public interface IIce : IGameSystem
{
    /// <summary>"aus", "läuft", "pause" or "fertig".</summary>
    string State { get; }
    /// <summary>Only the hull is protected, nothing is collected.</summary>
    bool Shield { get; }
    /// <summary>Switches the aiming autopilot on or off.</summary>
    void Assist();
    /// <summary>The most urgent piece (true position), or null.</summary>
    DVec3? Target => null;
    /// <summary>The last piece is gone, the collector fills up in peace.</summary>
    bool Tail => false;
    /// <summary>Line of keys for the objective.</summary>
    string Hint => "";
    /// <summary>How full the collector is, 0…1.</summary>
    double Sample => 0;
    /// <summary>How often the hull was hit.</summary>
    int Hits => 0;
    /// <summary>The ice comes. center: middle of the plume (true position).</summary>
    /// <param name="center">Whoever leaves its surroundings gets a break.</param>
    /// <param name="shield">Only protect the hull for so many seconds, 0 = fill the collector.</param>
    void Begin(Func<DVec3?> center, double shield = 0) { }
    void End() { }
}

/// <summary>What the story needs of the system "jolts" (src/game/jolts.ts): two close strokes of lightning on Jupiter.</summary>
public interface IJolts : IGameSystem
{
    bool Armed { get; }
    /// <summary>Strokes since <see cref="Arm"/>.</summary>
    int Count { get; }
    void Arm();
    void Disarm();
    /// <summary>Co-op: somebody has changed the fuse, the power comes back so many seconds sooner.</summary>
    void Sooner(double seconds) { }
    /// <summary>Co-op: a stroke at this place (true position), for the whole crew at once; the cockpit stays dark for so many seconds.</summary>
    void Hit(in DVec3 at, double dark = 1.5) { }
}

/// <summary>What the story needs of the system "storm" (src/game/storm.ts): the gust front on Titan and a mast with three anchors.</summary>
public interface IStorm : IGameSystem
{
    /// <summary>"aus", "zieht auf", "da" or "vorbei".</summary>
    string Phase { get; }
    /// <summary>Seconds until the front arrives, then 0.</summary>
    double Left { get; }
    /// <summary>The mast lies on the ground.</summary>
    bool Fallen { get; }
    /// <summary>Anchor that has to be set again after the mast has fallen.</summary>
    int? Loose => null;
    /// <summary>The storm is over, the mast stands and no anchor is loose.</summary>
    bool Done { get; }
    /// <summary>Points on the ground of the three anchors (true positions); empty before the storm.</summary>
    IReadOnlyList<DVec3> Anchors { get; }
    /// <summary>Which of the three anchors hold.</summary>
    IReadOnlyList<bool> Fixed { get; }
    /// <summary>The mast stands: the clock runs.</summary>
    /// <param name="mast">Foot of the mast (true position).</param>
    /// <param name="seconds">Until the front arrives; null = as in the story.</param>
    /// <param name="post">Name of the post in the save game; null = "titan".</param>
    void Begin(in DVec3 mast, double? seconds = null, string? post = null);
    /// <summary>Anchor i is set. False if that is impossible now.</summary>
    bool Set(int i);
    /// <summary>Pulls the mast up again. False if it does not lie.</summary>
    bool Raise();
    /// <summary>The story is done with it: the storm dies down, everything stays standing.</summary>
    void End();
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

/// <summary>What guide and story need of the system "posts" (src/game/posts.ts).</summary>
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
    /// <summary>Takes a post down.</summary>
    void Take(string id) { }
    /// <summary>Co-op: moves a post to another place (degrees, heading, height above the terrain).</summary>
    void Shift(string id, double lat, double lon, double heading, double height) { }
    /// <summary>Co-op: whoever carries hears badly now, because somebody else can listen ahead.</summary>
    bool Aided => false;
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
/// <param name="Leash">How far it drives from its place in m, null = 30.</param>
public sealed record MachineOrder(string Id, string Body, int Need, bool Fixed = false, double? Near = null, Func<DVec3?>? At = null, Func<bool>? Wait = null, double? Leash = null);

/// <summary>A prospector, as the story sees it.</summary>
public interface IMachine
{
    string Id { get; }
    DVec3 Pos { get; }
    /// <summary>True position of the mouth of the horn.</summary>
    DVec3 Horn { get; }
    /// <summary>Direction of the ground below it.</summary>
    DVec3 Nrm { get; }
    /// <summary>Where it drives and strikes.</summary>
    DVec3 Fwd { get; }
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

/// <summary>What guide and story need of the system "machines" (src/game/machines.ts).</summary>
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

/// <summary>The globe of a world of clouds, as others see it.</summary>
public interface IGasView
{
    string Id { get; }
    GasLook Look { get; }
    /// <summary>Height of the camera above the visible clouds in m, up to date while the globe is drawn.</summary>
    double Height { get; }
    /// <summary>The clouds draw what is below them themselves: no globe while they work on this body.</summary>
    bool HideGlobe { get; set; }
    /// <summary>The map is loaded; the clouds take their colours from it.</summary>
    bool HasMap => true;
    /// <summary>Optical depth of the rings at a distance from the axis in m; 0 beside them and as long as they are not loaded.</summary>
    double RingDepth(double r);
}

/// <summary>Worlds of clouds from outside: Jupiter, Saturn, Uranus, Neptune, Venus (system "gas", src/render/gas.ts).</summary>
public interface IGas : IGameSystem
{
    IGasView? View(string id);
}

/// <summary>One flash of lightning in the clouds (flashes in src/render/clouds.ts).</summary>
public sealed class CloudFlash
{
    /// <summary>True position.</summary>
    public DVec3 Pos;
    /// <summary>Strength now: luminance in the core.</summary>
    public double W;
    /// <summary>Seconds since the stroke.</summary>
    public double T = 9;
    /// <summary>Greatest strength, and how it flickers.</summary>
    public double Amp, Seed;
}

/// <summary>Cloud worlds: their scenes serve as places (system "clouds").</summary>
public interface IClouds : IGameSystem
{
    /// <summary>The body whose clouds are drawn as a volume, or null.</summary>
    string? Id => null;
    /// <summary>How much of the volume is there, 0…1; the rest is the globe.</summary>
    double Fade => 0;
    /// <summary>How dense they are at the camera, 0…1.</summary>
    double Here => 0;
    /// <summary>Range of sight at the camera in m.</summary>
    double Visibility => 1e6;
    ISite? Scene(string id);
    /// <summary>The two flashes of lightning of the clouds, always the same objects; null = none here.</summary>
    IReadOnlyList<CloudFlash>? Flashes => null;
    /// <summary>The dark streaks in the clouds of Venus, or null.</summary>
    IVenusStreaks? Streaks => null;
}

/// <summary>Dark streaks of the absorber at about 53 km (clouds.venusStreaks in src/render/clouds.ts). Positions are true ones at Venus.</summary>
public interface IVenusStreaks
{
    /// <summary>Middle of the nearest streak, or null.</summary>
    DVec3? Nearest(in DVec3 pos);
    /// <summary>Middles of the nearest streaks, the nearest one first, at most so many.</summary>
    IReadOnlyList<DVec3> Nearest(in DVec3 pos, int count);
    /// <summary>So many metres further along the streak at pos.</summary>
    DVec3 Along(in DVec3 pos, double metres);
    /// <summary>0…1.</summary>
    double Strength(in DVec3 pos);
}

/// <summary>What story, sound and ice need of the plumes on Enceladus, Io and Triton (system "plumes", src/render/plumes.ts).</summary>
public interface IPlumes : IGameSystem
{
    /// <summary>Density at a true position, 0…1.</summary>
    double Density(in DVec3 pos);
    /// <summary>Density at the camera, 0…1.</summary>
    double Here { get; }
    /// <summary>Direction to the nearest strong jet on Enceladus.</summary>
    DVec3 NearestJet(in DVec3 pos);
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
    /// <summary>Three blows of a prospector out of the distance (sound.action.knocks).</summary>
    void Knocks(in DVec3 pos) { }
}

/// <summary>Something that can be used with F. Pos gives the true position, or null while it does not exist.</summary>
public sealed record Interactable(string Id, Func<DVec3?> Pos, double Radius, Func<string> Label, Action Use)
{
    /// <summary>Seconds the key has to be held, 0 = a press is enough. May change while it is held: together it goes faster.</summary>
    public double Hold { get; set; }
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

/// <summary>What suit, machines and places need of the system "rocks" (src/render/rocks.ts).</summary>
public interface IRocks : IGameSystem
{
    /// <summary>Pushes an upright figure of this radius out of the rocks and takes the speed towards them away.</summary>
    void Push(ref DVec3 pos, ref DVec3 vel, in DVec3 up, double radius);
    /// <summary>Rocks from 0.3 m in diameter within radius, the nearest first. The next call reuses the list.</summary>
    IReadOnlyList<RockHit> Nearest(in DVec3 pos, double radius) => [];
    /// <summary>Keeps a circle free of scattered rocks until Include is called with it. Survives a change of the body.</summary>
    RockCircle Exclude(in DVec3 center, double radius) => new(center, radius);
    void Include(RockCircle circle) { }
}

/// <summary>The renderer's part of a frame; null in tests without graphics.</summary>
public interface IFrameHost
{
    /// <summary>The camera is fixed: light, shadows. Runs before all Late.</summary>
    void CameraFixed(double real);
    /// <summary>After all Late: terrain, sky, picture.</summary>
    void FrameDone(double real);
}
