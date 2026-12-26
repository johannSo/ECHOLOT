using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

public static partial class Wire
{
    private const int Aboard = 255, InDive = 254, None = 255;
    private static readonly string[] StormPhases = ["aus", "zieht auf", "da", "vorbei"], IceStates = ["aus", "läuft", "pause", "fertig"];

    private static bool On(int bits, int k) => ((bits >> k) & 1) != 0;

    // ---------- `p` figure, 66 bytes ----------

    public static string EncodeFigure(Figure f)
    {
        var o = new Writer(stackalloc byte[FigureBytes]);
        o.U8(1);
        o.U8(f.Dive ? InDive : f.Ref is { Length: > 0 } body ? BodyIndex(body) : Aboard);
        var bits = Bits(f.Lamp, f.Visor, f.Receiver, f.Scanning, f.Locked, f.Menu, f.Hidden, f.Loading, f.Backward, f.Third, f.Hold, f.Cabin, f.Away, f.Out);
        o.U16((int)f.State | (bits << 2));
        o.U32(Millis(f.T));
        o.Doubles(f.Pos);
        o.Shorts(f.Vel, 100);
        o.Direction(f.Fwd);
        o.Direction(f.Face);
        o.I16(f.Pitch * 1e4);
        var g = f.Gait;
        var phase = MathX.Round((g.Phase - Math.Floor(g.Phase)) * 256);
        // The phase goes round: 256 is 0 again.
        o.U8(phase >= 256 ? 0 : phase);
        o.U8(g.Right * 255);
        o.U8(g.Lope * 255);
        o.U8(g.Move * 255);
        o.U8(g.Speed / 0.05);
        o.U8(g.Stride / 0.02);
        o.U8(f.FootH / 0.02);
        o.U8(f.O2 * 255);
        o.U8(f.Gas * 255);
        var clip = f.Clip is null ? -1 : IndexIn(CrewTables.Clips, f.Clip);
        o.U8(clip < 0 ? None : clip);
        o.U8(f.ClipT * 10);
        o.U8(f.Carry);
        o.U8((int)f.Station);
        o.U8(f.Beam);
        o.U16(f.Fill * 65535);
        o.U8(f.Noise * 255);
        o.U8(f.Level * 255);
        return o.Text();
    }

    public static Figure? DecodeFigure(string? text)
    {
        if (Unpack(text, FigureBytes) is not { } bytes) return null;
        var i = new Reader(bytes);
        if (i.U8() != 1) return null;
        int where = i.U8(), bits = i.U16();
        var body = where < InDive ? BodyAt(where) : null;
        if (where < InDive && body is null) return null;
        var t = i.U32() / 1000.0;
        DVec3 pos = i.Doubles(), vel = i.Shorts(100), fwd = i.Direction(), face = i.Direction();
        var pitch = i.I16() / 1e4;
        var gait = new CrewGait
        {
            Phase = i.U8() / 256.0, Right = i.U8() / 255.0, Lope = i.U8() / 255.0, Move = i.U8() / 255.0, Speed = i.U8() * 0.05, Stride = i.U8() * 0.02,
        };
        double footH = i.U8() * 0.02, o2 = i.U8() / 255.0, gas = i.U8() / 255.0;
        var clip = i.U8();
        var clipT = i.U8() / 10.0;
        int carry = i.U8(), station = i.U8(), beam = i.U8();
        double fill = i.U16() / 65535.0, noise = i.U8() / 255.0, level = i.U8() / 255.0;
        if (!Finite(pos) || (clip != None && clip >= CrewTables.Clips.Count) || carry > 3 || station > (int)Station.Down) return null;
        if (beam > 6 && beam != 16 && beam != 17) return null;
        return new Figure
        {
            Ref = body, Dive = where == InDive, Out = On(bits, 15), State = (EvaState)(bits & 3), Lamp = On(bits, 2), Visor = On(bits, 3), Receiver = On(bits, 4),
            Scanning = On(bits, 5), Locked = On(bits, 6), Menu = On(bits, 7), Hidden = On(bits, 8), Loading = On(bits, 9), Backward = On(bits, 10),
            Third = On(bits, 11), Hold = On(bits, 12), Cabin = On(bits, 13), Away = On(bits, 14),
            T = t, Pos = pos, Vel = vel, Fwd = fwd, Face = face, Pitch = pitch, Gait = gait, FootH = footH, O2 = o2, Gas = gas,
            Clip = clip == None ? null : CrewTables.Clips[clip], ClipT = clipT, Carry = carry, Station = (Station)station, Beam = beam, Fill = fill,
            Noise = noise, Level = level,
        };
    }

    // ---------- `u` ship, 80 bytes ----------

    public static string EncodeShip(ShipPacket u)
    {
        var o = new Writer(stackalloc byte[ShipBytes]);
        o.U8(1);
        o.U8(BodyIndex(u.Ref));
        o.U16(Bits(u.Landed, u.Lights, u.Decoupled, u.Auto, u.GearDown, u.Hatch, u.Cockpit, u.Crashed, u.Cruise));
        o.U32(Millis(u.T));
        o.U16(u.Seat & 0xffff);
        o.U16(u.Seq & 0xffff);
        o.Doubles(u.Pos);
        o.Floats(u.Vel);
        o.I16(u.Quat.X * 32767);
        o.I16(u.Quat.Y * 32767);
        o.I16(u.Quat.Z * 32767);
        o.I16(u.Quat.W * 32767);
        o.Shorts(u.Rate, 1e4);
        o.U16(u.Fuel * 65535);
        o.U8(u.Throttle * 255);
        o.U8(u.Gear * 255);
        o.U8(u.ThrMain * 255);
        o.U8(u.ThrLift * 255);
        o.Bytes(u.Rcs);
        o.Bytes(u.RcsRot);
        o.U8(u.Shake * 127);
        o.U8(u.Noise * 255);
        o.F32(u.AutoDist);
        return o.Text();
    }

    public static ShipPacket? DecodeShip(string? text)
    {
        if (Unpack(text, ShipBytes) is not { } bytes) return null;
        var i = new Reader(bytes);
        if (i.U8() != 1 || BodyAt(i.U8()) is not { } body) return null;
        var bits = i.U16();
        var t = i.U32() / 1000.0;
        int seat = i.U16(), seq = i.U16();
        DVec3 pos = i.Doubles(), vel = i.Floats();
        var quat = new DQuat(i.I16() / 32767.0, i.I16() / 32767.0, i.I16() / 32767.0, i.I16() / 32767.0);
        var rate = i.Shorts(1e4);
        double fuel = i.U16() / 65535.0, throttle = i.U8() / 255.0, gear = i.U8() / 255.0, thrMain = i.U8() / 255.0, thrLift = i.U8() / 255.0;
        DVec3 rcs = i.Bytes(), rcsRot = i.Bytes();
        double shake = i.U8() / 127.0, noise = i.U8() / 255.0, autoDist = i.F32();
        if (bits > 511 || !Finite(pos) || !Finite(vel) || !double.IsFinite(autoDist) || quat.Length is not (> 0.9 and < 1.1)) return null;
        return new ShipPacket
        {
            Ref = body, Landed = On(bits, 0), Lights = On(bits, 1), Decoupled = On(bits, 2), Auto = On(bits, 3), GearDown = On(bits, 4), Hatch = On(bits, 5),
            Cockpit = On(bits, 6), Crashed = On(bits, 7), Cruise = On(bits, 8), T = t, Seat = seat, Seq = seq, Pos = pos, Vel = vel, Quat = quat.Normalized(),
            Rate = rate, Fuel = fuel, Throttle = throttle, Gear = gear, ThrMain = thrMain, ThrLift = thrLift, Rcs = rcs, RcsRot = rcsRot,
            Shake = shake, Noise = noise, AutoDist = autoDist,
        };
    }

    // ---------- `o` machine, 48 bytes ----------

    public static string EncodeMachine(MachinePacket m)
    {
        var index = IndexIn(CrewTables.Machines, m.Id);
        if (index < 0) throw new ArgumentException("Maschine unbekannt: " + m.Id);
        var o = new Writer(stackalloc byte[MachineBytes]);
        o.U8(index);
        o.U8(IndexIn(CrewTables.Phases, m.Phase));
        o.U8(Bits(m.Awake, m.Off, m.Open, m.Battery, m.Held));
        o.U8(m.Hits);
        o.U8(m.Need);
        o.U8(m.Target ?? None);
        o.U32(Millis(m.T));
        o.U32(m.Ring is { } ring ? Math.Max(1, Millis(ring)) : 0);
        o.Doubles(m.Pos);
        o.Direction(m.Fwd);
        o.I16(m.Horn * 1e4);
        o.U8(m.Fill * 255);
        o.U8(m.Speed * 100);
        o.U16(m.Listen * 1000);
        return o.Text();
    }

    public static MachinePacket? DecodeMachine(string? text)
    {
        if (Unpack(text, MachineBytes) is not { } bytes) return null;
        var i = new Reader(bytes);
        var id = At(CrewTables.Machines, i.U8());
        int phase = i.U8(), bits = i.U8(), hits = i.U8(), need = i.U8(), target = i.U8();
        var t = i.U32() / 1000.0;
        var ring = i.U32();
        DVec3 pos = i.Doubles(), fwd = i.Direction();
        double horn = i.I16() / 1e4, fill = i.U8() / 255.0, speed = i.U8() / 100.0, listen = i.U16() / 1000.0;
        if (id is null || phase >= CrewTables.Phases.Count || bits > 31 || (target > 3 && target != None) || !Finite(pos) || need > 20 || hits > 20) return null;
        return new MachinePacket
        {
            Id = id, Phase = CrewTables.Phases[phase], Awake = On(bits, 0), Off = On(bits, 1), Open = On(bits, 2), Battery = On(bits, 3), Held = On(bits, 4),
            Hits = hits, Need = need, Target = target == None ? null : target, T = t, Ring = ring == 0 ? null : ring / 1000.0, Pos = pos, Fwd = fwd,
            Horn = horn, Fill = fill, Speed = speed, Listen = listen,
        };
    }

    // ---------- `w` storm (20 bytes) and ice (14 bytes), told apart by the length ----------

    public static string EncodeFight(StormPacket? storm, IcePacket? ice)
    {
        var o = new Writer(stackalloc byte[StormBytes + IceBytes]);
        if (storm is { } s)
        {
            o.U8(Array.IndexOf(StormPhases, s.Phase));
            o.U8(Bits(s.Fixed));
            o.U8(s.Loose ?? None);
            o.U8(s.State);
            o.U32(Millis(s.T));
            o.F32(s.Lean);
            o.U16((s.FallX + 1) * 32767);
            o.U16((s.FallY + 1) * 32767);
            o.U8(s.Creak ?? None);
            o.U8(s.Missed);
            o.U16(s.CreakT * 100);
        }
        if (ice is not null)
        {
            o.U8(Array.IndexOf(IceStates, ice.State));
            o.U8(ice.Live);
            o.U16(ice.T * 100);
            o.U8(ice.Sample * 255);
            o.U8(ice.Hits);
            for (var k = 0; k < 6; k++) o.U8((k < ice.Crack.Length ? ice.Crack[k] : 0) * 255);
            o.U16(ice.Broken);
        }
        return o.Text();
    }

    public static (StormPacket? Storm, IcePacket? Ice)? DecodeFight(string? text)
    {
        if (Unpack(text, IceBytes, StormBytes + IceBytes) is not { Length: IceBytes or StormBytes or StormBytes + IceBytes } bytes) return null;
        var i = new Reader(bytes);
        StormPacket? storm = null;
        IcePacket? ice = null;
        if (bytes.Length != IceBytes)
        {
            var phase = At(StormPhases, i.U8());
            int holds = i.U8(), loose = i.U8(), state = i.U8();
            var t = i.U32() / 1000.0;
            double lean = i.F32(), fallX = i.U16() / 32767.0 - 1, fallY = i.U16() / 32767.0 - 1;
            int creak = i.U8(), missed = i.U8();
            var creakT = i.U16() / 100.0;
            if (phase is null || holds > 7 || (loose > 2 && loose != None) || (creak > 2 && creak != None) || state > 7 || !(Math.Abs(lean) <= 4)) return null;
            storm = new StormPacket
            {
                Phase = phase, Fixed = [On(holds, 0), On(holds, 1), On(holds, 2)], Loose = loose == None ? null : loose, State = state, T = t, Lean = lean,
                FallX = Math.Min(1, fallX), FallY = Math.Min(1, fallY), Creak = creak == None ? null : creak, Missed = missed, CreakT = creakT,
            };
        }
        if (bytes.Length != StormBytes)
        {
            var state = At(IceStates, i.U8());
            var live = i.U8();
            double t = i.U16() / 100.0, sample = i.U8() / 255.0;
            var hits = i.U8();
            var crack = new double[6];
            for (var k = 0; k < crack.Length; k++) crack[k] = i.U8() / 255.0;
            var broken = i.U16();
            if (state is null || live > 63) return null;
            ice = new IcePacket { State = state, Live = live, T = t, Sample = sample, Hits = hits, Crack = crack, Broken = broken };
        }
        return (storm, ice);
    }

    // ---------- `i` pieces of ice, 28 bytes each ----------

    public static string EncodePieces(IReadOnlyList<IcePacketPiece> pieces)
    {
        var o = new Writer(stackalloc byte[6 * PieceBytes]);
        for (var k = 0; k < Math.Min(6, pieces.Count); k++)
        {
            var p = pieces[k];
            o.U8(p.Slot);
            o.U8(p.Big ? 1 : 0);
            o.U16(p.Seed);
            o.U32(Millis(p.T0));
            o.Floats(p.Off);
            o.Shorts(p.Vel, 100);
            o.U16(p.R * 100);
        }
        return o.Text();
    }

    public static List<IcePacketPiece>? DecodePieces(string? text)
    {
        if (Unpack(text, 0, 6 * PieceBytes) is not { } bytes || bytes.Length % PieceBytes != 0) return null;
        var i = new Reader(bytes);
        var pieces = new List<IcePacketPiece>();
        var known = 0;
        while (i.Left > 0)
        {
            int slot = i.U8(), big = i.U8(), seed = i.U16();
            var t0 = i.U32() / 1000.0;
            DVec3 off = i.Floats(), vel = i.Shorts(100);
            var r = i.U16() / 100.0;
            if (slot > 5 || big > 1 || !Finite(off) || off.Length > 1e4 || On(known, slot)) return null;
            known |= 1 << slot;
            pieces.Add(new IcePacketPiece(slot, big == 1, seed, t0, off, vel, r));
        }
        return pieces;
    }
}
