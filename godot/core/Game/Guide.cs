using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Game;

// Port of src/game/guide.ts

/// <summary>
/// Knows the current goal of the story, allows more speed over long ways, flies, dives or walks there by itself on
/// request (T), and speaks up when somebody gets lost. Ship, capsule and suit ask here; the story knows nothing of it.
/// </summary>
/// <remarks>Nothing to draw. Has to run before every system that moves something, right after the cruise.</remarks>
public sealed class Guide(GameCore g) : IGameSystem
{
    public string Name => "guide";

    /// <summary>True position of the goal, valid if Has.</summary>
    public DVec3 Pos { get; private set; }
    public bool Has { get; private set; }
    public double Dist { get; private set; } = double.PositiveInfinity;
    /// <summary>The autopilot leads.</summary>
    public bool Auto { get; private set; }
    /// <summary>T was used up here in this frame.</summary>
    public bool Used { get; private set; }
    /// <summary>Kind of the goal, "wait" if there is none at the moment.</summary>
    public string Kind { get; private set; } = "wait";
    public double R { get; private set; }

    /// <summary>The goal asks for more than being near it.</summary>
    private bool _close;
    private Goal? _goal;
    /// <summary>Shortest distance so far, time without getting closer, time until the next word about it.</summary>
    private double _best = double.PositiveInfinity, _lost, _told;
    private double _stuck, _detour;
    private int _tries, _side = 1;
    private DVec3 _before, _mine;
    private DVec3? _leg;
    private bool _busy;

    private IStoryGoal? Story => g.Get<IStoryGoal>("story");
    private IEva? Eva => g.Get<IEva>("eva");
    private IIce? Ice => g.Get<IIce>("ice");

    private void Read()
    {
        var story = Story;
        var goal = story?.ActiveGoal;
        var mode = g.Mode;
        var ok = goal is not null && !story!.Recovering && !story.Done && (mode is "flight" or "dive" or "eva");
        Has = false;
        Dist = double.PositiveInfinity;
        Kind = ok ? goal!.Kind : "wait";
        R = goal?.R ?? 0;
        _close = goal?.Close == true;
        if (goal != _goal && !(Auto && ok && goal?.Kind == "enter"))
        {
            _goal = goal;
            _best = double.PositiveInfinity;
            _lost = 0;
            _tries = 0;
            if (Auto) Stop();
        }
        if (!ok)
        {
            if (Auto) Stop();
            return;
        }
        var p = Kind switch
        {
            "enter" => mode == "eva" ? Eva?.HatchPos() : null,
            "fly" or "scan" or "land" or "dive" or "walk" or "use" => goal!.Pos?.Invoke(),
            _ => null,
        };
        _mine = mode switch
        {
            "dive" => g.Get<IDive>("dive")!.Pos,
            "eva" => Eva!.Pos,
            _ => g.Ship.Pos,
        };
        if (p is not { } pos) return;
        Pos = pos;
        Has = true;
        Dist = pos.DistanceTo(_mine);
    }

    /// <summary>What the autopilot offers: aim, pilot, land, alt, dive, walk, home, or null = nothing at the moment.</summary>
    public string? Offer
    {
        get
        {
            // Only whoever sits at the controls can steer; for a sensor head the autopilot aims in the ice.
            if (g.Crew is { Pilot: false } crew && g.Mode == "flight") return crew.Heads.On && Ice?.State == "läuft" ? "aim" : null;
            var story = Story;
            if (_busy || story?.Cine == true || story?.Choosing == true) return null;
            return g.Mode switch
            {
                "flight" => OfferInFlight(),
                "dive" => Kind is "dive" or "scan" && Has && Dist > R + 8 ? "dive" : null,
                "eva" => OfferOnFoot(),
                _ => null,
            };
        }
    }

    private string? OfferInFlight()
    {
        var flight = g.Get<Flight>("flight");
        if (g.Ship.Landed || flight?.Locked == true) return null;
        if (Ice?.State == "läuft") return "aim";
        if (Kind == "alt") return "alt";
        if (Kind == "land") return g.Terrain is not null && flight?.Auto is null ? "land" : null;
        return Kind is "fly" or "scan" && Has && Dist > Math.Max(300, R * 1.15) ? "pilot" : null;
    }

    private string? OfferOnFoot()
    {
        if (Eva?.Locked == true) return null;
        if (Kind == "enter") return Dist > 14 ? "home" : null;
        return Kind is "walk" or "use" or "scan" && Has && Dist > Math.Max(_close ? 0 : 12, R * 1.1) ? "walk" : null;
    }

    private (string? Hint, string? Offer, bool Auto, bool Foot, Lang Lang) _hintFor;
    private string? _hint;

    /// <summary>Addition to the line of keys below the objective. Builds the text only when something has changed.</summary>
    public string? Hint(string? h)
    {
        var key = (h, Auto ? null : Offer, Auto, g.Mode == "eva", Loc.Lang);
        if (key == _hintFor) return _hint;
        _hintFor = key;
        return _hint = HintText(h, key.Item2);
    }

    private string? HintText(string? h, string? offer)
    {
        if (Auto)
        {
            var who = g.Mode == "eva" ? Loc.L("Der Anzug geht selbst", "The suit is walking by itself") : Loc.L("Die Automatik steuert", "The autopilot is steering");
            return $"{who}   ·   {Loc.L("Jede Steuertaste übernimmt", "Any control key takes over")}";
        }
        if (offer is null or "land" or "aim") return h;
        var t = offer == "home" ? Loc.L("T  Zur Leiter", "T  to the ladder") : Loc.L("T  Automatik", "T  autopilot");
        return string.IsNullOrEmpty(h) ? t : $"{h}   ·   {t}";
    }

    /// <summary>Key T: takes the offer or stops the autopilot. False if there was nothing to do.</summary>
    public bool Toggle()
    {
        if (Auto)
        {
            Stop();
            return true;
        }
        var offer = Offer;
        if (offer is null) return false;
        Used = true;
        switch (offer)
        {
            case "aim":
                Ice!.Assist();
                return true;
            case "land":
                g.Input.Press("autoland");
                return true;
            case "home":
                _ = Home();
                return true;
        }
        Auto = true;
        _stuck = _detour = 0;
        _leg = null;
        _before = _mine;
        g.Events.Emit("guide", true);
        return true;
    }

    public void Stop()
    {
        if (!Auto) return;
        Auto = false;
        if (Eva is { Goal: { } walk } eva)
        {
            walk.Done.Resolve(false);
            eva.Goal = null;
        }
        g.Events.Emit("guide", false);
    }

    /// <summary>Skips the way back on foot: cut to the ladder.</summary>
    private async GameTask Home()
    {
        _busy = true;
        try
        {
            await (Eva?.ToLadder() ?? GameTask.Completed);
        }
        finally
        {
            _busy = false;
        }
    }

    public void Update(double dt)
    {
        Used = false;
        if (dt <= 0) return;
        var i = g.Input;
        Read();
        if (g.Ui?.MenuOpen == true) return;
        var aim = Offer == "aim";
        var pad = (aim || g.Mode != "flight" || Kind != "land") && i.PadTap("autoland");
        if (Auto && (Steering(i) > 0.3 || (g.Mode == "flight" && i.Pressed("autoland"))))
        {
            Stop();
            if (pad) i.Take("autoland");
        }
        else if ((i.Pressed("cruise") || pad) && (Auto || Offer is not null))
        {
            Used = true;
            Toggle();
            // Otherwise Flight lands with the same button.
            if (pad) i.Take("autoland");
        }
        else if (aim && i.Pressed("autoland"))
        {
            i.Take("autoland");
            g.Ui?.Notify(Ice?.Shield == true
                ? Loc.L("Landen erst, wenn wir hindurch sind", "No landing until we're through")
                : Loc.L("Landen erst, wenn der Fänger voll ist", "No landing until the collector is full"));
        }

        if (!Auto) Watch(dt);
        else if (Offer is null or "aim") Stop();
        else if (g.Mode == "eva") Walk(dt);
    }

    private static double Steering(GameInput i) =>
        i.Held("forward") + i.Held("back") + i.Held("left") + i.Held("right") + i.Held("up") + i.Held("down") + i.Held("brake");

    /// <summary>The way on foot: around the ship, sideways past obstacles.</summary>
    private void Walk(double dt)
    {
        var eva = Eva!;
        var speed = _before.DistanceTo(eva.Pos) / dt;
        _before = eva.Pos;
        _stuck = speed < 0.2 ? _stuck + dt : Math.Max(0, _stuck - dt * 2);
        _detour -= dt;
        if (_stuck > 1.6)
        {
            _stuck = 0;
            if (++_tries > 7)
            {
                Stop();
                g.Ui?.Notify(Loc.L("Hier kommt der Anzug allein nicht weiter.", "The suit can't get any further here by itself."));
                return;
            }
            _detour = 2.6;
            _side = -_side;
            var up = eva.Pos.Normalized();
            var d = Pos - eva.Pos;
            d = d.AddScaled(up, -d.Dot(up)).Normalized();
            eva.GoTo((d.Cross(up) * (_side * 7)).AddScaled(d, 2.5) + eva.Pos, true, 0.8);
            return;
        }
        if (_detour > 0 && eva.Goal is not null) return;
        var next = Around(g, Pos);
        var corner = next.DistanceToSq(Pos) > 1;
        if (eva.Goal is not null && _leg is { } leg && leg.DistanceToSq(next) <= 0.3) return;
        _leg = next;
        eva.GoTo(next, true, corner ? 1 : Math.Max(1.1, R * 0.7));
    }

    /// <summary>Whoever does not get closer for a while is told direction and key.</summary>
    private void Watch(double dt)
    {
        // Closer than 8 m the marker is enough.
        var offer = Offer;
        if (!Has || offer is null or "aim" || Dist < 8 || Story?.Cine == true || g.Get<IPosts>("posts")?.IsPlacing == true || g.Get<IMachines>("machines")?.Heat > 0.3)
        {
            _lost = 0;
            return;
        }
        _told -= dt;
        if (Dist < _best * 0.97)
        {
            _best = Dist;
            _lost = 0;
            return;
        }
        _lost += dt;
        if (_lost < 16 || _told > 0) return;
        _told = 40;
        _lost = 0;
        _best = Dist;
        var key = offer switch
        {
            "land" => Loc.L("B  Landeautomatik", "B  autoland"),
            "home" => Loc.L("T  Zur Leiter", "T  to the ladder"),
            _ => Loc.L("T  Automatik", "T  autopilot"),
        };
        g.Ui?.Notify($"{Loc.L("Das Ziel liegt", "The target is")} {MathX.FormatDistance(Dist)} {Where()}.   {key}");
    }

    /// <summary>Direction of the goal seen from the camera, in words.</summary>
    private string Where()
    {
        var d = (Pos - g.View.Pos).Normalized().Rotate(g.View.Quat.Inverse());
        var a = Math.Atan2(d.X, -d.Z);
        if (Math.Abs(a) > 2.2) return Loc.L("hinter dir", "behind you");
        if (a > 0.5) return Loc.L("rechts von dir", "to your right");
        if (a < -0.5) return Loc.L("links von dir", "to your left");
        if (d.Y > 0.5) return Loc.L("über dir", "above you");
        return d.Y < -0.5 ? Loc.L("unter dir", "below you") : Loc.L("voraus", "ahead");
    }

    /// <summary>0…1: how exactly this direction points to the goal; flat = only horizontally.</summary>
    public double Toward(in DVec3 dir, bool flat = false)
    {
        if (!Has) return 0;
        var d = Pos - _mine;
        var f = dir;
        if (flat)
        {
            var up = _mine.Normalized();
            d = d.AddScaled(up, -d.Dot(up));
            f = f.AddScaled(up, -f.Dot(up));
        }
        if (d.LengthSq < 1 || f.LengthSq < 1e-4) return 0;
        return MathX.Smoothstep(0.72, 0.93, d.Normalized().Dot(f.Normalized()));
    }

    /// <summary>Height still missing to the middle of the wanted range in m, negative = sink.</summary>
    public double Climb
    {
        get
        {
            if (Story?.ActiveGoal is not { Kind: "alt" } goal) return 0;
            double low = goal.Min ?? -1e9, high = goal.Max ?? 1e9;
            return (high < 1e8 ? (low + high) / 2 : low + 1e3) - g.Ship.Alt;
        }
    }

    /// <summary>Horizontal distance in m.</summary>
    public double Flat
    {
        get
        {
            if (!Has) return 0;
            var up = _mine.Normalized();
            var d = Pos - _mine;
            return d.AddScaled(up, -d.Dot(up)).Length;
        }
    }

    /// <summary>Steers the ship: X pitch and Y yaw in rad/s, Z thrust 0…1. vm is the speed allowed at the moment.</summary>
    public DVec3 Steer(double vm)
    {
        var s = g.Ship;
        double left = Dist, near = R * 0.75, thrust;
        var d = Pos - s.Pos;
        if (Kind == "alt")
        {
            var far = -Climb;
            var up = s.Pos.Normalized();
            var heading = new DVec3(0, 0, -1).Rotate(s.Quat);
            heading = heading.AddScaled(up, -heading.Dot(up));
            if (heading.LengthSq < 0.01) heading = new DVec3(up.Z, 0, -up.X);
            var pitch = MathX.Clamp(-far / 5000, -1.2, 1.2);
            d = (heading.Normalized() * Math.Cos(pitch)).AddScaled(up, Math.Sin(pitch));
            left = Math.Abs(far);
            near = 150;
            thrust = MathX.Clamp(left / 3000, 0.15, 1);
        }
        else
        {
            thrust = MathX.Clamp(left * 0.35 / Math.Max(vm, 1), 0.05, 1);
        }
        d = d.Normalized().Rotate(s.Quat.Inverse());
        var off = Math.Acos(MathX.Clamp(-d.Z, -1, 1));
        var y = Math.Atan2(d.X, -d.Z);
        var x = Math.Abs(y) > 2.6 ? 0 : Math.Atan2(d.Y, MathX.Hypot(d.X, d.Z));
        return new DVec3(
            MathX.Clamp(x * 1.6, -0.75, 0.75),
            MathX.Clamp(-y * 1.6, -0.75, 0.75),
            left > near ? thrust * MathX.Saturate((0.7 - off) / 0.4) : 0);
    }

    /// <summary>
    /// Way around the parked ship (ship axes, from above): if the line crosses the rectangle around hull and gear, the
    /// best corner comes first. Returns the point to walk to next.
    /// </summary>
    public static DVec3 Around(GameCore g, in DVec3 target)
    {
        // Half size of the hull and of the way around it.
        const double hullX = 5.2, hullZ = 11, wayX = 7.2, wayZ = 13;
        var s = g.Ship;
        if (!s.Landed || g.Get<IEva>("eva") is not { } eva || eva.Pos.DistanceTo(s.Pos) > 400) return target;
        var toShip = s.Quat.Inverse();
        var a = (eva.Pos - s.Pos).Rotate(toShip);
        var t = (target - s.Pos).Rotate(toShip);
        double tx = t.X, tz = t.Z;
        if (Inside(tx, tz))
        {
            if (Math.Abs(a.Z - tz) < 2.5 && a.X * tx > 0 && Math.Abs(a.X) > Math.Abs(tx) - 1) return target;
            // Goal at the side of the hull: approach from the side.
            tx = (tx < 0 || tx == 0 ? -1 : 1) * wayX;
        }
        if (Inside(a.X, a.Z)) return ToRef((a.X < 0 ? -1 : 1) * wayX, a.Z);
        if (!Crosses(a.X, a.Z, tx, tz)) return tx == t.X ? target : ToRef(tx, tz);
        double bestX = 0, bestZ = 0, best = 1e9;
        for (var corner = 0; corner < 4; corner++)
        {
            double x = corner < 2 ? -wayX : wayX, z = corner % 2 == 0 ? -wayZ : wayZ;
            var first = MathX.Hypot(a.X - x, a.Z - z);
            if (Crosses(a.X, a.Z, x, z) || first < 1.2) continue;
            var length = first + (Crosses(x, z, tx, tz) ? 2 * wayX + MathX.Hypot(-x - tx, z - tz) : MathX.Hypot(x - tx, z - tz));
            if (length >= best) continue;
            best = length;
            bestX = x;
            bestZ = z;
        }
        return best < 1e9 ? ToRef(bestX, bestZ) : target;

        DVec3 ToRef(double x, double z) => new DVec3(x, 0, z).Rotate(s.Quat) + s.Pos;

        static bool Inside(double x, double z) => Math.Abs(x) < hullX && Math.Abs(z) < hullZ;

        static bool Crosses(double x0, double z0, double x1, double z1)
        {
            for (var i = 1; i < 40; i++) if (Inside(x0 + (x1 - x0) * i / 40, z0 + (z1 - z0) * i / 40)) return true;
            return false;
        }
    }
}
