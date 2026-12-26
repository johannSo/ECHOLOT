using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>Numbers of the fight against the ice together (TEAM in src/crew/icecrew.ts), in s, m, rad.</summary>
public static class IceTeam
{
    /// <summary>Loss per hit.</summary>
    public const double Cost = 0.15;
    /// <summary>So long a beam still counts after the piece has arrived: the network needs this much.</summary>
    public const double Late = 0.3;
    /// <summary>So long at most somebody waits until the host confirms that a piece is gone.</summary>
    public const double Wait = 0.8;
    /// <summary>Three waves: beginning of the first, from one to the next, length.</summary>
    public const double First = 2.5, Every = 12.2, Span = 8.8;
    /// <summary>So far beside the nose ice appears: with two players, from three on.</summary>
    public const double Two = 70 * MathX.Deg, More = 110 * MathX.Deg;
    /// <summary>At most this far from the last one the next piece for the same player stands.</summary>
    public const double Turn = 95 * MathX.Deg;
}

/// <summary>
/// Port of src/crew/icecrew.ts: the fight against the ice together (CREW.md 4, 6.2). The host throws the ice and judges; the paths
/// follow everywhere from the same clock. Everybody fills their own beam, together it goes faster. A piece that is blown apart or
/// bursts at the hull is seen by everybody at once; what it costs the host says. This file: beginning, every frame, what is sent.
/// IceCrew.Pieces.cs: what becomes of a piece. IceCrew.Throw.cs: the plan and the throwing. IceCrew.Hear.cs: a guest listens.
/// IceCrew.Who.cs: who takes what, texts.
/// </summary>
/// <remarks>For the picture: <see cref="Rays"/> and <see cref="Muzzle"/>; <see cref="IceDebris"/> fades them.</remarks>
public sealed partial class IceCrew(GameCore g) : IIceCrew
{
    private const int Slabs = 6;

    /// <summary>A place for a piece, beside <see cref="IceFight.Pieces"/>.</summary>
    private sealed class Slab
    {
        /// <summary>Clock of the crew: thrown, free since, own beam last on it.</summary>
        public double T0, Free, Shot;
        /// <summary>Where it began, relative to the ship.</summary>
        public DVec3 From;
        /// <summary>What each slot has done to it, and I.</summary>
        public readonly double[] By = new double[CrewTables.Max];
        public double Own;
        /// <summary>Blown apart here since, but the host does not know yet; 0 = no.</summary>
        public double Claim;
        /// <summary>Host: at the hull, the time allowed ends then; 0 = no.</summary>
        public double Due;
        public int Seed;
    }

    private readonly GameCore g = g;
    private readonly Slab[] _slabs = [new(), new(), new(), new(), new(), new()];
    private readonly List<IceRay> _rays = new(CrewTables.Max);
    private readonly IcePacket _packet = new();
    private readonly OwnPieces _pieces = new();
    /// <summary>The packet of the host that was taken over last.</summary>
    private IcePacket? _seen;
    /// <summary>I was the host in the last frame.</summary>
    private bool _lead;
    /// <summary>The end is said for a while longer, until then.</summary>
    private IcePacket? _end;
    private double _till;
    /// <summary>Most urgent piece of the last frame: it stays so more easily.</summary>
    private IcePiece? _was;

    public string Name => "icecrew";
    /// <summary>Beams of the others.</summary>
    public IReadOnlyList<IceRay> Rays => _rays;

    /// <summary>Where my beam comes from, relative to the ship; null = bow.</summary>
    public DVec3? Muzzle => Heads.On ? Below(g.View.Pos, g.View.Quat) : null;

    private ICrew Crew => g.Crew!;
    private IHeads Heads => Crew.Heads;
    private IceFight? Ice => g.Get<IceFight>("ice");

    /// <summary>Half a metre below the eye, so that the own beam is seen from the side.</summary>
    private DVec3 Below(in DVec3 pos, in DQuat quat) => pos + new DVec3(0, -0.5, 0).Rotate(quat) - g.Ship.Pos;

    public double Fill(int slot) => slot is >= 1 and <= Slabs && Ice?.Pieces[slot - 1] is { Live: true } p ? p.Crack : 0;

    // ---------- Beginning and every frame ----------

    public void Begin(IceFight fight)
    {
        Course();
        _spare = 0;
        Array.Fill(_given, -1);
        _seen = null;
        _lead = false;
        _end = null;
        _was = null;
        var now = Crew.Now();
        foreach (var s in _slabs)
        {
            s.T0 = s.Own = s.Shot = s.Claim = s.Due = 0;
            s.Free = now - 9;
            Array.Clear(s.By);
        }
        Array.Clear(_last);
        // Whoever comes later or loads anew steps in in the middle.
        if (Crew.Host && Crew.Feed(Feeds.Ice) is { } p && p.State != "fertig" && p.State != "aus") Adopt(fight, p);
    }

    private void Adopt(IceFight fight, IcePacket p)
    {
        fight.T = p.T;
        fight.Sample = p.Sample;
        fight.Hits = p.Hits;
        fight.Broken = p.Broken;
        _seen = p;
    }

    public void Step(IceFight fight, double dt)
    {
        var crew = Crew;
        var now = crew.Now();
        if (crew.Host && !_lead)
        {
            // New host: what was at the hull already costs nothing.
            _lead = true;
            Skip(fight);
            foreach (var s in _slabs) s.Due = 0;
        }
        else if (!crew.Host)
        {
            _lead = false;
        }
        if (!crew.Host) Hear(fight);
        if (fight.State != "läuft") return;

        fight.T += dt;
        fight.Sample = Math.Min(1, fight.Sample + dt / IceRules.Fill * (fight.Tail ? IceRules.Rush : 1));
        if (crew.Host) Throw(fight);
        else Skip(fight);
        _rays.Clear();
        fight.Urgent = fight.Hot = null;
        var best = 1e9;
        for (var k = 0; k < Slabs; k++) Move(fight, k, now, dt, ref best);
        _was = fight.Urgent;
        fight.TakeTarget();
        fight.SetFight(true);
        fight.Steer(dt);
        fight.Frame(dt);
        if (crew.Host && (fight.Sample >= 1 || fight.T >= IceRules.Cap)) fight.Finish();
    }

    /// <summary>Lines of the plan that are due are not thrown.</summary>
    private void Skip(IceFight fight)
    {
        while (fight.NextLine < _plan.Count && _plan[fight.NextLine].At <= fight.T) fight.NextLine++;
    }

    private void Move(IceFight fight, int k, double now, double dt, ref double best)
    {
        var p = fight.Pieces[k];
        var s = _slabs[k];
        var host = Crew.Host;
        if (s.Due != 0 && host) Judge(fight, p, s, k, now);
        if (!p.Live) return;
        var age = now - s.T0;
        p.Age = Math.Max(0, age);
        p.Left = IceRules.Eta - age;
        p.Offset = s.From.AddScaled(p.Vel, age);
        p.Quat = DQuat.FromAxisAngle(p.Spin, p.Turn * (age + 9));
        Sum(p, s, k);
        if (p.Glow > 0.99 && now - s.Shot < 0.1) fight.Hot = p;
        p.Glow = Math.Max(0, p.Glow - dt * 3.5);
        Friends(p, k);
        if (host && p.Crack >= 1)
        {
            Broke(fight, p, s, now);
            return;
        }
        if (p.Offset.Length < fight.HullReach(p.Offset) + p.R * 0.7 || p.Left < -0.5)
        {
            Land(fight, p, s, k, now);
            return;
        }
        var w = p.Left + Far(p, k) - (p == _was ? 0.6 : 0);
        if (w >= best) return;
        best = w;
        fight.Urgent = p;
    }

    // ---------- Sending ----------

    public void Update(double dt)
    {
        if (dt <= 0 || Ice is not { } fight) return;
        var crew = Crew;
        var now = crew.Now();
        var on = fight.State == "läuft";
        Report(fight, now, on);
        if (!on) _rays.Clear();
        if (!crew.Host)
        {
            _end = null;
            return;
        }
        if (fight.State == "aus")
        {
            if (_end is not null && now >= _till) _end = null;
            crew.Put(Feeds.Ice, _end);
            crew.Put(Feeds.Pieces, null);
            return;
        }
        Pack(fight);
        if (fight.State == "fertig")
        {
            // A copy: the packet itself is filled in anew by the next fight.
            _end ??= _packet with { Crack = [.. _packet.Crack] };
            _till = now + 3;
        }
        crew.Put(Feeds.Ice, _packet);
        _pieces.Fill(fight, _slabs);
        crew.Put(Feeds.Pieces, on && _pieces.Count > 0 ? _pieces : null);
    }

    /// <summary>What my beam does, for the others: first what is blown apart, until the host knows.</summary>
    private void Report(IceFight fight, double now, bool on)
    {
        var my = Crew.My;
        int beam = 0, at = -1;
        double fill = 0;
        for (var k = 0; k < Slabs && on; k++)
        {
            var s = _slabs[k];
            var claimed = at >= 0 && _slabs[at].Claim != 0;
            if (s.Claim != 0 && now - s.Claim < IceTeam.Wait && !Crew.Host)
            {
                if (claimed && s.Claim >= _slabs[at].Claim) continue;
                at = k;
                beam = k + 1;
                fill = 1;
            }
            else if (now - s.Shot < 0.15 && fight.Pieces[k].Live && !claimed)
            {
                at = k;
                beam = k + 1;
                fill = s.Own;
            }
        }
        if (beam != 0)
        {
            my.Beam = beam;
            my.Fill = fill;
        }
        else if (my.Beam is > 0 and <= Slabs)
        {
            my.Beam = 0;
            my.Fill = 0;
        }
    }

    private void Pack(IceFight fight)
    {
        var p = _packet;
        p.State = fight.State;
        p.Live = 0;
        for (var k = 0; k < Slabs; k++)
        {
            var piece = fight.Pieces[k];
            if (piece.Live || _slabs[k].Due != 0) p.Live |= 1 << k;
            p.Crack[k] = piece.Live ? piece.Crack : 0;
        }
        p.T = Math.Min(600, fight.T);
        p.Sample = fight.Sample;
        p.Hits = Math.Min(255, fight.Hits);
        p.Broken = fight.Broken;
    }

    /// <summary>The pieces on their way. A packet is only built when somebody reads it: some ten times a second, but this is filled in every frame.</summary>
    private sealed class OwnPieces : IReadOnlyList<IcePacketPiece>
    {
        private readonly int[] _slots = new int[Slabs];
        private IceFight? _fight;
        private Slab[] _slabs = [];

        public int Count { get; private set; }

        public void Fill(IceFight fight, Slab[] slabs)
        {
            _fight = fight;
            _slabs = slabs;
            Count = 0;
            for (var k = 0; k < Slabs; k++) if (fight.Pieces[k].Live) _slots[Count++] = k;
        }

        public IcePacketPiece this[int index]
        {
            get
            {
                var k = _slots[index];
                var p = _fight!.Pieces[k];
                var s = _slabs[k];
                return new IcePacketPiece(k, p.Big, s.Seed, s.T0, s.From, p.Vel, p.R);
            }
        }

        public IEnumerator<IcePacketPiece> GetEnumerator()
        {
            for (var i = 0; i < Count; i++) yield return this[i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
