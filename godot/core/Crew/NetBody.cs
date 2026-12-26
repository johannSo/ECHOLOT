using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>Port of src/crew/body.ts: own figure and ship into packets, and those of others out of them.</summary>
public static class NetBody
{
    /// <summary>Body of all who are in the dive: its axes are its own.</summary>
    private const string DiveRef = "dive";
    /// <summary>A gait that stands still, for whoever is on board.</summary>
    private static readonly CrewGait Still = new() { Right = 0.5, Stride = 1.6 };

    // ---------- Figure ----------

    /// <summary>Writes the own figure or capsule into body; false = on board (null in the browser version).</summary>
    public static bool Read(GameCore g, CrewBody body, double dt = 0)
    {
        body.Receiver = g.Get<Receiver>("receiver")?.On == true;
        if (g.Mode == "dive" && g.Get<IDive>("dive") is { } dive)
        {
            body.Dive = true;
            body.Pos = dive.Pos;
            body.Vel = dive.Vel;
            body.Up = DVec3.UnitY;
            body.Fwd = body.Face = new DVec3(0, 0, -1).Rotate(dive.Quat);
            body.Pitch = Math.Asin(Math.Max(-1, Math.Min(1, body.Fwd.Y)));
            body.Lamp = dive.Lamp;
            body.Grounded = false;
            body.FootH = 0;
            body.State = EvaState.Air;
            body.Clip = null;
            body.ClipT = 0;
            return true;
        }
        if (g.Get<Eva>("eva") is not { Active: true } eva) return false;
        body.Dive = false;
        body.Pos = eva.Pos;
        body.Vel = eva.Vel;
        body.Up = eva.Up;
        body.Fwd = eva.Fwd;
        body.Face = eva.Face;
        body.Pitch = eva.Pitch;
        body.Grounded = eva.Grounded;
        body.FootH = eva.FootH;
        body.Lamp = eva.Lamp;
        body.Visor = eva.Visor;
        body.State = eva.State;
        body.ClipT = eva.Clip == body.Clip ? body.ClipT + dt : 0;
        body.Clip = eva.Clip;
        var gait = eva.Gait;
        body.Gait = new CrewGait { Phase = gait.Phase, Right = gait.Right, Lope = gait.Lope, Move = gait.Move, Speed = gait.Speed, Stride = gait.Stride };
        return true;
    }

    /// <summary>
    /// Own state for the packet. On board Fwd and Pitch carry the view of the head in the axes of the ship. joining = is only just
    /// getting in, does not count yet.
    /// </summary>
    public static Figure FigureOf(GameCore g, Member me, double t, bool joining)
    {
        var b = me.Body;
        var eva = g.Get<Eva>("eva");
        var flight = g.Get<Flight>("flight");
        double cosPitch = Math.Cos(me.AimPitch), cosYaw = Math.Cos(me.AimYaw);
        var fwd = b?.Fwd ?? new DVec3(-Math.Sin(me.AimYaw) * cosPitch, Math.Sin(me.AimPitch), -cosYaw * cosPitch);
        return new Figure
        {
            Ref = b is { Dive: false } ? g.World.Ref.Id : null,
            Dive = b is { Dive: true },
            Out = b is not null,
            State = b?.State ?? EvaState.Ground,
            Lamp = b is { Lamp: true },
            Visor = b is { Visor: true },
            Receiver = g.Get<Receiver>("receiver")?.On == true,
            Scanning = g.Get<Scan>("scan")?.Active == true,
            Locked = b is not null ? eva?.Locked == true : flight?.Locked == true,
            Menu = me.Menu,
            Hidden = me.Hidden,
            Loading = joining,
            Backward = b is { Dive: false } && b.Vel.Dot(b.Face) < -0.15,
            Third = b is not null && eva?.View == "third",
            Hold = g.Input.Held("interact") > 0.3,
            Cabin = b is null && flight?.Cam == "cockpit",
            Away = me.Away,
            T = t,
            Pos = b?.Pos ?? DVec3.Zero,
            Vel = b?.Vel ?? DVec3.Zero,
            Fwd = fwd,
            Face = b?.Face ?? fwd,
            Pitch = b?.Pitch ?? me.AimPitch,
            Gait = b?.Gait ?? Still,
            FootH = b?.FootH ?? 0,
            O2 = me.O2,
            Gas = eva?.Gas ?? 1,
            Clip = b?.Clip is { } clip && CrewTables.Clips.Contains(clip) ? clip : null,
            ClipT = Math.Min(25, b?.ClipT ?? 0),
            Carry = me.Carry,
            Station = me.Station,
            Beam = me.Beam,
            Fill = me.Fill,
            Noise = me.Noise,
            Level = me.Level,
        };
    }

    /// <summary>Index in <see cref="CrewTables.Carry"/>; 0 for nothing and for what is not in there.</summary>
    public static int Carried(string? kind)
    {
        for (var i = 1; i < CrewTables.Carry.Count; i++) if (CrewTables.Carry[i] == kind) return i;
        return 0;
    }

    public static Sample<Figure> SampleOf(Figure f) => new(f.T, f.Out ? f.Dive ? DiveRef : f.Ref : null, f.Pos, f.Vel, DQuat.Identity, f);

    /// <summary>Writes the state shown of somebody else into member; here = my reference body. Null = nothing there yet.</summary>
    public static Figure? Show(Track<Figure> track, double now, Member member, CrewBody body, string here)
    {
        if (!track.At(now, out var shown) || track.A?.Data is not { } a || track.Last?.Data is not { } newest) return null;
        var b = track.B is { Data: { } next } other && other.Ref == track.A.Value.Ref ? next : a;
        var k = track.K;
        member.O2 = Mix(a.O2, b.O2, k);
        member.Level = Mix(a.Level, b.Level, k);
        member.Noise = a.Noise;
        member.Beam = newest.Beam;
        member.Fill = newest.Fill;
        member.Carry = newest.Carry;
        member.Station = newest.Station;
        member.Menu = newest.Menu;
        member.Hidden = newest.Hidden;
        member.Away = newest.Away;
        if (!a.Out)
        {
            member.Body = null;
            var view = a.Fwd.Lerp(b.Fwd, k);
            member.AimYaw = Math.Atan2(-view.X, -view.Z);
            member.AimPitch = Mix(a.Pitch, b.Pitch, k);
            return a;
        }
        if (!a.Dive && a.Ref != here)
        {
            member.Body = null;
            return a;
        }
        body.Dive = a.Dive;
        body.Pos = shown.Pos;
        body.Vel = shown.Vel;
        body.Up = a.Dive ? DVec3.UnitY : shown.Pos.Normalized();
        body.Fwd = Turned(a.Fwd, b.Fwd, k);
        body.Face = Turned(a.Face, b.Face, k);
        body.Pitch = Mix(a.Pitch, b.Pitch, k);
        body.State = a.State;
        body.Grounded = a.State == EvaState.Ground && !a.Dive;
        body.FootH = Mix(a.FootH, b.FootH, k);
        body.Lamp = a.Lamp;
        body.Visor = a.Visor;
        body.Receiver = a.Receiver;
        body.Clip = a.Clip;
        body.ClipT = a.ClipT + Math.Max(0, shown.T - a.T);
        CrewGait from = a.Gait, to = b.Gait;
        // The phase goes round: the shorter way.
        var step = to.Phase - from.Phase;
        step -= MathX.Round(step);
        var phase = from.Phase + step * k;
        body.Gait = new CrewGait
        {
            Phase = phase - Math.Floor(phase), Right = Mix(from.Right, to.Right, k), Lope = Mix(from.Lope, to.Lope, k),
            Move = Mix(from.Move, to.Move, k), Speed = Mix(from.Speed, to.Speed, k), Stride = Mix(from.Stride, to.Stride, k),
        };
        member.Body = body;
        return a;
    }

    private static double Mix(double a, double b, double k) => a + (b - a) * k;

    /// <summary>Direction between two others; exactly opposite ones have none.</summary>
    private static DVec3 Turned(in DVec3 a, in DVec3 b, double k)
    {
        var d = a.Lerp(b, k);
        return (d.LengthSq < 1e-4 ? b : d).Normalized();
    }

    // ---------- Ship ----------

    public static ShipPacket ShipOf(GameCore g, double t, int seat, int seq)
    {
        var s = g.Ship;
        var flight = g.Get<Flight>("flight");
        var auto = flight?.Auto;
        var cruising = g.Mode == "cruise";
        return new ShipPacket
        {
            Ref = g.World.Ref.Id, Landed = s.Landed, Lights = s.Lights, Decoupled = s.Decoupled, Auto = auto is not null, GearDown = s.GearTarget > 0.5,
            Hatch = s.HatchTarget > 0.5, Cockpit = flight?.Cam == "cockpit", Crashed = g.Get<IStoryGoal>("story")?.Recovering == true, Cruise = cruising,
            T = t, Seat = seat, Seq = seq, Pos = s.Pos, Vel = s.Vel, Quat = s.Quat,
            // On a cruise the angle around the path instead of the turning rate.
            Rate = cruising ? new DVec3(0, 0, g.Get<Cruise>("cruise")?.Roll ?? 0) : s.Rate,
            Fuel = s.Fuel, Throttle = s.Throttle, Gear = s.Gear, ThrMain = s.ThrMain, ThrLift = s.ThrLift, Rcs = s.Rcs, RcsRot = s.RcsRot,
            Shake = flight?.Shake ?? 0, Noise = Math.Max(s.ThrMain, s.ThrLift), AutoDist = auto?.Target is { } target ? target.DistanceTo(s.Pos) : 0,
        };
    }

    public static Sample<ShipPacket> SampleOf(ShipPacket u) => new(u.T, u.Ref, u.Pos, u.Landed ? DVec3.Zero : u.Vel, u.Quat, u);

    /// <summary>
    /// The pilot fell silent at the moment of touching down, close above the ground and slow: here the ship touches down by itself,
    /// otherwise it would hang there until they come back. Their next state is newer and counts.
    /// </summary>
    private static void Touch(GameCore g, Track<ShipPacket> track, double now)
    {
        if (track.Last is not { Data: { Landed: false, Cruise: false } u } last || g.Terrain is not { } terrain || track.Age(now) < 3) return;
        if (last.Ref != g.World.Ref.Id || g.SurfaceId != last.Ref || u.Vel.Length > 4 || u.Gear < 0.95) return;
        if (g.Get<Flight>("flight") is not { } flight) return;
        var s = g.Ship;
        var lowest = double.PositiveInfinity;
        foreach (var foot in s.Feet) lowest = Math.Min(lowest, terrain.Altitude(foot.Rotate(u.Quat) + u.Pos));
        if (lowest > 1.5) return;
        s.Pos = u.Pos;
        s.Quat = u.Quat;
        flight.Settle();
        track.Push(SampleOf(u with
        {
            T = u.T + 0.01, Landed = true, Vel = DVec3.Zero, Rate = DVec3.Zero, Pos = s.Pos, Quat = s.Quat, Throttle = 0, ThrMain = 0, ThrLift = 0,
        }));
    }

    /// <summary>
    /// Takes over the ship shown. False = nothing there yet, on a cruise (everybody calculates it), or at another body while one is
    /// outside.
    /// </summary>
    public static bool ShowShip(GameCore g, Track<ShipPacket> track, double now)
    {
        Touch(g, track, now);
        if (!track.At(now, out var shown) || track.A?.Data is not { } a || track.Last is not { Data: { } newest } last) return false;
        var b = track.B is { Data: { } next } other && other.Ref == track.A.Value.Ref ? next : a;
        var k = track.K;
        var s = g.Ship;
        if (a.Cruise) return false;
        if (a.Ref != g.World.Ref.Id)
        {
            if (g.Mode != "flight") return false;
            g.SetRef(a.Ref);
        }
        // Landed: exactly the last state.
        if (a.Landed && newest.Landed && last.Ref == a.Ref)
        {
            s.Pos = newest.Pos;
            s.Quat = newest.Quat;
            s.Vel = DVec3.Zero;
        }
        else
        {
            s.Pos = shown.Pos;
            s.Quat = shown.Quat.Normalized();
            s.Vel = a.Landed ? DVec3.Zero : shown.Vel;
        }
        s.Landed = a.Landed;
        s.Rate = a.Rate.Lerp(b.Rate, k);
        s.Fuel = Mix(a.Fuel, b.Fuel, k);
        s.Throttle = Mix(a.Throttle, b.Throttle, k);
        s.Gear = Mix(a.Gear, b.Gear, k);
        s.GearTarget = a.GearDown ? 1 : 0;
        s.Lights = a.Lights;
        s.Decoupled = a.Decoupled;
        s.ThrMain = Mix(a.ThrMain, b.ThrMain, k);
        s.ThrLift = Mix(a.ThrLift, b.ThrLift, k);
        s.Rcs = a.Rcs;
        s.RcsRot = a.RcsRot;
        s.Alt = g.Altitude(s.Pos);
        return true;
    }

    /// <summary>Seat taken over: flies on from the newest state, calculated up to now.</summary>
    public static void TakeShip(GameCore g, Track<ShipPacket> track, double now)
    {
        if (track.Last?.Data is not { Cruise: false } u || u.Ref != g.World.Ref.Id || g.Mode == "cruise") return;
        var s = g.Ship;
        s.Pos = u.Landed ? u.Pos : u.Pos.AddScaled(u.Vel, Math.Max(0, Math.Min(0.5, now - u.T)));
        s.Quat = u.Quat;
        s.Vel = u.Landed ? DVec3.Zero : u.Vel;
        s.Landed = u.Landed;
        s.Rate = u.Rate;
        s.Gear = u.Gear;
        s.GearTarget = u.GearDown ? 1 : 0;
        s.Fuel = u.Fuel;
        s.Lights = u.Lights;
        s.Decoupled = u.Decoupled;
    }
}
