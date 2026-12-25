using Echolot.Core.Maths;

namespace Echolot.Core.Game;

// Port of src/game/eva.ts: movement, ground, gait, collision

public sealed partial class Eva
{
    private readonly List<Collider> _near = [];
    private DVec3 _wish, _floorN, _prevVel, _lastPos;
    private double _wantUp, _wantDown, _recover, _hopT, _hopAir = 2, _slideS, _lastFloor, _crest;
    private bool _wantRun, _onMesh;
    private Foot _side = Foot.R;

    /// <summary>The figure gives the true point of the foot once it is loaded.</summary>
    public FootPoint? FootAt { get; set; }
    public delegate void FootPoint(Foot foot, ref DVec3 pos);

    /// <summary>Height of the soles above the ground, m.</summary>
    public double FootH => Grounded ? 0 : Math.Max(0, _pos.Length - g.World.Ref.R - _lastFloor);

    /// <summary>Top speed walking and running, limited by Froude number and footing.</summary>
    public static (double Walk, double Run) Speeds(double gravity) => gravity < Micro
        ? (0.95, 1.5)
        : (MathX.Clamp(1.25 + 0.28 * Math.Sqrt(gravity), 1.3, 1.85), MathX.Clamp(2.35 + 0.42 * Math.Sqrt(gravity), 2.4, 3.6));

    /// <summary>Speed of a jump in the suit; on the Moon about 0.45 m high, as with Apollo 16.</summary>
    public static double JumpV(double gravity) => gravity < Micro ? 0.42 + 0.3 * gravity : 0.72 + 0.4 * Math.Sqrt(gravity);

    private static double Push(double gravity) => MathX.Clamp(0.75 + 1.05 * gravity, 0.8, 6.5);

    /// <summary>Swept off the feet with a new true velocity. Works only while the figure stands free or flies.</summary>
    public bool Knock(in DVec3 velocity)
    {
        if (!Active || Locked || _busy || State == EvaState.Ladder) return false;
        GiveUpGoal();
        Vel = velocity;
        State = EvaState.Air;
        AirTime = 0;
        JumpT = -1;
        _lastFloor = _pos.Length - g.World.Ref.R;
        _pos = _pos.AddScaled(Up, 0.01);
        _dipV -= 0.9;
        _hopAir = 0.8;
        _pendX = _pendY = 0;
        Knocked = true;
        return true;
    }

    /// <summary>The part of v along the ground, unit length; north if there is none.</summary>
    private DVec3 Tangent(in DVec3 v)
    {
        var flat = v.AddScaled(Up, -v.Dot(Up));
        return flat.LengthSq > 1e-12 ? flat.Normalized() : MathX.EastNorth(Up).North;
    }

    private void Steer(bool control, double dt)
    {
        var input = g.Input;
        double x = 0, z = 0;
        _wantRun = false;
        _wantUp = _wantDown = 0;
        if (Goal is { } goal)
        {
            var d = goal.Pos - _pos;
            d = d.AddScaled(Up, -d.Dot(Up));
            var left = d.Length;
            goal.T += dt;
            if (left < goal.Stop)
            {
                Goal = null;
                goal.Done.Resolve(true);
            }
            else
            {
                d /= left;
                var c = MathX.Clamp(Fwd.Dot(d), -1, 1);
                var side = d.Cross(Fwd).Dot(Up) < 0 ? -1 : 1;
                Fwd = Fwd.RotateAxisAngle(Up, -side * Math.Min(Math.Acos(c), 2.4 * dt));
                z = c > 0.5 ? 1 : 0.15;
                _wantRun = goal.Run && left > 5;
                if (left < 3) z *= 0.6;
            }
        }
        else if (control)
        {
            x = input.Axis("left", "right");
            z = input.Axis("back", "forward");
            _wantRun = input.Held("boost") > 0.3;
            _wantUp = input.Held("up");
            _wantDown = input.Held("down");
            if (input.Pressed("up") && Grounded && JumpT < 0 && _recover < 0.25) JumpT = JumpWind;
        }

        // Whoever walks straight towards a far goal for a while starts to run, the suit helps; near the goal it calms down.
        var guide = g.Get<Guide>("guide");
        var far = guide is { Has: true } && z > 0.5 ? guide.Toward(Fwd, true) * MathX.Smoothstep(8, 18, guide.Dist) : 0;
        Drive = MathX.Damp(Drive, far, far > Drive ? 0.75 : 2.6, dt);
        if (Drive > 0.45) _wantRun = true;

        var l = MathX.Hypot(x, z);
        if (l > 1)
        {
            x /= l;
            z /= l;
        }
        _wish = (Fwd * z).AddScaled(Fwd.Cross(Up), x * 0.92);
        if (z < 0) _wish *= 0.72;
    }

    // ---------- Ground ----------

    /// <summary>Height of the ground above the reference radius: terrain, or a mesh up to the height of a step.</summary>
    private double FloorH(in DVec3 p, double reach)
    {
        var h = g.Terrain?.HeightAt(p) ?? 0;
        _onMesh = false;
        if (_near.Count > 0)
        {
            double r = p.Length, R = g.World.Ref.R;
            DVec3 from = p * ((r + 0.95) / r), down = p * (-1 / r);
            foreach (var c in _near)
            {
                if (!c.RaycastFirst(from, down, 0.95 + reach, out var hit)) continue;
                var y = r + 0.95 - hit.Distance - R;
                if (!(y > h && y < r - R + StepUp + 0.02)) continue;
                h = y;
                _onMesh = true;
                FloorSurface = c.Surface;
                _floorN = hit.Normal.Dot(down) > 0 ? -hit.Normal : hit.Normal;
            }
        }
        if (!_onMesh) FloorSurface = Surface;
        return h;
    }

    private void Snap()
    {
        Up = _pos.Normalized();
        Fwd = Tangent(Fwd);
        Face = Tangent(Face);
        CollectColliders();
        _pos = Up * (g.World.Ref.R + FloorH(_pos, 3));
        GroundNormal();
        Quat = MathX.LookQuat(Face, Up);
    }

    private void GroundNormal() => Normal = _onMesh ? _floorN : g.Terrain?.NormalAt(_pos, 0.45) ?? Up;

    // ---------- Movement ----------

    private void Integrate(double h)
    {
        Up = _pos.Normalized();
        Jet = DVec3.Zero;
        var (walk, run) = Speeds(Grav);
        var micro = Grav < Micro;
        run *= 1 + (micro ? 1.9 : 0.5) * Drive;
        _recover = Math.Max(0, _recover - h);
        if (Grounded) OnGround(h, walk, run, micro);
        else InAir(h, walk, run, micro);
        if (Grounded && Gas < 1) Gas = Math.Min(1, Gas + h / 7);
    }

    private void OnGround(double h, double walk, double run, bool micro)
    {
        var up = Up;
        var n = Normal;
        var R = g.World.Ref.R;
        double cos = MathX.Clamp(n.Dot(up), 0.05, 1), tan = Math.Sqrt(1 - cos * cos) / cos;
        Vel = Vel.AddScaled(up, -Vel.Dot(up));
        var down = n.AddScaled(up, -cos);
        if (down.LengthSq > 1e-8) down = down.Normalized();
        var wanted = _wish.Length;
        var uphill = wanted > 0.01 ? -_wish.Dot(down) / wanted * tan : 0;
        var slope = uphill > 0 ? 1 - 0.8 * MathX.Smoothstep(0.12, 0.72, uphill) : 1 - 0.25 * MathX.Smoothstep(0.15, 0.7, -uphill);
        var target = (_wantRun ? run : walk) * slope * (_recover > 0 ? 0.35 : 1);
        if (micro) target *= 0.35 + 0.4 * Drive;

        _slideS = MathX.Damp(_slideS, tan > 0.78 ? 1 : tan < 0.66 ? 0 : _slideS, 9, h);
        var slip = _slideS;
        var change = _wish * target - Vel;
        var most = change.Length;
        var push = Push(Grav) * (micro ? 1.6 : 1) * (1 - 0.8 * slip) * (wanted < 0.05 ? 1.15 : 1);
        if (most > 1e-6) Vel = Vel.AddScaled(change, Math.Min(1 - Math.Exp(-7 * h), push * h / most));
        if (slip > 0.01) Vel = Vel.AddScaled(down, slip * Grav * cos * Math.Max(0, tan - 0.5) * cos * h);
        State = slip > 0.4 && Vel.Length > 0.35 ? EvaState.Slide : EvaState.Ground;

        // Leaving the ground: hopping in very low gravity, otherwise the jump key.
        if (JumpT >= 0)
        {
            JumpT -= h;
            if (JumpT < 0)
            {
                Takeoff(JumpV(Grav), StepKind.Jump);
                return;
            }
        }
        else if (micro && wanted > 0.1 && _recover <= 0)
        {
            _hopT += h;
            if (_hopT > HopContact)
            {
                _hopT = 0;
                Vel = Vel.Lerp(_wish * ((_wantRun ? run : walk) * slope), 0.75);
                Takeoff(_wantRun ? 0.24 : 0.17, StepKind.Hop);
                return;
            }
        }

        double speed = Vel.Length, before = _pos.Length;
        if (speed <= 1e-4)
        {
            var floor = FloorH(_pos, StepUp);
            if (before - R - floor > 0.05) State = EvaState.Air;
            else _pos = _pos.WithLength(R + floor);
            return;
        }
        _lastPos = _pos;
        _pos = _pos.AddScaled(Vel, h);
        Collide();
        _pos = _pos.WithLength(before);
        var hf = FloorH(_pos, StepUp);
        double dy = R + hf - before, expected = -n.Dot(Vel) / cos * h;
        if (dy > Math.Max(0.03, speed * h * 1.7) && !_onMesh)
        {
            // Too steep.
            _pos = _lastPos;
            var against = Vel.Dot(down);
            if (against < 0) Vel = Vel.AddScaled(down, -against * 1.02);
            hf = FloorH(_pos, StepUp);
            _pos = _pos.WithLength(R + hf);
        }
        else if (dy < -StepUp)
        {
            _pos = _pos.WithLength(before);
            Vel = Vel.AddScaled(up, Math.Min(0, expected / h));
            State = EvaState.Air;
            AirTime = 0;
        }
        else
        {
            _pos = _pos.WithLength(R + hf);
            VisOff = MathX.Clamp(VisOff - (dy - expected), -0.4, 0.4);
        }
        Shore();
    }

    /// <summary>Free flight: an exact parabola, plus jets and (Titan, Mars) the drag of the air.</summary>
    private void InAir(double h, double walk, double run, bool micro)
    {
        var up = Up;
        var R = g.World.Ref.R;
        AirTime += h;
        var limit = micro ? 0.5 : 0.95;
        var usable = Gas > 0.004 && !Locked;
        var above = _pos.Length - R - _lastFloor;
        if (_wantUp > 0.3 && usable && AirTime > 0.12)
        {
            Jet = (up * limit).AddScaled(_wish, limit * 0.45);
            Gas -= h / 4.5;
        }
        else
        {
            var flat = Vel.AddScaled(up, -Vel.Dot(up));
            if (_wish.Length > 0.1 && usable)
            {
                var change = _wish * (_wantRun ? run : walk) - flat;
                if (change.Length > 0.12)
                {
                    Jet = Jet.AddScaled(change.Normalized(), 0.24);
                    Gas -= h / 24;
                }
            }
            else if (micro && usable && AirTime > 0.5)
            {
                var l = flat.Length;
                if (l > 0.12)
                {
                    Jet = Jet.AddScaled(flat, -0.3 / l);
                    Gas -= h / 24;
                }
            }
            if (_wantDown > 0.3 && usable)
            {
                Jet = Jet.AddScaled(up, -limit);
                Gas -= h / 9;
            }
            // The attitude control presses gently back to the ground.
            else if (micro && AirTime > 1.1 && above > 0.35 && !Locked) Jet = Jet.AddScaled(up, -0.14);
        }
        Gas = Math.Max(0, Gas);

        var a = up * -Grav + Jet;
        if (g.Atmos is { } air && air.Body.Id == g.World.Ref.Id)
        {
            var density = 1.2 * air.Density(Math.Max(0, _pos.Length - R)) * (air.Params.P0 / air.Params.T0) / 352;
            a = a.AddScaled(Vel, -Math.Min(4, 0.5 * density * 0.7 * Vel.Length / 180));
        }
        _pos = _pos.AddScaled(Vel, h).AddScaled(a, 0.5 * h * h);
        Vel = Vel.AddScaled(a, h);
        Collide();
        _lastFloor = FloorH(_pos, 0.04);
        if (_pos.Length - R <= _lastFloor)
        {
            _pos = _pos.WithLength(R + _lastFloor);
            Land();
        }
        if (Gas < 1 && Jet.LengthSq < 0.03) Gas = Math.Min(1, Gas + h / 30);
    }

    /// <summary>No wading into methane deeper than the knees.</summary>
    private void Shore()
    {
        if (g.Terrain?.SeaLevel is not { } sea || sea - (_pos.Length - g.World.Ref.R) < 0.32) return;
        var n = Normal.AddScaled(Up, -Normal.Dot(Up));
        if (n.LengthSq <= 1e-8) return;
        n = n.Normalized();
        var outwards = Vel.Dot(n);
        if (outwards > 0) Vel = Vel.AddScaled(n, -outwards);
        _pos = _lastPos;
    }

    private void Takeoff(double speed, StepKind kind)
    {
        var s = Normal.Dot(Vel) / Math.Max(0.3, Normal.Dot(Up));
        Vel = Vel.AddScaled(Up, speed - Math.Min(0, s) * 0.6 - Math.Max(0, s) * 0.6);
        State = EvaState.Air;
        AirTime = 0;
        JumpT = -1;
        _dipV += 0.25;
        _hopAir = 2 * speed / Grav;
        _lastFloor = _pos.Length - g.World.Ref.R;
        _pos = _pos.AddScaled(Up, 0.002);
        if (kind == StepKind.Hop) _side = _side == Foot.L ? Foot.R : Foot.L;
        EmitStep(kind, _side, kind == StepKind.Jump ? 0.7 : 0.25);
    }

    private void Land()
    {
        GroundNormal();
        var impact = Math.Max(0, -Vel.Dot(Normal));
        Vel = Vel.AddScaled(Normal, impact);
        State = EvaState.Ground;
        var air = AirTime;
        AirTime = 0;
        _hopT = 0;
        Vel = Vel.AddScaled(Up, -Vel.Dot(Up));
        Vel *= 1 - 0.35 * MathX.Smoothstep(1.2, 5, impact);
        _dipV -= Math.Min(2.6, impact * 0.85);
        if (impact > 3.4) _recover = Math.Min(1.1, 0.12 * impact);
        if (air < 0.09 && impact < 0.3) return;
        EmitStep(StepKind.Land, Foot.R, MathX.Saturate(0.18 + impact / 4));
        if (air > 0.5 || impact > 0.6) EmitStep(StepKind.Land, Foot.L, MathX.Saturate(0.12 + impact / 5));
        if (MathX.Saturate(impact / 6) <= 0.95) return;
        g.Pipeline.Hurt = Math.Min(1, g.Pipeline.Hurt + 0.5 + (impact - 5.7) * 0.05);
        g.Events.Emit("eva:hardland", new SpeedEvent(impact));
    }

    /// <summary>Lifting off at crests, gait, direction of the body, springs.</summary>
    private void After(double dt)
    {
        var up = Up = _pos.Normalized();
        Fwd = Tangent(Fwd);
        Face = Tangent(Face);
        var flat = Vel.AddScaled(up, -Vel.Dot(up));
        var speed = Gait.Speed = flat.Length;
        Accel = Accel.Lerp((Vel - _prevVel) / Math.Max(dt, 1e-4), 1 - Math.Exp(-8 * dt));
        _prevVel = Vel;
        if (Grounded)
        {
            GroundNormal();
            Crest(dt, flat, speed);
        }
        UpdateGait(dt, speed);
        if (State == EvaState.Slide && g.Rng.Next() < dt * 5) EmitStep(StepKind.Scuff, _side, 0.3);
        TurnBody(dt, flat, speed);
        var h = Math.Min(dt, 0.03);
        _dipV += (-Dip * 95 - _dipV * 13.5) * h;
        Dip = MathX.Clamp(Dip + _dipV * h, -0.32, 0.08);
        VisOff = MathX.Damp(VisOff, 0, 11, dt);
    }

    /// <summary>Where the ground falls away faster than a thrown body, the figure takes off.</summary>
    private void Crest(double dt, in DVec3 flat, double speed)
    {
        const double ahead = 0.3;
        if (speed <= 1.2 || Grav < Micro || _onMesh || g.Terrain is not { } terrain) return;
        var climb = -Normal.Dot(flat) / Math.Max(0.2, Normal.Dot(Up));
        var drop = terrain.HeightAt(_pos.AddScaled(flat, ahead)) - (_pos.Length - g.World.Ref.R);
        _crest = climb * ahead - 0.5 * Grav * ahead * ahead - drop > 0.1 ? _crest + dt : 0;
        if (_crest <= 0.03) return;
        _crest = 0;
        Vel = Vel.AddScaled(Up, climb);
        State = EvaState.Air;
        AirTime = 0;
        _lastFloor = _pos.Length - g.World.Ref.R;
    }

    /// <summary>The length of a cycle follows Froude similarity (∝ √g), the stride grows with the speed.</summary>
    private void UpdateGait(double dt, double speed)
    {
        var G = Gait;
        var froude = speed * speed / (Math.Max(Grav, 0.05) * 0.92);
        // Changes over with hysteresis, so that the clips do not stay mixed.
        G.Lope = MathX.Damp(G.Lope, Grav < Micro || froude > (G.Lope > 0.5 ? 0.72 : 0.98) ? 1 : 0, 7, dt);
        G.Right = 0.5 + (LopeRight - 0.5) * G.Lope;
        G.Move = MathX.Damp(G.Move, Grounded ? MathX.Smoothstep(0.08, 0.6, speed) : 0, 9, dt);
        if (Grav < Micro)
        {
            G.Rate = G.Rise = 0;
            G.Phase = !Grounded ? 0.172 + 0.64 * MathX.Saturate(AirTime / Math.Max(0.6, _hopAir))
                : _hopT > 0 ? (0.8125 + 0.359 * (_hopT / HopContact)) % 1 : 0;
            return;
        }
        double walk = 0.714 * Math.Pow(MathX.Clamp(speed, 0.25, 4) / 1.45, 0.62);
        double lope = 0.682 * Math.Sqrt(Grav / 1.62) * Math.Pow(MathX.Clamp(speed, 0.6, 4) / 1.7, 0.38);
        G.Rate = Grounded && speed > 0.08 ? walk + (lope - walk) * G.Lope : 0;
        if (G.Rate > 0) G.Stride = speed / G.Rate;
        var flight = G.Rate > 0 ? (1 - LopeUp) / G.Rate : 0;
        G.Rise = MathX.Damp(G.Rise, Math.Min(0.2, Grav * flight * flight / 8), 8, dt);
        if (State == EvaState.Slide) G.Rate *= 0.25;
        if (G.Rate <= 0) return;
        var before = G.Phase;
        G.Phase += G.Rate * dt;
        bool full = G.Phase >= 1, right = before < G.Right && G.Phase >= G.Right;
        if (full) G.Phase -= 1;
        if (!full && !right) return;
        _side = right ? Foot.R : Foot.L;
        EmitStep(G.Lope > 0.5 ? StepKind.Lope : StepKind.Walk, _side, MathX.Saturate(0.16 + speed * 0.16 + Grav * 0.03 + (full && G.Lope > 0.5 ? 0.12 : 0)));
    }

    /// <summary>The body turns to where it walks; backwards it keeps facing the view.</summary>
    private void TurnBody(double dt, in DVec3 flat, double speed)
    {
        Backward = speed > 0.25 && flat.Dot(Fwd) < -0.35 * speed && View == "first";
        var want = speed > 0.25 && Grounded ? (flat * (Backward ? -1 : 1)).Normalized() : Fwd;
        var angle = Math.Atan2(Face.Cross(want).Dot(Up), Face.Dot(want));
        if (speed <= 0.25)
        {
            // Standing, the view moves freely around the figure.
            if (View == "third" || Locked) angle = 0;
            else if (Math.Abs(Math.Atan2(Face.Cross(Fwd).Dot(Up), Face.Dot(Fwd))) < 0.5 && Math.Abs(Turn) < 0.05) angle = 0;
        }
        var most = speed > 0.25 ? 3.6 : 1.9;
        Turn = MathX.Damp(Turn, MathX.Clamp(angle * 5, -most, most) * (Grounded ? 1 : 0.35), 11, dt);
        Face = Tangent(Face.RotateAxisAngle(Up, Turn * dt));
        Quat = MathX.LookQuat(Face, Up);
    }

    private void EmitStep(StepKind kind, Foot foot, double power, Surface? surface = null)
    {
        var e = _step;
        e.Kind = kind;
        e.Foot = foot;
        e.Power = power;
        e.Surface = surface ?? FloorSurface;
        e.Dir = Face;
        e.Normal = Normal;
        e.Vel = Vel;
        var lead = kind is StepKind.Walk or StepKind.Lope ? (Backward ? -1 : 1) * Math.Min(0.34, 0.2 * Gait.Speed) : 0.02;
        e.Pos = _pos.AddScaled(Face.Cross(Up), (foot == Foot.L ? -1 : 1) * (kind == StepKind.Lope ? 0.095 : 0.125)).AddScaled(Face, lead);
        if (kind != StepKind.Ladder) FootAt?.Invoke(foot, ref e.Pos);
        g.Events.Emit("step", e);
    }

    // ---------- Collision ----------

    private void CollectColliders()
    {
        _near.Clear();
        if (g.Ship.Landed)
        {
            _ship.Origin = g.Ship.Pos;
            _ship.Quat = g.Ship.Quat;
            Check(_ship);
        }
        foreach (var c in Colliders) Check(c);

        void Check(Collider c)
        {
            if (c.Center.DistanceTo(_pos) < c.Radius + 3) _near.Add(c);
        }
    }

    /// <summary>Upright capsule that every triangle pushes away.</summary>
    private struct Capsule : ITriShape
    {
        public DVec3 Start, End, Min, Max;
        public double Radius;

        public readonly bool TouchesBox(in DVec3 min, in DVec3 max) =>
            max.X >= Min.X && min.X <= Max.X && max.Y >= Min.Y && min.Y <= Max.Y && max.Z >= Min.Z && min.Z <= Max.Z;

        public bool TouchesTriangle(in Triangle triangle)
        {
            var d = triangle.ClosestToSegment(Start, End, out var there, out var here);
            if (!(d < Radius)) return false;
            var push = (d < 1e-6 ? triangle.Normal() : (here - there) / d) * (Radius - d);
            Start += push;
            End += push;
            return false;
        }
    }

    /// <summary>Pushes the capsule out of obstacles and lets the speed slide along the wall.</summary>
    private void Collide()
    {
        g.Get<IRocks>("rocks")?.Push(ref _pos, ref Vel, Up, BodyRadius);
        foreach (var c in _near)
        {
            var r = BodyRadius / c.Scale;
            DVec3 start = c.PointToLocal(_pos.AddScaled(Up, StepUp + BodyRadius)), end = c.PointToLocal(_pos.AddScaled(Up, Height - BodyRadius)), wide = new(r, r, r);
            var capsule = new Capsule { Start = start, End = end, Min = start.Min(end) - wide, Max = start.Max(end) + wide, Radius = r };
            c.Mesh.ShapeCast(ref capsule);
            var push = (capsule.Start - start).Rotate(c.Quat) * c.Scale;
            var l = push.Length;
            if (l < 1e-5) continue;
            if (Grounded) push = push.AddScaled(Up, -push.Dot(Up));
            _pos += push;
            push /= l;
            var into = Vel.Dot(push);
            if (into < 0) Vel = Vel.AddScaled(push, -into);
        }
    }

    /// <summary>Free way from a point in a direction, at most max: for the camera, light and dust.</summary>
    public double ClearRay(in DVec3 from, in DVec3 direction, double max)
    {
        foreach (var c in _near)
            if (c.RaycastFirst(from, direction, max, out var hit)) max = Math.Min(max, hit.Distance);
        return max;
    }
}
