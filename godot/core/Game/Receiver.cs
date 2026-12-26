using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>Something the Listener can hear.</summary>
public sealed class SoundSource
{
    /// <summary>True position; null = silent or unknown.</summary>
    public required Func<DVec3?> Pos { get; init; }
    public int Voices { get; set; } = 1;
    public double Strength { get; set; }
    /// <summary>Distance in m at which half is left; null = no loss.</summary>
    public double? Range { get; init; }
    /// <summary>Played from memory: the direction does not matter.</summary>
    public bool Omni { get; init; }
    /// <summary>Only a carrier tone, no heartbeat (placing the antenna).</summary>
    public bool Tone { get; init; }
}

/// <summary>
/// Port of src/game/receiver.ts: the "Listener" is directional antenna, hydrophone and ice microphone in one. Shows and
/// plays the rhythm, the clearer the better one aims.
/// </summary>
/// <remarks>The display draws <see cref="Wave"/>, <see cref="Level"/> and <see cref="Angle"/> while <see cref="Shown"/>.</remarks>
public sealed class Receiver(GameCore g) : IGameSystem
{
    private double _idle, _acc, _beat;
    private long _seed = 1;

    public string Name => "receiver";
    public bool On { get; private set; }
    public SoundSource? Source { get; set; }
    /// <summary>Co-op: a find at a sensor head, counts if the mission has no source.</summary>
    public SoundSource? Extra { get; set; }
    /// <summary>In the background, if the mission has no source.</summary>
    public SoundSource? Ambient { get; set; }
    /// <summary>Quality of the reception, 0…1.</summary>
    public double Level { get; private set; }
    /// <summary>Heartbeat times quality, 0…1.</summary>
    public double Pulse { get; private set; }
    /// <summary>Angle to the source in rad.</summary>
    public double Angle { get; private set; } = Math.PI;
    public int Voices { get; private set; } = 1;
    /// <summary>Carrier tone instead of a heartbeat.</summary>
    public bool Tone { get; private set; }
    /// <summary>What the display shows, newest values at the end, −1…1.</summary>
    public float[] Wave { get; } = new float[256];

    /// <summary>With nothing to hear the display fades out after a few seconds and comes back with the next source.</summary>
    public bool Shown => On && _idle < 6;

    public void Toggle() => Toggle(!On);

    public void Toggle(bool on)
    {
        if (on == On) return;
        On = on;
        _idle = 0;
        g.Events.Emit("receiver", on);
    }

    /// <summary>Is the body we are at between us and a source far outside?</summary>
    public bool Behind(in DVec3 q)
    {
        var r = g.World.Ref.R;
        if (g.World.Ref.Id == "sun" || q.LengthSq < 9 * r * r) return false;
        var o = g.View.Pos;
        var d = (q - o).Normalized();
        var t = -o.Dot(d);
        return t > 0 && o.AddScaled(d, t).LengthSq < r * r * 0.996;
    }

    public void Update(double dt)
    {
        if (g.Input.Pressed("receiver") && g.Mode != "menu" && g.Ui?.MenuOpen != true) Toggle();
        if (dt <= 0) return;
        var s = Source ?? Extra ?? Ambient;
        _idle = s is not null || Level > 0.02 ? 0 : _idle + dt;
        // The angle is shown also while the Listener is off.
        var want = Listen(s);
        if (!On) want = 0;
        Level += (Math.Min(1, want) - Level) * (1 - Math.Exp(-dt * 2.6));
        if (Level < 1e-4) Level = 0;

        var phase = Rhythm.BeatCount(g.Time);
        // While a carrier tone fades, its rest does not turn into a heartbeat.
        Tone = On && (s?.Tone ?? (Tone && Level > 0.02));
        Pulse = Tone ? 0 : Rhythm.PulseAtPhase(phase, Voices) * Level;
        var beat = Math.Floor(phase);
        if (beat != _beat)
        {
            _beat = beat;
            if (Level > 0.04 && !Tone)
            {
                g.Get<ISound>("sound")?.Pulse(Voices, Level);
                g.Events.Emit("pulse", new PulseEvent(Voices, Level, s?.Omni == true));
            }
        }
        Draw(dt);
    }

    /// <summary>Sets angle and voices; returns how well the source comes in.</summary>
    private double Listen(SoundSource? s)
    {
        if (s is null)
        {
            Angle = Math.PI;
            return 0;
        }
        if (s.Omni)
        {
            Angle = 0;
            Voices = s.Voices;
            return s.Strength;
        }
        if (s.Pos() is not { } q)
        {
            Angle = Math.PI;
            return 0;
        }
        var d = q - g.View.Pos;
        var l = d.Length;
        Angle = Math.Acos(Math.Min(1, Math.Max(-1, d.Dot(new DVec3(0, 0, -1).Rotate(g.View.Quat)) / (l == 0 ? 1 : l))));
        var a = Angle / 0.5;
        var want = s.Strength * (0.1 + 0.9 * Math.Exp(-a * a));
        if (s.Range is { } range) want /= 1 + l / range * (l / range);
        if (Behind(q)) want = 0;
        Voices = s.Voices;
        return want;
    }

    /// <summary>48 values per second: carrier under the envelope, plus noise.</summary>
    private void Draw(double dt)
    {
        _acc += dt * 48;
        var n = (int)Math.Min(64, Math.Floor(_acc));
        _acc -= Math.Floor(_acc);
        if (n <= 0) return;
        var w = Wave;
        Array.Copy(w, n, w, 0, w.Length - n);
        for (var i = 0; i < n; i++)
        {
            var t = g.Time - (n - 1 - i) / 48.0;
            var e = Tone ? 0.62 : Rhythm.PulseAtPhase(Rhythm.BeatCount(t), Voices);
            _seed = _seed * 16807 % 2147483647;
            var noise = (_seed / 1073741823.5 - 1) * (On ? 0.16 * (1 - 0.75 * Level) + 0.012 : 0);
            w[w.Length - n + i] = (float)Math.Max(-1, Math.Min(1, e * Level * Math.Sin(t * 61) * 0.95 + noise));
        }
    }
}
