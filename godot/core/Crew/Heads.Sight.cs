using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>A free view that a head would like to have.</summary>
/// <param name="Pos">True position now, null = not there at the moment.</param>
public readonly record struct Sight(int Slot, string Label, DVec3? Pos);

/// <summary>Where the heads are, what they see past the hull, and what they would like to see.</summary>
public sealed partial class Heads
{
    private sealed record Wished(Func<DVec3?> Pos, string Label);

    /// <summary>Wish of somebody else: a body, or a direction among the stars.</summary>
    private readonly record struct Other(int Slot, int Body, DVec3 Dir, double Until);

    /// <summary>What the others were told last: number of the body + 1, or 0 and a direction.</summary>
    private readonly record struct Told(double Body, double X, double Y, double Z);

    private readonly List<Other> _others = [];
    private readonly List<Sight> _sights = [];
    private Wished? _mine;
    private Told _told;
    private double _toldT;

    /// <summary>
    /// True position of a head; at night the mast head goes up with the light mast. The browser version adds how deep the legs
    /// give way on the ground; the core only knows the ship itself.
    /// </summary>
    public DVec3 Place(Head head)
    {
        var s = g.Ship;
        var p = head == Core.Crew.Head.Mast && s.Mast > ShipLamps.Raised
            ? ShipLamps.MastFoot.AddScaled(ShipLamps.MastAxis, 0.89 + 3 * ShipLamps.MastStage * 0.96 * MathX.Smoothstep(0, 1, s.Mast))
            : HeadPorts.Of(head).Pos;
        return p.Rotate(s.Quat) + s.Pos;
    }

    /// <summary>Direction in the axes of the ship: within the swing and past the hull?</summary>
    internal bool Clear(Head head, in DVec3 d)
    {
        var port = HeadPorts.Of(head);
        var length = d.Length;
        double pitch = Math.Asin(MathX.Clamp(d.Y / (length > 0 ? length : 1), -1, 1)) / MathX.Deg, yaw = Math.Atan2(-d.X, -d.Z) / MathX.Deg;
        if (pitch < port.Low - 1 || pitch > port.High + 1) return false;
        if (Math.Abs(MathX.WrapPi((yaw - port.Middle) * MathX.Deg)) > (port.Half + 1) * MathX.Deg) return false;
        var table = port.Gear is not null && g.Ship.Gear > 0.5 ? port.Gear : port.Free;
        var k = (yaw / 15 % 24 + 24) % 24;
        if (double.IsNaN(k)) return false;
        var i = (int)Math.Floor(k);
        double from = table[i % 24], hull = from + (table[(i + 1) % 24] - from) * (k - i);
        return head == Core.Crew.Head.Belly ? pitch < hull : pitch > hull;
    }

    /// <summary>What the body itself covers has to be checked by whoever asks.</summary>
    public bool Sees(in DVec3 p, Head head) => Clear(head, (p - Place(head)).Normalized().Rotate(g.Ship.Quat.Inverse()));

    public Head? Seer(in DVec3 p)
    {
        if (Head is { } own && Sees(p, own)) return own;
        for (var i = 0; i < 3; i++) if (Sees(p, (Head)i)) return (Head)i;
        return null;
    }

    public HeadPose? Pose(int slot)
    {
        if (Find(slot) is not { Body: null } m || CrewTables.HeadOf(m.Station) is not { } head) return null;
        if (m.Me) return On ? new HeadPose(g.View.Pos, g.View.Quat) : null;
        var q = g.Ship.Quat;
        var up = Near ? g.Ship.Pos.Normalized() : DVec3.UnitY.Rotate(q);
        return new HeadPose(Place(head), MathX.LookQuat(HeadPorts.DirOf(m.AimYaw, m.AimPitch).Rotate(q), up));
    }

    private Member? Find(double slot)
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Crew.Members[i].Slot == slot) return Crew.Members[i];
        return null;
    }

    // ---------- Free view: what a head would like to see, the pilot knows, too ----------

    public void Target(Func<DVec3?>? pos, string? label = null) => _mine = pos is null ? null : new Wished(pos, label ?? "");

    /// <summary>Place the own head shall see now.</summary>
    public DVec3? Wish => _mine?.Pos();

    /// <summary>All wishes, the own one last, as long as whoever has it sits at a head. The next call reuses the list.</summary>
    public IReadOnlyList<Sight> Sights()
    {
        _sights.Clear();
        var w = g.World;
        var now = Crew.Now();
        foreach (var x in _others)
        {
            if (Find(x.Slot) is not { Lost: false, Body: null } m || x.Until < now || CrewTables.HeadOf(m.Station) is null) continue;
            if (x.Body >= 0)
            {
                var body = Bodies.All[x.Body];
                _sights.Add(new Sight(x.Slot, body.Name, w.Ref.Id == body.Id ? DVec3.Zero : w.BodyPos(body.Id)));
            }
            else
            {
                _sights.Add(new Sight(x.Slot, "", x.Dir.Rotate(w.InertialQuat(w.Ref.Id).Inverse()) * 1e12));
            }
        }
        if (_mine is { } mine && Head is not null) _sights.Add(new Sight(Crew.Me, mine.Label, mine.Pos()));
        return _sights;
    }

    /// <summary>Tells the others the own wish: a body, or a direction among the stars; after a change and every 5 s.</summary>
    private void Tell(double dt)
    {
        _toldT -= dt;
        var wish = Head is null ? null : _mine?.Pos();
        var now = wish is { } p ? Message(p) : default;
        if (now == _told ? wish is null || _toldT > 0 : _toldT > 3.8 && wish is not null) return;
        _toldT = 5;
        _told = now;
        Crew.Event(EventKind.Sight, now.Body, now.X, now.Y, now.Z);
    }

    private Told Message(in DVec3 p)
    {
        var w = g.World;
        for (var i = 0; i < Bodies.All.Count; i++)
        {
            var b = Bodies.All[i];
            if (p.DistanceTo(w.Ref.Id == b.Id ? DVec3.Zero : w.BodyPos(b.Id)) < b.R * 0.5) return new Told(i + 1, 0, 0, 1);
        }
        var d = (p - g.Ship.Pos).Normalized().Rotate(w.InertialQuat(w.Ref.Id));
        return new Told(0, Short(d.X), Short(d.Y), Short(d.Z));
    }

    private static double Short(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private void Wants(int from, double[] v)
    {
        if (from == Crew.Me || v.Length < 4) return;
        var n = v[0];
        if (!double.IsInteger(n) || n < 0 || n > Bodies.All.Count) return;
        var d = new DVec3(v[1], v[2], v[3]);
        if (n == 0 && d == DVec3.Zero)
        {
            Forget(from);
            return;
        }
        if (!(d.LengthSq is >= 0.5 and <= 2)) return;
        var other = new Other(from, (int)n - 1, d.Normalized(), Crew.Now() + 12);
        for (var i = 0; i < _others.Count; i++)
        {
            if (_others[i].Slot != from) continue;
            _others[i] = other;
            return;
        }
        _others.Add(other);
    }

    private void Forget(int slot)
    {
        for (var i = _others.Count - 1; i >= 0; i--) if (_others[i].Slot == slot) _others.RemoveAt(i);
    }
}
