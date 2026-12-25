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
    private static readonly Dictionary<string, GameTask<PackedScene>> Scenes = [];

    /// <summary>Whole file; height files that are packed inside are unpacked. Works on every thread.</summary>
    public static byte[] Bytes(string path)
    {
        var bytes = Godot.FileAccess.GetFileAsBytes(Root + path);
        if (bytes.Length == 0) throw new System.IO.FileNotFoundException($"{path}: {Godot.FileAccess.GetOpenError()}");
        if (bytes is not [0x1f, 0x8b, ..]) return bytes;
        using var unpacked = new MemoryStream();
        using (var zipped = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress)) zipped.CopyTo(unpacked);
        return unpacked.ToArray();
    }

    /// <summary>Parsed once and kept; do not change the result.</summary>
    public static JsonNode ReadJson(string path) => Json.GetOrAdd(path, p => JsonNode.Parse(Bytes(p))!);

    /// <summary>WebP, PNG or KTX2. Mipmaps are made if asked for and missing. Works on every thread.</summary>
    public static Image ReadImage(string path, bool mipmaps = true)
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
        if (mipmaps && !image.HasMipmaps() && !image.IsCompressed()) image.GenerateMipmaps();
        return image;
    }

    /// <summary>Runs work on a thread; its result arrives on the main thread with a later frame.</summary>
    public static GameTask<T> Run<T>(Func<T> work) => GameTask.From(Task.Run(work));

    /// <summary>Goes on in a later frame, to spread work that has to be done on the main thread.</summary>
    public static async GameTask NextFrame() => await Run(() => 0);

    /// <summary>Colour space is decided by the shader (source_color) and not here.</summary>
    public static async GameTask<ImageTexture> Texture(string path, bool mipmaps = true) => ImageTexture.CreateFromImage(await Run(() => ReadImage(path, mipmaps)));

    /// <summary>A new copy of a model. The file is loaded once.</summary>
    public static async GameTask<Node3D> Model(string path)
    {
        if (!Scenes.TryGetValue(path, out var scene)) Scenes[path] = scene = Run(() => ResourceLoader.Load<PackedScene>(Root + path) ?? throw new System.IO.FileNotFoundException(path));
        return (await scene).Instantiate<Node3D>();
    }

    /// <summary>Forgets a model, so that its memory is freed with its last copy.</summary>
    public static void Release(string path) => Scenes.Remove(path);
}
