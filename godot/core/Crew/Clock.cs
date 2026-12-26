using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>
/// Port of src/crew/clock.ts: the shared clock (CREW.md 3.8). A question every 2 s (more often the first eight times); the fastest
/// way there and the fastest way back among 16 count. It is approached with 5 ms per second, and jumps from 250 ms on. The first
/// host counts from zero, a new one goes on with its own clock. The clock never runs back: if the computer of the host has slept, it
/// makes up for the time when it wakes.
/// </summary>
/// <param name="real">Real time in ms; without it only the time of the game counts (tests).</param>
/// <param name="wall">Time of day in ms, goes on while the computer sleeps.</param>
public sealed class Clock(Func<double>? real = null, Func<double>? wall = null)
{
    /// <summary>Way there and way back in s, both with the unknown offset in it.</summary>
    private readonly record struct Trip(double There, double Back);

    /// <summary>A question somebody has asked, and when it came in.</summary>
    private readonly record struct Question(double N, double In);

    private readonly List<Trip> _trips = [];
    private readonly Question?[] _questions = new Question?[CrewTables.Max];
    private double? _last, _wallAt, _want;
    private double _at, _next;
    /// <summary>Number of the last question, and of the last one that is dealt with.</summary>
    private int _n, _dealt;
    private bool _boss;

    /// <summary>Distance to the clock of the host in s.</summary>
    public double Offset { get; private set; }
    /// <summary>At least one answer was heard (or host oneself).</summary>
    public bool Synced { get; private set; }
    /// <summary>Own clock, never jumps.</summary>
    public double Local { get; private set; }

    public void Update(double dt)
    {
        if (real is not null)
        {
            var r = real() / 1000;
            dt = _last is { } last ? Math.Max(0, r - last) : 0;
            _last = r;
        }
        if (wall is not null)
        {
            var n = wall() / 1000;
            var skip = _wallAt is { } was ? n - was - dt : 0;
            _wallAt = n;
            // More than twelve hours: somebody has set the clock.
            if (_boss && skip is > 1 and < 43200) dt += skip;
        }
        Local += dt;
        if (_want is not { } want) return;
        var d = want - Offset;
        if (!Synced || Math.Abs(d) > 0.25) Offset = want;
        else Offset += Math.Max(-0.005 * dt, Math.Min(0.005 * dt, d));
        Synced = true;
    }

    /// <summary>Clock of the crew, s.</summary>
    public double Now() => Math.Max(0, Local + Offset);

    /// <summary>Question for the next packet.</summary>
    public ClockPair Ask()
    {
        if (Local >= _next || _n == 0)
        {
            _n++;
            _at = Local;
            _next = Local + (_trips.Count < 8 ? 0.5 : 2);
        }
        return new ClockPair(_n, MathX.Round(_at * 1000));
    }

    /// <summary>Host: question of a slot heard.</summary>
    public void Asked(int from, ClockPair question)
    {
        if (_questions[from]?.N != question.N) _questions[from] = new Question(question.N, Now());
    }

    /// <summary>Host: answers, the middle between the arrival of the question and now. So the time it lies at the host cancels out.</summary>
    public ClockPair?[] Answers()
    {
        var now = Now();
        var answers = new ClockPair?[_questions.Length];
        for (var i = 0; i < answers.Length; i++)
        {
            if (_questions[i] is { } q) answers[i] = new ClockPair(q.N, MathX.Round((q.In + now) * 5000) / 10);
        }
        return answers;
    }

    public void Forget(int slot) => _questions[slot] = null;

    /// <summary>Answer of the host to the own question.</summary>
    public void Heard(ClockPair? answer)
    {
        if (answer is not { } a || a.N != _n || _dealt == _n) return;
        _dealt = _n;
        if (Local - _at > 3) return;
        var trip = new Trip(a.Ms / 1000 - _at, Local - a.Ms / 1000);
        _trips.Add(trip);
        if (_trips.Count > 16) _trips.RemoveAt(0);
        double there = double.PositiveInfinity, back = double.PositiveInfinity;
        foreach (var t in _trips)
        {
            there = Math.Min(there, t.There);
            back = Math.Min(back, t.Back);
        }
        if (there + back < 0)
        {
            // The clock of the host has jumped.
            _trips.Clear();
            _trips.Add(trip);
            (there, back) = trip;
        }
        _want = (there - back) / 2;
    }

    /// <summary>
    /// New host: go on, measure anew. A question still open no longer counts: the new one hears it only once it leads, and the wait
    /// would look like a long way there.
    /// </summary>
    public void Reset()
    {
        _boss = false;
        _dealt = _n;
        _trips.Clear();
        _next = Local;
        Array.Clear(_questions);
        _want = null;
    }

    /// <summary>Host oneself: the own clock counts.</summary>
    public void Lead()
    {
        Reset();
        _boss = Synced = true;
    }
}
