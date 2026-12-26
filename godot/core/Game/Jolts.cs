using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/game/jolts.ts: small thrills. Jupiter: two close strokes of lightning during the descent (<see cref="Arm"/>),
/// each a single flash (no flicker, for people sensitive to light), a jolt, 1.5 s of darkness in the cockpit, then the
/// screens start again. The ship can always be steered and nothing is ever lost. Europa: <see cref="Geiger"/> = clicks per
/// second in the suit. Contract: docs/ACTION.md.
/// </summary>
/// <remarks>The picture draws <see cref="Bolt"/> while there is one; the flash of the clouds comes through IClouds.Flashes.</remarks>
public sealed class Jolts : IJolts
{
    /// <summary>Greatest height (m above 1 bar) of the two strokes.</summary>
    private static readonly double[] Top = [42e3, 24e3];
    /// <summary>
    /// In s: least time between two strokes, how long the picture has to be fully visible after a fade (loaded game), silence
    /// on the radio before a stroke, length of the darkness, length of the restart.
    /// </summary>
    private const double Gap = 5, Clear = 2.5, Quiet = 1, Dark = 1.5, Back = 1.3;

    private readonly GameCore g;
    private double _quiet, _since = 99, _clear, _t = 99, _amp, _drift;
    /// <summary>Length of the darkness this time.</summary>
    private double _dark = Dark;
    private bool _power;
    private DVec3 _pos;
    private int _slot = -1;

    public Jolts(GameCore game)
    {
        g = game;
        g.Events.On("mode", _ => Restore());
        g.Events.On("story", _ => Disarm());
    }

    public string Name => "jolts";
    public int Count { get; private set; }
    public bool Armed { get; private set; }
    /// <summary>Clicks per second, only worth mentioning on foot on Europa.</summary>
    public double Geiger { get; private set; }
    /// <summary>The stroke that is flashing right now, or null.</summary>
    public BoltPath? Bolt { get; private set; }

    public void Arm()
    {
        Restore();
        Armed = true;
        Count = 0;
        _quiet = 0;
        _since = 99;
    }

    public void Disarm()
    {
        Restore();
        Armed = false;
    }

    /// <summary>Crew: a stroke at this place (true position), for everybody at the same time.</summary>
    /// <param name="at">Where it strikes.</param>
    /// <param name="dark">So long the cockpit is dark, s.</param>
    public void Hit(in DVec3 at, double dark = Dark)
    {
        _dark = dark;
        Strike(at);
    }

    /// <summary>Crew: somebody has changed the fuse, the power comes back so many seconds sooner.</summary>
    public void Sooner(double seconds)
    {
        if (_power && _t < _dark) _t = Math.Min(_dark, _t + seconds);
    }

    public void OnRef(string from, string to) => Restore();

    private IReadOnlyList<CloudFlash>? Flashes => g.Get<IClouds>("clouds")?.Flashes;
    private void SetPower(double k) => g.Get<IShipView>("shipView")?.Power(k);

    /// <summary>Power on board is back, the flash is off.</summary>
    private void Restore()
    {
        if (_power)
        {
            _power = false;
            SetPower(1);
        }
        if (_slot >= 0 && Flashes is { } flashes) flashes[_slot].W = flashes[_slot].Amp = 0;
        _slot = -1;
        _amp = 0;
        _t = 99;
        Bolt = null;
    }

    /// <summary>Landing, radio, scenes of the story, open menus and the fade-in of a loaded game come first.</summary>
    private bool Free()
    {
        if (g.Mode != "flight" || _clear <= Clear || g.World.Ref.Id != "jupiter" || g.Ship.Landed) return false;
        if (g.Get<Flight>("flight") is { } flight && (flight.Auto is not null || flight.Locked)) return false;
        return g.Get<IStoryGoal>("story") is not { } story || !(story.Cine || story.Choosing || story.Recovering || story.RadioBusy);
    }

    public void Update(double dt)
    {
        if (dt <= 0) return;
        Click(dt);
        _since += dt;
        _clear = g.Pipeline.Fade > 0.98 ? _clear + dt : 0;
        if (_t < _dark + Back) Darkness(dt);
        if (!Armed) return;
        _quiet = Free() ? _quiet + dt : 0;
        var altitude = g.Ship.Alt;
        if (Count >= 2)
        {
            if (!_power) Armed = false;
            return;
        }
        if (_quiet < Quiet || _since < Gap || altitude > Top[Count]) return;
        // Right below this LOT speaks up.
        if (altitude is > 14e3 and < 15.2e3) return;
        Strike();
    }

    private void Strike(DVec3? at = null)
    {
        var ship = g.Ship;
        var d = 900 + 500 * g.Rng.Next();
        Count++;
        _since = 0;
        _t = 0;
        _power = true;
        SetPower(0);
        // Ahead at an angle, so that it is seen, but beside the middle of the picture and in front of the window posts.
        var up = ship.Pos.Normalized();
        var ahead = new DVec3(0, 0, -1).Rotate(g.View.Quat);
        ahead = ahead.AddScaled(up, -ahead.Dot(up)).Normalized();
        var right = ahead.Cross(up);
        _pos = ship.Pos.AddScaled(ahead, d * 0.97).AddScaled(right, d * 0.25 * (Count % 2 != 0 ? 1 : -1)).AddScaled(up, 250);
        if (at is { } place) _pos = place;
        Bolt = new BoltPath(g.Rng, _pos, up);
        if (Flashes is { } flashes)
        {
            _slot = flashes[0].T > flashes[1].T ? 0 : 1;
            var mine = flashes[_slot];
            mine.Pos = _pos;
            mine.Amp = 0;
            flashes[1 - _slot].Amp = 0;
            _amp = g.Light.SunRaw.X * 0.1;
        }
        g.Get<Flight>("flight")?.AddShake(1.05);
        g.Events.Emit("lightning", new LightningEvent(d, 1, true));
        g.Events.Emit("jolt", new JoltEvent(Count));
    }

    private void Darkness(double dt)
    {
        _t += dt;
        if (_t < _dark) return;
        SetPower(MathX.Smoothstep(0, 1, (_t - _dark) / Back));
        if (_t < _dark + Back) return;
        _power = false;
        SetPower(1);
    }

    /// <summary>One flash: 50 ms up, then a soft decay.</summary>
    private double Flash => _t < 1.4 ? MathX.Smoothstep(0, 0.05, _t) * Math.Exp(-_t * 5.5) : 0;

    public void Late(double dt)
    {
        if (Bolt is not null)
        {
            if (_t < 0.7) Bolt.Level = MathX.Smoothstep(0, 0.04, _t) * Math.Exp(-_t * 8);
            else Bolt = null;
        }
        if (_slot < 0 || Flashes is not { } flashes) return;
        var flash = flashes[_slot];
        if (_t >= 1.4)
        {
            flash.W = 0;
            _slot = -1;
            return;
        }
        var w = Flash;
        flash.Pos = _pos;
        flash.Amp = 0;
        flash.T = 0;
        flash.W = _amp * w;
        var k = g.Light.SunRaw.X * 0.9 * w;
        var glow = new DVec3(k * 0.86, k * 0.92, k);
        g.Light.AmbientSky += glow;
        g.Light.AmbientGround += glow;
    }

    /// <summary>
    /// Europa lies in the radiation belt of Jupiter: outside a good five clicks per second, fewer in the shadow of the ship,
    /// next to nothing on board and below the ice.
    /// </summary>
    private void Click(double dt)
    {
        var europa = g.World.Ref.Id == "europa";
        double want = 0;
        if (europa && g.Mode == "eva")
        {
            _drift += dt;
            var d = g.Get<IEva>("eva") is { } eva ? eva.Pos.DistanceTo(g.Ship.Pos) : 99;
            want = (5.2 + 1.3 * Math.Sin(_drift * 0.31) + 0.8 * Math.Sin(_drift * 0.83 + 2)) * (0.4 + 0.6 * MathX.Smoothstep(5, 16, d));
        }
        else if (europa && (g.Mode == "dive" || (g.Mode == "flight" && g.Ship.Landed))) want = 0.12;
        Geiger = MathX.Damp(Geiger, want, 1.6, dt);
        if (Geiger < 0.01) Geiger = 0;
    }
}
