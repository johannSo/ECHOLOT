using Echolot.Core.Game;

namespace Echolot.Core.Crew;

/// <summary>What power given away can do. The order goes over the network.</summary>
public enum Gift { Beam, Cool, Speed }

/// <summary>Numbers of the power (CREW.md 5.2, 5.3), times in s.</summary>
public static class HeadPower
{
    /// <summary>So long the key is held, it works, and until the next own one.</summary>
    public const double Hold = 0.4, Seconds = 6, Rest = 10;
    public const double Beam = 1.6, Cool = 3, Speed = 1.25;
    /// <summary>From this heat of the hull on the power goes into the cooling.</summary>
    public const double Hot = 0.6;

    public static double Of(Gift gift) => gift switch
    {
        Gift.Beam => Beam,
        Gift.Cool => Cool,
        _ => Speed,
    };
}

/// <summary>Giving power (CREW.md 5.3).</summary>
public sealed partial class Heads
{
    private sealed class Grant
    {
        public int To;
        public Gift Kind;
        public double Until;
    }

    private readonly List<Grant> _gifts = [];
    /// <summary>When each slot gave last.</summary>
    private readonly double[] _given = [-99, -99, -99, -99];
    private double _held;
    /// <summary>The key has to be let go first.</summary>
    private bool _spent;

    /// <summary>How far the key of the power is held, 0…1.</summary>
    public double Hold { get; private set; }
    /// <summary>Own power: works until, clock of the crew.</summary>
    public double GaveTill { get; private set; }
    /// <summary>Own power: ready again from, clock of the crew.</summary>
    public double Ready { get; private set; }

    private Grant? Gifted(Gift kind, int slot)
    {
        foreach (var x in _gifts) if (x.Kind == kind && (kind == Core.Crew.Gift.Cool || x.To == slot)) return x;
        return null;
    }

    public double Boost(string what, int? slot = null)
    {
        Gift? kind = what switch
        {
            "beam" => Core.Crew.Gift.Beam,
            "cool" => Core.Crew.Gift.Cool,
            "speed" => Core.Crew.Gift.Speed,
            _ => null,
        };
        return kind is { } k && Gifted(k, slot ?? Crew.Me) is not null ? HeadPower.Of(k) : 1;
    }

    /// <summary>Whom it helps most now: first somebody who measures or breaks ice, then the cooling, then the controls.</summary>
    internal (int To, Gift Kind)? Need()
    {
        Member? dry = null, busy = null, pilot = null;
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (m.Lost) continue;
            if (m.Station == Station.Pilot) pilot ??= m;
            if (m.Me || m.Away || (m.Beam <= 0 && Crew.Figure(m.Slot)?.Scanning != true)) continue;
            busy ??= m;
            if (dry is null && Gifted(Core.Crew.Gift.Beam, m.Slot) is null) dry = m;
        }
        if ((dry ?? busy) is { } to) return (to.Slot, Core.Crew.Gift.Beam);
        if (g.Mode == "flight" && g.Ship.HullHeat > HeadPower.Hot) return (pilot?.Slot ?? Crew.Me, Core.Crew.Gift.Cool);
        if (pilot is null || pilot.Me || g.Mode != "flight" || g.Ship.Landed || Flight?.Auto is not null) return null;
        return (pilot.Slot, Core.Crew.Gift.Speed);
    }

    private void Give(double dt)
    {
        var now = Crew.Now();
        if (Locked || MenuOpen || g.Input.Held("up") <= 0.3)
        {
            _held = Hold = 0;
            _spent = false;
            return;
        }
        // In a film the picture belongs to the scene.
        if (_spent || now < Ready || Story?.Cine == true)
        {
            Hold = 0;
            return;
        }
        _held += dt;
        Hold = Math.Min(1, _held / HeadPower.Hold);
        if (_held < HeadPower.Hold) return;
        _spent = true;
        Hold = 0;
        if (Need() is not var (to, kind))
        {
            g.Ui?.Notify(Loc.L("Gerade braucht niemand Kraft", "Nobody needs power right now"));
            return;
        }
        GaveTill = now + HeadPower.Seconds;
        Ready = now + HeadPower.Rest;
        Crew.Event(EventKind.Power, to, (int)kind);
        Crew.Sound.Crew("power_give");
        var name = Find(to)?.Name ?? "?";
        g.Ui?.Notify(kind switch
        {
            Core.Crew.Gift.Beam => Loc.L($"Kraft für {name}: der Strahl misst schneller", $"Power for {name}: the beam scans faster"),
            Core.Crew.Gift.Cool => Loc.L("Kraft für die Kühlung", "Power for the cooling"),
            _ => Loc.L($"Kraft für {name}: das Schiff darf schneller", $"Power for {name}: the ship may go faster"),
        });
    }

    /// <summary>A gift from the network: only from somebody on board at a head, and no more often than allowed.</summary>
    private void Gift(int from, double[] v)
    {
        if (v.Length < 2 || Find(from) is not { Body: null } giver || giver.Station == Station.Pilot || Find(v[0]) is not { } to) return;
        if (v[1] is not (0 or 1 or 2)) return;
        var kind = (Gift)(int)v[1];
        if (kind == Core.Crew.Gift.Beam && from == to.Slot) return;
        if (kind == Core.Crew.Gift.Speed && to.Station != Station.Pilot) return;
        var now = Crew.Now();
        if (now - _given[from] < HeadPower.Rest - 1.5) return;
        _given[from] = now;
        Grant? old = null;
        foreach (var x in _gifts) if (x.To == to.Slot && x.Kind == kind) old ??= x;
        // Two gifts make it longer, not stronger.
        if (old is not null) old.Until = Math.Min(now + 2 * HeadPower.Seconds, old.Until + HeadPower.Seconds);
        else _gifts.Add(new Grant { To = to.Slot, Kind = kind, Until = now + HeadPower.Seconds });
        if (!to.Me || giver.Me) return;
        Crew.Sound.Crew("power_get");
        g.Ui?.Notify(Loc.L($"{giver.Name} gibt dir Kraft", $"{giver.Name} gives you power"));
    }

    private void Expire()
    {
        var now = Crew.Now();
        for (var i = _gifts.Count - 1; i >= 0; i--) if (_gifts[i].Until < now) _gifts.RemoveAt(i);
    }
}
