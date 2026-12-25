using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>METER of src/render/pipeline.ts as two compute passes. The final stage reads the result from the buffer in the same frame.</summary>
public sealed class ExposureMeter
{
    // MeterData in shaders/post/meter.glslinc: 32 counters, 4 whole numbers, 4 floats
    private const uint Bytes = (32 + 4 + 4) * 4, ResultAt = 36 * 4;

    private readonly GpuPass _count = new("meter_count"), _solve = new("meter_solve");
    private readonly Callable _arrived;
    private bool _asked;
    private PipelineState? _state;

    public Rid Buffer { get; private set; }
    /// <summary>Exposure before the protection of the highlights, and their luminance.</summary>
    public double Unprotected { get; private set; }
    public double Highlight { get; private set; }
    /// <summary>
    /// Asks for no more results. Before quitting, wait until <see cref="Idle"/>: an answer that arrives while the engine
    /// shuts down calls into C# code that is gone already, and the program crashes.
    /// </summary>
    public bool Stopped { get; set; }
    public bool Idle => !_asked;
    /// <summary>Results that have reached the processor so far.</summary>
    public int Results { get; private set; }

    public ExposureMeter() => _arrived = Callable.From<byte[]>(Arrived);

    public void Render(PostFrame frame, Rid small, PipelineState state)
    {
        var rd = Gpu.Rd;
        if (!Buffer.IsValid) Buffer = Gpu.Keep(rd.StorageBufferCreate(Bytes, new byte[Bytes]));
        _state = state;
        _count.Uniforms(0, frame.Uniforms).Storage(1, Buffer).Texture(2, Gpu.Linear, small).Dispatch(8, 9);
        _solve.Uniforms(0, frame.Uniforms).Storage(1, Buffer).Dispatch(1, 1);
        if (_asked || Stopped) return;
        // Never waits: the answer comes when that picture has left the GPU, about one frame later.
        _asked = true;
        rd.BufferGetDataAsync(Buffer, _arrived, ResultAt, 16);
    }

    private void Arrived(byte[] data)
    {
        _asked = false;
        if (data.Length < 16 || _state is null) return;
        _state.Exposure = BitConverter.ToSingle(data, 0);
        Unprotected = BitConverter.ToSingle(data, 4);
        Highlight = BitConverter.ToSingle(data, 8);
        Results++;
    }
}
