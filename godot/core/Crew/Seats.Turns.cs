using Echolot.Core.Game;

namespace Echolot.Core.Crew;

/// <summary>Taking turns after every mission (CREW.md 5.6).</summary>
public sealed partial class Seats
{
    // Meaning of the signal "rot": [1, next] proposal of the pilot, [2] keep it as it is, [3, next] now.
    private const double Proposes = 1, Objects = 2, Now = 3;

    private sealed class Rotation
    {
        public required int Next;
        public double T;
        public bool Go;
    }

    /// <summary>So long it is still waited for a good moment to ask, s.</summary>
    private double _pending;
    private string _step = "";
    private Rotation? _rot;
    /// <summary>Proposal I have read: whose, and who shall fly.</summary>
    private (int From, double Next)? _seenRot;
    private readonly List<GameTask> _waiters = [];

    public GameTask Rotate()
    {
        if (Crew.N < 2 || Crew.Fast) return GameTask.Completed;
        _pending = 90;
        var done = new GameTask();
        _waiters.Add(done);
        return done;
    }

    /// <summary>Whoever would fly next.</summary>
    private int? Following()
    {
        if (Holder() is not { } p) return null;
        var active = Crew.Active;
        for (var k = 1; k < 4; k++)
        {
            for (var i = 0; i < active.Count; i++)
            {
                if (active[i] is { Body: null, Away: false, Menu: false, Gap: < 3 } m && m.Slot == (p.Slot + k) % 4) return m.Slot;
            }
        }
        return null;
    }

    private void Finish()
    {
        _pending = 0;
        _rot = null;
        if (_waiters.Count == 0) return;
        GameTask[] all = [.. _waiters];
        _waiters.Clear();
        foreach (var w in all) w.Resolve();
    }

    private void Turn(double dt)
    {
        var signals = Crew.Signals(Signal.Rot);
        var step = Story?.Step ?? "";
        if (step != _step)
        {
            if (_step != "" && step != "" && !Crew.Fast && Crew.N > 1 && Story?.Done != true) _pending = 90;
            _step = step;
        }
        var p = Holder();
        var said = p is not null && signals.TryGetValue(p.Slot, out var v) && v.Length > 0 ? v : null;
        if (Crew.Pilot) Lead(dt, signals, said);
        else Answer(dt, signals, p, said);
    }

    /// <summary>Reads the proposal of the pilot, objects or takes over.</summary>
    private void Answer(double dt, IReadOnlyDictionary<int, double[]> signals, Member? p, double[]? said)
    {
        if (_pending > 0 && (_pending -= dt) <= 0) Finish();
        if (p is null || said is not [Proposes or Now, ..])
        {
            if (_seenRot is not null)
            {
                _seenRot = null;
                Crew.Ui.Withdraw("seat_keep");
                Finish();
            }
            if (signals.ContainsKey(Crew.Me)) Crew.Signal(Signal.Rot, null);
            return;
        }
        var next = said.Length > 1 ? said[1] : double.NaN;
        if (_seenRot is not { } seen || seen.From != p.Slot || !seen.Next.Equals(next))
        {
            _seenRot = (p.Slot, next);
            Propose(next);
        }
        if (said[0] != Now || next != Crew.Me || _wishT >= 0 || Crew.My.Body is not null) return;
        _wishT = 0;
        Crew.TakeSeat();
    }

    private void Lead(double dt, IReadOnlyDictionary<int, double[]> signals, double[]? said)
    {
        _seenRot = null;
        if (_rot is { } rot)
        {
            rot.T -= dt;
            if (Objected(signals) || Find(rot.Next) is not { Lost: false, Body: null })
            {
                KeepAsItIs();
                return;
            }
            if (rot.T > 0) return;
            if (rot.Go)
            {
                KeepAsItIs();
                return;
            }
            rot.Go = true;
            rot.T = 5;
            Crew.Signal(Signal.Rot, Now, rot.Next);
            Crew.Ui.Withdraw("seat_keep");
            return;
        }
        if (said is [Proposes or Now, ..]) Crew.Signal(Signal.Rot, null);
        if (_pending <= 0) return;
        if ((_pending -= dt) <= 0)
        {
            Finish();
            return;
        }
        if (Following() is not { } next || !Free || Occupied()) return;
        _pending = 0;
        _rot = new Rotation { Next = next, T = SeatRules.Ask };
        Crew.Signal(Signal.Rot, Proposes, next);
        Propose(next);
    }

    /// <summary>Not a good moment to ask.</summary>
    private bool Occupied()
    {
        if (Crew.Quiet || Crew.At.Quiet || Story?.Cine == true || Story?.RadioBusy == true) return true;
        if (Flight is { } flight && (flight.Auto is not null || flight.Locked)) return true;
        return Crew.Heads.Locked || g.Get<IIce>("ice")?.State == "läuft" || _asked is not null;
    }

    private bool Objected(IReadOnlyDictionary<int, double[]> signals)
    {
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var slot = Crew.Members[i].Slot;
            if (slot != Crew.Me && signals.TryGetValue(slot, out var x) && x is [Objects, ..]) return true;
        }
        return false;
    }

    private void KeepAsItIs()
    {
        Crew.Signal(Signal.Rot, null);
        if (_rot is { Go: false }) Note(Loc.L("Es bleibt, wie es ist", "It stays as it is"));
        Crew.Ui.Withdraw("seat_keep");
        Finish();
    }

    private void Propose(double next)
    {
        if (Find(next) is not { } m) return;
        Crew.Sound.Crew("offer");
        Note(m.Me ? Loc.L("Tauschen? Du fliegst weiter", "Swap round? You fly next") : Loc.L($"Tauschen? {m.Name} fliegt weiter", $"Swap round? {m.Name} flies next"));
        _ = AskKeep();
    }

    private async GameTask AskKeep()
    {
        if (!await Ask("seat_keep", Loc.L("So lassen", "Keep it as it is"), SeatRules.Ask, 0.3)) return;
        if (Crew.Pilot) KeepAsItIs();
        else Crew.Signal(Signal.Rot, Objects);
    }
}
