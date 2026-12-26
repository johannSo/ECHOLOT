using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

// The plan, and the host who throws.
public sealed partial class IceCrew
{
    /// <summary>As alone, until a fight begins.</summary>
    private readonly List<IceWave> _plan = [.. IceRules.Plan.Select(p => new IceWave(p.T, p.Big))];
    /// <summary>So many pieces each slot was given; −1 = none yet.</summary>
    private readonly int[] _given = [-1, -1, -1, -1];
    /// <summary>Direction of the last piece for each slot; zero = none yet.</summary>
    private readonly DVec3[] _last = new DVec3[CrewTables.Max];
    private double _side = 1;
    /// <summary>So many pieces are planned.</summary>
    private int _size = 11;
    /// <summary>Share of a piece that is left out because somebody has gone.</summary>
    private double _spare;

    public IReadOnlyList<IceWave> Plan => _plan;

    /// <summary>
    /// Three waves for as many as play now. In each the ice comes in salvos, one piece for everybody, one of them a block: first all
    /// have something to do, then they help each other. After that it goes on more calmly, in case the sample is not full yet.
    /// </summary>
    private void Course()
    {
        var n = _size = Crew.Scale.Ice;
        var players = Math.Clamp(Crew.N, 1, 4);
        _plan.Clear();
        for (var w = 0; w < 3; w++)
        {
            var k = n / 3 + (w < n % 3 ? 1 : 0);
            var salvos = Math.Max(2, (int)MathX.Round((double)k / players));
            for (var j = 0; j < k; j++)
            {
                var salvo = j * salvos / k;
                var place = j - (salvo * k + salvos - 1) / salvos;
                _plan.Add(new IceWave(
                    IceTeam.First + w * IceTeam.Every + salvo * IceTeam.Span / Math.Max(1.5, salvos - 1) + place * 0.55,
                    place == 1 && (w > 0 || salvo > 0)));
            }
        }
        var t = 42.0;
        for (var j = 0; t < 63; j++)
        {
            _plan.Add(new IceWave(t, j % 3 == 2));
            t += 40.0 / n;
        }
    }

    private int WaveOf(int i)
    {
        var first = (_size + 2) / 3;
        return i >= first + (_size + 1) / 3 ? 3 : i >= first ? 2 : 1;
    }

    private void Throw(IceFight fight)
    {
        while (fight.NextLine < _plan.Count && fight.T >= _plan[fight.NextLine].At)
        {
            var line = _plan[fight.NextLine];
            var over = fight.Over;
            var late = fight.T - line.At > 1.5;
            fight.NextLine++;
            if (over || late) continue;
            // One less on board: at once less ice.
            _spare += Math.Max(0, 1 - (double)Crew.Scale.Ice / _size);
            if (_spare >= 1) _spare--;
            else Toss(fight, line.Big);
        }
    }

    /// <summary>Every piece is meant for somebody: in turn for all who are awake on board, and where their head can see it.</summary>
    private void Toss(IceFight fight, bool big)
    {
        var now = Crew.Now();
        var slot = -1;
        for (var k = 0; k < Slabs; k++)
        {
            var s = _slabs[k];
            if (!fight.Pieces[k].Live && s.Due == 0 && now - s.Free > 1 && (slot < 0 || s.Free < _slabs[slot].Free)) slot = k;
        }
        if (slot < 0) return;
        var rng = g.Rng;
        var d = Aim(NextPlayer());
        var r = (big ? IceRules.BigRadius : IceRules.SmallRadius) * (0.9 + 0.2 * rng.Next());
        var off = d * IceRules.Far;
        var end = fight.HullReach(d) + r * 0.6;
        double x = rng.Next() - 0.5, y = rng.Next() - 0.5, z = rng.Next() - 0.5;
        var vel = (d * end + new DVec3(x, y, z) * 2.4 - off) / IceRules.Eta;
        Fresh(fight, new IcePacketPiece(slot, big, (int)(rng.Next() * 65535), now, off, vel, r));
    }

    /// <summary>Whoever has had the fewest; null = nobody is on board.</summary>
    private Member? NextPlayer()
    {
        var active = Crew.Active;
        var low = int.MaxValue;
        for (var i = 0; i < active.Count; i++)
        {
            var m = active[i];
            if (m.Body is null && _given[m.Slot] >= 0) low = Math.Min(low, _given[m.Slot]);
        }
        Member? who = null;
        for (var i = 0; i < active.Count; i++)
        {
            var m = active[i];
            if (m.Body is not null) continue;
            if (_given[m.Slot] < 0) _given[m.Slot] = low == int.MaxValue ? 0 : low;
            if (who is null || _given[m.Slot] < _given[who.Slot]) who = m;
        }
        if (who is not null) _given[who.Slot]++;
        return who;
    }

    /// <summary>Direction (reference axes) of a piece that this player shall ward off.</summary>
    private DVec3 Aim(Member? who)
    {
        var ship = g.Ship;
        var rng = g.Rng;
        var head = who is null ? null : CrewTables.HeadOf(who.Station);
        var max = Crew.N <= 2 ? IceTeam.Two : IceTeam.More;
        var ratio = g.World.Ref.R / ship.Pos.Length;
        var dip = -Math.Sqrt(Math.Max(0, 1 - ratio * ratio));
        ref var last = ref _last[who?.Slot ?? 0];
        var up = ship.Pos.Normalized();
        var d = DVec3.Zero;
        _side = -_side;
        for (var i = 0; i < 14; i++)
        {
            if (head is not { } h)
            {
                // At the controls: in front of the nose as alone.
                var a = 0.08 + (IceRules.Cone - 0.08) * rng.Next();
                var u = -0.12 + 0.87 * rng.Next();
                d = new DVec3(Math.Cos(u) * _side, Math.Sin(u), 0) * Math.Sin(a);
                d.Z = -Math.Cos(a);
            }
            else
            {
                var (low, high, from) = h switch
                {
                    Head.Mast => (0.2, 1.05, 0.3),
                    Head.Belly => (-0.8, -0.03, 0.3),
                    _ => (-0.3, 0.6, max * 0.6),
                };
                var yaw = (from + (max - from) * rng.Next()) * (rng.Next() < 0.5 ? -1 : 1);
                var pitch = low + (high - low) * rng.Next();
                d = new DVec3(-Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), -Math.Cos(yaw) * Math.Cos(pitch));
                if (Math.Acos(MathX.Clamp(-d.Z, -1, 1)) > max + 0.02) continue;
            }
            d = d.Rotate(ship.Quat);
            if (head is { } mine && !Heads.Sees(ship.Pos.AddScaled(d, IceRules.Far), mine)) continue;
            // Better before the black sky than before the bright moon, better not quite on the other side.
            if (i < 7 && (d.Dot(up) < dip + 0.03 || (last.LengthSq > 0 && last.AngleTo(d) > IceTeam.Turn))) continue;
            break;
        }
        last = d;
        return d;
    }

    /// <summary>Number from the seed of a piece, the same everywhere.</summary>
    private static double Roll(int seed, int n)
    {
        var x = Math.Sin((seed + 1) * 12.9898 + n * 78.233) * 43758.5453;
        return x - Math.Floor(x);
    }

    /// <summary>New piece, thrown by the host or heard from it.</summary>
    private void Fresh(IceFight fight, IcePacketPiece q)
    {
        var p = fight.Pieces[q.Slot];
        var s = _slabs[q.Slot];
        s.Seed = q.Seed;
        s.T0 = q.T0;
        s.From = q.Off;
        Array.Clear(s.By);
        s.Own = s.Shot = s.Claim = s.Due = 0;
        p.Live = true;
        p.Big = q.Big;
        p.Half = false;
        p.R = q.R;
        p.Seed = 1 + q.Seed % 5000 / 100.0;
        p.Crack = p.Glow = p.Age = 0;
        p.Left = IceRules.Eta;
        p.Offset = q.Off;
        p.Vel = q.Vel;
        p.Spin = new DVec3(Roll(q.Seed, 1) - 0.5, Roll(q.Seed, 2) - 0.5, Roll(q.Seed, 3) - 0.5).Normalized();
        p.Turn = (q.Big ? 0.35 : 0.8) + 0.8 * Roll(q.Seed, 4);
        var i = 0;
        while (i < _plan.Count && _plan[i].At <= fight.T + 0.5) i++;
        var wave = WaveOf(i - 1);
        if (wave > fight.Wave) fight.Emit("wave", n: fight.Wave = wave);
        fight.Emit("spawn", p);
    }
}
