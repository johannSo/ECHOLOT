using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Ui;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>A key at the sensor head and what it does.</summary>
public readonly record struct HeadKey(string Key, string Word);

/// <summary>One friend who looks for something during the cruise, as the pilot sees it.</summary>
/// <param name="X">Direction in the picture of the hull from behind, −1…1; Y upwards.</param>
/// <param name="Free">The hull is not in the way.</param>
public readonly record struct RollRow(string Text, string Color, double X, double Y, bool Free);

/// <summary>
/// Port of src/crew/ui/head.ts without the drawing: what stands in the picture of a sensor head, and at the pilot during the cruise who
/// needs a free view (CREW.md 5.2, 5.4).
/// </summary>
public sealed class HeadDisplay(GameCore g, Heads heads)
{
    /// <summary>So long (s) keys stand there that one never uses.</summary>
    private const double Learn = 240;
    private const int Zoomed = 0, Scanned = 1, Gave = 2, Marked = 3, Changed = 4, Viewed = 5;

    private readonly bool[] _done = new bool[6];
    private readonly RollRow[] _rolls = new RollRow[3];
    private List<HeadKey> _keys = [];
    private int _frame, _lows;
    /// <summary>Seconds the list has been seen; seconds since sitting down; seconds away from the head.</summary>
    private double _seen, _sat, _gone = 1e3, _low, _time;
    private bool _told;
    private Head? _from;
    private int _keyState = -1;

    /// <summary>The picture comes from a head.</summary>
    public bool On { get; private set; }
    /// <summary>0…1: how far the black lid covers the picture, when it switches.</summary>
    public double Lid => heads.Shutter > 0 ? Math.Pow(heads.Shutter, 0.7) : 0;
    /// <summary>Counts up when name, zoom, power, keys or the sentence about the hull have changed.</summary>
    public int Version { get; private set; }

    public string Title { get; private set; } = "";
    public string Zoom { get; private set; } = "";
    /// <summary>Place of the head on the ship, m in the axes of the ship.</summary>
    public DVec3 Port { get; private set; }
    public double Yaw { get; private set; }
    public double Pitch { get; private set; }
    /// <summary>Half of the horizontal angle of view, rad.</summary>
    public double Half { get; private set; }
    /// <summary>How far the key for giving power has been held, 0…1.</summary>
    public double Hold => heads.Hold;
    /// <summary>What is left of the power, or how far it has charged again, 0…1.</summary>
    public double Power { get; private set; }
    public bool PowerFlows { get; private set; }
    public string PowerText { get; private set; } = "";
    /// <summary>The hull is in the way; null = it is not.</summary>
    public string? Way { get; private set; }
    /// <summary>Keys above the outline of the ship; they go when they have been used.</summary>
    public IReadOnlyList<HeadKey> Keys => _keys;
    public bool KeysOn { get; private set; }
    /// <summary>The one line that matters now.</summary>
    public bool KeysHot { get; private set; }
    /// <summary>Direction of what is wanted, as the angle to the right of the nose; null = nothing.</summary>
    public double? WishAt { get; private set; }

    /// <summary>For the pilot during the cruise, 0 to 3.</summary>
    public IReadOnlyList<RollRow> Rolls => _rolls;
    public int RollCount { get; private set; }

    public static string NameOf(Head head) => head switch
    {
        Head.Mast => "Mast",
        Head.Belly => Loc.L("Bauch", "Belly"),
        _ => Loc.L("Heck", "Stern"),
    };

    private ICrew Crew => g.Crew!;

    /// <param name="shown">The displays are to be seen.</param>
    /// <param name="wide">Width of the picture by its height.</param>
    public void Update(double dt, bool shown, double wide)
    {
        _frame++;
        On = heads.On && shown;
        Pilot();
        if (heads.Head is not { } head)
        {
            _from = null;
            _gone += dt;
            KeysOn = false;
            Way = null;
            return;
        }
        if (!On)
        {
            KeysOn = false;
            return;
        }
        if (_gone > 60) _sat = 0;
        _gone = 0;
        Watch(head);
        var my = Crew.My;
        (Yaw, Pitch) = (my.AimYaw, my.AimPitch);
        WishAt = heads.Wish is { } wish ? Bearing(wish) : null;
        _time += dt;
        if (_frame % 3 != 0) return;
        Port = HeadPorts.Of(head).Pos;
        Half = Math.Atan(Math.Tan(heads.Fov * MathX.Deg / 2) * wide);
        var name = NameOf(head);
        if (_name != name)
        {
            _name = name;
            Title = $"{(int)head + 2}  {name}";
            Version++;
        }
        var times = Math.Tan(g.Settings.Fov * MathX.Deg / 2) / Math.Tan(heads.Fov * MathX.Deg / 2);
        var tenths = (int)MathX.Round(times * 10);
        if (tenths != _tenths) (_tenths, Zoom) = (tenths, $"{tenths / 10}{Loc.L(",", ".")}{tenths % 10}×");
        ShowPower();
        Lines(_time, head);
        _time = 0;
    }

    private int _tenths = -1;
    private string _name = "", _way = "";
    private (Head, Lang)? _other;

    /// <summary>The other head would see it. Built only when it is another one, or in another language.</summary>
    private string WayTo(Head other)
    {
        if (_other == (other, Loc.Lang)) return _way;
        _other = (other, Loc.Lang);
        return _way = Loc.L("Der Rumpf ist im Weg", "The hull is in the way") + $"   ·   {(int)other + 2}  {NameOf(other)}";
    }

    private string Keep(string old, string now)
    {
        if (old == now) return old;
        Version++;
        return now;
    }

    private double Bearing(in DVec3 p)
    {
        var v = (p - g.View.Pos).Rotate(g.Ship.Quat.Inverse());
        return Math.Atan2(v.X, -v.Z);
    }

    private void ShowPower()
    {
        double now = Crew.Now(), live = heads.GaveTill - now, rest = heads.Ready - now;
        PowerFlows = live > 0;
        Power = live > 0 ? live / HeadPower.Seconds : rest > 0 ? 1 - rest / (HeadPower.Rest - HeadPower.Seconds) : 1;
        PowerText = Keep(PowerText, live > 0 ? Loc.L("Kraft fließt", "Power flowing") : rest > 0 ? Loc.L("Kraft lädt", "Power charging") : Loc.L("Kraft bereit", "Power ready"));
    }

    private void Lines(double dt, Head head)
    {
        var ship = g.Ship;
        string? way = null;
        if (heads.Wish is { } p && !heads.Sees(p, head))
        {
            way = heads.Seer(p) is { } other ? WayTo(other)
                : g.Mode == "cruise" ? Loc.L("Der Rumpf ist im Weg. Das Steuer kann ihn rollen", "The hull is in the way. The pilot can roll it") : Loc.L("Der Rumpf ist im Weg", "The hull is in the way");
        }
        else if (heads.Blocked) way = Loc.L("Rumpf im Weg", "Hull in the way");
        if (Way != way)
        {
            Way = way;
            Version++;
        }

        // Low above land once per approach: the belly head sees the ground. Nobody looks for a landing place while taking off.
        if (ship.Landed || ship.Alt > 9000 || g.Mode != "flight") _low = 0;
        else if (head == Head.Mast && _low == 0 && _lows < 3 && g.World.Ref.Landable && ship.Alt < 4000 && ship.VSpeed < 0 && heads.Since > 2)
        {
            _low = 9;
            _lows++;
        }
        if (_low > 0) _low = head == Head.Mast && _low - dt > 0 ? _low - dt : -1;

        if (!_told && !Crew.Quiet && !Crew.Fast)
        {
            _told = true;
            g.Ui?.Notify(Loc.L("Du schaust jetzt durch eine Kamera auf dem Rumpf. Es gibt drei: Mast, Bauch und Heck.", "You are now looking through a camera on the hull. There are three: mast, belly and stern."));
        }

        var pad = g.Input.OnPad;
        var fresh = _sat < 12;
        _sat += dt;
        // Building the lines is work: only when something in them has changed.
        var state = Used() << 5 | (Loc.En ? 16 : 0) | (_low > 0 ? 8 : 0) | (pad ? 4 : 0) | (fresh ? 2 : 0) | (_seen < Learn ? 1 : 0);
        if (state != _keyState)
        {
            _keyState = state;
            _keys = Rows(pad, fresh);
            KeysHot = _low > 0;
            Version++;
        }
        KeysOn = _keys.Count > 0 && !Crew.Quiet;
        if (KeysOn && g.Ui?.MenuOpen != true) _seen += dt;
    }

    private int Used()
    {
        var bits = 0;
        for (var i = 0; i < _done.Length; i++) if (_done[i]) bits |= 1 << i;
        return bits;
    }

    /// <summary>What a head can do, the most important first, with the key or button one has in the hand now.</summary>
    private List<HeadKey> Rows(bool pad, bool fresh)
    {
        if (_low > 0) return [new(pad ? Loc.L("Steuerkreuz rechts", "D-pad right") : KeyNames.Of("seat3"), Loc.L("Zum Bauchkopf: Landeplatz suchen", "Belly head: find a landing spot"))];
        if (_seen >= Learn && !fresh) return [];
        HeadKey[] all =
        [
            new(pad ? Loc.L("Linker Stick", "Left stick") : Loc.L("Mausrad", "Mouse wheel"), Loc.L("näher", "zoom")),
            new(pad ? "X" : KeyNames.Of("scan"), Loc.L("messen", "scan")),
            new(pad ? "RT" : KeyNames.Of("up"), Loc.L("Kraft geben", "give power")),
            new(pad ? Loc.L("Rechter Stick gedrückt", "Right stick pressed") : KeyNames.Of("mark"), Loc.L("markieren", "mark")),
            new(pad ? Loc.L("Steuerkreuz rechts", "D-pad right") : $"{KeyNames.Of("seat2")} {KeyNames.Of("seat3")} {KeyNames.Of("seat4")}", Loc.L("anderer Kopf", "other head")),
            new(pad ? "Y" : KeyNames.Of("view"), Loc.L("Sitzplatz", "seat view")),
        ];
        return [.. all.Where((_, i) => fresh || !_done[i])];
    }

    /// <summary>Notes what has been practised. In every frame: a press lasts only one.</summary>
    private void Watch(Head head)
    {
        var input = g.Input;
        _done[Zoomed] |= Math.Abs(heads.Zoom - g.Settings.Fov) > 6;
        _done[Scanned] |= input.Held("scan") > 0.5;
        _done[Gave] |= heads.GaveTill > 0;
        _done[Marked] |= input.Pressed("mark");
        _done[Viewed] |= input.Pressed("view");
        _done[Changed] |= _from is { } from && from != head;
        _from = head;
    }

    /// <summary>Pilot during the cruise: hull from behind, a ring for every head with something to see; filled = free view.</summary>
    private void Pilot()
    {
        if (!Crew.Pilot || g.Mode != "cruise" || Crew.Quiet)
        {
            RollCount = 0;
            return;
        }
        if (_frame % 3 != 0) return;
        var sights = heads.Sights();
        var n = 0;
        var toShip = g.Ship.Quat.Inverse();
        for (var i = 0; i < sights.Count && n < _rolls.Length; i++)
        {
            Member? m = null;
            for (var k = 0; k < Crew.Members.Count; k++) if (Crew.Members[k].Slot == sights[i].Slot) m = Crew.Members[k];
            if (m is null || sights[i].Pos is not { } p || CrewTables.HeadOf(m.Station) is not { } head) continue;
            var free = heads.Sees(p, head);
            var v = (p - g.Ship.Pos).Rotate(toShip);
            var q = MathX.Hypot(v.X, v.Y);
            if (q == 0) q = 1;
            var old = _rolls[n];
            var text = n < RollCount && old.Free == free && old.Color == m.Color ? old.Text : free ? Loc.L($"{m.Name}: freie Sicht", $"{m.Name}: clear view") : Loc.L($"{m.Name}: Rumpf im Weg", $"{m.Name}: hull in the way");
            _rolls[n++] = new RollRow(text, m.Color, v.X / q, v.Y / q, free);
        }
        RollCount = n;
    }
}
