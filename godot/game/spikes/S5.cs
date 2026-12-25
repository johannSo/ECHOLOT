using System.Diagnostics;
using System.Text.Json;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Echolot.Game.Spikes;

/// <summary>S5: models and compressed pictures. Run s5_prepare.sh first. Loads each model in every way, compares it with the numbers in the GLB and takes the times.</summary>
public partial class S5 : Spike
{
    private static readonly string[] Models = ["ship", "cockpit", "astronaut", "rocks_lunar", "enc_fan", "eur_grazer_hi"];
    private Node3D stage = null!;

    protected override void Build()
    {
        Frames = 3;
        stage = new Node3D();
        AddChild(stage);
        string show = Str("show", "");
        if (show != "")
        {
            // A look at the difference: the hull from close by, light from the side.
            Frames = 20;
            Node ship = ResourceLoader.Load<PackedScene>($"res://s5/{show}/ship/ship.glb").Instantiate();
            stage.AddChild(ship);
            var sun = new DirectionalLight3D { ShadowEnabled = true, LightEnergy = 1.2f, DirectionalShadowMaxDistance = 60, RotationDegrees = new Vector3(-25, 70, 0) };
            AddChild(sun);
            Cam.LookAtFromPosition(new Vector3(6, 3, 7), new Vector3(1.2f, 0.8f, 0), Vector3.Up);
        }
    }

    protected override void Finish()
    {
        if (Has("show"))
        {
            Shot();
            return;
        }

        Say($"editor build {OS.HasFeature("editor")}, template {OS.HasFeature("template")}, release {OS.HasFeature("release")}");
        string[] ways = Str("ways", "lossless,basis,extract,raw").Split(',');
        foreach (string way in ways)
        {
            double sum = 0;
            foreach (string model in Models)
            {
                sum += Load(way, model);
            }

            Say($"== {way}: all six models {sum:0} ms on one thread");
        }

        foreach (string f in new[] { "moon", "clouds", "ariel" })
        {
            Ktx(f);
        }
    }

    private double Load(string way, string model)
    {
        string path = $"res://s5/{way}/{model}/{model}.glb";
        ulong before = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed);
        long t0 = Stopwatch.GetTimestamp();
        Node scene;
        double worker = 0;
        if (way == "raw")
        {
            // Reading and decoding on a worker thread; only the finished tree is used on the main thread.
            Node? made = null;
            var thread = new System.Threading.Thread(() =>
            {
                long t = Stopwatch.GetTimestamp();
                var doc = new GltfDocument();
                var state = new GltfState { HandleBinaryImage = 3 };
                Error e = doc.AppendFromBuffer(FileAccess.GetFileAsBytes(path), "", state, 8); // 8: generate tangents where they are missing
                made = e == Error.Ok ? doc.GenerateScene(state) : null;
                worker = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            });
            thread.Start();
            thread.Join();
            if (made == null)
            {
                Check($"{way} {model}", false, "did not load");
                return 0;
            }

            scene = made;
        }
        else
        {
            var packed = ResourceLoader.Load<PackedScene>(path, "", ResourceLoader.CacheMode.Ignore);
            if (packed == null)
            {
                Check($"{way} {model}", false, "did not load");
                return 0;
            }

            scene = packed.Instantiate();
        }

        double load = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        stage.AddChild(scene);
        double all = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        ulong after = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed);
        Compare(way, model, scene);
        Say($"   {way} {model}: {load:0} ms{(worker > 0 ? $" (worker {worker:0})" : "")}, in the tree after {all:0} ms, pictures {(after - before) / 1e6:0} MB of video memory, formats {Formats(scene)}");
        scene.QueueFree();
        stage.RemoveChild(scene);
        scene.Free();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return all;
    }

    private static IEnumerable<MeshInstance3D> Meshes(Node n)
    {
        if (n is MeshInstance3D m && m.Mesh != null)
        {
            yield return m;
        }

        foreach (Node c in n.GetChildren())
        {
            foreach (MeshInstance3D x in Meshes(c))
            {
                yield return x;
            }
        }
    }

    private static string Formats(Node scene)
    {
        var seen = new Dictionary<string, int>();
        var done = new HashSet<ulong>();
        foreach (MeshInstance3D m in Meshes(scene))
        {
            for (int s = 0; s < m.Mesh.GetSurfaceCount(); s++)
            {
                if (m.Mesh.SurfaceGetMaterial(s) is not BaseMaterial3D mat)
                {
                    continue;
                }

                foreach (BaseMaterial3D.TextureParam p in new[] { BaseMaterial3D.TextureParam.Albedo, BaseMaterial3D.TextureParam.Normal, BaseMaterial3D.TextureParam.Metallic })
                {
                    Texture2D t = mat.GetTexture(p);
                    if (t != null && done.Add(t.GetInstanceId()))
                    {
                        string key = $"{p}:{t.GetImage().GetFormat()}{(t.GetImage().HasMipmaps() ? "+mips" : "")}";
                        seen[key] = seen.GetValueOrDefault(key) + 1;
                    }
                }
            }
        }

        return string.Join(" ", seen.Select(k => $"{k.Key}x{k.Value}"));
    }

    private sealed record Source(int Vertices, int Triangles, int Surfaces, int Morphs, int Joints, Vector3 Min, Vector3 Max, Vector4 CMin, Vector4 CMax, int WithExtra);

    /// <summary>Totals over all primitives as written in the GLB, every mesh once.</summary>
    private static Source Read(string model)
    {
        byte[] b = FileAccess.GetFileAsBytes($"res://s5/raw/{model}/{model}.glb");
        int n = BitConverter.ToInt32(b, 12);
        using JsonDocument doc = JsonDocument.Parse(b.AsMemory(20, n));
        JsonElement r = doc.RootElement;
        JsonElement acc = r.GetProperty("accessors");
        JsonElement views = r.GetProperty("bufferViews");
        int bin = 20 + n + 8;
        int verts = 0, tris = 0, surfaces = 0, morphs = 0, extra = 0;
        Vector3 min = Vector3.Inf, max = -Vector3.Inf;
        Vector4 cmin = Vector4.Inf, cmax = -Vector4.Inf;
        foreach (JsonElement mesh in r.GetProperty("meshes").EnumerateArray())
        {
            foreach (JsonElement p in mesh.GetProperty("primitives").EnumerateArray())
            {
                JsonElement at = p.GetProperty("attributes");
                JsonElement pos = acc[at.GetProperty("POSITION").GetInt32()];
                int count = pos.GetProperty("count").GetInt32();
                verts += count;
                surfaces++;
                tris += acc[p.GetProperty("indices").GetInt32()].GetProperty("count").GetInt32() / 3;
                morphs += p.TryGetProperty("targets", out JsonElement t) ? t.GetArrayLength() : 0;
                JsonElement lo = pos.GetProperty("min");
                JsonElement hi = pos.GetProperty("max");
                min = min.Min(new Vector3(lo[0].GetSingle(), lo[1].GetSingle(), lo[2].GetSingle()));
                max = max.Max(new Vector3(hi[0].GetSingle(), hi[1].GetSingle(), hi[2].GetSingle()));
                foreach ((string name, int shift) in new[] { ("TEXCOORD_2", 0), ("TEXCOORD_3", 2) })
                {
                    if (!at.TryGetProperty(name, out JsonElement a))
                    {
                        continue;
                    }

                    extra += shift == 0 ? 1 : 0;
                    JsonElement ac = acc[a.GetInt32()];
                    JsonElement view = views[ac.GetProperty("bufferView").GetInt32()];
                    int off = bin + (view.TryGetProperty("byteOffset", out JsonElement o) ? o.GetInt32() : 0) + (ac.TryGetProperty("byteOffset", out o) ? o.GetInt32() : 0);
                    int stride = view.TryGetProperty("byteStride", out o) ? o.GetInt32() : 8;
                    for (int i = 0; i < count; i++)
                    {
                        for (int c = 0; c < 2; c++)
                        {
                            float v = BitConverter.ToSingle(b, off + i * stride + c * 4);
                            cmin[shift + c] = MathF.Min(cmin[shift + c], v);
                            cmax[shift + c] = MathF.Max(cmax[shift + c], v);
                        }
                    }
                }
            }
        }

        int joints = r.TryGetProperty("skins", out JsonElement skins) ? skins.EnumerateArray().Max(s => s.GetProperty("joints").GetArrayLength()) : 0;
        return new Source(verts, tris, surfaces, morphs, joints, min, max, cmin, cmax, extra);
    }

    private void Compare(string way, string model, Node scene)
    {
        Source want = Read(model);
        int verts = 0, tris = 0, surfaces = 0, morphs = 0, joints = 0, extra = 0, noTangent = 0;
        Vector3 min = Vector3.Inf, max = -Vector3.Inf;
        Vector4 cmin = Vector4.Inf, cmax = -Vector4.Inf;
        var done = new HashSet<ulong>();
        foreach (MeshInstance3D m in Meshes(scene))
        {
            joints = Math.Max(joints, m.Skin?.GetBindCount() ?? 0);
            if (!done.Add(m.Mesh.GetInstanceId()))
            {
                continue;
            }

            var mesh = (ArrayMesh)m.Mesh;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                Godot.Collections.Array a = mesh.SurfaceGetArrays(s);
                Vector3[] pos = a[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                verts += pos.Length;
                tris += a[(int)Mesh.ArrayType.Index].AsInt32Array().Length / 3;
                surfaces++;
                morphs += mesh.GetBlendShapeCount();
                noTangent += a[(int)Mesh.ArrayType.Tangent].VariantType == Variant.Type.Nil ? 1 : 0;
                foreach (Vector3 p in pos)
                {
                    min = min.Min(p);
                    max = max.Max(p);
                }

                float[] c0 = a[(int)Mesh.ArrayType.Custom0].AsFloat32Array();
                if (c0.Length > 0)
                {
                    extra++;
                    int k = c0.Length / pos.Length;
                    for (int i = 0; i < c0.Length; i++)
                    {
                        cmin[i % k] = MathF.Min(cmin[i % k], c0[i]);
                        cmax[i % k] = MathF.Max(cmax[i % k], c0[i]);
                    }
                }
            }
        }

        // Vertices may be split or merged, so ranges and triangles must agree exactly and the vertex count is reported.
        float tolerance = 2e-4f * (want.Max - want.Min).Length();
        bool ok = tris == want.Triangles && surfaces == want.Surfaces && morphs == want.Morphs && joints == want.Joints && extra == want.WithExtra
            && (min - want.Min).Length() < tolerance && (max - want.Max).Length() < tolerance
            && (extra == 0 || ((cmin - want.CMin).Length() < 1e-3f && (cmax - want.CMax).Length() < 1e-3f));
        Check($"{way} {model}", ok, $"vertices {verts}/{want.Vertices}, triangles {tris}/{want.Triangles}, surfaces {surfaces}/{want.Surfaces}, morphs {morphs}/{want.Morphs}, joints {joints}/{want.Joints}, CUSTOM0 {extra}/{want.WithExtra}{(extra > 0 ? $" {cmin}..{cmax} want {want.CMin}..{want.CMax}" : "")}, range off by {(min - want.Min).Length():0.#e0} {(max - want.Max).Length():0.#e0}, surfaces without tangents {noTangent}");
    }

    private void Ktx(string name)
    {
        string path = $"res://s5/ktx/{name}.ktx2";
        long t0 = Stopwatch.GetTimestamp();
        var img = new Image();
        Error e = img.LoadKtxFromBuffer(FileAccess.GetFileAsBytes(path));
        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        t0 = Stopwatch.GetTimestamp();
        Texture2D? tex = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path, "", ResourceLoader.CacheMode.Ignore) : null;
        double ms2 = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        Check($"ktx2 {name}", e == Error.Ok, $"Image.LoadKtxFromBuffer {e}: {img.GetWidth()}x{img.GetHeight()} {img.GetFormat()} mips {img.GetMipmapCount()}, {ms:0} ms; ResourceLoader {(tex == null ? "no" : $"{tex.GetWidth()}x{tex.GetHeight()} {ms2:0} ms")}");
    }
}
