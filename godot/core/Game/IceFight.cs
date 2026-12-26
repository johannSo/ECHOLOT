using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>A piece of ice on its way to the ship.</summary>
public sealed class IcePiece : IceChunk
{
    /// <summary>It has cracked halfway.</summary>
    public bool Half;
    /// <summary>Seconds until it arrives, and since it appeared.</summary>
    public double Left, Age;
    public DVec3 Spin = DVec3.UnitY;
    /// <summary>Rad/s around Spin.</summary>
    public double Turn;
    /// <summary>True position when it was last asked for (<see cref="IceFight.PosOf"/>).</summary>
    public DVec3 Pos;
    public ScanPoint Point { get; internal set; } = null!;
}

/// <summary>What the display of the ice sample reads from the fight with the ice (src/ui/hud.ts).</summary>
public interface IIceDisplay
{
    /// <summary>Line for the sample, or null = no fight.</summary>
    string? Label { get; }
    /// <summary>What stands below it; empty = nothing.</summary>
    string Note { get; }
    /// <summary>The sample, 0…1.</summary>
    double Sample { get; }
    /// <summary>True position of the ring to aim with and its radius in m, 0 = none.</summary>
    double Ring(out DVec3 at);
    /// <summary>The piece in the beam: true position, radius in m and how far it has cracked, 0…1.</summary>
    (DVec3 Pos, double R, double Crack)? Grip { get; }
}

/// <summary>
/// Port of src/game/ice.ts: chunks of ice in the plume of Enceladus. The collector takes 45 s; meanwhile chunks come towards
/// the ship in waves until it is almost full. The beam blows them apart; a hit shakes the ship and costs some of the sample,
/// nothing else. Everything is computed relative to the ship (reference axes), so turning to aim changes nothing about the
/// paths. Ends by itself. Contract: docs/ACTION.md; numbers: <see cref="IceRules"/>.
/// This file: beginning, end, clock and texts. IceFight.Aim.cs: beam and autopilot. IceFight.Pieces.cs: the ice of a single player;
/// that of a crew comes from <see cref="Crew.IceCrew"/>.
/// </summary>
/// <remarks>
/// For the picture: <see cref="Pieces"/> with Live, <see cref="Debris"/> (null while nothing is to be drawn) and
/// <see cref="Hot"/>. For the display: <see cref="Ring"/>, <see cref="Held"/>, <see cref="Label"/>, <see cref="Note"/>.
/// </remarks>
public sealed partial class IceFight : IIce, IIceDisplay
{
    private readonly GameCore g;
    private readonly IcePiece[] _pieces = new IcePiece[6];
    private readonly MarkerDef _mark;
    private Func<DVec3?> _center = () => null;
    private IcePiece? _target;
    private double _side = 1, _nudge;
    private bool _fighting, _steering;
    private (int Value, Lang Lang, string Text) _label = (-1, Lang.De, ""), _note = (-1, Lang.De, "");
    /// <summary>Label of the marker of a block with a crew, and the direction in it.</summary>
    private (string Where, string Text) _block = ("", "");

    public IceFight(GameCore game)
    {
        g = game;
        for (var i = 0; i < _pieces.Length; i++) _pieces[i] = NewPiece(i);
        _mark = new MarkerDef(MarkPos, "", "target") { Caption = Caption };
        g.Events.On("mode", _ =>
        {
            if (g.Mode != "flight" && State == "läuft") Pause();
        });
        // A new stage or a loaded game: begins from the start.
        g.Events.On("story", _ => End());
    }

    public string Name => "ice";
    public string State { get; internal set; } = "aus";
    /// <summary>How close the fight is, 0…1, for the music.</summary>
    public double Heat { get; private set; }
    public double Sample { get; internal set; }
    /// <summary>Seconds since the beginning, without breaks.</summary>
    public double T { get; internal set; }
    public int Hits { get; internal set; }
    public int Broken { get; internal set; }
    /// <summary>T: the computer aims, the beam stays with the player.</summary>
    public bool Auto { get; private set; }
    /// <summary>Nothing is collected: chunks cross the path, Sample is only the clock, hits are counted.</summary>
    public bool Shield { get; private set; }

    public IReadOnlyList<IcePiece> Pieces => _pieces;
    public IceDebris? Debris { get; private set; }
    /// <summary>The piece that arrives next.</summary>
    public IcePiece? Urgent { get; internal set; }
    /// <summary>The piece under the beam.</summary>
    public IcePiece? Hot { get; internal set; }
    public DVec3? Target => _target?.Pos;

    // Written by IceCrew, too: next line of the plan, newest wave; seconds a loss is still shown, and how much it was.
    internal int NextLine { get; set; }
    internal int Wave { get; set; }
    internal double Loss { get; set; }
    internal double Lost { get; set; }

    private Scan? Scan => g.Get<Scan>("scan");
    private Flight? Flight => g.Get<Flight>("flight");
    /// <summary>I steer the ship; at a sensor head the view always aims.</summary>
    private bool Pilot => g.Crew is null or { Pilot: true };
    private bool Outside => Flight?.Cam == "chase" && Pilot;

    private IcePiece NewPiece(int i)
    {
        var p = new IcePiece();
        p.Point = new ScanPoint
        {
            // Ring and marker show the piece already: no label.
            Id = "eis_" + i, Log = "", Range = () => 1500, Label = () => "", Radius = 1,
            Miss = () => Miss(p),
            Pos = () => p.Live && State == "läuft" ? PosOf(p) : null,
            Beam = dt => Beam(p, dt),
            Fill = () => p.Crack,
        };
        return p;
    }

    /// <summary>With a crew the direction, the same for all: so it can be called out to the others.</summary>
    private string Caption()
    {
        var where = g.Crew is { } crew && Urgent is { } p ? crew.IceCrew.Where(p) : "";
        if (where.Length == 0) return Urgent?.Big == true ? Loc.L("Eisblock", "Ice block") : Loc.L("Eisbrocken", "Chunk of ice");
        if (Urgent?.Big != true) return where;
        if (!ReferenceEquals(_block.Where, where)) _block = (where, Loc.L($"Eisblock · {where}", $"Ice block · {where}"));
        return _block.Text;
    }

    /// <summary>Slightly above, so that the ice stays visible.</summary>
    private DVec3? MarkPos()
    {
        if (Urgent is not { } p) return null;
        var d = PosOf(p).DistanceTo(g.View.Pos);
        if (d < 60) return null;
        return new DVec3(0, 1, 0).Rotate(g.View.Quat) * (p.R * 1.3 + d * 0.016) + p.Pos;
    }

    /// <summary>True position of a piece now.</summary>
    public DVec3 PosOf(IcePiece p) => p.Pos = g.Ship.Pos + p.Offset;

    // ---------- Beginning and end ----------

    public void Begin(Func<DVec3?> center, double shield = 0)
    {
        End();
        _center = center;
        State = "läuft";
        Sample = T = Loss = 0;
        NextLine = Hits = Broken = Wave = 0;
        Shield = shield != 0;
        if (Shield) Sample = MathX.Clamp(1 - shield / IceRules.Fill, 0, 1);
        Flight?.CancelAuto();
        foreach (var p in _pieces) Scan?.Add(p.Point);
        g.Ui?.Marker("ice", _mark);
        Debris ??= new IceDebris(g);
        g.Crew?.IceCrew.Begin(this);
    }

    public void End()
    {
        if (State == "aus") return;
        Clear();
        State = "aus";
        _center = () => null;
        foreach (var p in _pieces) Scan?.Remove(p.Point.Id);
        g.Ui?.Marker("ice", null);
    }

    /// <summary>Nothing more arrives before the end.</summary>
    public bool Over => NextLine >= (g.Crew?.IceCrew.Plan.Count ?? IceRules.Plan.Length) || (1 - Sample) * IceRules.Fill < IceRules.Eta || T + IceRules.Eta > IceRules.Cap;

    public bool Tail => State == "läuft" && Urgent is null && Over;

    public string Hint
    {
        get
        {
            var pad = g.Input.OnPad;
            var tail = Tail;
            if (!tail && !Auto && g.Crew?.IceCrew.Hint(this) is { Length: > 0 } mine) return mine;
            if (tail)
            {
                return Shield
                    ? Loc.L("Es werden weniger. Gleich sind wir durch.", "There are fewer of them now. We're nearly through.")
                    : Loc.L("Das Eis lässt nach. Der Fänger schließt gleich.", "The ice is letting up. The collector is about to close.");
            }
            if (Auto)
            {
                return pad
                    ? Loc.L("Die Automatik zielt   ·   X  gedrückt halten", "The autopilot is aiming   ·   X  hold")
                    : Loc.L("Die Automatik zielt   ·   R  gedrückt halten", "The autopilot is aiming   ·   R  hold");
            }
            return pad
                ? Loc.L("X  auf das Eis halten   ·   Steuerkreuz rechts: Automatik zielt", "X  hold on the ice   ·   D-pad right: autopilot aims")
                : Loc.L("R  auf das Eis halten   ·   T  Automatik zielt", "R  hold on the ice   ·   T  autopilot aims");
        }
    }

    /// <summary>Drops all pieces, lets go of beam and controls.</summary>
    internal void Clear()
    {
        foreach (var p in _pieces) p.Live = false;
        Urgent = _target = Hot = null;
        SetFight(false);
        Aim(false);
    }

    internal void Pause()
    {
        foreach (var p in _pieces) if (p.Live) Debris?.Burst(p, false);
        State = "pause";
        Clear();
    }

    internal void SetFight(bool on)
    {
        if (on == _fighting) return;
        _fighting = on;
        if (Scan is { } scan) scan.Fight = on;
        if (Flight is { } flight) flight.Cap = on ? IceRules.Speed : double.PositiveInfinity;
    }

    internal void Emit(string kind, IcePiece? p = null, int? n = null, double? sample = null, bool? calm = null) =>
        g.Events.Emit("ice", new IceEvent(kind, p?.Big, p is null ? null : PosOf(p), n, sample, calm));

    internal void Finish()
    {
        Clear();
        State = "fertig";
        g.Ui?.Marker("ice", null);
        foreach (var p in _pieces) Scan?.Remove(p.Point.Id);
        Emit("done", sample: Sample);
    }

    // ---------- Every frame ----------

    public void Update(double dt)
    {
        if (dt <= 0) return;
        if (State is "aus" or "fertig")
        {
            Heat = MathX.Damp(Heat, 0, 0.8, dt);
            Debris?.Update(dt, _pieces);
            if (State == "aus" && Debris?.Busy == false) Debris = null;
            return;
        }
        var crew = g.Crew;
        crew?.IceCrew.Step(this, dt);
        var far = g.Mode == "flight" && _center() is { } center ? center.DistanceTo(g.Ship.Pos) : double.PositiveInfinity;
        // With a crew the host decides about the break.
        if (crew is null or { Host: true })
        {
            if (State == "läuft" && far > IceRules.Out) Pause();
            else if (State == "pause" && far < IceRules.Back) State = "läuft";
        }
        if (State == "läuft" && crew is null) Advance(dt);
        var near = Urgent is null ? 0 : 1 - MathX.Saturate(Urgent.Left / IceRules.Eta);
        Heat = MathX.Damp(Heat, State != "läuft" ? 0 : Urgent is not null ? 0.5 + 0.5 * near : Tail ? 0.2 : 0.4, 1.2, dt);
        Loss = Math.Max(0, Loss - dt);
        Debris?.Update(dt, _pieces);
    }

    public void Late(double dt) => Debris?.Late(Hot, dt, g.Crew?.IceCrew.Rays, g.Crew?.IceCrew.Muzzle);

    public void OnRef(string from, string to)
    {
        if (State == "läuft") Pause();
    }

    // ---------- Display ----------

    /// <summary>Line of the display for the sample, or null.</summary>
    public string? Label
    {
        get
        {
            if (State is not ("läuft" or "pause")) return null;
            var value = Shield ? 1000 + Hits : (int)MathX.Round(Sample * 100);
            if (_label.Value != value || _label.Lang != Loc.Lang) _label = (value, Loc.Lang, LabelText(value));
            return _label.Text;
        }
    }

    private string LabelText(int percent)
    {
        if (!Shield) return Loc.L($"Eisprobe {percent} %", $"Ice sample {percent}%");
        return Hits > 0 ? Loc.L($"Treffer am Rumpf: {Hits}", $"Hits on the hull: {Hits}") : Loc.L("Rumpf unversehrt", "Hull intact");
    }

    /// <summary>What stands below it; empty = nothing.</summary>
    public string Note
    {
        get
        {
            var hit = Loc.L("Treffer", "Hit");
            if (Shield) return Loss > 0 ? hit : "";
            if (State == "pause") return Loc.L("Der Fänger wartet", "The collector is waiting");
            if (Loss <= 0) return "";
            if (Lost < 0.005) return hit;
            var percent = (int)Math.Ceiling(Lost * 100);
            if (_note.Value != percent || _note.Lang != Loc.Lang) _note = (percent, Loc.Lang, Loc.L($"Treffer, {percent} % verloren", $"Hit, {percent}% lost"));
            return _note.Text;
        }
    }
}
