using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.AudioOut;

/// <summary>
/// The voices, played by an ordinary AudioStreamPlayer until the mixer comes in phase E; music and sounds are missing here.
/// The story does not depend on the sound card: it takes the length from the index and counts on game time.
/// </summary>
public sealed partial class VoicePlayer : AudioStreamPlayer, ISound
{
    private const int MostPreloaded = 4;

    private readonly GameCore g;
    private string _folder = "";
    private JsonObject _index = [];
    private readonly Dictionary<string, GameTask<AudioStreamOggVorbis>> _loaded = [];
    private int _token;

    string IGameSystem.Name => "sound";

    public VoicePlayer(GameCore game)
    {
        g = game;
        FollowLanguage();
    }

    /// <summary>The language can change in the main menu, long after this has been built.</summary>
    private void FollowLanguage()
    {
        var folder = Loc.L("voice/", "voice-en/");
        if (folder == _folder) return;
        _folder = folder;
        _index = Assets.ReadJson(folder + "index.json").AsObject();
        _loaded.Clear();
    }

    private double Length(string id) => (double?)_index[id]?["duration"] ?? 0;

    private GameTask<AudioStreamOggVorbis> Load(string id)
    {
        if (_loaded.TryGetValue(id, out var stream)) return stream;
        var path = _folder + (string)_index[id]!["file"]!;
        return _loaded[id] = Assets.Run(() => AudioStreamOggVorbis.LoadFromBuffer(Assets.Bytes(path)) ?? throw new InvalidDataException(path));
    }

    public void PreloadVoice(IReadOnlyList<string> ids)
    {
        FollowLanguage();
        for (var i = 0; i < Math.Min(ids.Count, MostPreloaded); i++) if (Length(ids[i]) > 0) Load(ids[i]);
    }

    public async GameTask<double> Voice(string id)
    {
        var token = ++_token;
        FollowLanguage();
        if (Length(id) <= 0) return 0;
        var stream = await Load(id);
        if (token != _token) return 0;
        _loaded.Remove(id); // most lines are heard once
        Stream = stream;
        Play();
        return Length(id);
    }

    public void StopVoice()
    {
        _token++;
        Stop();
    }

    void ISound.Pulse(int voices, double level) { }

    public void Late(double dt)
    {
        StreamPaused = g.Paused;
        VolumeDb = (float)Mathf.LinearToDb(g.Settings.Master * g.Settings.Voice);
    }
}
