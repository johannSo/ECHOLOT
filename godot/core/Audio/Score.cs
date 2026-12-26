using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>
/// Port of src/audio/score.ts: the score as a state machine in three layers.
/// 1. Place and situation decide the piece (PlaceTrack). While one explores freely it plays once or one and a half times, leaves,
///    lets only the world sound for 45 to 110 s and comes back at another bar.
/// 2. Cues of the story put a <see cref="Direction"/> above that: piece, level, openness, silence, scene. It holds until the next
///    cue or stage.
/// 3. Tension: the layers danger, awe and life and the stem "tension", without steps, after what is happening.
/// </summary>
public sealed class Score(GameCore game, IAudioEngine engine, GameEar ear, Rng rng)
{
    private const double Bar = AudioManifest.BarSeconds;

    private readonly GameCore g = game;
    private readonly IAudioEngine e = engine;
    private Direction _now = new();
    /// <summary>Free exploration, in audio time: plays until, rests until, and when the motif is heard from afar meanwhile.</summary>
    private double _playTo, _restTo, _echoAt;
    private string? _piece;
    private double _danger, _awe, _life, _speed;
    /// <summary>The danger is a fight: it comes quickly and is over a few seconds after it.</summary>
    private bool _fought;
    private double _lastHit = -1e9;
    /// <summary>When what follows the end of the story begins, 0 = nothing.</summary>
    private double _credits;

    /// <summary>Fight or storm, 0…1; set by <see cref="Sound"/>.</summary>
    public double Fight { get; set; }
    /// <summary>Sounds of the surroundings, 0…1, without steps.</summary>
    public double Ambience { get; private set; } = 1;
    public double Womb { get; private set; }
    public double Choir { get; private set; }

    /// <summary>The cue that holds, "" = none.</summary>
    public string CueId { get; private set; } = "";
    public string? Piece => _piece;
    /// <summary>One of the breaks of free exploration.</summary>
    public bool Resting => e.Now < _restTo;
    /// <summary>Audio times: until when the piece plays, until when it rests (0 = it does not), when the motif is heard from afar.</summary>
    internal (double PlayTo, double RestTo, double EchoAt) Breaks
    {
        get => (_playTo, _restTo, _echoAt);
        set => (_playTo, _restTo, _echoAt) = value;
    }
    public double Danger => _danger;
    public double Awe => _awe;
    public double Life => _life;

    /// <summary>Own heartbeat of the direction, null = none.</summary>
    public (double Level, int Voices)? Heart => _now.Heart;
    /// <summary>Level of the heartbeat that is received.</summary>
    public double Beat => _now.Received;
    public bool Silent => _now.Silent;

    public void Cue(string id)
    {
        if (id == "m5_ping") return; // only the sonar, no music
        if (!ScoreCues.Cues.TryGetValue(id, out var direction))
        {
            g.Warn($"[audio] unknown cue {id}", null);
            return;
        }
        CueId = id;
        Direct(direction ?? new Direction(), id is "free" or "m5_surface" or "m10_home" ? 7 : 3);
        _credits = id == "m10_end" ? e.Now + 7 : 0;
    }

    public void Stage(string step, string stage)
    {
        var direction = ScoreCues.Stages.GetValueOrDefault($"{step}/{stage}");
        if (direction is null && _now.Scene is not null) return;
        CueId = "";
        Direct(direction ?? new Direction { Keep = true }, 3);
    }

    /// <summary>A line has ended.</summary>
    public void SayEnd(string id)
    {
        if (_now.Until == id) Direct(_now.Next ?? new Direction(), 3);
    }

    /// <summary>An accident is over, the situation is new: back to the place.</summary>
    public void Release() => Direct(new Direction(), 3);

    /// <param name="cut">Seconds in which a scene that is running fades out.</param>
    private void Direct(Direction d, double cut)
    {
        _now = d;
        if (!d.Keep) e.StopOneShots(cut);
        Womb = d.Womb;
        Choir = d.Choir;
        Wonder(d.Awe);
        Closeness(d.Life);
        if (d.Hit is not null) Hit(d.Hit);
        if (d.Stems is null) e.SetStem("singer", 0, 7);
        else foreach (var (stem, gain) in d.Stems) e.SetStem(stem, gain, 4.8);
        if (d.Scene is not null) _ = PlayScene(d);
        _restTo = 0;
        Update(0, true);
    }

    private async GameTask PlayScene(Direction d)
    {
        await e.PlayOneShotMusic(d.Scene!, new OneShotOptions { Gain = d.SceneGain });
        if (_now == d && d.Next is not null) Direct(d.Next, 1);
    }

    /// <summary>A one-shot above everything, at most every 12 s.</summary>
    public void Hit(string id, double gain = 1)
    {
        var t = e.Now;
        if (t - _lastHit < 12 && id != "crash") return;
        _lastHit = t;
        _ = e.PlayOneShotMusic(id, new OneShotOptions { Gain = gain });
    }

    public void Wonder(double k) => _awe = Math.Max(_awe, k);
    public void Closeness(double k) => _life = Math.Max(_life, k);

    private string? PlaceTrack()
    {
        var home = ear.Mission == "m10" && !ear.StoryDone;
        return g.Mode switch
        {
            "boot" => null,
            "menu" => "menu",
            "cruise" => home ? "homecoming" : "cruise",
            _ when ear.Diving => "europa_dive",
            _ when home && g.World.Ref.Id == "earth" => "homecoming",
            _ => ScoreCues.TrackFor(g.World.Ref.Id),
        };
    }

    /// <summary>About ten times a second.</summary>
    /// <param name="dt">Audio time since the last call.</param>
    /// <param name="force">A new direction: also in the pause.</param>
    public void Update(double dt, bool force = false)
    {
        var menu = g.Mode == "menu";
        if (!e.Running || (g.Paused && !force && !menu)) return;
        var t = e.Now;
        var d = _now;
        Feel(dt);
        Ambience += (d.Ambience - Ambience) * (force ? 0 : 1 - Math.Exp(-dt / 1.1));
        if (_credits != 0 && t > _credits)
        {
            _credits = 0;
            if (d.Next is not null) Direct(d.Next, 0.5);
            return;
        }
        var id = d.Music != Direction.ByPlace && !menu ? d.Music : PlaceTrack();
        if (ear.Cruising && d.Music == Direction.ByPlace && !menu && ear.CruiseProgress > 0.45) e.Prefetch(ScoreCues.TrackFor(ear.CruiseTarget ?? "earth"));
        else if (!ear.Cruising) e.Prefetch(null);
        PlayPiece(id, menu || d.Steady || g.Mode == "cruise" || id is null, t);
        SetLayers(id is null || menu || d.Silent, t);
        SetLevel(force);
    }

    /// <summary>The situation becomes tension.</summary>
    private void Feel(double dt)
    {
        var s = g.Ship;
        double want = 0;
        if (g.Mode == "flight")
        {
            foreach (var w in s.Warnings) want = Math.Max(want, w == "SINKRATE" ? 0.9 : w == "FAHRWERK" ? 0.5 : 0.3);
            want = Math.Max(want, Math.Max(MathX.Saturate((s.HullHeat - 0.35) * 1.5), MathX.Saturate((s.GLoad - 4.5) / 4)));
        }
        if (ear.Outside) want = Math.Max(want, MathX.Saturate((0.22 - ear.O2) * 6));
        if (ear.Cruising)
        {
            want = 0;
        }
        else if (Fight > 0.12)
        {
            _fought = true;
            want = Math.Max(want, 0.95 * Fight);
        }
        else if (_danger < 0.04)
        {
            _fought = false;
        }
        var seconds = want > _danger ? (_fought ? 1 : 1.6) : _fought ? 1.9 : 6;
        _danger += (want - _danger) * (1 - Math.Exp(-dt / seconds));
        var fast = g.Mode == "flight" && !s.Landed ? MathX.Saturate((s.Speed - 90) / 700) * MathX.Saturate(1 - s.RadarAlt / 9000) : 0;
        _speed += (fast - _speed) * (1 - Math.Exp(-dt / 2.5));
        _awe *= Math.Exp(-dt / 38);
        _life *= Math.Exp(-dt / 45);
        var plume = ear.Plume;
        if (plume > 0.05) Wonder(0.5 * MathX.Saturate(plume * 4));
    }

    /// <param name="steady">Without breaks.</param>
    private void PlayPiece(string? id, bool steady, double t)
    {
        var d = _now;
        if (id != _piece)
        {
            _piece = id;
            _restTo = 0;
            _playTo = t + (id is null ? 0 : e.TrackBars(id)) * Bar * (1 + rng.Next() * 0.6);
            e.SetMusic(id, new MusicOptions { Fade = d.Fade ?? (id is null ? 3.5 : g.Mode == "menu" ? 3 : 2 * Bar), Stems = d.Stems });
        }
        else if (id is not null && !steady)
        {
            if (_restTo != 0 && t > _restTo)
            {
                _restTo = 0;
                var bars = e.TrackBars(id);
                _playTo = t + bars * Bar * (0.6 + rng.Next() * 0.8);
                e.SetMusic(id, new MusicOptions { Fade = 4 * Bar, From = 4 * Math.Floor(rng.Next() * bars / 4), Stems = d.Stems });
            }
            else if (_restTo == 0 && t > _playTo && _danger < 0.3)
            {
                _restTo = t + 45 + rng.Next() * 65;
                _echoAt = t + 22 + rng.Next() * 12;
                e.SetMusic(null, new MusicOptions { Fade = 14 });
            }
        }
        else if (id is not null && _restTo != 0)
        {
            _restTo = 0;
            e.SetMusic(id, new MusicOptions { Fade = 2 * Bar, Stems = d.Stems });
        }
    }

    /// <param name="off">No music, so no layers of it.</param>
    private void SetLayers(bool off, double t)
    {
        var menu = g.Mode == "menu";
        var level = _now.Level ?? 1;
        var near = ear.ListenerOn && !ear.Tone ? ear.Level * 0.55 : 0;
        // In a break the motif is heard once from afar.
        var echo = _restTo != 0 && t > _echoAt && t < _echoAt + 12 * Bar;
        e.SetLayer("danger", off && (menu || _now.Silent || !_fought) ? 0 : MathX.Saturate(_danger * 0.95), 2);
        e.SetLayer("awe", off ? 0 : MathX.Clamp(_awe * 0.7 * Math.Max(0.5, level), 0, 0.8), 4);
        e.SetLayer("life", off ? 0 : echo ? 0.4 : MathX.Clamp(Math.Max(_life * 0.6, near), 0, 0.7), 4);
        if (!ear.Cruising) return;
        var p = ear.CruiseProgress;
        e.SetStem("tension", MathX.Saturate(p * 5) * MathX.Saturate((1 - p) * 4) * 0.9, 3);
    }

    private void SetLevel(bool force)
    {
        var seconds = force ? 2 : 2.8;
        if (g.Mode == "menu")
        {
            e.SetMix(1, 1, seconds);
            return;
        }
        var standing = g.Ship.Landed && g.Mode == "flight";
        var open = _now.Open ?? (ear.Outside ? 0.8 : standing ? 0.75 : 0.9 + _speed * 0.1);
        var level = (_now.Level ?? 1) * (ear.Outside ? 0.78 : standing ? 0.82 : 0.88 + 0.14 * _speed);
        e.SetMix(level, open, seconds);
    }
}
