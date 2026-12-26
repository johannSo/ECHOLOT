using Echolot.Core.Crew;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>The camera, a true position in reference axes. Exactly one system writes it per frame.</summary>
public sealed class ViewState
{
    public DVec3 Pos = new(0, 0, 2e7);
    public DQuat Quat = DQuat.Identity;
    public double Fov = 62, Near = 0.05;
    /// <summary>What the fine shadows are centred on (true position), if FocusOn.</summary>
    public DVec3 Focus;
    public bool FocusOn;
    /// <summary>
    /// Half extent of the finest shadow map in m (extents[0] in src/render/csm.ts): 2.5 in the cockpit, 12.5 outside the ship,
    /// 9 on foot. The picture of the ship sets it.
    /// </summary>
    public double FineShadows = 9;
}

/// <summary>
/// One of the two spotlights. Position and target are relative to the camera; intensity in the unit of the sun times m²,
/// 0 = off. Angle is half the opening in rad.
/// </summary>
public sealed class Lamp
{
    public DVec3 Position, Target;
    public DVec3 Color = DVec3.One;
    public double Intensity, Angle = 0.5, Penumbra = 0.6;
}

/// <summary>
/// Port of the part of src/core/game.ts that has nothing to do with graphics: systems, modes, reference body and the
/// order of a frame. Modes: boot, menu, flight, cruise, eva, dive, cinematic.
/// </summary>
public class GameCore
{
    /// <summary>Every change makes a new list: a running frame ends with the systems it began with.</summary>
    private List<IGameSystem> _systems = [];

    public WorldModel World { get; } = new();
    public Events Events { get; } = new();
    public GameInput Input { get; } = new();
    public ShipState Ship { get; } = new();
    public ViewState View { get; } = new();
    public PipelineState Pipeline { get; } = new();
    public Lamp[] Lamps { get; } = [new(), new()];
    public SceneLight Light { get; } = new();
    public IStorage Storage { get; }
    public Settings Settings { get; }
    /// <summary>Replaces Math.random of the browser version, in the same order of calls.</summary>
    public Rng Rng { get; set; }
    public TaskQueue Tasks { get; } = new();
    public IFrameHost? Host { get; set; }
    public IReadOnlyList<IGameSystem> Systems => _systems;
    /// <summary>The crew, or null in solo play. Set once by <see cref="CrewSystem.Install"/>.</summary>
    public ICrew? Crew { get; internal set; }

    public string Mode { get; private set; } = "boot";
    public bool Paused { get; set; }
    public double TimeScale { get; set; } = 1;
    public int FrameNo { get; private set; }
    /// <summary>Length of this frame in s without pause and slow motion; the sound goes by it.</summary>
    public double RealDt { get; private set; }
    /// <summary>Game time in s. Set only by Step and by whoever draws a recorded moment again.</summary>
    public double Time { get; set; }

    /// <summary>Terrain of SurfaceId; the renderer sets both.</summary>
    public ITerrain? Terrain { get; set; }
    public string? SurfaceId { get; set; }
    public bool SurfaceReady { get; set; }

    /// <summary>Air around the camera, or null; whoever chooses the atmosphere to draw sets it. Its body need not be the reference body.</summary>
    public Atmosphere? Atmos { get; set; }

    /// <summary>Errors that must not stop the game. Tests collect them, the game logs them.</summary>
    public Action<string, Exception?> Warn { get; set; } = (_, _) => { };

    public GameCore(IStorage storage, uint seed)
    {
        Storage = storage;
        Settings = Settings.Load(storage);
        Input.Sensitivity = Settings.Sensitivity;
        Input.InvertY = Settings.InvertY;
        Rng = new Rng(seed);
        Tasks.Unhandled = e => Warn("task", e);
        TaskQueue.Current = Tasks;
        Rhythm.Reset();
    }

    /// <summary>Terrain under the camera's reference body, or null.</summary>
    public ITerrain? Ground => SurfaceId == World.Ref.Id ? Terrain : null;

    public T Add<T>(T system) where T : IGameSystem
    {
        _systems = [.. _systems, system];
        return system;
    }

    /// <summary>Puts a system in front of all others, in place of the one with the same name (the bot plays before the frame).</summary>
    public void AddFirst(IGameSystem system)
    {
        _systems = [system, .. _systems.Where(s => s.Name != system.Name)];
    }

    /// <summary>Puts systems in front of the one with this name, or at the end if there is none.</summary>
    internal void InsertBefore(string name, params IGameSystem[] systems)
    {
        var i = _systems.FindIndex(s => s.Name == name);
        Insert(i < 0 ? _systems.Count : i, systems);
    }

    /// <summary>Puts systems behind the one with this name, or at the end if there is none.</summary>
    internal void InsertAfter(string name, params IGameSystem[] systems)
    {
        var i = _systems.FindIndex(s => s.Name == name);
        Insert(i < 0 ? _systems.Count : i + 1, systems);
    }

    private void Insert(int at, IGameSystem[] systems)
    {
        var list = new List<IGameSystem>(_systems);
        list.InsertRange(at, systems);
        _systems = list;
    }

    /// <summary>System by name, or null if it does not exist (yet) or is something else.</summary>
    public T? Get<T>(string name) where T : class
    {
        foreach (var s in _systems) if (s.Name == name) return s as T;
        return null;
    }

    public IUi? Ui => Get<IUi>("ui");

    public async GameTask Init(Action<int, int, string>? progress = null)
    {
        for (var i = 0; i < _systems.Count; i++)
        {
            progress?.Invoke(i + 1, _systems.Count, _systems[i].Name);
            await _systems[i].Init();
        }
    }

    public void SetMode(string mode)
    {
        if (mode == Mode) return;
        var from = Mode;
        Mode = mode;
        Events.Emit("mode", new ModeChange(from, mode));
    }

    /// <summary>Changes the reference body and converts ship, view and all systems.</summary>
    public void SetRef(string id)
    {
        var from = World.Ref.Id;
        if (from == id) return;
        World.Convert(ref Ship.Pos, ref Ship.Quat, ref Ship.Vel, id);
        World.Convert(ref View.Pos, ref View.Quat, id);
        World.Convert(ref View.Focus, id);
        foreach (var s in _systems) s.OnRef(from, id);
        World.SetRef(id);
        Events.Emit("ref", new RefChange(from, id));
    }

    /// <summary>Distance to the surface: terrain, or ellipsoid.</summary>
    public double Altitude(in DVec3 p)
    {
        if (Ground is not { } terrain) return p.Length - EllipsoidRadius(p);
        var a = p.Length - World.Ref.R;
        return a > 60000 ? a : terrain.Altitude(p);
    }

    public virtual double EllipsoidRadius(in DVec3 p) => EllipsoidRadius(p, World.Ref);

    public static double EllipsoidRadius(in DVec3 p, BodyDef body)
    {
        if (body.Flat == 0) return body.R;
        double s = p.Y / p.Length, q = 1 - body.Flat;
        return body.R / Math.Sqrt(1 + s * s * (1 / (q * q) - 1));
    }

    /// <summary>One frame. real is the time since the last one, at most 0.1 s.</summary>
    public void Step(double real)
    {
        TaskQueue.Current = Tasks;
        FrameNo++;
        RealDt = real;
        var dt = Paused ? 0 : real * TimeScale;
        Time += dt;
        Input.BeginFrame(real);
        if (Mode != "cruise") World.Update(dt);
        // Whoever is hooked in during the frame (a crew) begins with the next one.
        var systems = _systems;
        foreach (var s in systems) s.Update(dt);
        World.Camera = View.Pos;
        if (World.Ref.Id == "sun") World.SunDir = (-View.Pos).Normalized();
        Host?.CameraFixed(real);
        foreach (var s in systems) s.Late(dt);
        Host?.FrameDone(real);
        if (!Paused) Pipeline.AutoBias = Pipeline.ExposureBias;
        Input.EndFrame();
        Tasks.Run();
    }
}
