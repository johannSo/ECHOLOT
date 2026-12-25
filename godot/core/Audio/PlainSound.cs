using Echolot.Core.Game;

namespace Echolot.Core.Audio;

/// <summary>
/// The system "sound" until the sound direction (score, foley, action, heart) comes with task E3 and replaces it: speech, volumes
/// and pause go through the engine; music and sounds are missing.
/// </summary>
public sealed class PlainSound : ISound
{
    private readonly GameCore g;

    public PlainSound(GameCore game, IAudioEngine engine)
    {
        g = game;
        Engine = engine;
        Follow();
        _ = engine.Unlock();
    }

    public string Name => "sound";
    public IAudioEngine Engine { get; }

    public void PreloadVoice(IReadOnlyList<string> ids) => _ = Engine.PreloadVoice(ids);
    public GameTask<double> Voice(string id) => Engine.Voice(id);
    public void StopVoice() => Engine.StopVoice();
    public void Pulse(int voices, double level) { }

    public void Late(double dt)
    {
        Follow();
        Engine.Tick(g.RealDt);
    }

    private void Follow()
    {
        var wanted = new Volumes(g.Settings.Master, g.Settings.Music, g.Settings.Sfx, g.Settings.Voice);
        if (Engine.GetVolumes() != wanted) Engine.SetVolumes(wanted);
        Engine.SetPaused(g.Paused);
    }
}
