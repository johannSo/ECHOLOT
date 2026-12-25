using Echolot.Core.Game;

namespace Echolot.Core.Audio;

public sealed partial class AudioEngine
{
    /// <summary>The index is asked for again after so many seconds if it was missing.</summary>
    private const double IndexPatience = 20;
    private const int MostPreloaded = 4;

    private sealed record Line(string Id, Clip Clip, Player Player, Param Gain, double Level, double At, double From);

    private Line? _voice;
    /// <summary>A line that the pause has interrupted, and where it goes on.</summary>
    private (string Id, Clip Clip, double Position, double Level)? _held;
    private int _voiceToken;
    private double _unduckAt;

    private Dictionary<string, VoiceDef>? _index;
    private GameTask? _indexTask;
    private double _indexAsked = double.NegativeInfinity;
    private string _voiceFolder = "";

    public Action<string>? OnVoiceEnd { get; set; }
    public Func<string, bool> KeepHeld { get; set; } = _ => true;
    public bool IsVoicePlaying => _voice is not null;

    private void LoadIndex()
    {
        _indexAsked = WallClock;
        _voiceFolder = Loc.L("voice/", "voice-en/");
        _indexTask = LoadIndexNow(_voiceFolder);
    }

    private async GameTask LoadIndexNow(string folder)
    {
        try
        {
            var index = await _files.Run(() => VoiceDef.ParseIndex(_files.Text(folder + "index.json")));
            if (folder == _voiceFolder) _index = index;
        }
        catch (Exception e)
        {
            if (e is not StageCancelled) Warn(folder, $"no index of the voices in {folder}", e);
        }
    }

    /// <summary>The language can change in the main menu, long after this has been built.</summary>
    private void FollowLanguage()
    {
        if (_voiceFolder == Loc.L("voice/", "voice-en/") && (_index is not null || WallClock - _indexAsked <= IndexPatience)) return;
        if (_voiceFolder != Loc.L("voice/", "voice-en/")) _index = null;
        LoadIndex();
    }

    private async GameTask<Clip?> Find(string id)
    {
        if (_mixer is null) return null;
        FollowLanguage();
        await _indexTask!;
        return _index is not null && _index.TryGetValue(id, out var line) ? await Load(_voiceFolder + line.File, VoiceClip(line)) : null;
    }

    private static ClipDef VoiceClip(VoiceDef line) => new() { File = line.File, Samples = line.Samples };

    public double VoiceDuration(string id) => _index is not null && _index.TryGetValue(id, out var line) ? line.Duration : 0;

    public async GameTask PreloadVoice(IReadOnlyList<string> ids)
    {
        var jobs = new List<GameTask>();
        for (var i = 0; i < Math.Min(ids.Count, MostPreloaded); i++) jobs.Add(Find(ids[i]));
        await GameTask.All(jobs);
    }

    public async GameTask<double> Voice(string id, double gain = 1)
    {
        var token = ++_voiceToken;
        if (!Running) return 0;
        var clip = await Find(id);
        if (clip is null || _mixer is null || token != _voiceToken) return 0;
        if (!_paused) _held = null;
        CutVoice(0.06);
        Speak(id, clip, gain, 0);
        // Most lines are heard once.
        if (_index is not null && _index.TryGetValue(id, out var line)) _cache.Remove(_voiceFolder + line.File);
        return clip.Duration;
    }

    private void Speak(string id, Clip clip, double level, double from)
    {
        var mixer = _mixer!;
        double at = Now + 0.03, end = at + clip.Duration - from;
        var gain = new Param(0);
        gain.SetAt(0, at, 0);
        gain.LinearTo(level, at + (from > 0 ? 0.06 : 0.004), 0);
        if (end - at > 0.3)
        {
            // Some recordings are cut hard at the end.
            gain.SetAt(level, end - 0.09, 0);
            gain.LinearTo(0, end - 0.05, 0);
        }
        var player = new Player(new ClipSource(clip), mixer.Speech) { Start = at, Offset = from, Gain = gain };
        var line = new Line(id, clip, player, gain, level, at, from);
        player.OnEnded = () =>
        {
            if (_voice != line) return;
            _voice = null;
            _unduckAt = Now + 0.9;
            OnVoiceEnd?.Invoke(id);
        };
        _voice = line;
        _unduckAt = 0;
        Duck(true);
        Start(player);
    }

    /// <summary>Music under speech: quieter and hollowed out where speech lies; bass and air stay. Remains so between two lines.</summary>
    private void Duck(bool on)
    {
        if (_mixer is not { } mixer) return;
        mixer.Ramp(mixer.VoiceDuck, on ? 0.56 : 1, on ? 0.3 : 1.8);
        mixer.Ramp(mixer.VoiceDip, on ? -6 : 0, on ? 0.3 : 1.8);
        mixer.Ramp(mixer.SfxDuck, on ? 0.5 : 1, on ? 0.3 : 1.4);
        mixer.Ramp(mixer.GroundDuck, on ? 0.8 : 1, on ? 0.3 : 1.4);
    }

    private void CutVoice(double fade)
    {
        if (_voice is not { } line || _mixer is not { } mixer) return;
        _voice = null;
        mixer.Ramp(line.Gain, 0, fade);
        mixer.Stop(line.Player, Now + fade * 1.8);
        _unduckAt = Now + 0.25;
    }

    /// <summary>The game is paused: the line waits, and later goes on a moment before.</summary>
    private void HoldVoice()
    {
        if (_voice is not { } line) return;
        var position = Now - line.At + line.From;
        CutVoice(0.05);
        if (position < line.Clip.Duration - 0.25) _held = (line.Id, line.Clip, Math.Max(0, position - 0.12), line.Level);
    }

    private void ReleaseVoice()
    {
        var held = _held;
        _held = null;
        if (held is not { } h || !KeepHeld(h.Id)) return;
        CutVoice(0.05);
        Speak(h.Id, h.Clip, h.Level, h.Position);
    }

    public void StopVoice()
    {
        _voiceToken++;
        if (!_paused) _held = null;
        CutVoice(0.05);
    }

    public double GetVoiceLevel() => _mixer is null || _voice is null ? 0 : Math.Clamp((20 * Math.Log10(_mixer.SpeechLevel() + 1e-6) + 46) / 34, 0, 1);
}
