using Echolot.Core.Game;

namespace Echolot.Core.Audio;

/// <summary>Which event is heard how.</summary>
public sealed partial class Sound
{
    /// <summary>s between two sounds of the interface.</summary>
    private const double UiPause = 0.07;

    private double _lifeT = -1e9, _aimT = -1e9, _floorT = -1e9;
    private string _aim = "";
    /// <summary>Seconds since the last sound of the interface, in real time.</summary>
    private double _uiT = 1;

    private void Listen()
    {
        Action.Listen(_listeners);
        ListenToStory();
        ListenToShip();
        ListenToSuit();
        ListenToDive();
        _listeners.On<Settings>("settings", _ => ApplySettings());
        _listeners.On<bool>("paused", e.SetPaused);
        _listeners.On("photo", () => Foley.One("switch", 0.5, 1.3, bus: Category.Ui));
    }

    private void ListenToStory()
    {
        var on = _listeners;
        on.On<IdEvent>("cue", p => Cue(p.Id));
        on.On<StoryStep>("story", p =>
        {
            if (p.Step != "m0" && Foley.Power < 1) Foley.Boot(true, false);
            Foley.Descend(false);
            Score.Stage(p.Step, p.Stage);
        });
        on.On<IdEvent>("say:end", p => Score.SayEnd(p.Id));
        on.On<ModeChange>("mode", p =>
        {
            if (p.To == "eva")
            {
                Need("foot");
                Need("suit");
            }
            if (p.To == "dive") Need("dive");
            if (p.To == "menu") Score.Release();
        });
        on.On("cruiseEnd", () => Score.Wonder(0.8));
        on.On<ObjectiveChange>("objective", p => Objective(p.Text));
    }

    private void Cue(string id)
    {
        switch (id)
        {
            case "new_game" or "cockpit_off": Foley.Boot(false, false); break;
            case "cockpit_boot": Foley.Boot(true); break;
            case "m0_free" when Foley.Power < 0.5: Foley.Boot(true, false); break;
            case "m5_descent": Foley.Descend(true); break;
            case "m5_water" or "m5_surface": Foley.Descend(false); break;
        }
        if (id.StartsWith("life_", StringComparison.Ordinal)) _lifeT = e.Now;
        // Free exploration: the ship wakes up, the music follows the place.
        if (id == "cockpit_boot" && _ear.StoryDone) return;
        Score.Cue(id);
    }

    private void ListenToShip()
    {
        var on = _listeners;
        var f = Foley;
        on.On<Touchdown>("touchdown", p => f.Touchdown(p.V, p.Hard));
        on.On("liftoff", () => f.One("creak", 0.3, 0.9));
        on.On<Bump>("bump", p => f.One("dust_hit", Math.Min(1, 0.4 + p.V * 0.1), 0.6));
        on.On("crash", f.Crash);
        // Comes in every frame while the ship hangs at its lowest height.
        on.On("floor", () =>
        {
            if (e.Now - _floorT <= 7) return;
            _floorT = e.Now;
            f.One("creak", 0.5, 0.8);
        });
        on.On<double>("gear", x => f.One(x != 0 ? "gear_extend" : "gear_retract", 0.8));
        on.On("lights", () =>
        {
            var outside = _ear.Outside;
            f.One("switch", outside ? 0.35 : 0.6, 1, outside ? 1800 : MediumPaths.Open, bus: outside ? Category.Suit : Category.Cabin);
        });
        on.On<bool>("autoland", x => f.One("switch", 0.5, x ? 1.05 : 0.9));
        on.On("decouple", () => f.One("switch", 0.5, 0.95));
        on.On<bool>("receiver", x => f.One(x ? "radio_on" : "radio_off", 0.35));
        on.On<LightningEvent>("lightning", p =>
        {
            if (!p.Near) f.Lightning(p.Distance, p.Power);
        });
    }

    private void ListenToSuit()
    {
        var on = _listeners;
        var f = Foley;
        on.On<StepEvent>("step", step =>
        {
            if (g.Crew?.Sound.Hush != true) f.Step(step);
        });
        on.On("eva:hardland", () => f.One("land", 1, 0.8));
        on.On<bool>("hatch", open => f.One(open ? "airlock_out" : "airlock_in", 0.8));
        on.On("visor", () => f.One("suit_cloth", 0.6, 1.3));
        on.On<IdEvent>("interact", p => Use(p.Id));
        on.On("scan:start", () => f.Scan(true));
        on.On("scan:stop", () => f.Scan(false));
        on.On<Scanned>("scanned", p =>
        {
            f.Scan(false);
            f.One("scan_confirm", 0.6);
            if (!p.Life) return;
            Score.Closeness(0.9);
            if (e.Now - _lifeT > 15 && !Score.Silent && !_ear.Cine) Score.Hit("discovery", 0.8);
        });
    }

    /// <summary>Something is used with F.</summary>
    private void Use(string id)
    {
        if (id.Contains("core", StringComparison.Ordinal))
        {
            Foley.One("core_pull", 0.9);
            return;
        }
        // The hatch is heard by "hatch", building by "post" and "storm".
        if (id.StartsWith("ship_", StringComparison.Ordinal) || id.StartsWith("post_", StringComparison.Ordinal)) return;
        if (Has("anker") || Has("anchor") || Has("mast")) return;
        if (Has("capsule") || Has("dive")) Foley.One("hatch", 0.5, 1, 1200, bus: Category.Suit);
        else Foley.One("switch", 0.5, 0.9, 3000, bus: _ear.Outside ? Category.Suit : Category.Cabin);

        bool Has(string part) => id.Contains(part, StringComparison.Ordinal);
    }

    private void ListenToDive()
    {
        var on = _listeners;
        var f = Foley;
        on.On<DivePingEvent>("dive:ping", p => f.Sonar(p.D));
        on.On("dive:breakthrough", f.Breach);
        on.On<SpeedEvent>("dive:bump", p => f.One("impact_hull", Math.Min(0.5, 0.15 + p.V * 0.15), 0.8, 900, bus: Category.Water));
        on.On("dive:answer", () => f.One("singer_call", 0.75));
        on.On("dive:water", Free);
        on.On("dive:end", () => f.Ascend(true));
        on.On("dive:surface", Free);

        void Free()
        {
            f.Descend(false);
            f.Ascend(false);
        }
    }

    /// <summary>A new goal, but not every new number in it.</summary>
    private void Objective(string? text)
    {
        var aim = text is null ? "" : string.Concat(text.Where(c => c is not (>= '0' and <= '9' or '.' or ',')));
        if (aim.Length == 0 || aim == _aim) return;
        _aim = aim;
        if (e.Now - _aimT <= 6 || _ear.Cine || Score.Silent) return;
        _aimT = e.Now;
        Foley.One("ui_objective", 0.4);
    }

    // ---------- Interface: very quiet, not more often than every 70 ms ----------

    /// <summary>Another button has the keys or the mouse on it.</summary>
    public void UiMove() => Ui("ui_move", 0.28);

    /// <summary>A button has been pressed.</summary>
    public void UiSelect()
    {
        _uiT = UiPause;
        Ui("ui_select", 0.42);
    }

    /// <summary>Escape in a menu.</summary>
    public void UiBack() => Ui("ui_back", 0.35);

    private void Ui(string id, double gain)
    {
        if (_uiT < UiPause || !e.Running) return;
        _uiT = 0;
        Foley.One(id, gain);
    }
}
