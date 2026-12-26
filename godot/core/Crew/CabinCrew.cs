using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>A seat in the cabin.</summary>
/// <param name="Eye">From the eye of the pilot, axes of the ship, m.</param>
/// <param name="Left">So far the head turns to the left, Right = to the right, rad.</param>
public readonly record struct CabinSeat(DVec3 Eye, double Left, double Right);

/// <summary>One of the others in the cabin, for the picture.</summary>
public sealed class CabinMate
{
    /// <summary>Which suit; the figure has to be built anew when it changes.</summary>
    public Who Who { get; internal set; }
    /// <summary>Index in <see cref="CabinCrew.Seats"/>; 0 holds the levers (<see cref="CabinCrew.Levers"/>).</summary>
    public int Seat { get; internal set; }
    /// <summary>Faded in, 0…1.</summary>
    public double Show { get; internal set; }
    public bool On { get; internal set; }
    /// <summary>Where the helmet looks, axes of the ship, rad.</summary>
    public double Yaw { get; internal set; }
    public double Pitch { get; internal set; }
    /// <summary>Distance from the own eye, m.</summary>
    public double Far { get; internal set; }
    /// <summary>Has been created.</summary>
    internal bool Known;
}

/// <summary>
/// Port of src/crew/cabincrew.ts without its figures (CREW.md 12): the others sit around one, look where their head on the hull
/// looks, and the pilot has the hands on the levers. The own view moves to the own seat. Only while one sits in the cabin.
/// </summary>
public sealed class CabinCrew(GameCore g) : ICabinCrew
{
    /// <summary>All four sit: below the ceiling at the back there are only 1.8 m.</summary>
    public static readonly IReadOnlyList<CabinSeat> Seats =
    [
        new(new(0, 0, 0), 2.7, 2.7), new(new(0.74, 0.02, 0.92), 2.3, 1.35), new(new(-0.74, 0.02, 0.92), 1.35, 2.3), new(new(0, 0.05, 1.27), 1.7, 1.7),
    ];

    /// <summary>Handles of thrust lever and stick, from the eye of the pilot.</summary>
    public static readonly (DVec3 Left, DVec3 Right) Levers = (new(-0.4, -0.375, -0.19), new(0.41, -0.33, -0.2));

    private readonly GameCore g = g;
    private readonly CabinMate[] _mates = [new(), new(), new(), new()];

    public string Name => "cabincrew";

    /// <summary>The cabin as it is shown for this slot; for the picture.</summary>
    public CabinMate Shown(int slot) => _mates[slot];

    /// <summary>
    /// The pilot sits in front; whoever would be at home there takes the pilot's seat for as long. So only one moves when two
    /// swap.
    /// </summary>
    public int Seat(int slot)
    {
        int home = -1, pilot = -1;
        for (var i = 0; i < g.Crew!.Members.Count; i++)
        {
            var m = g.Crew.Members[i];
            if (m.Lost) continue;
            if (m.Slot == slot) home = Rank(slot);
            if (m.Station == Station.Pilot && (pilot < 0 || Rank(m.Slot) < pilot)) pilot = Rank(m.Slot);
        }
        if (home < 0) return 3;
        if (pilot < 0) return Math.Min(3, home + 1);
        if (home == pilot) return 0;
        return home == 0 ? pilot : home;
    }

    /// <summary>Place in the order of the slots among those who are there.</summary>
    private int Rank(int slot)
    {
        var rank = 0;
        for (var i = 0; i < g.Crew!.Members.Count; i++) if (!g.Crew.Members[i].Lost && g.Crew.Members[i].Slot < slot) rank++;
        return rank;
    }

    public DVec3 Eye(int slot) => (g.Get<Flight>("flight")?.Eye ?? default) + Seats[Seat(slot)].Eye;

    /// <summary>Head of a friend in the cabin, true position; null = not to be seen now.</summary>
    public DVec3? HeadOf(int slot) => _mates[slot].On ? Eye(slot).Rotate(g.Ship.Quat) + g.Ship.Pos : null;

    /// <summary>One of the folding seats (1 to 3) is taken; the empty ones are folded away.</summary>
    public bool Used(int seat)
    {
        foreach (var o in _mates) if (o.Seat == seat && o.Show > 0) return true;
        return false;
    }

    /// <summary>I sit in the cabin and see it.</summary>
    public bool Inside => g.Mode is "flight" or "cruise" && g.Get<Flight>("flight")?.Cam == "cockpit";

    public void Update(double dt)
    {
        if (!Inside)
        {
            foreach (var o in _mates) o.On = false;
            return;
        }
        var crew = g.Crew!;
        var own = Seats[crew.Pilot ? 0 : Seat(crew.Me)];
        if (crew.My.Body is null && !crew.Pilot) Sit(own);
        for (var slot = 0; slot < _mates.Length; slot++)
        {
            Member? m = null;
            for (var i = 0; i < crew.Members.Count; i++) if (crew.Members[i].Slot == slot) m = crew.Members[i];
            Move(_mates[slot], m, own, dt);
        }
    }

    /// <summary>The own view from the own seat, not through walls.</summary>
    private void Sit(in CabinSeat seat)
    {
        var v = g.View;
        var head = g.Get<Flight>("flight")!.Head;
        v.Pos += seat.Eye.Rotate(g.Ship.Quat);
        double yaw = MathX.Clamp(head.Yaw, -seat.Right, seat.Left), pitch = MathX.Clamp(head.Pitch, -0.85, 1.1);
        if (yaw == head.Yaw && pitch == head.Pitch) return;
        head.Yaw = yaw;
        head.Pitch = pitch;
        v.Quat = g.Ship.Quat * DQuat.FromAxisAngle(DVec3.UnitY, yaw) * DQuat.FromAxisAngle(DVec3.UnitX, pitch);
    }

    private void Move(CabinMate o, Member? m, in CabinSeat own, double dt)
    {
        if (m is null)
        {
            o.Show = 0;
            o.On = o.Known = false;
            return;
        }
        var on = !m.Me && !m.Lost && m.Body is null && !m.Loading;
        var seat = Seat(m.Slot);
        if (!o.Known || o.Who != m.Who)
        {
            o.On = o.Known = false;
            o.Show = 0;
            if (!on) return;
            o.Known = true;
            o.Who = m.Who;
            o.Seat = seat;
        }
        if (seat != o.Seat)
        {
            // Whoever changes the seat fades out first.
            if (o.Show <= 0 || !o.On) o.Seat = seat;
            else o.Show = Math.Max(0, o.Show - dt * 4);
        }
        else
        {
            o.Show = MathX.Clamp(o.Show + (on ? dt * 2.2 : -dt * 2.8), 0, 1);
        }
        o.On = on;
        if (o.Show <= 0) return;
        var still = m.Gap >= 3;
        o.Yaw = still ? 0 : m.AimYaw;
        o.Pitch = still ? -0.1 : m.AimPitch;
        o.Far = Seats[o.Seat].Eye.DistanceTo(own.Eye);
    }
}
