using System.Runtime.InteropServices;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.AudioOut;

/// <summary>
/// The way of the sound out of the program: a thread of its own calculates the mixer about 60 ms ahead and hands it to the engine.
/// Sound cards that take a lot at once (Bluetooth, for one) get more: every time there was too little, the lead grows.
/// If nothing takes the sound (no sound card, or it went away), time follows the game instead, and as soon as something takes it
/// again, it is heard. Owns the <see cref="AudioEngine"/>; both end with the session.
/// </summary>
public sealed partial class MixerOutput : AudioStreamPlayer
{
    /// <summary>Samples ready for the sound card: 60 ms at first, 160 ms at most, 20 ms more after every shortage.</summary>
    private const int Least = 2880, Most = 7680, More = 960;
    private const int Part = 480;
    /// <summary>Nobody has taken a sample for so many ms: there is no output.</summary>
    private const double LongestWait = 250;
    /// <summary>s between two looks at the delay of the sound card, which costs time.</summary>
    private const double LatencyEvery = 2;

    private readonly Action<string, Exception?> _warn;
    private AudioStreamGeneratorPlayback? _playback;
    private System.Threading.Thread? _thread;
    private volatile bool _stop;
    private volatile Exception? _failed;
    private double _nextLatency;
    private int _capacity, _shortages, _ahead = Least;
    private long _rendered;

    /// <summary>
    /// Without a sound card Godot plays into nothing, but in real time. Normally the game does not wait for that; a check without
    /// sound card uses it to test this class.
    /// </summary>
    public static bool UseDummy { get; set; }

    public AudioEngine Engine { get; }
    /// <summary>How often the sound card got nothing because the thread was late.</summary>
    public int Shortages => Volatile.Read(ref _shortages);
    /// <summary>Samples that are kept ready.</summary>
    public int Ahead => Volatile.Read(ref _ahead);
    /// <summary>Samples calculated so far.</summary>
    public long Rendered => Volatile.Read(ref _rendered);

    private sealed class Loader : IWorkRunner
    {
        public GameTask<T> Run<T>(Func<T> work) => Assets.Run(work);
    }

    public MixerOutput(uint seed, Action<string, Exception?> warn)
    {
        _warn = warn;
        var files = new VorbisFiles(Assets.Bytes, new Loader());
        // Its own row of random numbers: the story must not depend on how fast sounds load.
        Engine = new AudioEngine(files, AudioManifest.Parse(files.Text("audio/manifest.json")), new Rng(seed ^ 0x5011d), warn);
    }

    public override void _Ready()
    {
        if (AudioServer.GetDriverName() == "Dummy" && !UseDummy) return;
        Stream = new AudioStreamGenerator { MixRateMode = AudioStreamGenerator.AudioStreamGeneratorMixRate.Custom, MixRate = Dsp.Rate, BufferLength = (float)(Most + Part) / Dsp.Rate };
        Play();
        _playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
        if (_playback is null)
        {
            _warn("[audio] no output", null);
            return;
        }
        _capacity = _playback.GetFramesAvailable();
        _thread = Assets.Thread("Sound", ThreadPriority.Highest, Work);
    }

    public override void _Process(double delta)
    {
        if (_failed is { } e)
        {
            _failed = null;
            _warn("[audio] the sound has stopped", e);
        }
        if (_thread is null || (_nextLatency -= delta) > 0) return;
        _nextLatency = LatencyEvery;
        Engine.OutputLatency = AudioServer.GetOutputLatency() + (double)Ahead / Dsp.Rate;
    }

    private void Work()
    {
        try
        {
            Loop(_playback!);
        }
        catch (Exception e)
        {
            _failed = e;
        }
        Engine.Clock = ClockSource.Game;
    }

    /// <summary>The sound thread. Allocates nothing.</summary>
    private void Loop(AudioStreamGeneratorPlayback playback)
    {
        var part = new Vector2[Part];
        var taken = Time.GetTicksMsec();
        var before = 0;
        while (!_stop && !Assets.Stopping)
        {
            var ready = _capacity - playback.GetFramesAvailable();
            if (ready < before)
            {
                taken = Time.GetTicksMsec();
                if (ready <= 0 && Engine.Clock == ClockSource.Output)
                {
                    Interlocked.Increment(ref _shortages);
                    Volatile.Write(ref _ahead, Math.Min(Most, _ahead + More));
                }
                Engine.Clock = ClockSource.Output;
            }
            else if (Time.GetTicksMsec() - taken > LongestWait)
            {
                Engine.Clock = ClockSource.Game;
            }
            // Not before the game has built the mixer
            while (ready < _ahead && Engine.Mixer is { } mixer)
            {
                mixer.Render(MemoryMarshal.Cast<Vector2, float>(part.AsSpan()));
                if (!playback.PushBuffer(part.AsSpan())) break;
                Interlocked.Add(ref _rendered, Part);
                ready += Part;
            }
            before = ready;
            System.Threading.Thread.Sleep(4);
        }
    }

    public override void _ExitTree()
    {
        _stop = true;
        _thread?.Join(500);
        _thread = null;
        Stop();
        _playback = null;
        Engine.Dispose();
    }
}
