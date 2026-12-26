using Echolot.Core.Crew;
using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>The crew's part of src/game/flight.ts (docs/CREW.md 3.8, 5.6).</summary>
public sealed partial class Flight
{
    /// <summary>Stands for the landing autopilot at the controls on another computer.</summary>
    private readonly AutoLanding _remote = new() { Remote = true };

    /// <summary>
    /// Whoever does not have the pilot's seat only looks around; the ship comes from the network. True = the picture of this
    /// frame is done.
    /// </summary>
    private bool Crewed(ICrew crew, double dt)
    {
        var s = g.Ship;
        if (crew.Pilot)
        {
            if (Auto?.Remote == true)
            {
                // The seat has just come to me while the autopilot was landing: mine takes over.
                Auto = null;
                if (!s.Landed) StartAuto(null);
            }
            return false;
        }

        var (landed, lights, gear, decoupled) = (s.Landed, s.Lights, s.GearTarget, s.Decoupled);
        var fall = -s.Vel.Dot(s.Pos.Normalized());
        if (dt > 0 && g.Mode is not ("cruise" or "dive") && crew.ShowShip())
        {
            if (s.Landed != landed)
            {
                if (landed) g.Events.Emit("liftoff");
                else g.Events.Emit("touchdown", new Touchdown(Math.Max(0, fall), fall > 4.5));
                AddShake(0.4);
            }
            if (s.Lights != lights) g.Events.Emit("lights", s.Lights);
            if (s.GearTarget != gear) g.Events.Emit("gear", s.GearTarget);
            if (s.Decoupled != decoupled) g.Events.Emit("decouple", s.Decoupled);
            if (crew.Feed(Feeds.Ship) is { } u)
            {
                Shake = Math.Max(Shake, u.Shake);
                if (u.Auto != (Auto is not null)) Auto = u.Auto ? _remote : null;
            }
        }
        else if (Auto is { Remote: false })
        {
            Auto = null;
        }

        if (g.Mode is not ("flight" or "cruise")) return true;
        if (g.Input.Pressed("view") && crew.Heads.Head is null)
        {
            Cam = Cam == "cockpit" ? "chase" : "cockpit";
            g.Events.Emit("camera", Cam);
        }
        if (!Locked && !crew.Heads.On)
        {
            var (x, y) = g.Input.Look();
            LookAround(x, y);
            if (Cam != "cockpit") Chase.Dist = MathX.Clamp(Chase.Dist * (1 + g.Input.Wheel * 0.1), 18, 120);
        }
        _setSpeed = 0;
        if (g.Mode == "flight" && dt > 0)
        {
            s.Alt = g.Altitude(s.Pos);
            Telemetry(dt);
        }
        Camera(dt);
        return true;
    }

    /// <summary>The pilot opens a menu while the others fly on: the ship stops. Autopilots go on.</summary>
    public void Brake()
    {
        if (Auto is not null || g.Get<Guide>("guide")?.Auto == true) return;
        _setSpeed = 0;
        if (g.Ship.Decoupled) SetDecoupled(false);
    }

    /// <summary>The pilot was lost in flight: stop, and land if the ground is close.</summary>
    public void Hold()
    {
        var s = g.Ship;
        _setSpeed = 0;
        _leveling = false;
        if (s.Decoupled) SetDecoupled(false);
        Auto = null;
        if (!s.Landed && g.World.Ref.Landable && s.RadarAlt < 400) StartAuto(null);
    }
}
