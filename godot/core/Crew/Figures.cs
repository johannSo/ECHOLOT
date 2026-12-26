using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>A step of somebody else ("crew:step"). Always the same object: valid only while the event runs.</summary>
public sealed class CrewStep
{
    public int Slot { get; internal set; }
    public StepEvent Step { get; } = new();
}

/// <summary>
/// Port of src/crew/figures.ts without its picture: the others on foot (CREW.md 12). One figure per person (<see cref="FigurePose"/>),
/// where they really are, with tracks, dust and steps. Without the model (tests, still loading) none of it does anything.
/// </summary>
/// <remarks>
/// The Godot side loads the model, hands it over with <see cref="Load"/> and draws every <see cref="Friend"/> of <see cref="All"/> that is
/// Visible, its Ray and the <see cref="Lamps"/>.
/// </remarks>
public sealed class Figures(GameCore g) : IFigures
{
    /// <summary>Further away nobody is to be seen any more, m.</summary>
    private const double Sight = 4000;
    /// <summary>On the ladder the right foot steps at half of the cycle.</summary>
    private const double RightStep = 0.5;

    private readonly GameCore g = g;
    private readonly Friend?[] _friends = new Friend?[CrewTables.Max];
    /// <summary>Who has which slot now.</summary>
    private readonly Friend?[] _slots = new Friend?[CrewTables.Max];
    private readonly string?[] _asked = new string?[CrewTables.Max];
    private readonly bool[] _seen = new bool[CrewTables.Max];
    private readonly CrewStep _step = new();
    private FigureModel? _model;
    private bool _scanner;
    private double _night;

    public string Name => "figures";
    /// <summary>By person (<see cref="Who"/>), null = not seen so far.</summary>
    public IReadOnlyList<Friend?> All => _friends;
    /// <summary>Light of the other lamps in the picture.</summary>
    public FriendLamps Lamps { get; } = new(g);

    /// <param name="scanner">The model of the scanner has been loaded, too.</param>
    public void Load(FigureModel model, bool scanner) => (_model, _scanner) = (model, scanner);

    public void OnRef(string from, string to)
    {
        foreach (var o in _friends)
        {
            if (o is null) continue;
            o.Pose.Reset();
            o.Show = 0;
        }
    }

    private Friend? One(int slot) => slot >= 0 && slot < _slots.Length ? _slots[slot] : null;

    public DVec3? At(int slot) => One(slot) is { Show: > 0 } o ? o.Pose.Pos : null;
    /// <summary>The figure itself, while it is to be seen.</summary>
    public FigurePose? Pose(int slot) => One(slot) is { Show: > 0 } o ? o.Pose : null;
    public double Clear(int slot) => One(slot)?.Clear ?? 1;

    public void Play(int slot, string clip)
    {
        if (slot != g.Crew!.Me)
        {
            if (slot >= 0 && slot < _asked.Length) _asked[slot] = clip;
            return;
        }
        if (g.Get<Eva>("eva") is { Active: true, Locked: false } eva) _ = eva.PlayClip(clip);
    }

    // ---------- Update ----------

    public void Update(double dt)
    {
        if (_model is null)
        {
            Array.Clear(_asked);
            return;
        }
        Array.Clear(_slots);
        Array.Clear(_seen);
        var crew = g.Crew!;
        for (var i = 0; i < crew.Members.Count; i++) if (!crew.Members[i].Me) Show(crew, crew.Members[i], dt);
        for (var i = 0; i < _friends.Length; i++)
        {
            if (_seen[i] || _friends[i] is not { } o) continue;
            o.Was = false;
            o.Show = 0;
        }
        Array.Clear(_asked);
    }

    private void Show(ICrew crew, Member m, double dt)
    {
        var wet = g.Mode == "dive";
        var here = m.Body is { Dive: false } && !wet && !m.Lost && g.Mode is not ("cruise" or "menu");
        var distance = here ? m.Body!.Pos.DistanceTo(g.View.Pos) : double.PositiveInfinity;
        var on = distance < Sight;
        ref var o = ref _friends[(int)m.Who];
        if (o is null)
        {
            if (!on) return;
            o = new Friend(m.Who, new FigurePose(g, _model!) { HasScanner = _scanner });
        }
        o.Slot = m.Slot;
        _slots[m.Slot] = o;
        _seen[(int)m.Who] = true;
        if (on)
        {
            var b = o.Body = m.Body!;
            var f = crew.Figure(m.Slot);
            o.Pose.Far = distance;
            PlayOnce(o, b, _asked[m.Slot], dt);
            if (!o.Was) o.Pose.Reset();
            Take(o, m.Carry);
            Aim(o, m, f);
            o.Pose.Step(b, f, dt, m.Gap >= 1.2, crew.Help.Fallen(m.Slot), o.Clip ?? b.Clip, o.Clip is not null ? o.ClipT : b.ClipT);
            Steps(o, m, b, dt);
        }
        o.Was = on;
        o.Show = on ? Math.Min(1, o.Show + dt * 2.2) : wet || m.Body is null ? Math.Max(0, o.Show - dt * 2.8) : 0;
    }

    private void PlayOnce(Friend o, CrewBody b, string? asked, double dt)
    {
        if (asked is not null && b.Clip is null) (o.Clip, o.ClipT, o.ClipLength) = (asked, 0, FigurePose.Length(_model!, asked));
        if (o.Clip is null) return;
        o.ClipT += dt;
        if (o.ClipT >= o.ClipLength || b.Clip is not null || b.State != EvaState.Ground) o.Clip = null;
    }

    private static void Take(Friend o, int carry)
    {
        if (carry == o.Carry) return;
        o.Carry = carry;
        o.Pose.Cargo = carry > 0 && carry < CrewTables.Carry.Count && CrewTables.Carry[carry] is { } kind ? new Cargo(Carry.HalfWidth(kind)) : null;
    }

    /// <summary>At a machine the scanner points at its horn.</summary>
    private void Aim(Friend o, Member m, Figure? f)
    {
        o.Pose.Aim = null;
        if (m.Beam >= 16 && HornOf(m.Beam) is { } horn) o.Pose.Aim = o.AimAt = horn;
        o.Pose.Scanning = f?.Scanning == true;
    }

    private DVec3? HornOf(int beam)
    {
        if (Horn is { } horn) return horn;
        var machines = g.Get<Machines>("machines");
        return (beam == 17 ? machines?.Get("zwei") : machines?.Active) is { Placed: true } machine ? machine.Horn : null;
    }

    /// <summary>For tests: every beam ends here.</summary>
    internal DVec3? Horn { get; set; }

    // ---------- Steps ----------

    /// <summary>From the gait shown: prints, dust and the event for the sound, exactly when the foot touches down.</summary>
    private void Steps(Friend o, Member m, CrewBody b, double dt)
    {
        ref readonly var gait = ref b.Gait;
        var air = b.State == EvaState.Air && !o.Pose.Hit;
        var was = o.Phase;
        o.Phase = gait.Phase;
        if (dt <= 0) return;
        if (air) o.FallSpeed = Math.Max(0, -b.Vel.Dot(b.Up));
        if (air != o.Air)
        {
            o.Air = air;
            if (!air)
            {
                var power = MathX.Saturate(0.15 + o.FallSpeed / 4.5);
                Emit(o, m, b, StepKind.Land, Foot.R, power);
                if (o.FallSpeed > 0.6) Emit(o, m, b, StepKind.Land, Foot.L, power * 0.9);
            }
            else if (b.Vel.Dot(b.Up) > 0.3) Emit(o, m, b, StepKind.Jump, Foot.R, 0.6);
            return;
        }
        if (b.State == EvaState.Ladder)
        {
            if (was < RightStep != gait.Phase < RightStep) Emit(o, m, b, StepKind.Ladder, gait.Phase < RightStep ? Foot.L : Foot.R, 0.35);
            return;
        }
        if (air || gait.Speed < 0.15 || m.Gap > 1.2) return;
        var advance = gait.Phase - was;
        advance -= MathX.Round(advance);
        if (advance is <= 0 or > 0.4) return;
        var full = gait.Phase < was;
        var right = (was < gait.Right || full) && gait.Phase >= gait.Right && was - (full ? 1 : 0) < gait.Right;
        if (full || right) Emit(o, m, b, gait.Lope > 0.5 ? StepKind.Lope : StepKind.Walk, right ? Foot.R : Foot.L, MathX.Saturate(0.18 + gait.Speed * 0.17));
    }

    private void Emit(Friend o, Member m, CrewBody b, StepKind kind, Foot foot, double power)
    {
        var e = _step.Step;
        var metal = kind == StepKind.Ladder || g.Terrain is { } terrain && Math.Abs(terrain.Altitude(b.Pos)) > 0.3;
        (e.Kind, e.Foot, e.Power) = (kind, foot, power);
        e.Surface = metal ? Surface.Metal : g.Get<Eva>("eva")?.Surface ?? Surface.Regolith;
        (e.Dir, e.Normal, e.Vel, e.Pos) = (b.Face, b.Up, b.Vel, o.Pose.Sole(foot));
        _step.Slot = m.Slot;
        g.Events.Emit("crew:step", _step);
        if (o.Pose.Far < 160) g.Get<Footprints>("footprints")?.OnStep(e);
    }

    // ---------- Late ----------

    public void Late(double dt)
    {
        Night();
        var wet = g.Mode == "dive";
        foreach (var o in _friends) if (o is not null) o.Visible = false;
        for (var i = 0; i < g.Crew!.Members.Count; i++)
        {
            var m = g.Crew.Members[i];
            if (m.Me || One(m.Slot) is not { } o || o.Show <= 0 || wet || o.Body is not { } b) continue;
            o.Clear = Inside(o, b) ? 0 : MathX.Saturate(o.Clear + (Blocks(o.Pose) ? -dt : dt) * 1.4);
            o.Name = m.Name;
            o.O2 = m.O2;
            o.Pose.Late(dt, b, o.Seen);
            o.Visible = o.Clear > 0 && InView(o.Pose);
            Shine(o, m, b);
            Beam(o, m, b, dt);
        }
    }

    /// <summary>
    /// In a film scene the camera looks at the same for everybody and nobody can step aside. Whoever stands close in front of it then
    /// would hide the whole sky.
    /// </summary>
    private bool Blocks(FigurePose f)
    {
        if (f.Far > 3.5 || g.Get<IStoryGoal>("story")?.Cine != true) return false;
        // The nearer, the wider: whoever stands an arm's length to the side still has the backpack in the picture.
        var aspect = (double)g.Pipeline.Width / g.Pipeline.Height;
        var wide = Math.Atan(Math.Tan(g.View.Fov * Math.PI / 360) * MathX.Hypot(1, aspect)) + 0.03;
        var view = new DVec3(0, 0, -1).Rotate(g.View.Quat);
        var up = f.Pos.Normalized();
        ReadOnlySpan<double> heights = [0.5, 1.2, 1.8];
        foreach (var h in heights)
        {
            var to = f.Pos.AddScaled(up, h) - g.World.Camera;
            var d = to.Length;
            if (d < 0.8 || to.AngleTo(view) - Math.Asin(Math.Min(1, 0.55 / d)) < wide) return true;
        }
        return false;
    }

    /// <summary>
    /// All climb down the same ladder at once and stand on the same spot for a moment: with the camera inside somebody else's suit one
    /// would see it from within. The figure comes back softly as soon as there is room.
    /// </summary>
    private bool Inside(Friend o, CrewBody b)
    {
        var f = o.Pose;
        if (f.Far > 3 || g.Mode != "eva" || g.Get<Eva>("eva") is not { Active: true } eva) return false;
        if (eva.State == EvaState.Ladder && b.State == EvaState.Ladder && eva.Pos.DistanceTo(f.Pos) < 1.6) return true;
        var up = f.Pos.Normalized();
        var to = g.View.Pos - f.Pos;
        var h = to.Dot(up);
        return h > -0.3 && h < 2.3 && to.AddScaled(up, -h).Length < 0.5;
    }

    /// <summary>Far away and behind the camera: not drawn at all. Near by it stays, its shadow may fall into the picture.</summary>
    private bool InView(FigurePose f) => f.Far < 40 || (f.Pos - g.World.Camera).Dot(new DVec3(0, 0, -1).Rotate(g.View.Quat)) > -2;

    /// <summary>By day one does not see the light of other lamps on the ground: only at night or in deep dusk.</summary>
    private void Night()
    {
        Lamps.Clear();
        if (g.Mode == "dive") return;
        var body = g.World.Ref;
        var thick = (body.Atmo?.P0 ?? 0) > 5e4;
        _night = body.Id == "titan" ? 1 : 1 - MathX.Saturate((g.Light.SunDir.Dot(g.View.Pos.Normalized()) + (thick ? 0.02 : -0.01)) / 0.09);
        Lamps.Land(g.Mode == "eva" ? 0 : 3);
    }

    private void Shine(Friend o, Member m, CrewBody b)
    {
        var f = o.Pose;
        if (_night <= 0 || !b.Lamp || m.Gap >= 3 || f.Far > 900) return;
        var camera = g.World.Camera;
        var dir = (b.Fwd * Math.Cos(b.Pitch)).AddScaled(b.Up, Math.Sin(b.Pitch) - 0.05).Normalized();
        DVec3 left = f.LampL - camera, right = f.LampR - camera;
        if (f.Far < 90) Lamps.Cone((left + right) * 0.5, dir, 6.8 * Math.Pow(Math.Max(1e-6, g.Light.SunRaw.X) / 10, 0.72) * _night * o.Show);
        var glass = g.Pipeline.RefLum * 0.9 * o.Show * (1 - 0.8 * f.Lie);
        Lamps.Glow(left, dir, glass);
        Lamps.Glow(right, dir, glass);
    }

    /// <summary>Beam of a friend to a machine: the same as the own one, only weaker, so that the own one stays in front.</summary>
    private void Beam(Friend o, Member m, CrewBody b, double dt)
    {
        var on = o.Pose.Scanning && m.Beam >= 16 && o.Pose.Aim is not null && o.Show > 0.5;
        if (!on && o.Ray is null) return;
        var ray = o.Ray ??= new Sparks(g) { K = 0.55 };
        var muzzle = o.Pose.Muzzle;
        ray.Clear();
        if (on) ray.Glow(2, muzzle, ray.Tint, 0.8, 0.04);
        ray.Late(dt, b.Up, 1.6, on, muzzle - g.World.Camera, o.AimAt, m.Fill);
    }
}
