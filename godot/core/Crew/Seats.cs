using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>Numbers of changing seats (CREW.md 5.6), in s unless noted.</summary>
public static class SeatRules
{
    /// <summary>Metres above ground from which seats may be swapped in the air.</summary>
    public const double Altitude = 300;
    /// <summary>After a hit by ice.</summary>
    public const double Hit = 6;
    /// <summary>For an answer, and how long F has to be held.</summary>
    public const double Ask = 8, Hold = 0.6;
    /// <summary>So long offered controls wait.</summary>
    public const double Give = 20;
    /// <summary>So long the host only keeps the controls of somebody who was lost.</summary>
    public const double Keep = 30;
    /// <summary>Without a hand on the controls for so long, silence means yes.</summary>
    public const double Asleep = 45;
}

/// <summary>
/// Port of src/crew/seats.ts: the pilot's seat with wish, swap, taking turns and a lost pilot. The host decides who flies; here
/// it is only asked and answered.
/// </summary>
public sealed partial class Seats(GameCore g) : ISeats
{
    // Meaning of the signal "seat": 0 and 1 are read by the host, 2 = I hand over the controls, 3 = I keep them for somebody lost.
    private const double Wants = 1, Gives = 2, Keeps = 3;

    private readonly GameCore g = g;
    private double _hitAt = -99;
    /// <summary>Seconds since the own wish, −1 = none.</summary>
    private double _wishT = -1;
    /// <summary>Slots whose wish I have refused, as long as it stands.</summary>
    private readonly List<int> _no = [];
    /// <summary>Slots that wish for the seat, whoever came first in front.</summary>
    private readonly List<int> _wishes = [];
    private int? _asked;
    /// <summary>I had the seat in the last frame; null = first frame.</summary>
    private bool? _flew;
    private int? _last;
    private double _offerT, _keepT;
    /// <summary>Offers of the pilot I have read already.</summary>
    private readonly List<(int Slot, double Kind)> _told = [];
    /// <summary>Seconds without a hand on the controls.</summary>
    private double _touched;
    /// <summary>Head to sit down at after handing over.</summary>
    private Head? _then;

    public string Name => "seats";

    private ICrew Crew => g.Crew!;
    private IStoryGoal? Story => g.Get<IStoryGoal>("story");
    private Flight? Flight => g.Get<Flight>("flight");
    private bool Flying => g.Mode is "flight" or "cruise";

    public GameTask Init()
    {
        g.Events.On<IceEvent>("ice", p =>
        {
            if (p?.Kind == "hit") _hitAt = g.Time;
        });
        g.Events.On<CrewEvent>("crew", p =>
        {
            if (p?.Kind == "pilot_lost" && Crew.Pilot) Guard(p.Slot);
        });
        return GameTask.Completed;
    }

    /// <summary>Whoever has the seat and is there.</summary>
    private Member? Holder()
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Crew.Members[i] is { Station: Station.Pilot, Lost: false } m) return m;
        return null;
    }

    private Member? Find(double slot)
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Crew.Members[i].Slot == slot) return Crew.Members[i];
        return null;
    }

    /// <summary>First number of the signal "seat" of a slot, NaN = none.</summary>
    private double Said(int slot) => Crew.Signals(Signal.Seat).TryGetValue(slot, out var v) && v.Length > 0 ? v[0] : double.NaN;

    /// <summary>Why not now; null = allowed.</summary>
    private string? Bar()
    {
        if (Story?.Recovering == true) return Loc.L("Gleich. Erst fängt sich das Schiff", "In a moment. The ship is recovering first");
        if (Holder() is not { Away: false, Gap: < 3 }) return null;
        if (g.Time - _hitAt < SeatRules.Hit) return Loc.L("Gleich. Erst das Eis", "In a moment. The ice first");
        var s = g.Ship;
        if (s.Landed || g.Mode == "cruise" || Math.Min(s.RadarAlt, s.Alt) > SeatRules.Altitude) return null;
        return Loc.L("Tauschen geht ab 300 m Höhe oder am Boden", "You can swap above 300 m or on the ground");
    }

    public bool Free => Flying && Bar() is null;

    private void Note(string text, bool warn = false) => g.Ui?.Notify(text, warn ? "warn" : "info");

    /// <summary>Key 1: asks for the seat; once more takes it back.</summary>
    public void Wish()
    {
        if (Crew.My.Body is not null || !Flying) return;
        if (Crew.Pilot)
        {
            if (Said(Crew.Me) != Gives) return;
            Crew.Signal(Signal.Seat, null);
            _then = null;
            Note(Loc.L("Du bleibst am Steuer", "You stay at the controls"));
            return;
        }
        if (_wishT >= 0)
        {
            Drop();
            return;
        }
        if (Bar() is { } no)
        {
            Note(no);
            return;
        }
        var p = Holder();
        Crew.TakeSeat();
        _wishT = 0;
        if (p is { Away: false } && Said(p.Slot) is not (Gives or Keeps))
        {
            Note(Loc.L($"Du möchtest fliegen. {p.Name} entscheidet", $"You would like to fly. It is up to {p.Name}"));
        }
    }

    private void Drop()
    {
        _wishT = -1;
        if (!Crew.Pilot) Crew.LeaveSeat();
    }

    public void Update(double dt)
    {
        if (dt <= 0) return;
        var on = Flying && Crew.My.Body is null && g.Ui?.MenuOpen != true;
        if (on && g.Input.Pressed("seat1")) Wish();
        Changes();
        if (Crew.Pilot)
        {
            Steering(dt, on);
        }
        else
        {
            _asked = null;
            _no.Clear();
            // Also here: whoever takes over the controls asks in the order in which the others wished.
            Queue();
            _offerT = _keepT = 0;
            _rot = null;
            if (_wishT >= 0 && (_wishT += dt) > SeatRules.Ask + 1.5)
            {
                Drop();
                if (Holder() is { } p) Note(Loc.L($"{p.Name} fliegt weiter", $"{p.Name} keeps flying"));
            }
            Others(on);
        }
        Turn(dt);
    }

    /// <summary>A new seat: the picture, and one sentence for everybody.</summary>
    private void Changes()
    {
        if (_flew is { } flew && flew != Crew.Pilot)
        {
            Close();
            Finish();
            _wishT = -1;
            _touched = 0;
            var flight = Flight;
            if (Crew.Pilot)
            {
                if (flight is not null && Crew.My.Body is null)
                {
                    flight.Cam = "cockpit";
                    flight.ResetHead();
                    g.Events.Emit("camera", "cockpit");
                }
                Crew.Heads.Cut();
            }
            else if (Crew.My.Body is null)
            {
                var head = _then;
                _then = null;
                if (head is { } h) Crew.Heads.Go(h);
                else if (flight is not null) flight.Cam = "cockpit";
            }
        }
        _flew = Crew.Pilot;
        if (Holder() is not { } p || p.Slot == _last) return;
        if (_last is not null && !Crew.Fast && Crew.N > 1 && !(p.Me && _keepT > 0))
        {
            Note(p.Me ? Loc.L("Du fliegst", "You are flying") : Loc.L($"{p.Name} fliegt jetzt", $"{p.Name} is flying now"));
        }
        _last = p.Slot;
    }

    // ---------- At the controls ----------

    private bool Touching()
    {
        var i = g.Input;
        if (i.Held("forward") + i.Held("back") + i.Held("up") + i.Held("down") + i.Held("left") + i.Held("right") + i.Held("brake") > 0) return true;
        var (x, y) = i.Look();
        if (Math.Abs(x) + Math.Abs(y) > 0.02) return true;
        return i.Pressed("autoland") || i.Pressed("cruise") || g.Mode == "cruise" || Flight?.Auto is not null;
    }

    private void Steering(double dt, bool on)
    {
        var mine = Said(Crew.Me);
        _touched = Touching() ? 0 : _touched + dt;
        if (on && !Crew.Heads.Locked && Crew.N > 1)
        {
            if (g.Input.Pressed("seat2")) HandOver(Head.Mast, mine);
            if (g.Input.Pressed("seat3")) HandOver(Head.Belly, mine);
            if (g.Input.Pressed("seat4")) HandOver(Head.Stern, mine);
        }
        if (mine == Gives && _offerT > 0 && (_offerT -= dt) <= 0)
        {
            Crew.Signal(Signal.Seat, null);
            _then = null;
            Note(Loc.L("Niemand wollte fliegen. Du bleibst am Steuer", "Nobody wanted to fly. You stay at the controls"));
        }
        if (_keepT > 0)
        {
            if ((_keepT -= dt) > 0)
            {
                if (mine != Keeps) Crew.Signal(Signal.Seat, Keeps);
            }
            else if (mine == Keeps) Crew.Signal(Signal.Seat, null);
        }

        Queue();
        for (var i = _no.Count - 1; i >= 0; i--) if (!_wishes.Contains(_no[i])) _no.RemoveAt(i);
        int? wish = _wishes.Count > 0 ? _wishes[0] : null;
        if (_asked is not null && _asked != wish) Close();
        if (wish is not { } w) return;
        if (mine is Gives or Keeps || (_rot is { Go: true } rot && rot.Next == w))
        {
            Yield();
            return;
        }
        if (_asked is not null || _no.Contains(w)) return;
        _asked = w;
        Crew.Sound.Crew("offer");
        _ = AskSwap(w);
    }

    /// <summary>Keeps the wishes in the order in which they came.</summary>
    private void Queue()
    {
        for (var i = _wishes.Count - 1; i >= 0; i--) if (!Wishing(_wishes[i])) _wishes.RemoveAt(i);
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var slot = Crew.Members[i].Slot;
            if (Wishing(slot) && !_wishes.Contains(slot)) _wishes.Add(slot);
        }
    }

    private bool Wishing(int slot) => slot != Crew.Me && Find(slot) is { Lost: false } && Said(slot) == Wants;

    /// <summary>The pilot would like to sit at a head: offers the controls.</summary>
    private void HandOver(Head head, double mine)
    {
        if (mine == Gives)
        {
            _then = head;
            return;
        }
        if (Bar() is { } no)
        {
            Note(no);
            return;
        }
        _then = head;
        _offerT = SeatRules.Give;
        Crew.Signal(Signal.Seat, Gives);
        Note(Loc.L("Du gibst das Steuer ab, sobald jemand 1 drückt. 1  behalten", "You hand over the controls as soon as someone presses 1. 1  keep them"));
    }

    private async GameTask AskSwap(int w)
    {
        var name = Find(w)?.Name ?? "?";
        var yes = await Ask("seat_swap", Loc.L($"{name} möchte fliegen: tauschen", $"{name} would like to fly: swap"), SeatRules.Ask, SeatRules.Hold);
        if (_asked != w) return;
        _asked = null;
        if (!Crew.Pilot || Said(w) != Wants) return;
        // The last one: the ship does not get anywhere (src/story/crew/bord.ts).
        if (yes || _touched > SeatRules.Asleep || Story?.Stuck > 90) Yield();
        else _no.Add(w);
    }

    /// <summary>Stands up: the host gives the seat to the first wish.</summary>
    private void Yield()
    {
        Close();
        _offerT = _keepT = 0;
        Crew.LeaveSeat();
    }

    /// <summary>The pilot was lost in flight: I only keep the controls until somebody presses 1.</summary>
    private void Guard(int slot)
    {
        if (Crew.N < 2) return;
        _keepT = SeatRules.Keep;
        Note(Find(slot) is { Me: false } m
            ? Loc.L($"{m.Name} ist weg. Du hältst das Steuer", $"{m.Name} is gone. You have the controls")
            : Loc.L("Du hältst das Steuer", "You have the controls"), true);
    }

    // ---------- The others ----------

    private void Others(bool on)
    {
        var p = Holder();
        var kind = p is null ? double.NaN : Said(p.Slot);
        if (p is null || kind is not (Gives or Keeps))
        {
            if (_told.Count > 0) Crew.Ui.Withdraw("seat_free");
            _told.Clear();
            return;
        }
        if (!on || _told.Contains((p.Slot, kind))) return;
        _told.Add((p.Slot, kind));
        if (_wishT >= 0) return;
        Crew.Sound.Crew("offer");
        // An offer with key and time instead of a note: it is meant to be done, not only read.
        if (kind == Keeps) _ = OfferSeat();
        else Note(Loc.L($"{p.Name} gibt das Steuer ab. 1  übernehmen", $"{p.Name} is handing over the controls. 1  take them"));
    }

    private async GameTask OfferSeat()
    {
        var text = Loc.L("Der Pilotensitz ist frei: Steuer übernehmen", "The pilot's seat is free: take the controls");
        var ok = await Crew.Ui.Offer(new Offer("seat_free", text, "1", SeatRules.Keep));
        if (ok && !Crew.Pilot && _wishT < 0) Wish();
    }

    /// <summary>A question to be answered with F.</summary>
    private GameTask<bool> Ask(string id, string text, double seconds, double hold) => Crew.Ui.Offer(new Offer(id, text, "F", seconds, hold));

    private void Close()
    {
        _asked = null;
        Crew.Ui.Withdraw("seat_swap");
    }
}
