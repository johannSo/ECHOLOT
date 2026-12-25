using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>The tone curve on the GPU against goldens/agx.json: 33 greys and 32 colours with three looks, within 1/255.</summary>
public sealed class AgxMatchesWeb : Check
{
    protected override Task Run()
    {
        var golden = JsonNode.Parse(File.ReadAllText(ProjectSettings.GlobalizePath("res://") + "../goldens/agx.json"))!;
        var samples = golden["samples"]!.AsArray();
        var looks = golden["looks"]!.AsArray();
        double worst = 0;
        for (var l = 0; l < looks.Count; l++)
        {
            var values = new Vector4[samples.Count + 1];
            values[0] = new Vector4(looks[l]!["contrast"]!.GetValue<float>(), looks[l]!["saturation"]!.GetValue<float>(), 0, 0);
            for (var i = 0; i < samples.Count; i++)
            {
                var c = samples[i]!["in"]!;
                values[i + 1] = new Vector4(c[0]!.GetValue<float>(), c[1]!.GetValue<float>(), c[2]!.GetValue<float>(), 0);
            }
            var bytes = MemoryMarshal.AsBytes<Vector4>(values).ToArray();
            var buffer = Gpu.Rd.StorageBufferCreate((uint)bytes.Length, bytes);
            new GpuPass("agx_test").Storage(0, buffer).Dispatch(samples.Count, 1);
            var result = MemoryMarshal.Cast<byte, Vector4>(Gpu.Rd.BufferGetData(buffer));
            for (var i = 0; i < samples.Count; i++)
            {
                var wanted = samples[i]!["out"]![l]!;
                for (var c = 0; c < 3; c++)
                {
                    var off = Math.Abs(result[i + 1][c] - wanted[c]!.GetValue<double>());
                    worst = Math.Max(worst, off);
                    Expect(off <= 1 / 255.0, $"look {l}, sample {i}, channel {c}: {result[i + 1][c]} instead of {wanted[c]}");
                }
            }
            Gpu.Rd.FreeRid(buffer);
        }
        Expect(samples.Count >= 64, "too few samples");
        GD.Print($"  {samples.Count} samples, {looks.Count} looks, largest difference {worst * 255:0.000} of 255");
        return Task.CompletedTask;
    }
}
