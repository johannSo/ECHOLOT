using System.Diagnostics;
using System.Globalization;
using Godot;

namespace Echolot.Game;

/// <summary>
/// Notes long frames of a bot run, and which pipelines the engine compiled in them (--autoplay … --watch). Canvas, mesh and
/// surface: when something is loaded or first becomes visible; draw: too late, the picture waited; specialization: in the
/// background, a slower general pipeline draws until it is there.
/// </summary>
public sealed partial class FrameWatch(GameSession session) : Node
{
    /// <summary>A frame from this duration on is listed, in ms.</summary>
    private const double Long = 50;

    private static readonly (string Name, RenderingServer.RenderingInfo Info)[] Sources =
    [
        ("canvas", RenderingServer.RenderingInfo.PipelineCompilationsCanvas), ("mesh", RenderingServer.RenderingInfo.PipelineCompilationsMesh),
        ("surface", RenderingServer.RenderingInfo.PipelineCompilationsSurface), ("draw", RenderingServer.RenderingInfo.PipelineCompilationsDraw),
        ("specialization", RenderingServer.RenderingInfo.PipelineCompilationsSpecialization),
    ];

    private readonly ulong[] _seen = new ulong[Sources.Length], _atStart = new ulong[Sources.Length];
    private readonly List<double> _frames = [];
    private long _last;
    private bool _playing;

    public override void _Process(double delta)
    {
        var now = Stopwatch.GetTimestamp();
        var ms = _last == 0 ? 0 : Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds;
        _last = now;
        var made = "";
        for (var i = 0; i < Sources.Length; i++)
        {
            var count = RenderingServer.GetRenderingInfo(Sources[i].Info);
            if (count != _seen[i]) made += $" {Sources[i].Name} {count - _seen[i]}";
            _seen[i] = count;
        }
        if (!session.Loaded) return;
        if (!_playing)
        {
            _playing = true;
            _seen.CopyTo(_atStart, 0);
            foreach (var name in (string[])["surface", "surfaceReady", "site", "touchdown", "liftoff"])
                session.G.Events.On(name, _ => GD.Print(string.Create(CultureInfo.InvariantCulture, $"EVENT {session.G.Time,8:0.0}  {name}")));
            return;
        }
        _frames.Add(ms);
        if (ms < Long && !made.Contains("draw")) return;
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"FRAME {session.G.Time,8:0.0}  {session.Story.Step}/{session.Story.Stage?.Id} {session.G.Mode}: {ms:0} ms{(made.Length > 0 ? ", pipelines:" + made : "")}, collections {GC.CollectionCount(2)}"));
    }

    public void Summary()
    {
        if (_frames.Count == 0) return;
        _frames.Sort();
        double At(double q) => _frames[(int)(q * (_frames.Count - 1))];
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"FRAMES {_frames.Count}: median {At(0.5):0.0} ms, 99 % {At(0.99):0.0}, 99.9 % {At(0.999):0.0}, longest {_frames[^1]:0} ms; {_frames.Count(f => f > 100)} over 100 ms"));
        GD.Print("PIPELINES while playing: " + string.Join(", ", Sources.Select((s, i) => $"{s.Name} {_seen[i] - _atStart[i]} (loading {_atStart[i]})")));
    }
}
