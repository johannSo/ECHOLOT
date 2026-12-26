using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Game;

// Where a machine can stand, and how it drives there.
public sealed partial class Machines
{
    /// <summary>Courses to get around something, the nearest first.</summary>
    private static readonly double[] Fan = [0, 0.45, -0.45, 0.9, -0.9, 1.35, -1.35, 1.9, -1.9, 2.6, -2.6];
    private static readonly double[] Ahead = [0.8, 1.7];

    private static uint Hash(string s)
    {
        uint h = 7;
        foreach (var c in s) h = unchecked(h * 31 + c);
        return h;
    }

    private DVec3 OnGround(in DVec3 p) => p.WithLength(g.World.Ref.R + g.Terrain!.HeightAt(p));

    // ---------- Finding a place ----------

    private void Place(Prospector x)
    {
        var terrain = g.Terrain!;
        var r = g.World.Ref.R;
        if (Record(x.Id) is { } saved && saved["body"].Text() == x.Order.Body && saved["lat"].Number() is { } lat)
        {
            x.Pos = MathX.LatLonToDir(lat, saved["lon"].Number() ?? 0);
            Stand(x, terrain.HeightAt(x.Pos), saved["heading"].Number() ?? 0);
            if (saved["home"] is System.Text.Json.Nodes.JsonArray { Count: 2 } home)
            {
                var dir = MathX.LatLonToDir(home[0].Number() ?? 0, home[1].Number() ?? 0);
                x.Home = dir * (r + terrain.HeightAt(dir));
            }
            return;
        }
        if (x.Order.At?.Invoke() is not { } wanted) return;
        var up = wanted.Normalized();
        var (east, north) = MathX.EastNorth(up);
        var first = Hash(x.Id) % 628 / 100.0;
        if (Search() is not { } best) return;
        x.Pos = best;
        Stand(x, terrain.HeightAt(best), first - Math.PI);
        Save(x);

        // In rings around the wanted point; the first good place wins, otherwise the least bad one.
        DVec3? Search()
        {
            DVec3? least = null;
            var score = 1e9;
            for (double ring = 0; ring <= 34; ring += ring < 12 ? 1.5 : 3)
            {
                var n = ring > 0 ? (int)Math.Min(20, Math.Ceiling(6.283 * ring / 2.2)) : 1;
                for (var i = 0; i < n; i++)
                {
                    var a = first + (double)i / n * 6.283;
                    var p = up.AddScaled(east, ring * Math.Cos(a) / r).AddScaled(north, ring * Math.Sin(a) / r).Normalized();
                    p *= r + terrain.HeightAt(p);
                    var q = Bad(x, p, true) * 40 + ring;
                    if (q < score)
                    {
                        score = q;
                        least = p;
                    }
                    if (q == ring) return least;
                }
            }
            return least;
        }
    }

    internal void Stand(Prospector x, double height, double heading)
    {
        x.Pos = x.Pos.WithLength(g.World.Ref.R + height);
        x.Up = x.Pos.Normalized();
        var (east, north) = MathX.EastNorth(x.Up);
        x.Fwd = (north * Math.Cos(heading)).AddScaled(east, Math.Sin(heading)).Normalized();
        x.Home = x.Pos;
        x.Nrm = g.Terrain!.NormalAt(x.Pos, 1);
        x.Placed = true;
        x.Pose();
        FreeRocks(x);
        x.Rock = g.Get<IRocks>("rocks")?.Exclude(x.Pos, 2.6);
    }

    private void FreeRocks(Prospector x)
    {
        if (x.Rock is null) return;
        g.Get<IRocks>("rocks")?.Include(x.Rock);
        x.Rock = null;
    }

    /// <summary>The ship has landed too close: the machine moves aside.</summary>
    private void Aside()
    {
        foreach (var x in _list)
        {
            if (!x.Placed || !Here(x) || x.Pos.DistanceTo(g.Ship.Pos) > MachineRules.Ship) continue;
            var here = x.Pos;
            (Flags["machines"] as System.Text.Json.Nodes.JsonObject)?.Remove(x.Id);
            var order = x.Order;
            x.Order = order with { At = () => here };
            Place(x);
            x.Order = order;
        }
    }

    /// <summary>How badly does it stand here? 0 = well. Stricter when it is set up (fresh).</summary>
    private double Bad(Prospector x, in DVec3 p, bool fresh = false)
    {
        var terrain = g.Terrain!;
        var up = p.Normalized();
        var height = terrain.HeightAt(p);
        double bad = 0;
        if (g.Ship.Landed || fresh) bad += Math.Max(0, MachineRules.Ship - p.DistanceTo(g.Ship.Pos));
        if (!fresh) bad += Math.Max(0, p.DistanceTo(x.Home) - Leash(x));
        else if (Story?.LandTarget?.Invoke() is { } pad) bad += Math.Max(0, MachineRules.Ship - pad.DistanceTo(p));
        var normal = terrain.NormalAt(p, 1);
        var n = normal.Dot(up);
        var slope = Math.Sqrt(Math.Max(0, 1 - n * n)) / Math.Max(0.05, n);
        bad += 12 * Math.Max(0, slope - (fresh ? MachineRules.Flat : MachineRules.Slope));
        if (terrain.SeaLevel is { } sea) bad += 5 * Math.Max(0, sea + (fresh ? 0.5 : 0.2) - height);
        if (fresh) bad += Uneven(p, up, normal);
        if (g.Get<IRocks>("rocks")?.Nearest(p, fresh ? 2 : 0.95) is { } rocks)
        {
            for (var i = 0; i < rocks.Count; i++)
            {
                if (rocks[i].Top > (fresh ? 0.6 : 0.24)) bad += Math.Max(0, rocks[i].R + (fresh ? 1.6 : 0.95) - rocks[i].Pos.DistanceTo(p));
            }
        }
        return bad + (Roof(p, up, height, fresh ? 1.6 : 0.8) ? 3 : 0);
    }

    /// <summary>Bumps under the wheels.</summary>
    private double Uneven(in DVec3 p, in DVec3 up, in DVec3 normal)
    {
        var (east, north) = MathX.EastNorth(up);
        double bad = 0;
        for (var i = 0; i < 8; i++)
        {
            var a = i * 0.785;
            var q = OnGround(p.AddScaled(east, 1.3 * Math.Cos(a)).AddScaled(north, 1.3 * Math.Sin(a)));
            bad += 6 * Math.Max(0, Math.Abs((q - p).Dot(normal)) - 0.14);
        }
        return bad;
    }

    private static double Leash(Prospector x) => x.Order.Leash ?? MachineRules.Leash;

    /// <summary>Something built, or rock above the ground (cave, station).</summary>
    private bool Roof(in DVec3 p, in DVec3 up, double height, double r)
    {
        if (g.Get<Eva>("eva") is not { Colliders: { Count: > 0 } colliders }) return false;
        var (east, north) = MathX.EastNorth(up);
        foreach (var c in colliders)
        {
            if (c.PointToLocal(p).DistanceTo(c.Mesh.Center) > c.Mesh.Radius + 3) continue;
            var down = c.DirectionToLocal(-up);
            for (var i = 0; i < 5; i++)
            {
                var a = i * 1.571;
                var from = i == 0 ? p : p.AddScaled(east, r * Math.Cos(a)).AddScaled(north, r * Math.Sin(a));
                from = c.PointToLocal(from.WithLength(g.World.Ref.R + height + 30));
                if (c.Mesh.RaycastFirst(from, down, 0, double.PositiveInfinity, out var hit) && hit.Distance < 30 - 0.35) return true;
            }
        }
        return false;
    }

    // ---------- Driving ----------

    /// <summary>Course: to the player, home when the player is out of its area or it hunts nobody; around obstacles.</summary>
    private void Steer(Prospector x, double dt, DVec3? aim)
    {
        if (x.Order.Fixed || (x.Plan -= dt) > 0) return;
        x.Plan = 0.25;
        var chase = aim is { } hunted && hunted.DistanceTo(x.Home) < Leash(x) + 8;
        var d = (chase ? aim!.Value : x.Home) - x.Pos;
        d = d.AddScaled(x.Up, -d.Dot(x.Up));
        var l = d.Length;
        x.Want = l > 0.05 ? d / l : x.Fwd;
        x.Go = false;
        if (l < (chase ? MachineRules.Near : 2)) return;
        var now = Bad(x, x.Pos);
        foreach (var step in Fan)
        {
            var a = step * x.Side;
            var course = x.Want.RotateAxisAngle(x.Up, a);
            if (!Clear(x, course, now)) continue;
            if (a != 0) x.Side = Math.Sign(a);
            x.Want = course;
            x.Go = true;
            return;
        }
    }

    private bool Clear(Prospector x, in DVec3 course, double now)
    {
        foreach (var s in Ahead)
        {
            var bad = Bad(x, OnGround(x.Pos.AddScaled(course, s)));
            if (bad > 0 && bad > now - 0.02) return false;
        }
        return true;
    }

    private void Move(Prospector x, double dt, bool on)
    {
        var angle = Math.Acos(MathX.Clamp(x.Fwd.Dot(x.Want), -1, 1));
        var side = x.Fwd.Cross(x.Want).Dot(x.Up) < 0 ? -1 : 1;
        var go = on && !x.Order.Fixed;
        var turn = go && (x.Go || x.Want.LengthSq > 0.5) && angle > 0.03 ? side * Math.Min(MachineRules.Turn, angle * 2.5) : 0;
        x.Turn = MathX.Damp(x.Turn, turn, 7, dt);
        if (Math.Abs(x.Turn) < 1e-3 && turn == 0) x.Turn = 0;

        var v = go && x.Go ? MachineRules.Speed * MathX.Saturate((0.75 - angle) / 0.4) : 0;
        if (v > 0)
        {
            var ahead = OnGround(x.Pos.AddScaled(x.Fwd, 0.5));
            if (x.Probe.DistanceToSq(ahead) > 0.04)
            {
                x.Probe = ahead;
                var bad = Bad(x, ahead);
                x.Held = bad > 0 && bad > Bad(x, x.Pos);
            }
            if (x.Held) v = 0;
        }
        x.V += MathX.Clamp(v - x.V, -MachineRules.Accel * 1.6 * dt, MachineRules.Accel * dt);
        if (x.V > 0.02 && x.V - MachineRules.Accel * dt <= 0.02 && v > 0) Emit(x, "drive");
        if (x.Turn != 0) x.Fwd = x.Fwd.RotateAxisAngle(x.Up, x.Turn * dt);
        x.WayLeft += (x.V - x.Turn * 0.505) * dt;
        x.WayRight += (x.V + x.Turn * 0.505) * dt;
        if (x.V > 0)
        {
            x.Pos = OnGround(x.Pos.AddScaled(x.Fwd, x.V * dt));
            x.Up = x.Pos.Normalized();
        }
        x.Fwd = x.Fwd.AddScaled(x.Up, -x.Fwd.Dot(x.Up)).Normalized();
        if (x.V > 0 || x.Turn != 0) x.Nrm = x.Nrm.Lerp(g.Terrain!.NormalAt(x.Pos, 0.9), 1 - Math.Exp(-6 * dt)).Normalized();
    }

    /// <summary>The hull pushes the figure away (outline of a capsule, gently).</summary>
    private static void Shove(Prospector x, Eva eva, double dt)
    {
        if (eva.State == EvaState.Ladder) return;
        var d = eva.Pos - x.Pos;
        var h = d.Dot(x.Up);
        if (h > 1.5 || h < -2 || d.LengthSq > 9) return;
        var along = MathX.Clamp(d.Dot(x.Fwd), -MachineRules.Half, MachineRules.Half);
        d = d.AddScaled(x.Up, -h).AddScaled(x.Fwd, -along);
        var l = d.Length;
        if (l < 1e-3)
        {
            d = x.Fwd.Cross(x.Up);
            l = d.Length;
        }
        var over = MachineRules.Radius + 0.36 - l;
        if (over <= 0) return;
        d /= l;
        eva.Pos = eva.Pos.AddScaled(d, Math.Min(over, 2.5 * dt + over * (1 - Math.Exp(-14 * dt)))).WithLength(eva.Pos.Length);
        var n = eva.Vel.Dot(d);
        if (n < x.V * 0.5) eva.Vel = eva.Vel.AddScaled(d, -n);
    }
}
