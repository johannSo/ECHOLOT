using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>Jobs that are offered until the stage ends or <see cref="Stop"/> (jobs() in src/story/crew/jobs.ts). Made by <see cref="Jobs.Start"/>.</summary>
public sealed class JobList
{
    private readonly record struct Word(double T, Func<string?> Text);

    private readonly CrewCtx c;
    private readonly GameCore g;
    private readonly Flight? _flight;
    private readonly List<Job> _all;
    private readonly Dictionary<string, double> _done = [];
    private readonly Queue<Word> _words = [];
    private Job? _was;
    private bool _stopped, _looks;
    private double _pick, _calm, _held;
    /// <summary>Label and step of the bar that stands there.</summary>
    private string _shown = "";
    private double _step = -1;
    /// <summary>Seconds the running job has been there, and how far it is; seconds without own work.</summary>
    private double _age, _part, _free;

    internal JobList(CrewCtx ctx, IEnumerable<Job?> jobs)
    {
        c = ctx;
        g = ctx.G;
        _flight = g.Get<Flight>("flight");
        _all =
        [
            .. jobs.OfType<Job>(), Sterne.Stars(c), Sterne.Depth(c),
            Sterne.Stars(c) with { Id = "stern_p", At = JobAt.Pilot, When = () => g.Mode == "cruise" || (g.Mode == "flight" && g.Ship.Landed) },
        ];
        c.Bg(Run());
    }

    public Job? Current { get; private set; }

    /// <summary>At once: right after it a new group can begin.</summary>
    public void Stop()
    {
        _stopped = true;
        Show(null);
    }

    public void Add(params IEnumerable<Job> jobs) => _all.AddRange(jobs);

    private async GameTask Run()
    {
        try
        {
            await c.Until(Step);
        }
        finally
        {
            var had = Current;
            had?.OnEnd?.Invoke();
            had?.End?.Invoke();
            Current = null;
            Gaze();
            if (had is not null)
            {
                _shown = "x";
                Bar(null);
                // Otherwise the work of the next group may stand there already.
                if (!c.Ended)
                {
                    c.Marker("job", null);
                    c.Work(null);
                }
            }
        }
    }

    private bool Step()
    {
        var dt = c.S.Dt;
        LookAround();
        Gaze();
        _calm = c.S.Radio.Busy ? 0 : _calm + dt;
        _free = Current is not null ? 0 : _free + dt;
        Say();
        if (_stopped)
        {
            Show(null);
            return _words.Count == 0;
        }
        if (!c.Open)
        {
            Show(null);
            return false;
        }
        var at = Here();
        var nr = at == JobAt.Head ? Math.Max(0, c.Job - 1) : c.Rank;
        if ((_pick -= dt) <= 0 || Current is null || !Fits(Current, at, nr)) Choose(at, nr);
        // What stands above the actual objective makes room after a while.
        if (Current != _was)
        {
            _was = Current;
            _held = 0;
        }
        else if (Current is { Over: true } over && !c.Free && (_held += dt) > 45)
        {
            _done[over.Id] = g.Time;
            Show(null);
            return false;
        }
        if (Current is { } job) Do(job, dt);
        return false;
    }

    private void Do(Job job, double dt)
    {
        var p = job.Step(dt);
        _age += dt;
        _part = p;
        Bar(MathX.Clamp(p, 0, 1));
        if (p < 1) return;
        _done[job.Id] = g.Time;
        if (job.Word is not null) _words.Enqueue(new Word(g.Time, job.Word));
        Show(null);
        _pick = 0;
        job.OnDone?.Invoke();
        job.Done?.Invoke();
    }

    /// <summary>The sentences about finished jobs, one after the other, while nobody speaks.</summary>
    private void Say()
    {
        if (_words.Count == 0 || _calm <= 0.6) return;
        var word = _words.Dequeue();
        _calm = -2.5;
        if (g.Time - word.T < 30 && word.Text() is { Length: > 0 } text) c.Notify(text);
    }

    private JobAt Here() =>
        g.Mode == "dive" ? JobAt.Dive : c.Out || g.Mode == "eva" ? JobAt.Foot : c.Crew.Pilot ? JobAt.Pilot : JobAt.Head;

    private bool Fits(Job j, JobAt at, int nr)
    {
        if (c.Crew.Repair.Busy && !j.IsFirst) return false;
        if (!c.Free && !(j.Over && j.IsFor(nr))) return false;
        if (j.At != at) return false;
        if (_done.TryGetValue(j.Id, out var done) && !(j.Again is { } again && g.Time - done > again)) return false;
        if (j.Only && !j.IsFor(nr)) return false;
        if (j.Lull > 0 && j != Current && _free <= j.Lull) return false;
        return j.Ready;
    }

    private void Choose(JobAt at, int nr)
    {
        _pick = 0.5;
        Job? best = null;
        var least = 1e9;
        // What has been begun may be finished: only something more important takes it away, otherwise only if nobody touches it for 14 s.
        var grip = _age < 14 || _part > 0.12;
        for (var i = 0; i < _all.Count; i++)
        {
            var j = _all[i];
            if (!Fits(j, at, nr)) continue;
            var first = j.IsFirst;
            double score = i + (first ? -100 : 0) + (j.Last ? 300 : 0) + (j.IsFor(nr) ? 0 : 200) - (j == Current ? 60 : 0);
            if (j == Current && !first && grip) score = Math.Min(score, -50);
            if (score >= least) continue;
            least = score;
            best = j;
        }
        Show(best);
    }

    private void Show(Job? job)
    {
        if (job == Current) return;
        if (Current is { } old)
        {
            Bar(null);
            old.OnEnd?.Invoke();
            old.End?.Invoke();
            if (old.Mark is not null && !c.Ended) c.Marker("job", null);
        }
        Current = job;
        _age = _part = 0;
        if (job is null)
        {
            c.Work(null);
            return;
        }
        job.OnBegin?.Invoke();
        job.Begin?.Invoke();
        c.Work(new CrewCtx.Shown(job.Goal, job.Text, job.Hint));
        if (job.Mark is { } m) c.Marker("job", m.Pos, m.Label, m.Kind, m.Min, true, m.Bare);
    }

    private void Bar(double? p)
    {
        if (p is null || Current?.Bar is not { } label)
        {
            if (_shown.Length > 0) c.Ui?.Prompt("job", null);
            _shown = "";
            _step = -1;
            return;
        }
        var step = MathX.Round(p.Value * 40);
        if (step == _step && ReferenceEquals(label, _shown)) return;
        _step = step;
        _shown = label;
        c.Ui?.Prompt("job", label, new PromptOpts(null, p));
    }

    /// <summary>On the ground the mouse turns the head of whoever sits at the controls, as long as they look for something.</summary>
    private void Gaze()
    {
        var on = Current is { At: JobAt.Pilot } && g.Mode == "flight" && g.Ship.Landed;
        if (_flight is null || on == _looks) return;
        _looks = on;
        _flight.FreeLook = on;
    }

    /// <summary>During the cruise nobody has to steer: the pilot looks around like the others.</summary>
    private void LookAround()
    {
        if (g.Mode != "cruise" || !c.Crew.Pilot || _flight is not { Cam: "cockpit" } || c.Ui?.MenuOpen == true) return;
        var (x, y) = g.Input.Look();
        _flight.Head.Yaw = MathX.Clamp(_flight.Head.Yaw - x * 0.9, -2.7, 2.7);
        _flight.Head.Pitch = MathX.Clamp(_flight.Head.Pitch - y * 0.9, -1.2, 1.1);
    }
}
