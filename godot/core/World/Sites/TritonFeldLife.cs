using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of the api, of update() and of late() in src/entities/sites/triton_feld.ts: mood of the choir, the front of light, the
/// knocker with its two clips, the reflection of Neptune and the exposure of the picture by night.
/// </summary>
public sealed class TritonFeldLife(GameCore g)
{
    /// <summary>Length of the clips of props/knocker.glb in s.</summary>
    public const double KnockLength = 1.6, SwitchLength = 0.2;
    private static readonly BodyDef Neptune = Bodies.Get("neptune");

    private CreatureMood _mood = CreatureMood.Calm;
    /// <summary>Seconds since the front of light started; −1 = none.</summary>
    private double _front = -1;
    private bool _on, _packed, _built;
    private double _packTime, _hit = 99, _knockTime, _switchTime, _eyes = 1, _soft = 1;

    public CreatureContext Context { get; } = new();
    public bool KnockerVisible { get; private set; } = true;
    /// <summary>Places of the two clips in s; null = the clip does not play.</summary>
    public double? KnockClip => _built && _on && _knockTime >= 0 ? _knockTime % KnockLength : null;
    public double? SwitchClip => _built && _on ? Math.Min(SwitchLength, _switchTime) : null;

    // The uniforms of the clear ice
    /// <summary>uLum.</summary>
    public double Light { get; private set; }
    /// <summary>uHit.z: seconds since the last blow of the knocker.</summary>
    public double Hit => _hit;
    /// <summary>uSoft.</summary>
    public double Soft => _soft;
    /// <summary>uNep: direction to Neptune and its angular radius; uNepCol: luminance of its lit disk.</summary>
    public DVec3 NeptuneDir { get; private set; }
    public double NeptuneRadius { get; private set; }
    public DVec3 NeptuneColor { get; private set; }
    /// <summary>uHz: haze in the distance.</summary>
    public DVec3 Haze { get; private set; }
    /// <summary>uCam of the choir: the eye in the axes of the choir.</summary>
    public DVec3 Eye { get; private set; }
    /// <summary>Light of the lamp on the knocker.</summary>
    public double Indicator { get; private set; }

    public void SetMood(CreatureMood mood) => _mood = mood;

    /// <summary>A front of light runs from the listener to the horizon, in about 13 s.</summary>
    public void Wave() => _front = 0;

    public void Knocker(bool on)
    {
        _on = on;
        if (on)
        {
            _packed = false;
            KnockerVisible = true;
        }
        Play();
    }

    public void PackKnocker()
    {
        _on = false;
        _packed = true;
        _packTime = 0;
    }

    /// <summary>The place has been built.</summary>
    public void Start()
    {
        _built = true;
        KnockerVisible = !_packed;
        Play();
    }

    /// <summary>The place is taken down.</summary>
    public void End()
    {
        _built = false;
        g.Pipeline.ExpMax = 1e9;
    }

    private void Play()
    {
        if (!_built || !_on) return;
        _switchTime = 0;
        _knockTime = -0.5;
    }

    /// <param name="dt">Seconds.</param>
    /// <param name="knocker">True position of the anchor "klopfer".</param>
    public void Update(double dt, in DVec3 knocker)
    {
        if (_front >= 0)
        {
            _front += dt;
            if (_front > 26) _front = -1;
        }
        _hit += dt;
        if (_on)
        {
            var before = _knockTime;
            _knockTime += dt;
            _switchTime += dt;
            // The hammer falls 0.9 s after the beginning of its clip.
            if (_knockTime > 0 && Math.Floor((_knockTime - 0.9) / KnockLength) > Math.Floor((before - 0.9) / KnockLength))
            {
                _hit = 0;
                g.Events.Emit("knock", new KnockEvent(knocker));
            }
        }
        if (!_packed || !KnockerVisible) return;
        _packTime += dt;
        if (_packTime > 1.1) KnockerVisible = false;
    }

    public void Late(double dt, TritonFeldPlan plan, TriChoir choir)
    {
        double reference = g.Pipeline.RefLum, lamp = g.Lamps[0].Intensity;
        // Who lands or arrives by day shall only suspect the choir; with the lamp off the eye gets used to the dark.
        _eyes = MathX.Damp(_eyes, lamp > 1e-7 ? 0.55 : 1, 0.8, dt);
        choir.SetLight(reference * 1.25 * _eyes, reference * 9, lamp * 0.6);
        double t = _front, radius = t < 0 ? -1e4 : 7 * t + 11.5 * t * t, width = 5 + radius * 0.10;
        var strength = t < 0 ? 0 : 1.9 * MathX.Smoothstep(0, 0.35, t) * (1 - MathX.Smoothstep(14, 24, t)) * (1 + 0.0012 * Math.Max(0, radius));
        choir.SetFront(radius, Math.Max(5, width), strength);

        var player = g.Mode == "eva" && g.Get<Eva>("eva") is { Active: true } eva ? eva.Pos : g.View.Pos;
        Context.Mood = _mood;
        Context.Fill(g, plan.ToWorld(plan.Offset) - g.World.Camera, plan.Quat, TriChoir.Voices, player - g.World.Camera);
        choir.Update(dt, Context);
        var eye = plan.ToLocal(g.View.Pos);
        Eye = eye - plan.Offset;

        Light = reference;
        _soft = MathX.Damp(_soft, _mood == CreatureMood.Silent ? 0.25 : 1, 0.6, dt);
        Mirror();
        var sun = g.Light.Sun;
        Haze = new DVec3(sun.X * 0.011, sun.Y * 0.0112, sun.Z * 0.0135);
        // Picture by night: the exposure does not brighten the dark ice, or Neptune would burn out and the depth turn grey.
        g.Pipeline.ExpMax = eye.Length < 2500 && g.Mode != "cruise" ? 0.85 / reference : 1e9;
        Indicator = reference * (_on ? 3 + 9 * Math.Exp(-_hit * 5) : 1.2 * (Math.Sin(g.Time * 2.6) > 0.9 ? 1 : 0.05));
    }

    /// <summary>Neptune in the ice: direction, angular radius, luminance of the lit disk.</summary>
    private void Mirror()
    {
        var way = g.World.BodyPos("neptune") - g.World.Camera;
        var distance = way.Length;
        NeptuneDir = way / distance;
        NeptuneRadius = Neptune.R / distance;
        var phase = 0.5 - 0.5 * NeptuneDir.Dot(g.Light.SunDir);
        var light = Neptune.GeoAlbedo * g.World.SunE() * phase / 3.1416;
        var a = Neptune.Albedo;
        var most = Math.Max(a[0], Math.Max(a[1], a[2]));
        NeptuneColor = new DVec3(light * a[0] / most, light * a[1] / most, light * a[2] / most);
    }
}
