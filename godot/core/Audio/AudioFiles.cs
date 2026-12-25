using System.Text;
using Echolot.Core.Game;

namespace Echolot.Core.Audio;

/// <summary>Runs work on another thread; the result arrives on the game thread.</summary>
public interface IWorkRunner
{
    GameTask<T> Run<T>(Func<T> work);
}

/// <summary>Where the engine gets its files. Paths are relative to assets/. All but Run is called on any thread.</summary>
public interface IAudioFiles : IWorkRunner
{
    string Text(string path);
    /// <summary>A short sound, whole. samples is its exact length, 0 = unknown.</summary>
    Clip Clip(string path, int samples, float[]? seam);
    /// <summary>A long recording, to be read piece by piece.</summary>
    IPcmReader Open(string path);
}

/// <summary>Runs work at once, for tests and for rendering without real time.</summary>
public sealed class AtOnce : IWorkRunner
{
    public GameTask<T> Run<T>(Func<T> work)
    {
        var task = new GameTask<T>();
        try
        {
            task.Resolve(work());
        }
        catch (Exception e)
        {
            task.Reject(e);
        }
        return task;
    }
}

/// <summary>Ogg Vorbis files; somebody else reads the bytes and has the threads (the game: Assets.Bytes and Assets.Run).</summary>
public sealed class VorbisFiles(Func<string, byte[]> read, IWorkRunner runner) : IAudioFiles
{
    public string Text(string path) => Encoding.UTF8.GetString(read(path));
    public Clip Clip(string path, int samples, float[]? seam) => Audio.Clip.Decode(read(path), samples, seam);
    public IPcmReader Open(string path) => new VorbisPcm(read(path));
    public GameTask<T> Run<T>(Func<T> work) => runner.Run(work);
}
