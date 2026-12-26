using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>
/// Port of src/story/barks.ts: casual remarks of the ship's computer. They react to what happens and never talk over the
/// story. Also refuels on ice.
/// </summary>
public sealed class Barks(GameCore g, StorySystem story)
{
    private static readonly HashSet<string> Ice = ["europa", "ganymede", "callisto", "enceladus", "triton", "miranda"];

    private static readonly Dictionary<string, string> First = new()
    {
        ["mercury"] = "bark_mercury", ["io"] = "bark_io", ["ganymede"] = "bark_ganymede", ["callisto"] = "bark_callisto", ["miranda"] = "bark_miranda",
    };

    /// <summary>Crew: who is missing or back and has not been said yet; who lies on the ground.</summary>
    private (string Line, double T)? _news;
    private readonly HashSet<int> _down = [];
    private bool _refuel, _dark, _jumped, _low;
    private int _scans;
    private double _t;

    private Radio Radio => story.Radio;

    /// <summary>Crew: LOT is recording, or all shall be silent; above 0 LOT is silent too (<see cref="Coop.CrewCtx.Hush"/>).</summary>
    public int Hush { get; set; }

    public void Init()
    {
        var e = g.Events;
        e.On<CrewEvent>("crew", p =>
        {
            if (g.Crew?.Lobby.Started == true && p.Kind is "lost" or "back") _news = (p.Kind == "lost" ? "bark_c_leave" : "bark_c_back", g.Time);
        });
        e.On<Touchdown>("touchdown", p =>
        {
            _dark = false;
            Radio.Bark(p.Hard ? "bark_hard" : "bark_touch", p.Hard ? 20 : 240, 5, 1);
        });
        e.On<Bump>("bump", p => Radio.Bark(p.Reason == "gear" ? "bark_gear" : "bark_slope", 25));
        e.On("liftoff", _ => _dark = _refuel = false);
        e.On<string>("floor", Floor);
        e.On("cruiseStart", _ => Radio.Bark("bark_cruise", 400, 6, 1.2));
        e.On<TravelTarget>("cruiseEnd", Arrived);
        e.On<Scanned>("scanned", p =>
        {
            _scans++;
            Radio.Bark(p.Life ? "bark_scan_life" : _scans % 2 != 0 ? "bark_scan" : "bark_scan2", p.Life ? 200 : 50, 4, 0.5);
        });
        e.On("eva:exit", _ =>
        {
            _jumped = false;
            Radio.Bark("bark_eva", 500, 5, 0.8);
        });
        e.On("eva:enter", _ => Radio.Bark("bark_hatch", 500, 4, 0.4));
        e.On<OxygenEvent>("eva:o2", p =>
        {
            if (p.Level >= 2) Radio.Bark("bark_o2", 60, 8, 0.3);
        });
        e.On("photo", _ => Radio.Bark("bark_photo", 180));
        // Once in the whole game, and only if LOT gets a word in.
        e.On<MachineEvent>("machine", p =>
        {
            var id = p.Kind switch { "struck" => "bark_struck", "jam" => "bark_jam", _ => null };
            if (id is not null && !story.Flags.ContainsKey(id) && Radio.Bark(id, 20, 6, 0.3)) story.Flags[id] = 1;
        });
    }

    private void Floor(string id)
    {
        var a = g.Ship.Alt;
        var above = id switch { "venus" => 48500, "earth" => 1.9e5, "sun" => 7.6e9, _ => Flight.FloorAlt(Bodies.Get(id)) + 5000 };
        if (story.Recovering || a > above) return;
        Radio.Bark(id switch { "venus" => "bark_venus", "earth" => "bark_earth", "sun" => "bark_sun", _ => "bark_gas" }, 90);
    }

    private void Arrived(TravelTarget t)
    {
        var seen = "seen_" + t.Body;
        if (First.TryGetValue(t.Body, out var line) && !story.Flags.ContainsKey(seen))
        {
            story.Flags[seen] = 1;
            Radio.Say(line);
        }
        else
        {
            Radio.Bark("bark_arrive", 300, 5, 1.6);
        }
    }

    public void Update(double dt)
    {
        var s = g.Ship;
        var b = g.World.Ref;
        if (g.Crew is { } crew) People(crew);
        if (s.Landed && Ice.Contains(b.Id) && (g.Mode is "flight" or "eva")) Refuel(dt);
        if ((_t += dt) < 0.25) return;
        _t = 0;
        if (story.Recovering) return;
        if (g.Mode == "flight" && !s.Landed) InFlight(b);
        else if (g.Mode == "eva") OnFoot(b);
    }

    /// <summary>Somebody goes, comes, or lies on the ground.</summary>
    private void People(ICrew crew)
    {
        if (!crew.Lobby.Started) return;
        // The session reports who is missing or back. The host may say it; if it was the host who left, the next one says it.
        if (_news is { } news)
        {
            // In the middle of the silence LOT does not say it.
            if (crew.Quiet || crew.At.Quiet || Hush > 0) _news = news with { T = g.Time };
            else if (crew.Host || g.Time - news.T > 12 || crew.Feed(Feeds.Spoken)?.Id == news.Line) _news = null;
            if (_news is null && crew.Host) Radio.Shout(news.Line);
        }
        var eva = g.Get<IEva>("eva");
        foreach (var m in crew.Members)
        {
            if (m.Station != Station.Down || m.Lost) _down.Remove(m.Slot);
            else if (_down.Add(m.Slot) && !m.Me && m.Body is { } body && eva?.Active == true && body.Pos.DistanceTo(eva.Pos) < 60) Radio.Bark("bark_c_down", 120, 6, 0.3);
        }
    }

    private void Refuel(double dt)
    {
        var s = g.Ship;
        if (s.Fuel < 0.85) _refuel = true;
        if (s.Fuel >= 1 && (g.Crew is null || !_refuel)) return;
        // Otherwise the level comes from the pilot.
        if (g.Crew is null or { Pilot: true }) s.Fuel = Math.Min(1, s.Fuel + dt / 70);
        if (s.Fuel < 1 || !_refuel) return;
        _refuel = false;
        Radio.Bark("bark_fuel_ok", 60, 20);
    }

    private void InFlight(BodyDef b)
    {
        var s = g.Ship;
        if (s.Fuel < 0.2 && !_low)
        {
            _low = true;
            Radio.Bark("bark_fuel", 200, 20);
        }
        else if (s.Fuel > 0.4)
        {
            _low = false;
        }
        if (!b.Landable) return;
        if (g.Get<Flight>("flight")?.Auto is null && s.RadarAlt < 700 && s.VSpeed < -(s.RadarAlt * 0.6 + 7)) Radio.Bark("bark_fast", 40, 1.5, 0.1);
        if (s.Warnings.Contains("FAHRWERK")) Radio.Bark("bark_gear", 45, 2, 1.5);
        if (s.Alt >= 7000 || s.VSpeed >= 0 || _dark || s.Pos.Normalized().Dot(g.World.SunDir) >= -0.06) return;
        _dark = true;
        Radio.Bark("bark_dark", 120, 12);
        if (s.Lights || g.Crew is { Pilot: false }) return;
        s.Lights = true;
        g.Events.Emit("lights", true);
    }

    private void OnFoot(BodyDef b)
    {
        if (g.Get<IEva>("eva") is not { } eva) return;
        var d = eva.Pos.DistanceTo(g.Ship.Pos);
        if (d > 520) Radio.Bark("bark_far", 300, 8);
        if (b.Id != "miranda" || _jumped) return;
        var cliff = Places.Get("verona");
        if (eva.Pos.AngleTo(MathX.LatLonToDir(cliff.Lat, cliff.Lon)) * b.R >= 1500 || d <= 25) return;
        _jumped = true;
        Radio.Bark("bark_jump", 600, 20);
    }
}
