using Echolot.Core.Maths;

namespace Echolot.Core.Game;

// Aiming: axis of the beam, the autopilot, and the camera behind the ship.
public sealed partial class IceFight
{
    // ---------- Aiming ----------

    /// <summary>
    /// Axis of the beam: the view in the cockpit, the nose in the outside view (there the ship stands in the middle of the
    /// picture, and every piece flies there by itself).
    /// </summary>
    public (DVec3 From, DVec3 Dir) Sight()
    {
        var outside = Outside;
        return (outside ? g.Ship.Pos : g.View.Pos, new DVec3(0, 0, -1).Rotate(outside ? g.Ship.Quat : g.View.Quat));
    }

    /// <summary>Angle beside the axis compared with the beam, up to 1 = hit.</summary>
    private double Miss(IcePiece p)
    {
        var (from, dir) = Sight();
        var to = PosOf(p) - from;
        return dir.AngleTo(to) / Math.Max(IceRules.Aim, Math.Atan(p.R / Math.Max(1, to.Length)));
    }

    /// <summary>
    /// Point on the axis of the beam at the distance of the most urgent piece, for the ring to aim with. Returns its radius in
    /// m, 0 = no fight.
    /// </summary>
    public double Ring(out DVec3 at)
    {
        at = default;
        if (State != "läuft") return 0;
        var (from, dir) = Sight();
        var d = Target is { } target ? MathX.Clamp(target.DistanceTo(from), 60, IceRules.Far) : 200;
        at = from.AddScaled(dir, d);
        return d * Math.Tan(IceRules.Aim);
    }

    /// <summary>The piece that is in the beam's reach right now.</summary>
    public IcePiece? Held
    {
        get
        {
            if (Scan?.Current is not { Miss: not null } c) return null;
            foreach (var p in _pieces) if (p.Live && p.Point == c) return p;
            return null;
        }
    }

    (DVec3 Pos, double R, double Crack)? IIceDisplay.Grip => Held is { } p ? (p.Pos, p.R, p.Crack) : null;

    /// <summary>
    /// Outside view: leads the camera behind the ship, otherwise the ice is outside the picture. The right mouse button looks
    /// around freely.
    /// </summary>
    internal void Frame(double dt)
    {
        if (Flight is not { } flight || !Pilot || !Outside || flight.FreeLook || g.Input.RightMouse) return;
        var chase = flight.Chase;
        const double turn = 2 * Math.PI;
        chase.Yaw = MathX.Damp(chase.Yaw, MathX.Round(chase.Yaw / turn) * turn, 2.2, dt);
        chase.Pitch = MathX.Damp(chase.Pitch, 0.2, 2.2, dt);
    }

    /// <summary>
    /// T (the guide takes the key): turns the nose to the most urgent piece. A key of the controls or a clear movement of the
    /// mouse takes over; a wobble while pressing the button does not.
    /// </summary>
    public void Assist() => Aim(!Auto);

    private void Aim(bool on)
    {
        Auto = on;
        _nudge = 0;
        if (!on && g.Crew is { } crew) crew.Heads.Chase = null;
        if (on || !_steering) return;
        _steering = false;
        g.Input.Virtual.Remove("yaw");
        g.Input.Virtual.Remove("pitch");
    }

    internal void Steer(double dt)
    {
        if (!Auto) return;
        // At a sensor head the autopilot turns the head, not the ship.
        var heads = Pilot ? null : g.Crew!.Heads;
        if (heads is { On: false })
        {
            Aim(false);
            return;
        }
        var i = g.Input;
        var (lookX, lookY) = i.Look();
        // Way of the mouse in the last moments (rad).
        _nudge = _nudge * Math.Exp(-dt / 0.3) + MathX.Hypot(lookX, lookY);
        var keys = i.Held("forward") + i.Held("back") + i.Held("left") + i.Held("right") + i.Held("up") + i.Held("down");
        if (_nudge > 0.05 || (heads is null && keys > 0.3))
        {
            Aim(false);
            g.Ui?.Notify(Loc.L("Automatik aus, du zielst selbst", "Autopilot off, you are aiming"));
            return;
        }
        if (heads is not null)
        {
            heads.Chase = Target;
            return;
        }
        double x = 0, y = 0;
        if (Urgent is not null)
        {
            var (from, forward) = Sight();
            var to = (Urgent.Pos - from).Normalized();
            var angle = forward.AngleTo(to);
            var axis = forward.Cross(to).Normalized().Rotate(g.Ship.Quat.Inverse()) * MathX.Clamp(angle * 2.2, 0, 0.8);
            x = axis.X;
            y = axis.Y;
        }
        i.Virtual["pitch"] = x;
        i.Virtual["yaw"] = y;
        _steering = true;
    }
}
