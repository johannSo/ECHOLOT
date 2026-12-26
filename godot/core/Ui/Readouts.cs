using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Ui;

/// <summary>A bar of 0…1 that only counts as changed in steps one can see.</summary>
public struct BarValue
{
    public double Value { get; private set; }

    public bool Set(double v, double step = 0.01)
    {
        v = MathX.Round(MathX.Saturate(v) / step) * step;
        if (v == Value) return false;
        Value = v;
        return true;
    }
}

/// <summary>
/// Port of the numbers in src/ui/hud.ts: instruments of the outside view, of the suit, of the capsule, of the cruise and of the
/// Listener. The fight with the ice has a class of its own, <see cref="IceReadout"/>.
/// Texts are renewed twelve times per second. Every group counts its Version up when something in it has changed.
/// </summary>
/// <remarks>In the cockpit the screens of the ship show all this, so the HUD has nothing there, as in the original.</remarks>
public sealed class Readouts
{
    private const int TextEvery = 5;

    private readonly GameCore g;
    private readonly HudSources _sources;
    private string _from = "";
    private int _frame;

    public Readouts(GameCore game, HudSources sources)
    {
        g = game;
        _sources = sources;
        g.Events.On("cruiseStart", _ => _from = g.World.Ref.Name);
        g.Events.On("mode", _ => _frame = 0);
    }

    // ---------- What is shown ----------

    /// <summary>Flying with the camera outside.</summary>
    public bool Outside { get; private set; }
    /// <summary>Close to the ground: the landing aid.</summary>
    public bool Landing { get; private set; }
    public bool OnFoot { get; private set; }
    public bool Helmet { get; private set; }
    public bool Diving { get; private set; }
    public bool Cruising { get; private set; }
    public bool ListenerOn { get; private set; }

    // ---------- Flight ----------

    public int FlightVersion { get; private set; }
    public TextCell Speed { get; } = new();
    public TextCell SpeedUnit { get; } = new();
    public TextCell Heading { get; } = new();
    /// <summary>Empty while time runs normally.</summary>
    public TextCell Warp { get; } = new();
    public TextCell Altitude { get; } = new();
    public TextCell AltitudeUnit { get; } = new();
    public TextCell Climb { get; } = new();
    public bool Sinking { get; private set; }
    /// <summary>Empty when there is no ground below.</summary>
    public TextCell Radar { get; } = new();
    /// <summary>Empty without air.</summary>
    public TextCell Pressure { get; } = new();
    public TextCell Gear { get; } = new();
    public BarValue Thrust, Fuel;
    public bool FuelLow { get; private set; }
    /// <summary>Place of the plumb bob on the scale of heights (1 m … 100 000 km), 0…1.</summary>
    public BarValue Lead;

    /// <summary>Artificial horizon in rad.</summary>
    public double Pitch { get; private set; }
    public double Roll { get; private set; }

    /// <summary>Warnings of the ship as they are read, renewed only when they change.</summary>
    public IReadOnlyList<string> Warnings => _warnings;
    public int WarningVersion { get; private set; }
    private readonly List<string> _warnings = [], _warningIds = [];

    // ---------- Landing aid ----------

    /// <summary>Drift to the right and ahead in m/s.</summary>
    public double DriftX { get; private set; }
    public double DriftY { get; private set; }
    public double Drift => MathX.Hypot(DriftX, DriftY);
    public bool DriftBad => Drift > 3 && g.Ship.RadarAlt < 40;
    public double Sink => Math.Max(0, -g.Ship.VSpeed);
    /// <summary>Sink rate that is safe at this height.</summary>
    public double SinkLimit => Math.Max(2, g.Ship.RadarAlt * 0.45 + 2);
    public bool SinkBad => Sink > SinkLimit * 1.1;
    /// <summary>Slope of the ground in degrees.</summary>
    public double Slope { get; private set; }
    public bool SlopeKnown => g.Terrain is not null;
    public TextCell DriftText { get; } = new();
    public TextCell SlopeText { get; } = new();
    public TextCell SinkText { get; } = new();

    // ---------- Suit ----------

    public int SuitVersion { get; private set; }
    public TextCell Oxygen { get; } = new();
    public BarValue OxygenBar, Gas;
    public bool OxygenLow { get; private set; }
    public TextCell SuitPressure { get; } = new();
    public TextCell Outdoors { get; } = new();
    public TextCell ShipDistance { get; } = new();
    public TextCell ShipDistanceUnit { get; } = new();
    public TextCell Gravity { get; } = new();
    public bool Lamp { get; private set; }
    public bool Visor { get; private set; }

    // ---------- Capsule ----------

    public int DiveVersion { get; private set; }
    /// <summary>In m below the surface of the ice.</summary>
    public TextCell Depth { get; } = new();
    public TextCell WaterPressure { get; } = new();
    public TextCell Water { get; } = new();
    public TextCell DiveHeading { get; } = new();
    public TextCell DiveSpeed { get; } = new();
    public bool DiveLamp { get; private set; }
    public string DiveLampText => DiveLamp ? Loc.L("an", "on") : Loc.L("aus", "off");
    /// <summary>Place of the plumb bob between the lower side of the ice (0) and the lake bed (1).</summary>
    public BarValue DepthLead;

    // ---------- Cruise ----------

    public int CruiseVersion { get; private set; }
    public TextCell From { get; } = new();
    public TextCell To { get; } = new();
    public TextCell Days { get; } = new();
    public TextCell Date { get; } = new();
    public TextCell Left { get; } = new();
    /// <summary>The key for fast forward is offered.</summary>
    public bool CanSkip { get; private set; }
    public BarValue Way;

    // ---------- Listener ----------

    public TextCell Reception { get; } = new();
    public double ReceptionLevel { get; private set; }
    /// <summary>Direction to the source: −1 left … 1 right, or null.</summary>
    public double? Bearing { get; private set; }

    /// <summary>Once per frame, when the camera is fixed and the HUD is to be seen.</summary>
    public void Update()
    {
        var s = g.Ship;
        var eva = g.Mode == "eva" ? g.Get<Eva>("eva") : null;
        Outside = g.Mode == "flight" && g.Get<Flight>("flight")?.Cam == "chase";
        Landing = Outside && !s.Landed && g.World.Ref.Landable && s.RadarAlt < 1500;
        OnFoot = g.Mode == "eva";
        Helmet = eva?.View == "first";
        Diving = g.Mode == "dive";
        Cruising = g.Mode == "cruise";
        var texts = _frame++ % TextEvery == 0;
        // Phase G: in co-op the Listener is also seen from a sensor head during the cruise.
        ListenerOn = g.Mode is "flight" or "eva" or "dive" && _sources.Listener?.Shown() == true;
        if (ListenerOn) UpdateListener(_sources.Listener!, texts);
        if (texts) UpdateWarnings();
        if (Outside)
        {
            Attitude();
            if (texts) UpdateFlight();
            if (Landing) UpdateLanding(texts);
        }
        if (eva is not null && texts) UpdateSuit(eva);
        if (Diving && texts && g.Get<Dive>("dive") is { } dive) UpdateDive(dive.Depth, dive.Quat, dive.Vel.Length, dive.Lamp, dive.IceDepth, dive.FloorDepth);
        if (Cruising && g.Get<Cruise>("cruise") is { } cruise) UpdateCruise(cruise, texts);
    }

    private static string WarningText(string id) => id switch
    {
        "AUSSENDRUCK" => Loc.L("Außendruck zu hoch", "Outside pressure too high"),
        "TREIBSTOFF" => Loc.L("Treibstoff unter 20 %", "Fuel below 20%"),
        "SINKRATE" => Loc.L("Sinkrate zu hoch", "Sink rate too high"),
        "FAHRWERK" => Loc.L("Fahrwerk ausfahren: ", "Lower landing gear: ") + KeyNames.Of("gear"),
        _ => id,
    };

    private void UpdateWarnings()
    {
        var show = g.Mode == "flight" && !g.Ship.Landed;
        var count = show ? g.Ship.Warnings.Count : 0;
        var same = count == _warningIds.Count;
        for (var i = 0; same && i < count; i++) same = _warningIds[i] == g.Ship.Warnings[i];
        if (same) return;
        _warningIds.Clear();
        _warnings.Clear();
        for (var i = 0; i < count; i++)
        {
            _warningIds.Add(g.Ship.Warnings[i]);
            _warnings.Add(WarningText(g.Ship.Warnings[i]));
        }
        WarningVersion++;
    }

    /// <summary>The language has changed: all texts are written anew.</summary>
    public void Relabel()
    {
        _warningIds.Clear();
        _warnings.Clear();
        _frame = 0;
        WarningVersion++;
        FlightVersion++;
        SuitVersion++;
        DiveVersion++;
        CruiseVersion++;
    }

    private void Attitude()
    {
        var up = g.Ship.Pos.Normalized().Rotate(g.Ship.Quat.Inverse());
        Pitch = Math.Asin(MathX.Clamp(-up.Z, -1, 1));
        Roll = Math.Atan2(up.X, up.Y);
    }

    /// <summary>Course of the nose in degrees, 0 = north.</summary>
    public static double HeadingOf(in DQuat q, in DVec3 up)
    {
        var (east, north) = MathX.EastNorth(up);
        var f = new DVec3(0, 0, -1).Rotate(q);
        return (Math.Atan2(f.Dot(east), f.Dot(north)) / MathX.Deg + 360) % 360;
    }

    private void UpdateFlight()
    {
        var s = g.Ship;
        var b = g.World.Ref;
        var up = s.Pos.Normalized();
        var changed = false;
        Span<char> buffer = stackalloc char[64];

        var w = new CharWriter(buffer);
        changed |= SpeedUnit.Set(Fmt.Speed(ref w, s.Speed));
        changed |= Speed.Set(w.Text);
        w = new CharWriter(buffer);
        changed |= AltitudeUnit.Set(Fmt.Dist(ref w, s.Alt));
        changed |= Altitude.Set(w.Text);
        w = new CharWriter(buffer);
        Fmt.Heading(ref w, HeadingOf(s.Quat, up));
        changed |= Heading.Set(w.Text);
        w = new CharWriter(buffer);
        if (s.Warp > 1.5)
        {
            w.Add('×');
            w.Number(s.Warp, s.Warp < 10 ? 1 : 0);
        }
        changed |= Warp.Set(w.Text);
        changed |= Thrust.Set(Math.Max(s.ThrMain, s.ThrLift));
        changed |= Fuel.Set(s.Fuel);
        if (FuelLow != s.Fuel < 0.2) changed = true;
        FuelLow = s.Fuel < 0.2;

        var sinking = s.VSpeed < -0.05;
        if (Sinking != sinking) changed = true;
        Sinking = sinking;
        w = new CharWriter(buffer);
        Fmt.SpeedUnit(ref w, Math.Abs(s.VSpeed));
        changed |= Climb.Set(w.Text);
        w = new CharWriter(buffer);
        if (b.Landable && s.Alt < 12000)
        {
            if (s.Landed) w.Add(Loc.L("am Boden", "landed"));
            else Fmt.DistUnit(ref w, s.RadarAlt);
        }
        changed |= Radar.Set(w.Text);
        w = new CharWriter(buffer);
        if ((s.Pressure > 0.5 || b.Kind == "gas") && b.Atmo is not null) Fmt.Pressure(ref w, s.Pressure);
        changed |= Pressure.Set(w.Text);
        changed |= Gear.Set(s.Gear > 0.99 ? Loc.L("verriegelt", "locked") : s.Gear < 0.01 ? Loc.L("eingefahren", "retracted") : Loc.L("fährt", "moving"));
        changed |= Lead.Set(Math.Log10(Math.Max(1, s.Alt)) / 8, 0.002);
        if (g.Terrain is { } terrain && s.Alt < 3000 && b.Landable) Slope = Math.Acos(MathX.Clamp(terrain.NormalAt(s.Pos, 4).Dot(up), -1, 1)) / MathX.Deg;
        if (changed) FlightVersion++;
    }

    private void UpdateLanding(bool texts)
    {
        var s = g.Ship;
        var up = s.Pos.Normalized();
        var ahead = new DVec3(0, 0, -1).Rotate(s.Quat).ProjectOnPlane(up).Normalized();
        DriftX = s.Vel.Dot(ahead.Cross(up));
        DriftY = s.Vel.Dot(ahead);
        if (!texts) return;
        Span<char> buffer = stackalloc char[32];
        var w = new CharWriter(buffer);
        w.Number(Drift, 1);
        w.Add(" m/s");
        DriftText.Set(w.Text);
        w = new CharWriter(buffer);
        if (SlopeKnown)
        {
            w.Number(Slope);
            w.Add('°');
        }
        else w.Add('–');
        SlopeText.Set(w.Text);
        w = new CharWriter(buffer);
        w.Number(Sink, 1);
        w.Add(" m/s");
        SinkText.Set(w.Text);
    }

    private void UpdateSuit(Eva e)
    {
        var b = g.World.Ref;
        var changed = false;
        Span<char> buffer = stackalloc char[64];
        var w = new CharWriter(buffer);
        w.Number(e.O2 * 100);
        changed |= Oxygen.Set(w.Text);
        changed |= OxygenBar.Set(e.O2, 0.005);
        if (OxygenLow != e.O2 < 0.25) changed = true;
        OxygenLow = e.O2 < 0.25;
        changed |= Gas.Set(e.Gas);
        changed |= SuitPressure.Set("296 hPa");
        w = new CharWriter(buffer);
        Fmt.Temp(ref w, g.Atmos is { } air && air.Body.Id == b.Id ? air.Params.T0 : b.TempK);
        changed |= Outdoors.Set(w.Text);
        w = new CharWriter(buffer);
        w.Number(b.G / 9.81, b.G < 0.5 ? 3 : 2);
        w.Add(" g");
        changed |= Gravity.Set(w.Text);
        if (Lamp != e.Lamp || Visor != e.Visor) changed = true;
        (Lamp, Visor) = (e.Lamp, e.Visor);
        w = new CharWriter(buffer);
        changed |= ShipDistanceUnit.Set(Fmt.Dist(ref w, e.Pos.DistanceTo(e.HatchPos())));
        changed |= ShipDistance.Set(w.Text);
        if (changed) SuitVersion++;
    }

    /// <summary>Instruments of the capsule. In a lake there is no north: the heading counts from −z of the dive.</summary>
    /// <param name="depth">Depths in m below the surface of the ice.</param>
    public void UpdateDive(double depth, in DQuat quat, double speed, bool lamp, double iceDepth, double floorDepth)
    {
        Span<char> buffer = stackalloc char[64];
        var w = new CharWriter(buffer);
        w.Number(depth);
        var changed = Depth.Set(w.Text);
        w = new CharWriter(buffer);
        Fmt.Pressure(ref w, depth * 1.314 * 960);
        changed |= WaterPressure.Set(w.Text);
        changed |= Water.Set("−3 °C");
        var ahead = new DVec3(0, 0, -1).Rotate(quat);
        w = new CharWriter(buffer);
        Fmt.Heading(ref w, (Math.Atan2(ahead.X, -ahead.Z) / MathX.Deg + 360) % 360);
        changed |= DiveHeading.Set(w.Text);
        w = new CharWriter(buffer);
        w.Number(speed, 1);
        w.Add(" m/s");
        changed |= DiveSpeed.Set(w.Text);
        if (DiveLamp != lamp) changed = true;
        DiveLamp = lamp;
        changed |= DepthLead.Set((depth - iceDepth) / Math.Max(1, floorDepth - iceDepth), 0.002);
        if (changed) DiveVersion++;
    }

    private void UpdateCruise(Cruise c, bool texts)
    {
        if (Way.Set(c.Progress, 0.0005)) CruiseVersion++;
        if (!texts) return;
        var part = MathX.Clamp((c.Progress - 0.16) / 0.68, 0, 1);
        var changed = From.Set(_from.Length > 0 ? _from : g.World.Ref.Name);
        changed |= To.Set(c.Target is { } t ? Bodies.Get(t.Body).Name : "");
        Span<char> buffer = stackalloc char[64];
        var w = new CharWriter(buffer);
        var hours = c.Days < 1.5;
        if (!hours) w.Add(Loc.L("Tag ", "Day "));
        w.Number(hours ? c.Days * 24 * part : MathX.Round(c.Days * part));
        w.Add(Loc.L(" von ", " of "));
        w.Number(hours ? c.Days * 24 : c.Days);
        if (hours) w.Add(Loc.L(" Stunden", " hours"));
        changed |= Days.Set(w.Text);
        w = new CharWriter(buffer);
        Fmt.Date(ref w, g.World.Jd);
        changed |= Date.Set(w.Text);
        w = new CharWriter(buffer);
        if (!Loc.En) w.Add("noch ");
        Fmt.DistUnit(ref w, c.Remaining);
        if (Loc.En) w.Add(" to go");
        changed |= Left.Set(w.Text);
        var skip = c.Progress < 0.9;
        if (skip != CanSkip) changed = true;
        CanSkip = skip;
        if (changed) CruiseVersion++;
    }

    private void UpdateListener(ListenerSource r, bool texts)
    {
        ReceptionLevel = r.Level();
        if (r.Bearing() is { } p)
        {
            var d = (p - g.View.Pos).Rotate(g.View.Quat.Inverse());
            Bearing = MathX.Clamp(Math.Atan2(d.X, -d.Z) / 1.6, -1, 1);
        }
        else Bearing = null;
        if (!texts) return;
        if (_sources.Placing?.Invoke() is { Close: true } placing)
        {
            Reception.Set(placing.Word ?? "");
            return;
        }
        if (ReceptionLevel < 0.05 && !r.HasSource() && _sources.Sending?.Invoke() is { } sending)
        {
            Reception.Set(sending);
            return;
        }
        var peak = 0f;
        foreach (var v in r.Wave) peak = Math.Max(peak, Math.Abs(v));
        var w = new CharWriter(stackalloc char[32]);
        if (ReceptionLevel < 0.05) w.Add(peak > 0.25 ? Loc.L("verklingt", "fading") : Loc.L("nur Rauschen", "noise only"));
        else
        {
            w.Add(Loc.L("Empfang ", "Signal "));
            w.Number(ReceptionLevel * 100);
            w.Add(Loc.L(" %", "%"));
        }
        Reception.Set(w.Text);
    }
}
