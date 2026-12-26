using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>On the ground oneself: without air, or knocked over by the ring of a prospector.</summary>
public sealed partial class Help
{
    private static readonly PromptOpts Resting = new("F", 0);

    /// <summary>Seconds left to wait for friends, and seconds left on the back after a fall.</summary>
    private double _left, _daze;
    /// <summary>Seconds F is held so as not to wait any longer.</summary>
    private double _wait;
    /// <summary>Distance of the others, smoothed: tells who comes closer.</summary>
    private readonly double[] _far = new double[CrewTables.Max];
    private string _come = "";
    private double _comeT;
    private bool _shown;
    /// <summary>Seconds since the feet were torn away, −1 = no.</summary>
    private double _standT = -1;

    /// <summary>Who is on the way, or that somebody has to come; null = I do not lie.</summary>
    public string? Notice { get; private set; }
    private string? _noticeOf;
    /// <summary>Seconds until LOT fetches me.</summary>
    public int Seconds => Down ? (int)Math.Max(0, Math.Ceiling(_left)) : 0;
    /// <summary>The dark edge breathes along, 0…1.</summary>
    public double Breath => 0.5 + 0.5 * Math.Sin((Eva?.BreathPhase ?? 0) * 6.283);

    public bool Fall()
    {
        if (Down || Eva is not { Active: true } eva) return Down;
        if (Crew.Quiet || Story?.Recovering == true || !Hope(eva)) return false;
        Down = true;
        _left = HelpRules.Wait;
        _daze = 0;
        _come = "";
        Array.Fill(_far, -1);
        eva.Locked = true;
        Crew.My.Station = Station.Down;
        LookUp(eva);
        return true;
    }

    /// <summary>Somebody could still come.</summary>
    private bool Hope(Eva eva)
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Standing(Crew.Members[i]) && Crew.Members[i].Body!.Pos.DistanceTo(eva.Pos) < HelpRules.Hope) return true;
        return false;
    }

    /// <summary>Another active player on foot who does not lie.</summary>
    private static bool Standing(Member m) => m is { Me: false, Lost: false, Away: false, Body.Dive: false } && m.Station != Station.Down;

    private void LookUp(Eva eva)
    {
        var from = eva.Pitch;
        _ = eva.Run(0.9, k =>
        {
            if (Down || _daze > 0) eva.Pitch = from + (0.42 - from) * MathX.Smoothstep(0, 1, k);
        });
    }

    /// <summary>The ring tears everybody down in the walk itself; here it counts that the figure has landed.</summary>
    private void Knocked(Eva? eva, double dt)
    {
        if (eva is not { Active: true } || g.Mode != "eva")
        {
            _standT = -1;
            return;
        }
        if (eva.Knocked)
        {
            eva.Knocked = false;
            _standT = 0;
        }
        if (_standT < 0) return;
        _standT += dt;
        if (eva.Grounded && _standT > 0.25)
        {
            _standT = -1;
            if (!Down && !eva.Locked && Company(eva)) Hit(eva);
        }
        else if (_standT > 8)
        {
            _standT = -1;
        }
    }

    private bool Company(Eva eva)
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Other(Crew.Members[i]) && Crew.Members[i].Body!.Pos.DistanceTo(eva.Pos) < 40) return true;
        return false;
    }

    /// <summary>On the back until one gets up or somebody helps.</summary>
    private void Hit(Eva eva)
    {
        _daze = HelpRules.Dazed;
        eva.Locked = true;
        Crew.Event(EventKind.Help, 0, HelpRules.Dazed);
        LookUp(eva);
    }

    private void Wake()
    {
        Down = false;
        _daze = 0;
        if (Crew.My.Station == Station.Down) Crew.My.Station = Station.None;
        if (Eva is { } eva) eva.Locked = false;
    }

    private void Mine(Eva eva, double dt)
    {
        if ((g.Mode != "eva" || !eva.Active) && (Down || _daze > 0)) Wake();
        if (_daze > 0)
        {
            _daze = Math.Max(0, _daze - dt);
            eva.Locked = _daze > 0;
        }
        if (Down) Lie(eva, dt);
        var lies = Down || _daze > 0;
        eva.Lie = MathX.Damp(eva.Lie, lies ? 1 : 0, lies ? 4.2 : 3.4, dt);
        if (!lies && eva.Lie < 0.01) eva.Lie = 0;
    }

    private void Lie(Eva eva, double dt)
    {
        eva.Locked = true;
        Crew.My.Station = Station.Down;
        _left -= dt;
        Coming(eva, dt);
        // One may decide not to wait.
        var give = g.Input.Held("interact") > 0.3 && g.Ui?.MenuOpen != true;
        _wait = give ? _wait + dt : 0;
        var gone = true;
        for (var i = 0; i < Crew.Members.Count; i++) if (Standing(Crew.Members[i])) gone = false;
        if (_left <= 0 || _wait > 1.5 || gone)
        {
            _wait = 0;
            Down = false;
            Crew.My.Station = Station.None;
            eva.Locked = false;
            _ = eva.Rescue();
        }
        else if (eva.O2 > 0.2)
        {
            // Beside the ship the suit fills up by itself.
            Wake();
        }
    }

    /// <summary>Who is on the way to me?</summary>
    private void Coming(Eva eva, double dt)
    {
        Member? near = null;
        var least = HelpRules.Come;
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (m.Me || m.Lost || m.Body is not { Dive: false } body || m.Station == Station.Down || !Known(m.Slot)) continue;
            var d = body.Pos.DistanceTo(eva.Pos);
            var before = _far[m.Slot] < 0 ? d : _far[m.Slot];
            _far[m.Slot] = before + (d - before) * (1 - Math.Exp(-2 * dt));
            if (d >= least || (d >= 3 && before - d <= 0.12)) continue;
            least = d;
            near = m;
        }
        if (near is not null)
        {
            _come = near.Name;
            _comeT = 1.5;
        }
        else if ((_comeT -= dt) < 0)
        {
            _come = "";
        }
    }

    private void Paint()
    {
        if (Down)
        {
            g.Ui?.Prompt("liegen", Loc.L("Von LOT zurückholen lassen", "Let LOT bring you back"), _wait > 0 ? new PromptOpts("F", _wait / 1.5) : Resting);
            if (Notice is null || _noticeOf != _come)
            {
                _noticeOf = _come;
                Notice = _come != "" ? Loc.L($"{_come} kommt", $"{_come} is coming") : Loc.L("Keine Luft. Warte auf die anderen", "Out of air. Waiting for the others");
            }
        }
        else if (_shown)
        {
            g.Ui?.Prompt("liegen", null);
            Notice = null;
        }
        _shown = Down;
    }
}
