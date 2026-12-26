using Echolot.Core.Creatures;
using Echolot.Core.Maths;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.Game;

/// <summary>Animals, pulses, pressure waves and light of the dive, and what the picture needs of them.</summary>
public sealed partial class Dive
{
    /// <summary>The five singers are asked for a halo each, the wreck is entry 0.</summary>
    private const int SingerCount = 5;

    private double _lampAuto = 1, _lampCue = 1, _pingT, _pingR, _answerAt = -1, _lastBeat;
    /// <summary>Seconds since the turning point, or -1.</summary>
    private double _revealT = -1;
    private DVec3 _pingFrom;
    private readonly double[] _waves = [0, 0];
    private int _wave, _beatN;
    private readonly List<DiveEcho> _echoes = [];
    private readonly CreatureContext _grazing = new();

    /// <summary>Brightness of the headlights, 0…1 (lenses of the outer model); above 0.3 the animals notice them.</summary>
    public double LampLevel { get; private set; }
    /// <summary>Distance at which the two cones of light meet (m).</summary>
    public double AimDistance { get; private set; } = 20;
    /// <summary>What the sonar has found.</summary>
    public IReadOnlyList<DiveEcho> Echoes => _echoes;
    /// <summary>The choir of far singers: its time in s, and whether it is lit (0 or 1).</summary>
    public double ChoirTime { get; private set; }
    public double ChoirLit { get; private set; }
    /// <summary>The flock of grazers is near enough to move and to be seen.</summary>
    public bool GrazersShown { get; private set; }
    /// <summary>Shaft and wreck can be seen from here.</summary>
    public bool ShaftShown { get; private set; }
    public bool WreckShown { get; private set; }
    /// <summary>Light of the nearest glowing animal on hull and ice (in the shaft: the lamps on the wall), and the working light at the stern for the outside view.</summary>
    public DiveLight Glow { get; } = new(new DVec3(0.22, 0.62, 1), 34, 2);
    public DiveLight Stern { get; } = new(new DVec3(1, 0.8, 0.6), 6, 1.6);
    /// <summary>How far the snow has drifted (m). A cloud with tiles of the size B is moved by mod(Water.Camera - SnowDrift, B).</summary>
    public DVec3 SnowDrift { get; private set; }

    /// <summary>What the screens in the cabin show; they are only drawn in the inside view.</summary>
    public DivePanel Panel => new(Depth, _p.X, _p.Z, _capsuleYaw, _v.Length, Phase == DivePhase.Water ? CeilingDistance : 99, FloorDistance, Lamp, _pingT > 0 ? _pingR : 0, Next);

    /// <summary>Sonar: a visible pressure wave, microbes light up, the singers answer.</summary>
    public void Ping()
    {
        if (_pingT > 0 || Phase != DivePhase.Water) return;
        _pingT = 4;
        _pingR = 1;
        _pingFrom = _p;
        var nearest = 1e9;
        for (var i = 0; i < SingerCount; i++) nearest = Math.Min(nearest, Singers.Middle(i).DistanceTo(_p));
        g.Events.Emit("dive:ping", new DivePingEvent(nearest));
        if (nearest < 170)
        {
            _answerAt = nearest / 48 + 0.7;
            Singers.Ping(_answerAt);
        }
        _echoes.Clear();
        for (var i = 0; i < SingerCount; i++)
        {
            var at = Singers.Middle(i);
            if (at.DistanceTo(_p) < 190) AddEcho(at.X, at.Z);
        }
        foreach (var s in Spires) if (MathX.Hypot(s.X - _p.X, s.Z - _p.Z) < 190) AddEcho(s.X, s.Z);
        AddEcho(Nereus.X, Nereus.Z);
    }

    private void AddEcho(double x, double z) => _echoes.Add(new DiveEcho { X = x, Z = z, Strength = -MathX.Hypot(x - _p.X, z - _p.Z) });

    private void Live(double dt)
    {
        var count = Rhythm.BeatCount(g.Time);
        var beat = Math.Floor(count);
        var phase = count - beat;
        Water.Beat = phase;
        Singers.Update(dt, g.Time, phase, _p, _v, Water);
        GrazersShown = MathX.Hypot(_p.X - Graze.X, _p.Z - Graze.Z) < 95;
        if (GrazersShown)
        {
            var c = _grazing;
            (c.Time, c.Pulse, c.BeatPhase, c.LampOn) = (g.Time, Rhythm.PulseAtPhase(count), phase, LampLevel > 0.3);
            c.PlayerPos = c.LampPos = _p - new DVec3(Graze.X, GrazeY, Graze.Z);
            c.LampDir = Forward;
            Grazers.Update(dt, c);
        }
        Sonar(dt);
        if (_revealT >= 0) Waves(dt, beat);
        Wreck.Boost = MathX.Damp(Wreck.Boost, 1, 1.1, dt);
        ChoirTime += dt;
        ChoirLit = _revealT >= 0 ? 1 : 0;
        if (Phase == DivePhase.Water) Wreck.Update(dt, Rhythm.PulseAtPhase(count), Water);
        Headlights(dt);
    }

    private void Sonar(double dt)
    {
        if (_pingT > 0)
        {
            _pingT -= dt;
            _pingR += 48 * dt;
            var k = Math.Max(0, 1 - _pingR / 190);
            Water.ShellColor[2] = new DVec3(0.2, 0.85, 1.05) * (k * k);
            Water.ShellRadius[2] = _pingR;
            foreach (var e in _echoes)
            {
                if (e.Strength >= 0) e.Strength = Math.Max(0.001, e.Strength - dt * 0.12);
                else if (_pingR > -e.Strength) e.Strength = 1;
            }
        }
        if (_answerAt < 0) return;
        _answerAt -= dt;
        if (_answerAt < 0) g.Events.Emit("dive:answer", new DiveAnswerEvent(Singers.Lead));
    }

    /// <summary>With every heartbeat a wave from the wreck; the first one wakes ice, chimneys and choir.</summary>
    private void Waves(double dt, double beat)
    {
        _revealT += dt;
        if (beat != _lastBeat)
        {
            _lastBeat = beat;
            _beatN++;
            _wave = 1 - _wave;
            _waves[_wave] = 0.5;
            g.Events.Emit("dive:wave", new DiveWaveEvent(_beatN));
            Wreck.Boost = 2.6;
        }
        for (var i = 0; i < _waves.Length; i++)
        {
            if (_waves[i] <= 0)
            {
                Water.ShellColor[i] = DVec3.Zero;
                continue;
            }
            _waves[i] += (_beatN <= 2 ? 30 : 20) * dt;
            var r = _waves[i];
            Water.ShellColor[i] = new DVec3(0.16, 0.6, 0.8) * (0.55 * Math.Exp(-r / 42) * (_beatN <= 2 ? 1 : 0.55));
            Water.ShellRadius[i] = r;
            Water.Awake = Math.Max(Water.Awake, Math.Min(230, r));
        }
    }

    /// <summary>The headlights adjust to the nearest surface, or ice close by would be far too bright.</summary>
    private void Headlights(double dt)
    {
        var f = Forward;
        var d = Phase == DivePhase.Water ? 26 : 3.2;
        if (Phase == DivePhase.Water)
        {
            for (var t = 2.0; t < 26; t += t < 8 ? 1 : 2.5)
            {
                double x = _p.X + f.X * t, y = _p.Y + f.Y * t, z = _p.Z + f.Z * t;
                var solid = y > Ice.HeightAt(x, z) - 0.4 || y < FloorY(x, z) || (MathX.Hypot(x - Nereus.X, z - Nereus.Z) < 2.6 && y > Wreck.Pos.Y - 2.8);
                if (!solid) continue;
                d = t;
                break;
            }
        }
        d = Math.Min(d, Singers.Closest + 1);
        // The capsules of the others count too.
        if (g.Crew is { } crew) d = crew.Capsules.Ahead(Pos, f, d);
        AimDistance = MathX.Damp(AimDistance, d, 2.2, dt);
        _lampAuto = MathX.Damp(_lampAuto, MathX.Clamp(Math.Pow(d / 13, 1.75), 0.035, 1), 1.6, dt);
        var cue = Story?.Cine == true ? _lampCue : _revealT >= 0 ? 0.45 : 1;
        LampLevel = MathX.Damp(LampLevel, (Lamp ? 1 : 0) * cue, _lampCue < 1 ? 0.8 : 4, dt);
    }

    public void Late(double dt)
    {
        if (!Active || !Ready) return;
        var v = g.View;
        var camera = v.Pos;
        camera.Y -= RY;
        Water.Camera = camera;
        var water = Phase == DivePhase.Water;
        var inside = View == "inside";

        // Light: no sun, no sky. Only a trace of the shimmer of the ice.
        var glow = water ? 1 + 1.6 * (_revealT >= 0 ? MathX.Smoothstep(1, 9, _revealT) : 0) : 0.8;
        var light = g.Light;
        light.Sun = light.SunRaw = DVec3.Zero;
        light.AmbientSky = new DVec3(0.010 * glow, 0.050 * glow, 0.066 * glow);
        light.AmbientGround = new DVec3(0.005 * glow, 0.024 * glow, 0.034 * glow);
        light.PlanetCos = 0;
        g.Pipeline.SunVisible = 0;
        g.Pipeline.RefLum = 1;
        Water.Ambient = new DVec3(0.0020, 0.0125, 0.0195) * (water ? glow : 0);
        Water.Trail = 1;

        WreckShown = camera.DistanceTo(Wreck.Pos) < 120;
        ShaftShown = !water || MathX.Hypot(camera.X, camera.Z) < 70;
        Wreck.PlaceLight(camera);

        // The lamps on the booms follow the view; both cones meet on the motif.
        var middle = _p - camera;
        var aim = Quat.Slerp(v.Quat, inside ? 0.8 : 0.35);
        for (var i = 0; i < g.Lamps.Length; i++)
        {
            var l = g.Lamps[i];
            l.Position = LampSpots[i].Rotate(Quat) + _p - camera;
            l.Target = new DVec3(0, 0.1, -Math.Max(2.4, AimDistance)).Rotate(aim) + middle;
            l.Intensity = 520 * LampLevel * _lampAuto;
        }

        for (var i = 0; i < DiveWater.ShellCount; i++)
        {
            var runs = i < 2 ? _waves[i] > 0 && _revealT >= 0 : _pingT > 0;
            if (runs) Water.ShellPos[i] = (i < 2 ? Wreck.Middle : _pingFrom) - camera;
        }
        Shimmer(water, middle, aim);
        Stern.Intensity = inside ? 0 : 5;
        Stern.Position = new DVec3(0.7, 1.9, 2.3).Rotate(Quat) + middle;

        SnowDrift = SnowDrift.AddScaled(water ? _current : DVec3.Zero, dt);
        SnowDrift = new DVec3(SnowDrift.X, SnowDrift.Y - 0.018 * dt, SnowDrift.Z);
        Bubbles.Update(dt, camera, Ice, water ? 0 : ShaftSpeed * 0.9);
    }

    /// <summary>The nearest glowing animal lights hull and ice; in the shaft it is the reflection of the own lamps.</summary>
    private void Shimmer(bool water, in DVec3 middle, in DQuat aim)
    {
        if (!water)
        {
            Glow.Position = new DVec3(0, 0.35, -1.25).Rotate(aim) + middle;
            Glow.Intensity = 3.4 * LampLevel * MathX.Smoothstep(-1, 9, _p.Y);
            Array.Clear(Water.BioColor);
            return;
        }
        var best = 1;
        var most = 0.0;
        for (var i = 1; i <= SingerCount; i++)
        {
            var c = Water.BioColor[i];
            var k = (c.Z + c.Y) / (4 + Water.BioPos[i].LengthSq + Water.BioSize[i] * Water.BioSize[i]);
            if (k <= most) continue;
            most = k;
            best = i;
        }
        Glow.Position = Water.BioPos[best];
        Glow.Intensity = (Water.BioColor[best].Y + Water.BioColor[best].Z) * 7;
    }
}
