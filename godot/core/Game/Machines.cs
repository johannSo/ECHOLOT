using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/game/machines.ts: abandoned mining robots. They strike the ground and listen for water. Whoever holds the
/// measuring beam into the horn while they listen overloads them. Contract: docs/ACTION.md; numbers: <see cref="MachineRules"/>.
/// This file: list, saved games, loop and display. Machines.Rules.cs: phases, beam, ring, jump. Machines.Moving.cs: places
/// and driving.
/// </summary>
/// <remarks>The picture draws every machine in <see cref="List"/> that is Placed; see <see cref="Prospector"/>.</remarks>
public sealed partial class Machines(GameCore game) : IMachines
{
    private readonly GameCore g = game;
    private readonly List<Prospector> _list = [];
    private readonly JsonObject _local = [];
    private JsonObject? _seen;
    /// <summary>Index of the machine the loop is at: a handler may remove machines meanwhile.</summary>
    private int _at;
    private bool _fighting;
    private double _tip;
    /// <summary>The hint to jump is on the screen.</summary>
    private bool _coached;
    private Prospector? _gauged;
    private string _named = "";

    public string Name => "machines";
    public double Heat { get; private set; }
    public Prospector? Active { get; private set; }
    IMachine? IMachines.Active => Active;
    public bool Dodge { get; private set; }
    public IReadOnlyList<Prospector> List => _list;
    /// <summary>The one with the display at its horn.</summary>
    public Prospector? Gauged => _gauged;

    public GameTask Init()
    {
        g.Events.On("touchdown", _ => Aside());
        return GameTask.Completed;
    }

    // ---------- Orders, saved games ----------

    private Scan? Scan => g.Get<Scan>("scan");
    private StorySystem? Story => g.Get<StorySystem>("story");
    private JsonObject Flags => Story?.Flags ?? _local;
    private JsonObject? Record(string id) => Flags["machines"] is JsonObject all ? all[id] as JsonObject : null;

    /// <summary>Another saved game has been loaded: whatever it does not order again disappears.</summary>
    private void Sync()
    {
        var flags = Flags;
        if (flags == _seen) return;
        if (_seen is not null) while (_list.Count > 0) Remove(_list[0].Id);
        _seen = flags;
    }

    IMachine IMachines.Spawn(MachineOrder order) => Spawn(order);

    public Prospector Spawn(MachineOrder order)
    {
        Sync();
        if (Get(order.Id) is { } known)
        {
            if (known.Order.Body != order.Body)
            {
                Remove(order.Id);
                return Spawn(order);
            }
            known.Order = order;
            if (g.Crew is null && !known.Off && known.Hits >= order.Need) known.Hits = order.Need - 1;
            return known;
        }
        var x = new Prospector(order);
        _list.Add(x);
        x.Changed = () =>
        {
            if (x.Placed) Save(x, true);
        };
        if (Record(order.Id) is { } saved) Load(x, saved);
        if (order.At?.Invoke() is { } wanted) x.Pos = wanted;
        AddTargets(x);
        return x;
    }

    private void Load(Prospector x, JsonObject saved)
    {
        x.Off = saved["off"].Flag();
        x.Hits = (int)(saved["hits"].Number() ?? 0);
        // How many are needed says with a crew whoever computes the machine.
        if (g.Crew is null) x.Hits = Math.Min(x.Hits, x.Order.Need - (x.Off ? 0 : 1));
        x.Struck = (int)(saved["struck"].Number() ?? 0);
        x.LoadBattery(saved["battery"] is null || saved["battery"].Flag());
        if (!x.Off) return;
        x.Phase = MachinePhase.Off;
        x.Dead = 99;
    }

    private void AddTargets(Prospector x)
    {
        Scan?.Add(new ScanPoint
        {
            Id = "schuerfer_" + x.Id, Log = "", Radius = 0.32,
            // The camera outside stands behind the figure: the reach counts from the helmet all the same.
            Range = () => MachineRules.Reach + BehindFigure(),
            Pos = () => x.Placed && Here(x) ? x.Horn : null,
            Enabled = () => x.Awake && !x.Off && g.Mode == "eva",
            Label = () => TargetLabel(x),
            Idle = () => !x.Open,
            Beam = dt => Beam(x, dt),
            Fill = () => x.Fill,
        });
        // While it sleeps: whoever is curious gets an answer.
        Scan?.Add(new ScanPoint
        {
            Id = "schuerfer_ruht_" + x.Id, Log = "tech_schuerfer", Radius = 0.9, Range = () => 14,
            Label = () => Loc.L("Schürfer, reglos", "Prospector, motionless"),
            Pos = () => x.Placed && Here(x) ? x.Pos.AddScaled(x.Nrm, 0.9) : null,
            Enabled = () => !x.Awake && !x.Off && g.Mode == "eva",
            Done = () => g.Ui?.Notify(Loc.L("Firma Nordkolk. Er antwortet nicht, aber seine Batterie ist voll.", "Nordkolk company. It doesn't answer, but its battery is full.")),
        });
    }

    private double BehindFigure() => g.Get<Eva>("eva") is { View: "third" } eva ? g.View.Pos.DistanceTo(eva.Eye) : 0;

    /// <summary>Only one instruction at a time: while the ring is coming, the jump counts. The key is shown only when it does something.</summary>
    private string TargetLabel(Prospector x)
    {
        if (x.Phase == MachinePhase.Hammer) return Scan?.Active == true ? Loc.L("Hammer schlägt: Strahl aus", "Hammer striking: beam off") : "";
        if (_coached) return "";
        return x.Phase == MachinePhase.Listen
            ? Loc.L("Trichter offen: Strahl halten", "Horn open: hold the beam")
            : Loc.L("Trichter zu: warten, bis er horcht", "Horn closed: wait until it listens");
    }

    IMachine? IMachines.Get(string id) => Get(id);

    public Prospector? Get(string id)
    {
        foreach (var x in _list) if (x.Id == id) return x;
        return null;
    }

    public void Remove(string id)
    {
        if (Get(id) is not { } x) return;
        FreeRocks(x);
        var i = _list.IndexOf(x);
        _list.RemoveAt(i);
        if (i <= _at) _at--;
        Scan?.Remove("schuerfer_" + id);
        Scan?.Remove("schuerfer_ruht_" + id);
        if (Active == x) Active = null;
        if (_gauged == x) Gauge(null);
    }

    public void Wake(string id)
    {
        if (Get(id) is not { Off: false, Awake: false } x || g.Crew?.Brawl.Start(x) == false) return;
        x.Awake = true;
        x.Enter(MachinePhase.Drive, -MachineRules.Start);
        Emit(x, "wake");
    }

    public void Sleep(string id)
    {
        if (Get(id) is not { Off: false } x) return;
        x.Awake = false;
        x.Enter(MachinePhase.Sleep);
        x.Ring = -1;
    }

    internal void Emit(Prospector x, string kind, int? n = null) => g.Events.Emit("machine", new MachineEvent(x.Id, kind, n, x.Pos));

    // Numbers go into the save game as double: read back without a file, a JsonNode only gives the type it was made of.
    internal void Save(Prospector x, bool auto = false)
    {
        var (lat, lon) = MathX.DirToLatLon(x.Pos);
        var home = MathX.DirToLatLon(x.Home);
        var (east, north) = MathX.EastNorth(x.Up);
        if (Flags["machines"] is not JsonObject all) Flags["machines"] = all = [];
        all[x.Id] = new JsonObject
        {
            ["body"] = x.Order.Body, ["lat"] = lat, ["lon"] = lon, ["heading"] = Math.Atan2(x.Fwd.Dot(east), x.Fwd.Dot(north)),
            ["hits"] = (double)x.Hits, ["struck"] = (double)x.Struck, ["off"] = x.Off, ["battery"] = x.Battery, ["home"] = new JsonArray(home.Lat, home.Lon),
        };
        if (auto) Story?.Autosave();
    }

    /// <summary>Its world is here, with its ground.</summary>
    private bool Here(Prospector x) => g.World.Ref.Id == x.Order.Body && g.Terrain is not null && g.SurfaceId == x.Order.Body;

    // ---------- Loop ----------

    public void Update(double dt)
    {
        if (dt <= 0) return;
        Sync();
        var brawl = g.Crew?.Brawl;
        // Menu open: everything stays as it is; with a crew the others go on fighting.
        var menu = g.Ui?.MenuOpen == true;
        if (menu && brawl is null) return;
        var eva = g.Get<Eva>("eva");
        var foot = g.Mode == "eva" && eva?.Active == true;
        Prospector? near = null, tip = null;
        var nearest = 1e9;
        Dodge = false;
        for (_at = 0; _at < _list.Count; _at++)
        {
            var x = _list[_at];
            brawl?.Sync(x, dt, Here(x));
            if (!Here(x))
            {
                Leave(x);
                continue;
            }
            if (!x.Placed)
            {
                Place(x);
                if (!x.Placed) continue;
            }
            if (x.Off) x.Dead += dt;
            var d = foot ? eva!.Pos.DistanceTo(x.Pos) : 1e9;
            var mine = foot && !eva!.Locked && Story is not ({ Cine: true } or { Recovering: true }) && d < MachineRules.Far && !menu;
            var live = brawl?.Live(x) ?? mine;
            if (x.Beamed > 0) x.Beamed--;
            x.Lit = x.Beamed > 0 && x.Open;
            if (!x.Awake && !x.Off && x.Order.Near is { } wake && live && (brawl?.Close(x) ?? d) < wake) Wake(x.Id);
            if (foot) Shove(x, eva!, dt);
            if (!x.Awake)
            {
                x.Pose();
                continue;
            }
            if (live)
            {
                if (brawl is null) Advance(x, dt, eva!, eva!.Pos);
                else brawl.Step(x, dt, eva!);
                if (mine) RollRing(x, dt, eva!);
                else RollAway(x, dt);
                if (mine && d < nearest)
                {
                    nearest = d;
                    near = x;
                }
                if (x.Awake && mine) FindCue(x, eva!);
                if (x.Cue != 0 && x == near) tip = x;
            }
            else if (x.Phase != MachinePhase.Drive || x.T > 0)
            {
                x.Enter(MachinePhase.Drive);
                x.Ring = -1;
                x.V = x.Turn = 0;
            }
            x.Pose();
        }
        Active = near;
        var hot = near is not null && nearest < 40
            ? MathX.Saturate((40 - nearest) / 14) * near.Phase switch { MachinePhase.Hammer => 1, MachinePhase.Listen => 0.8, _ => 0.65 }
            : 0;
        Heat = hot > 0 || Heat > 0.002 ? MathX.Damp(Heat, hot, hot > Heat ? 1.2 : 0.45, dt) : 0;
        var fight = near is not null && nearest < MachineRules.Fight;
        if (Scan is { } scan && fight != _fighting) scan.Fight = _fighting = fight;
        Coach(Scan is not null && fight ? tip : null);
        Gauge(fight ? near : null);
    }

    /// <summary>The ring is none of my business: I am on board or in the menu.</summary>
    private static void RollAway(Prospector x, double dt)
    {
        if (x.Ring < 0) return;
        x.Passed = true;
        x.Ring += dt;
        if (x.Ring * MachineRules.RingSpeed > MachineRules.RingReach) x.Ring = -1;
    }

    /// <summary>The player is on another world.</summary>
    private void Leave(Prospector x)
    {
        if (x.Placed)
        {
            x.Placed = false;
            FreeRocks(x);
        }
        if (x.Awake) x.Enter(MachinePhase.Drive);
        x.Ring = -1;
    }

    // ---------- Display ----------

    /// <summary>Key to jump with, until somebody has got over the ring three times.</summary>
    private void Coach(Prospector? x)
    {
        var cue = x is not null && g.Settings.Resist != "ruhig" && (Flags["ring_ok"].Number() ?? 0) < 3 ? x.Cue : 0;
        var p = cue == 1 ? MathX.Round(20 * MathX.Saturate(1 - x!.Ready / Math.Max(0.1, x.Span))) / 20 : 0;
        var tip = cue * 10 + p;
        _coached = cue > 0;
        if (tip == _tip) return;
        _tip = tip;
        var text = cue switch
        {
            2 => Loc.L("Jetzt springen", "Jump now"),
            1 => Loc.L("Bereit zum Springen", "Get ready to jump"),
            _ => null,
        };
        g.Ui?.Prompt("machine", text, cue == 2 ? new PromptOpts("LEER") { Hot = true } : new PromptOpts(Progress: p));
    }

    /// <summary>Display at the horn: progress of the beam as a ring, below it a diamond for every hit that is needed.</summary>
    private void Gauge(Prospector? x)
    {
        var name = x is null ? "" : g.Crew?.Brawl.Label(x) ?? Loc.L("Schürfer", "Prospector");
        if (x == _gauged && name == _named) return;
        _gauged = x;
        _named = name;
        g.Ui?.Marker("schuerfer_ziel", x is null ? null : GaugeOf(x, name));
    }

    /// <summary>A method of its own: what a lambda captures is allocated as soon as the method begins, and Gauge runs in every frame.</summary>
    private MarkerDef GaugeOf(Prospector x, string name) => new(() => x.Horn, name, "gauge", Edge: true)
    {
        Gauge = () => new MarkerGauge(x.Fill, x.Open && !(x.Rolling && _coached), x.Hits, x.Need, 0.2),
    };
}
