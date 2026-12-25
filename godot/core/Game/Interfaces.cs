using Echolot.Core.Maths;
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

public sealed record MarkerDef(Func<DVec3?> Pos, string Label, string Kind, double MinDist = 0, bool Edge = false, bool Bare = false);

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
}

/// <summary>The renderer's part of a frame; null in tests without graphics.</summary>
public interface IFrameHost
{
    /// <summary>The camera is fixed: light, shadows. Runs before all Late.</summary>
    void CameraFixed(double real);
    /// <summary>After all Late: terrain, sky, picture.</summary>
    void FrameDone(double real);
}
