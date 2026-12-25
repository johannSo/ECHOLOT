using System.Reflection;
using Echolot.Core;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Game.AudioOut;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The game as <see cref="GameSession"/> builds it, with the real sound and its output, but without picture, interface and terrain:
/// for checks that run without a graphics card. The bot plays, in real time.
/// </summary>
internal sealed class SoundSession
{
    /// <summary>Hands every call on to the engine and counts what was played.</summary>
    private class Ear : DispatchProxy
    {
        public IAudioEngine Engine = null!;
        public Dictionary<string, int> Played = null!;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name is nameof(IAudioEngine.Play) or nameof(IAudioEngine.Voice) or nameof(IAudioEngine.SetMusic) && args![0] is string id) Played[id] = Played.GetValueOrDefault(id) + 1;
            return method.Invoke(Engine, args);
        }
    }

    /// <summary>Smooth balls instead of worlds.</summary>
    private sealed class Balls(GameCore g) : IFrameHost
    {
        public void CameraFixed(double real)
        {
            var b = g.World.Ref;
            var near = b.Landable && g.World.Camera.Length < b.R * 9;
            if (near == (g.SurfaceId == b.Id)) return;
            g.Terrain = near ? new Ball(b.R) : null;
            g.SurfaceId = near ? b.Id : null;
            g.SurfaceReady = near;
            if (!near) return;
            g.Events.Emit("surface", b.Id);
            g.Events.Emit("surfaceReady", b.Id);
        }

        public void FrameDone(double real) { }
    }

    private sealed class Ball(double r) : ITerrain
    {
        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel => null;
        public double HeightAt(in DVec3 dir) => 0;
        public double Altitude(in DVec3 pos) => pos.Length - r;
        public DVec3 NormalAt(in DVec3 pos, double eps) => pos.Normalized();
    }

    private readonly MixerOutput _output;

    public GameCore G { get; }
    public Sound Sound { get; }
    public AudioEngine Engine => _output.Engine;
    public MixerOutput Output => _output;
    /// <summary>How often every sound, line and piece of music was asked for.</summary>
    public Dictionary<string, int> Played { get; } = [];
    public int Steps { get; private set; }

    public SoundSession(Node root, BotOptions options, Action<string, Exception?> warn)
    {
        const uint seed = 1;
        G = new GameCore(new MemoryStorage(), seed) { Warn = warn };
        G.Host = new Balls(G);
        G.Add(new Cruise(G));
        G.Add(new Guide(G));
        G.Add(new Flight(G));
        G.Add(new Eva(G));
        _output = new MixerOutput(seed, warn) { Name = "Output" };
        var ear = DispatchProxy.Create<IAudioEngine, Ear>();
        ((Ear)(object)ear).Engine = _output.Engine;
        ((Ear)(object)ear).Played = Played;
        Sound = G.Add(new Sound(G, ear, new Rng(seed ^ 0x5011e)));
        root.AddChild(_output);
        G.Add(new Interact(G));
        G.Add(new Scan(G));
        G.Add(new Receiver(G));
        G.Add(new Machines(G));
        G.Add(new Posts(G));
        G.Add(new IceFight(G));
        G.Add(new Jolts(G));
        G.Add(new Storm(G));
        G.Add(new Logbook(G));
        var story = G.Add(new StorySystem(G));
        _ = G.Init();
        G.Tasks.Run();
        G.Events.On("step", _ => Steps++);
        G.SetMode("flight");
        _ = new Bot(G, story).Run(options);
    }

    /// <summary>Counts from here on.</summary>
    public void Forget()
    {
        Played.Clear();
        Steps = 0;
    }

    /// <summary>As when a session leaves the tree.</summary>
    public void Close()
    {
        Sound.Dispose();
        _output.QueueFree();
    }
}
