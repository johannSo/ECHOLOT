using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>Points of the ship other systems ask for, in ship axes.</summary>
public sealed class ShipAnchors
{
    public DVec3 Eye = new(0, 0.95, -5.6), Exit = new(-3.94, -3, -3.26), LadderBottom = new(-3.34, -2.95, -3.26), LadderTop = new(-2.8, -0.36, -3.26),
        HatchLight, Dock, CapsuleBay;
}

/// <summary>
/// Port of src/entities/shipView.ts: everything one sees of the Kormoran. Hull, cabin, engines, dust, lamps, camera from
/// behind, systems on board. Runs after flight and eva. Rules in docs/ENGINE.md, "Kormoran".
/// </summary>
public sealed class ShipView : IShipView
{
    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly ChaseCam _chase;
    private double _power = 1, _boot = 1;

    public string Name => "shipView";
    public ShipSystems Systems { get; }
    public Exterior Ext { get; }
    public ShipLamps Lamps { get; }
    public Suspension Stance { get; }
    public ShipAnchors Anchors { get; } = new();
    /// <summary>True position at which the ship is drawn: its position minus the sinking into the legs.</summary>
    public DVec3 Pos { get; private set; }
    /// <summary>The camera sits in the cockpit.</summary>
    public bool Inside { get; private set; }
    /// <summary>Half the edge of the finest shadow cascade this view needs, in m; null = whatever the host uses.</summary>
    public double? ShadowExtent { get; private set; }

    public ShipView(GameCore game, RenderHost host)
    {
        g = game;
        _host = host;
        _chase = new ChaseCam(g);
        Systems = new ShipSystems(g);
        Ext = new Exterior(g);
        Lamps = new ShipLamps(g);
        Stance = new Suspension(g);
    }

    /// <summary>Power on board 0…1; values in between show the self-test of the screens.</summary>
    public void Power(double k)
    {
        _power = MathX.Saturate(k);
        _boot = 1;
    }

    /// <summary>Opens or closes the doors of the capsule bay (2.5 s).</summary>
    public void CapsuleDoors(bool open) => Ext.CapsuleTarget = open ? 1 : 0;

    /// <summary>Point in ship axes to true position, as drawn.</summary>
    public DVec3 ToWorld(in DVec3 p) => p.Rotate(g.Ship.Quat) + Pos;

    public async GameTask Init()
    {
        await Ext.Load();
        _host.AddChild(Ext.Root);
        TakeAnchors();
        g.Get<Eva>("eva")?.SetShipBody(Ext.Collider());
        g.Events.On("touchdown", (Touchdown? e) => Stance.Hit(e?.V ?? 1));
        g.Events.On("liftoff", _ => Stance.LiftOff());
        // The computer switches the landing lights on by itself in the dark.
        g.Events.On("gear", (double down) =>
        {
            if (down == 0 || g.Ship.Lights || ShipLamps.Day(g) >= 0.12) return;
            g.Ship.Lights = true;
            g.Events.Emit("lights", true);
        });
        g.Events.On("cue", (IdEvent? cue) =>
        {
            if (cue?.Id == "cockpit_off") _power = 0;
            else if (cue?.Id == "cockpit_boot" && _power >= 0.99) _boot = 0;
        });
    }

    private void TakeAnchors()
    {
        var p = Ext.Ports;
        if (p.TryGetValue("cockpit_eye", out var eye)) Anchors.Eye = eye.Pos;
        if (p.TryGetValue("eva_spawn", out var exit)) Anchors.Exit = exit.Pos;
        if (p.TryGetValue("light_hatch", out var hatch)) Anchors.HatchLight = hatch.Pos;
        if (p.TryGetValue("dock_port", out var dock)) Anchors.Dock = dock.Pos;
        if (p.TryGetValue("capsule_bay", out var bay)) Anchors.CapsuleBay = bay.Pos;
        if (p.TryGetValue("light_land_0", out var left)) Lamps.Land0 = left.Pos;
        if (p.TryGetValue("light_land_1", out var right)) Lamps.Land1 = right.Pos;
        if (g.Get<Flight>("flight") is { } flight) flight.Eye = Anchors.Eye;
        for (var i = 0; i < 4; i++) if (p.TryGetValue($"foot_{i}", out var foot)) g.Ship.Feet[i] = foot.Pos;
        g.Ship.FootY = g.Ship.Feet[0].Y;
    }

    public void Update(double dt)
    {
        var s = g.Ship;
        var flight = g.Get<Flight>("flight");
        if (_boot < 1) _power = _boot = Math.Min(1, _boot + dt / 3.2);
        if (!s.Landed && g.Mode == "flight") s.HatchTarget = 0;
        var d = s.HatchTarget - s.Hatch;
        if (d != 0) s.Hatch += MathX.Sign(d) * Math.Min(Math.Abs(d), dt / 5);
        Systems.Update(dt, _power, g.Get<Receiver>("receiver")?.On == true);
        Stance.Update(dt, 1);

        var flying = g.Mode is "flight" or "cruise";
        Inside = flying && flight?.Cam == "cockpit";
        var down = DVec3.UnitY.Rotate(s.Quat) * -Stance.Sink;
        if (Inside)
        {
            g.View.Pos += down;
            // The head looks slightly down at the desk, less so the further it turns up or down.
            g.View.Quat = g.View.Quat * DQuat.FromAxisAngle(DVec3.UnitX, -0.09 * (1 - Math.Min(1, Math.Abs(flight!.Head.Pitch) * 2)));
        }
        else if (flying && flight is not null)
        {
            _chase.Update(dt, flight, Stance.Sink);
        }
        Pos = s.Pos + down;
        if (flying || g.Mode == "menu") ShadowExtent = Inside ? 2.5 : 12.5;
        else ShadowExtent = g.Mode == "eva" ? 9 : null;
    }

    public void Late(double dt)
    {
        if (!Ext.Ready) return;
        var s = g.Ship;
        if (g.Mode == "menu") Pos = s.Pos;
        _host.Place(Ext.Root, Pos, s.Quat);
        Lamps.Update(dt, Pos, _power, Inside);
        var look = new ExteriorLook
        {
            Main = Systems.Thrust[1],
            Lift = Systems.Lift,
            Nozzle = Math.Max(Systems.NozzleT, Systems.LiftT * 0.95),
            Lights = s.Lights ? _power : 0,
            HatchLight = s.Hatch > 0.02 ? _power : 0,
            Power = _power,
            Day = ShipLamps.Day(g),
        };
        Ext.Update(dt, Inside, (Pos - g.World.Camera).Length, look, Stance, Lamps);
        if (g.Mode == "dive") Ext.Root.Visible = false;
    }
}
