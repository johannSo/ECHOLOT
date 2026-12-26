using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of src/render/assets.ts. Paths are relative to assets/ with the names after conversion (tools/assets.mjs).
/// Reading and decoding run on worker threads; results arrive with a later frame.
/// </summary>
public static class Assets
{
    private const string Root = "res://assets/";
    private static readonly ConcurrentDictionary<string, JsonNode> Json = new();
    private static readonly Dictionary<string, Shared<PackedScene>> Scenes = [];
    private static int _running, _lasting;

    /// <summary>The program ends: work that has not begun is given up. Threads in the engine while it shuts down would crash it.</summary>
    public static bool Stopping { get; set; }
    /// <summary>No thread is loading.</summary>
    public static bool Idle => Volatile.Read(ref _running) == 0;
    /// <summary>Not even a lasting thread (<see cref="Thread"/>) is left: the engine may go.</summary>
    public static bool AllEnded => Idle && Volatile.Read(ref _lasting) == 0;

    /// <summary>
    /// Whole file; height files that are packed inside are unpacked. Of a model it is the copy without pictures, since an
    /// exported game does not hold the model itself; such models are listed under GEOMETRY in tools/assets/plan.mjs.
    /// Works on every thread.
    /// </summary>
    public static byte[] Bytes(string path)
    {
        if (path.EndsWith(".glb", StringComparison.Ordinal)) path = path[..^4] + ".geometry";
        var bytes = Godot.FileAccess.GetFileAsBytes(Root + path);
        if (bytes.Length == 0) throw new System.IO.FileNotFoundException($"{path}: {Godot.FileAccess.GetOpenError()}");
        if (bytes is not [0x1f, 0x8b, ..]) return bytes;
        using var unpacked = new MemoryStream();
        using (var zipped = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress)) zipped.CopyTo(unpacked);
        return unpacked.ToArray();
    }

    /// <summary>Parsed once and kept; do not change the result.</summary>
    public static JsonNode ReadJson(string path) => Json.GetOrAdd(path, p => JsonNode.Parse(Bytes(p))!);

    /// <summary>
    /// WebP, PNG or KTX2. Mipmaps are made if asked for and missing; srgb: colours, averaged as light and not as encoded
    /// values, or the lights of cities would grow dark in the distance. flip: the way up the browser version loads pictures
    /// that it does not take as they are. Works on every thread.
    /// </summary>
    public static Image ReadImage(string path, bool mipmaps = true, bool srgb = false, bool flip = false)
    {
        var bytes = Bytes(path);
        var image = new Image();
        var error = path.GetExtension() switch
        {
            "webp" => image.LoadWebpFromBuffer(bytes),
            "png" => image.LoadPngFromBuffer(bytes),
            "ktx2" => image.LoadKtxFromBuffer(bytes),
            _ => throw new ArgumentException("unknown kind of picture: " + path),
        };
        if (error != Error.Ok) throw new InvalidDataException($"{path}: {error}");
        if (flip) image.FlipY();
        if (!mipmaps || image.HasMipmaps() || image.IsCompressed()) return image;
        if (srgb && image.GetFormat() is Image.Format.Rgb8 or Image.Format.Rgba8) return WithLinearMipmaps(image);
        image.GenerateMipmaps();
        return image;
    }

    private static readonly ushort[] Linear = [.. Enumerable.Range(0, 256).Select(i => (ushort)Math.Round(65535 * ToLinear(i / 255.0)))];
    private static readonly byte[] Encoded = [.. Enumerable.Range(0, 4096).Select(i => (byte)Math.Round(255 * ToSrgb(i / 4095.0)))];

    private static double ToLinear(double x) => x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    private static double ToSrgb(double x) => x <= 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;

    private static Image WithLinearMipmaps(Image image)
    {
        int w = image.GetWidth(), h = image.GetHeight(), channels = image.GetFormat() == Image.Format.Rgba8 ? 4 : 3;
        var first = image.GetData();
        var total = 0;
        for (int x = w, y = h; ; x = Math.Max(1, x / 2), y = Math.Max(1, y / 2))
        {
            total += x * y * channels;
            if (x == 1 && y == 1) break;
        }
        var all = new byte[total];
        first.CopyTo(all, 0);
        var level = new ushort[first.Length];
        for (var i = 0; i < level.Length; i++) level[i] = channels == 4 && i % 4 == 3 ? (ushort)(first[i] * 257) : Linear[first[i]];
        for (var at = first.Length; at < total;)
        {
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2), right = w > 1 ? channels : 0, below = h > 1 ? w * channels : 0;
            var next = new ushort[nw * nh * channels];
            for (var y = 0; y < nh; y++)
            {
                for (var x = 0; x < nw; x++)
                {
                    for (var c = 0; c < channels; c++)
                    {
                        var i = (y * 2 * w + x * 2) * channels + c;
                        var mean = (level[i] + level[i + right] + level[i + below] + level[i + right + below] + 2) / 4;
                        next[(y * nw + x) * channels + c] = (ushort)mean;
                        all[at++] = c == 3 ? (byte)(mean / 257) : Encode(mean);
                    }
                }
            }
            (level, w, h) = (next, nw, nh);
        }
        return Image.CreateFromData(image.GetWidth(), image.GetHeight(), true, image.GetFormat(), all);
    }

    /// <summary>The table is too coarse for the darkest tones, where the curve is a straight line.</summary>
    private static byte Encode(int linear) => linear < 205 ? (byte)((linear * 12.92 * 255 + 32767) / 65535) : Encoded[(linear + 8) >> 4 < 4096 ? (linear + 8) >> 4 : 4095];

    /// <summary>Runs work on a thread; its result arrives on the main thread with a later frame.</summary>
    public static GameTask<T> Run<T>(Func<T> work)
    {
        Interlocked.Increment(ref _running);
        return GameTask.From(Task.Run(() =>
        {
            try
            {
                return Stopping ? throw new StageCancelled() : work();
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }));
    }

    /// <summary>A thread of its own that uses the engine for a long time. It has to end by itself as soon as Stopping is set.</summary>
    public static System.Threading.Thread Thread(string name, ThreadPriority priority, Action work)
    {
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                work();
            }
            finally
            {
                Interlocked.Decrement(ref _lasting);
            }
        }) { Name = name, Priority = priority, IsBackground = true };
        Interlocked.Increment(ref _lasting);
        thread.Start();
        return thread;
    }

    /// <summary>Goes on in a later frame, to spread work that has to be done on the main thread.</summary>
    public static async GameTask NextFrame() => await Run(() => 0);

    /// <summary>
    /// The upload happens on the thread, too: the engine allows that for textures, and a large map would stop the picture.
    /// Colour space is decided by the shader (source_color); srgb only makes the mipmaps right.</summary>
    public static GameTask<ImageTexture> Texture(string path, bool mipmaps = true, bool srgb = false, bool flip = false) => Run(() =>
    {
        using var image = ReadImage(path, mipmaps, srgb, flip);
        return ImageTexture.CreateFromImage(image);
    });

    /// <summary>A new copy of a model. The file is loaded once.</summary>
    public static async GameTask<Node3D> Model(string path)
    {
        while (true)
        {
            if (!Scenes.TryGetValue(path, out var scene)) Scenes[path] = scene = new Shared<PackedScene>(() => Run(() => Open(path)));
            // Someone else who was waiting for the same file may have given it back at once.
            var loaded = await scene.Get();
            if (GodotObject.IsInstanceValid(loaded)) return loaded.Instantiate<Node3D>();
        }
    }

    private static readonly ConcurrentDictionary<string, Resource> Kept = new();

    /// <summary>
    /// A shader or font of the project, kept for as long as the program runs. Never use GD.Load for these: once nobody holds
    /// the object, .NET lets go of it on a thread of its own, and a new session that asks the engine for the same file at that
    /// moment gets an object that is half gone ("Handle is not initialized").
    /// </summary>
    public static T Keep<T>(string path) where T : Resource =>
        (T)Kept.GetOrAdd(path, p => ResourceLoader.Load<T>(p) ?? throw new System.IO.FileNotFoundException(p));

    /// <summary>
    /// Never from the engine's cache: it could hand out a scene that .NET is just letting go of on another thread, and that
    /// crashes. Scenes is our cache.
    /// </summary>
    private static PackedScene Open(string path) =>
        ResourceLoader.Load<PackedScene>(Root + path, cacheMode: ResourceLoader.CacheMode.Ignore) ?? throw new System.IO.FileNotFoundException(path);

    /// <summary>Forgets a model, so that its memory is freed with its last copy. Its own part goes at once and not when .NET cleans up.</summary>
    public static void Release(string path)
    {
        if (!Scenes.Remove(path, out var shared) || shared.Started is not { } scene) return;
        scene.Finally(() =>
        {
            if (!scene.IsFailed) scene.Value.Dispose();
        });
    }
}

/// <summary>
/// Something that is loaded once and shared by all sessions. A task belongs to the session that started it: if that one ends
/// meanwhile (back to the main menu), it never finishes. So a new session starts it again, as does whoever asks after a failure.
/// </summary>
public sealed class Shared<T>(Func<GameTask<T>> load)
{
    private GameTask<T>? _done;
    /// <summary>
    /// Both weak: whoever waits for the task hangs on it, and the queue leads to the whole game. Held firmly, a session that
    /// ends while something loads would stay in memory. Until it is done, the thread that loads keeps the task alive.
    /// </summary>
    private readonly WeakReference<GameTask<T>?> _running = new(null);
    private readonly WeakReference<TaskQueue?> _session = new(null);

    /// <summary>The task if there is one; does not start it.</summary>
    public GameTask<T>? Started => _done ?? (_running.TryGetTarget(out var task) ? task : null);

    public GameTask<T> Get()
    {
        if (_done is not null) return _done;
        if (_running.TryGetTarget(out var known) && !known.IsFailed && _session.TryGetTarget(out var session) && session == TaskQueue.Current) return known;
        var task = load();
        _session.SetTarget(TaskQueue.Current);
        _running.SetTarget(task);
        task.Finally(() =>
        {
            if (!task.IsFailed) _done = task;
        });
        return task;
    }
}
