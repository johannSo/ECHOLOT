using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>Single sounds that come by themselves: thrusters, structure, warnings, bubbles, ice, creatures.</summary>
public sealed partial class Foley
{
    /// <summary>What the choir of Triton sings: A D E G A.</summary>
    private static readonly string[] ChoirNotes = ["choir_1", "choir_2", "choir_3", "choir_4", "choir_5"];

    private readonly List<IShot> _sung = [];
    private double _choirAt;
    private double _rcsT, _creakT = 20, _loadBefore = 1, _stress, _warnT, _bubbleT = 3, _crackT = 12, _callT = 8;
    private double _bar = -1;

    private void Chance(double dt, double ambience)
    {
        var outside = ear.Outside;
        var sub = Submerged;
        var flying = g.Mode == "flight" && !outside && !sub;
        var bar = Math.Floor((e.Now - e.Epoch) / Bar);
        var newBar = bar != _bar;
        _bar = bar;
        if (flying || g.Mode == "cruise")
        {
            Thrusters(dt);
            Structure(dt, ambience);
            Warnings(dt, flying);
        }
        if (sub)
        {
            Water(dt, ambience);
            if (newBar && bar % 3 == 0 && ear.Diving) Wreck(ambience);
        }
        // Ice works, below the water and through the boots.
        if (sub || (outside && g.World.Ref.Id is "europa" or "enceladus" or "triton")) Ice(dt, ambience, sub);
        if (newBar && _floater.Near > 0)
        {
            var k = _floater.Near;
            One("floater_breath", 0.9 * k, Random(0.96, 1.03), 600 + 5000 * k, 0, null, Category.Structure);
        }
        Sing();
    }

    /// <summary>Bursts as long as they work, from the side they push to.</summary>
    private void Thrusters(double dt)
    {
        var s = g.Ship;
        var a = s.Rcs.Length + s.RcsRot.Length;
        _rcsT -= dt;
        if (a <= 0.12 || _rcsT > 0) return;
        _rcsT = Random(0.24, 0.5);
        One("rcs", 0.18 + 0.4 * Math.Min(1, a), Random(0.92, 1.08), Open, Math.Max(-0.7, Math.Min(0.7, -s.Rcs.X - s.RcsRot.Y * 0.7)));
    }

    /// <summary>The hull works when the load changes, in heat and under pressure, and otherwise seldom.</summary>
    private void Structure(double dt, double ambience)
    {
        var s = g.Ship;
        var change = s.GLoad - _loadBefore;
        if (double.IsNaN(change)) change = 0;
        change = Math.Max(-20, Math.Min(20, change));
        // Only real changes of the load, no trembling
        _loadBefore += change * Math.Min(1, dt * 2.5);
        var stress = MathX.Saturate((Math.Abs(change) - 0.35) * 0.9) + MathX.Saturate(s.HullHeat) * 0.6 + MathX.Saturate((s.Pressure - 3e5) / 4e6) * 0.5;
        _stress += (stress - _stress) * Math.Min(1, dt * 0.8);
        _creakT -= dt * (1 + 6 * Math.Min(1, _stress));
        if (_creakT > 0) return;
        _creakT = Random(30, 85);
        One("creak", (0.22 + 0.5 * Math.Min(1, _stress)) * (0.4 + 0.6 * ambience), Random(0.8, 1.1), Open, Random(-0.6, 0.6));
    }

    /// <summary>Sinking too fast is urgent, everything else is told seldom.</summary>
    private void Warnings(double dt, bool flying)
    {
        _warnT -= dt;
        var warnings = g.Ship.Warnings;
        if (warnings.Count == 0)
        {
            _warnT = Math.Min(_warnT, 0.2);
        }
        else if (_warnT <= 0 && flying)
        {
            if (warnings.Contains("SINKRATE"))
            {
                One("ui_warn", 0.5);
                _warnT = 1.6;
            }
            else
            {
                One("ui_caution", 0.4);
                _warnT = warnings.Contains("FAHRWERK") ? 6 : 25;
            }
        }
    }

    private void Water(double dt, double ambience)
    {
        _bubbleT -= dt * (0.4 + ear.DiveSpeed);
        if (_bubbleT <= 0)
        {
            _bubbleT = Random(3, 10);
            One("bubbles", Random(0.2, 0.5), Random(0.8, 1.15), Open, Random(-0.6, 0.6));
        }
        _callT -= dt;
        if (_callT > 0 || !ear.Diving) return;
        _callT = Random(9, 26);
        var k = Closeness("singer", 160);
        if (k > 0.05) One("singer_call", (0.1 + 0.45 * k) * (0.35 + 0.65 * ambience), Random(0.94, 1.06), 700 + 9000 * k, Random(-0.7, 0.7));
    }

    /// <summary>Every third bar: the wreck of the Nereus calls, and grazers scrape at the ice.</summary>
    private void Wreck(double ambience)
    {
        var k = Closeness("nereus", 60);
        if (k > 0.04) One("nereus_ping", 0.7 * k * ambience * ambience, 1, 900 + 6000 * k);
        if (Distance("graze") < 45) One("grazer_scrape", 0.5, Random(0.9, 1.1), Open, Random(-0.5, 0.5));
    }

    private void Ice(double dt, double ambience, bool sub)
    {
        _crackT -= dt;
        if (_crackT > 0) return;
        _crackT = Random(14, 45);
        One("ice_crack", (sub ? 0.5 : 0.35) * (0.3 + 0.7 * ambience) * Random(0.5, 1), Random(0.75, 1.05), sub ? 2500 : 500, Random(-0.8, 0.8), null, sub ? Category.Water : Category.Suit);
    }

    private void Sing()
    {
        if (Choir == 0 && _sung.Count > 0)
        {
            foreach (var shot in _sung) shot.Stop(1.4);
            _sung.Clear();
        }
        if (Choir <= 0 || e.Now <= _choirAt) return;
        var at = e.NextBar(0.05) + (rng.Next() < 0.5 ? 0 : 1.2);
        _choirAt = at + Random(0.8, 2.2);
        if (_sung.Count > 5) _sung.RemoveAt(0);
        _sung.Add(One(ChoirNotes[(int)Math.Floor(rng.Next() * 5)], Choir * Random(0.2, 0.42), 1, Open, Random(-0.8, 0.8), at));
    }

    /// <summary>1 beside a place in the water, one half at this distance in m.</summary>
    private double Closeness(string anchor, double half)
    {
        var x = Distance(anchor) / half;
        return 1 / (1 + x * x);
    }

    private double Distance(string anchor) => ear.Diving && ear.DiveAnchor(anchor) is { } p ? p.DistanceTo(ear.DivePos) : 1e9;
}
