using System.Diagnostics;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;
using Surface = Echolot.Game.Render.Surface;

namespace Echolot.Game.Checks;

/// <summary>A game with the whole picture and a camera over the ground, moved by hand.</summary>
public abstract class GroundCheck : Check
{
    protected GameCore g = null!;
    protected RenderHost Host = null!;
    protected Surface Surface = null!;
    protected Rocks Rocks = null!;
    private readonly List<string> _warnings = [];

    protected void Build(string quality = "mittel")
    {
        g = new GameCore(new MemoryStorage(), 1) { Paused = true, Warn = (text, error) => _warnings.Add($"{text}: {error}") };
        g.Settings.Quality = quality;
        g.Settings.DynamicRes = false;
        Host = Main.BuildPicture(Root, g);
        Surface = Host.Part<Surface>();
        Rocks = Host.Part<Rocks>();
        g.SetMode("cinematic");
    }

    /// <summary>Camera above a place in daylight.</summary>
    protected void Look(string body, double lat, double lon, double height, double heading = 0, double pitch = -10)
    {
        g.SetRef(body);
        var up = MathX.LatLonToDir(lat, lon);
        // Turns the body until the sun stands about 25° high.
        for (var i = 0; i < 2000 && Math.Abs(g.World.SunDir.Dot(up) - 0.42) > 0.02; i++)
        {
            g.World.Jd += 0.02;
            g.World.Update(0);
        }
        var (east, north) = MathX.EastNorth(up);
        double h = heading * MathX.Deg, p = pitch * MathX.Deg;
        g.View.Quat = MathX.LookQuat((north * Math.Cos(h) + east * Math.Sin(h)) * Math.Cos(p) + up * Math.Sin(p), up);
        var ground = g.Ground?.HeightAt(up) ?? 0;
        g.View.Pos = up * (g.World.Ref.R + ground + height);
        g.World.Camera = g.View.Pos;
    }

    protected async Task Frame()
    {
        g.Step(1 / 60.0);
        await NextFrame();
    }

    protected async Task<bool> UntilReady(string what, double seconds = 40)
    {
        var clock = Stopwatch.StartNew();
        for (var calm = 0; calm < 5;)
        {
            if (clock.Elapsed.TotalSeconds > seconds)
            {
                Fail($"{what}: not ready after {seconds} s ({Surface.Terrain?.Pending} tiles, {Rocks.Pending} cells pending)");
                return false;
            }
            await Frame();
            calm = Host.AllReady ? calm + 1 : 0;
        }
        foreach (var w in _warnings) Fail(w);
        _warnings.Clear();
        return true;
    }
}

/// <summary>What the workers computed is what the shaders read: tiles, normals and far shadows, layer by layer.</summary>
public sealed class GroundOnGpu : GroundCheck
{
    protected override async Task Run()
    {
        Build();
        Look("moon", -5.75, 179.3, 2);
        await UntilReady("moon");
        Look("moon", -5.75, 179.3, 2);
        if (!await UntilReady("moon")) return;
        var terrain = Surface.Terrain!;
        var builder = new TileBuilder(new HeightField(HeightInit.Load("moon", Assets.Bytes)));
        var expected = new Core.World.TileData();
        var compared = 0;
        var up = g.World.Camera.Normalized();
        var (east, north) = MathX.EastNorth(up);
        foreach (var distance in (double[])[0, 30, 300, 3000, 30000, 200000])
        {
            if (terrain.Tree.ShownAt((up + east * (distance / terrain.Tree.R) + north * (distance / 2 / terrain.Tree.R)).Normalized()) is not { } tile) continue;
            builder.Build(tile.Job, expected);
            var (pos, nrm) = terrain.Textures.Read(tile.Layer);
            Expect(pos.AsSpan().SequenceEqual(expected.Pos), $"positions of level {tile.Level} differ");
            Expect(nrm.AsSpan().SequenceEqual(expected.Nrm), $"normals of level {tile.Level} differ");
            compared++;
        }
        Expect(compared >= 5, $"only {compared} tiles compared");
        for (var k = 0; k < FarShadows.Maps; k++)
        {
            var map = terrain.Textures.ReadShade(k);
            Expect(map.Length == FarShadows.Size * FarShadows.Size * 2 && map.All(float.IsFinite) && map.Distinct().Count() > 1000, $"far shadow map {k} is empty or broken");
        }
        GD.Print($"info {compared} tiles and {FarShadows.Maps} far shadow maps read back; {terrain.Tree.Layers} layers of at most {GroundTextures.LayersFor(int.MaxValue)}");
    }
}

/// <summary>All landable bodies load without errors; leaving one frees its memory and stops its threads.</summary>
public sealed class GroundBodyChange : GroundCheck
{
    private static double Megabytes(RenderingServer.RenderingInfo info) => RenderingServer.GetRenderingInfo(info) / 1048576.0;

    private async Task<double> Leave()
    {
        var old = Surface.Terrain?.Tree;
        g.SetRef("earth");
        g.View.Pos = new DVec3(0, 0, 3e7);
        for (var i = 0; i < 6; i++) await Frame();
        Expect(Surface.Terrain is null && g.Terrain is null && g.SurfaceId is null && !g.SurfaceReady, "terrain still there");
        Expect(old is null || old.WorkersAlive == 0, "threads still running");
        // Textures of the engine's own resources go with their last reference.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        for (var i = 0; i < 6; i++) await Frame();
        return Megabytes(RenderingServer.RenderingInfo.VideoMemUsed);
    }

    protected override async Task Run()
    {
        Build();
        // Maps of distant bodies are kept once they have been seen: the first round loads them all, the second must add nothing.
        double most = 0, last = 0;
        async Task<bool> Visit(string body)
        {
            Look(body, 10, 20, 500, pitch: -40);
            if (!await UntilReady(body)) return false;
            most = Math.Max(most, Megabytes(RenderingServer.RenderingInfo.VideoMemUsed));
            last = await Leave();
            return true;
        }
        foreach (var body in Bodies.All.Where(b => b.Landable)) if (!await Visit(body.Id)) return;
        var first = last;
        foreach (var body in (string[])["moon", "mars", "europa", "titan"]) if (!await Visit(body)) return;
        GD.Print($"info video memory: {first:F0} MB after the first round, {last:F0} MB after the second, at most {most:F0} MB with ground");
        Expect(last < first + 8, $"{last - first:F0} MB were not freed");
    }
}

/// <summary>Nothing is allocated per frame while the camera moves over loaded ground.</summary>
public sealed class GroundAllocations : GroundCheck
{
    protected override async Task Run()
    {
        Build();
        Look("moon", -5.75, 179.3, 2);
        await UntilReady("moon");
        Look("moon", -5.75, 179.3, 2);
        if (!await UntilReady("moon")) return;
        var forward = g.View.Quat;
        long allocated = 0;
        const int frames = 200;
        for (var i = -100; i < frames; i++)
        {
            g.View.Quat = DQuat.FromAxisAngle(g.View.Pos.Normalized(), Math.Sin(i * 0.05) * 0.6) * forward;
            var before = GC.GetAllocatedBytesForCurrentThread();
            g.Step(1 / 60.0);
            if (i >= 0) allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            await NextFrame();
        }
        GD.Print($"info {allocated / (double)frames:F0} bytes per frame");
        Expect(allocated / frames < 100, $"{allocated / frames} bytes per frame");
    }
}

/// <summary>
/// What ground and rocks cost in the three Moon views at the two lower quality levels: triangles and draw calls of the
/// picture and of every shadow split, processor and GPU time with and without them. Only prints. Start Godot with
/// --gpu-profile, otherwise the engine does not mark its own passes.
/// </summary>
public sealed class GroundCost : GroundCheck
{
    protected override async Task Run()
    {
        Build();
        var window = Root.GetWindow();
        window.Borderless = true;
        window.Size = new Vector2I(1280, 720);
        (string Name, double Lat, double Lon, double Height, double Heading, double Pitch)[] views =
            [("50 km", -7.2, 179.18, 5e4, 0, -42), ("1.2 km down", -5.75, 179.35, 1200, 0, -89.9), ("2 m", -5.70, 179.30, 2, 20, -7)];
        foreach (var quality in (string[])["niedrig", "mittel"])
        {
            g.Settings.Quality = quality;
            foreach (var v in views)
            {
                Look("moon", v.Lat, v.Lon, v.Height, v.Heading, v.Pitch);
                await UntilReady(v.Name);
                Look("moon", v.Lat, v.Lon, v.Height, v.Heading, v.Pitch);
                Rocks.Field?.Refresh();
                if (!await UntilReady(v.Name)) return;
                Print(quality, v.Name);
                var with = await Measure();
                Surface.Hidden = Rocks.Hidden = true;
                var without = await Measure();
                Surface.Hidden = Rocks.Hidden = false;
                GD.Print($"info   GPU {with.All:F2} ms (shadows {with.Shadows:F2}, scene {with.Scene:F2}), without ground {without.All:F2} ({without.Shadows:F2}, {without.Scene:F2}); ground and rocks on the processor {with.Cpu:F2} ms");
            }
        }
    }

    private void Print(string quality, string view)
    {
        var splits = Host.Part<SunShadows>().Splits;
        var info = new int[ShadowSplits.Max + 1, 2, 2];
        void Count(DrawRows rows, int kind, Func<int, int> triangles, bool casters)
        {
            for (var group = 0; group < rows.Count.Length; group++)
            {
                if (rows.Count[group] == 0) continue;
                for (var k = 0; k <= splits.Count; k++)
                {
                    if (casters ? k == 0 || !splits.ReachesSlice(k - 1, rows.Box[group].ToBox()) : k > 0) continue;
                    info[k, kind, 0] += rows.Count[group] * triangles(group);
                    info[k, kind, 1]++;
                }
            }
        }
        var tree = Surface.Terrain!.Tree;
        Count(tree.Rows, 0, i => TileTree.Triangles(i % 4), false);
        Count(tree.CasterRows, 0, i => TileTree.Triangles(i / TileTree.CasterGroups), true);
        if (Rocks.Field is { } field && Rocks.Visible)
        {
            Count(field.Rows, 1, i => Rocks.Triangles[i % 3], false);
            Count(field.CasterRows, 1, i => Rocks.Triangles[i % 3], true);
        }
        var viewport = Root.GetViewport().GetViewportRid();
        int Info(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo what) => RenderingServer.ViewportGetRenderInfo(viewport, type, what);
        GD.Print($"info {quality}, {view}: {tree.Drawn} tiles, {(Rocks.Visible ? Rocks.Count : 0)} rocks; engine counts picture {Info(RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} triangles in "
            + $"{Info(RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} calls, shadows {Info(RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} in "
            + $"{Info(RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)}");
        for (var k = 0; k <= splits.Count; k++)
        {
            GD.Print($"info   {(k == 0 ? "picture" : "split " + k)}: ground {info[k, 0, 0]} triangles in {info[k, 0, 1]} calls, rocks {info[k, 1, 0]} in {info[k, 1, 1]}");
        }
    }

    private readonly record struct Cost(double All, double Shadows, double Scene, double Cpu);

    /// <summary>
    /// Medians over 80 frames after 40. In between the card gets work that does not count, otherwise it lowers its clock.
    /// </summary>
    private async Task<Cost> Measure()
    {
        PostProfile.Clear();
        PostProfile.On = true;
        var cpu = new List<double>();
        for (var i = 0; i < 120; i++)
        {
            if (i == 40) PostProfile.Clear();
            _burn.Run();
            await Frame();
            if (i >= 40) cpu.Add(Surface.Milliseconds + Rocks.Milliseconds);
        }
        PostProfile.On = false;
        cpu.Sort();
        static bool Counts(string name) => name != Burn.Mark;
        static bool Shadow(string name) => Counts(name) && name.Contains("Shadow", StringComparison.OrdinalIgnoreCase);
        static bool Scene(string name) => name.Contains("Opaque") || name.Contains("Pre-Pass") || name.Contains("Prepass");
        if (_first) GD.Print("info marks:\n" + PostProfile.Table());
        _first = false;
        return new Cost(PostProfile.Total(Counts), PostProfile.Total(Shadow), PostProfile.Total(Scene), cpu[cpu.Count / 2]);
    }

    private readonly Burn _burn = new();
    private bool _first = true;

    /// <summary>Useless arithmetic between two time marks.</summary>
    private sealed class Burn
    {
        public const string Mark = "burn";
        private const string Code = """
            #version 450
            layout(local_size_x = 64) in;
            layout(set = 0, binding = 0, std430) buffer B { float x[]; };
            void main() { float a = float(gl_GlobalInvocationID.x); for (int i = 0; i < 3000; i++) a = fract(sin(a) * 43758.5453 + float(i)); if (a > 2.) x[0] = a; }
            """;
        private readonly Rid _pipeline, _set;

        public Burn()
        {
            var shader = Gpu.Rd.ShaderCreateFromSpirV(Gpu.Rd.ShaderCompileSpirVFromSource(new RDShaderSource { SourceCompute = Code }));
            _pipeline = Gpu.Rd.ComputePipelineCreate(shader);
            var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.StorageBuffer, Binding = 0 };
            uniform.AddId(Gpu.Rd.StorageBufferCreate(16));
            _set = Gpu.Rd.UniformSetCreate([uniform], shader, 0);
        }

        public void Run()
        {
            Gpu.Rd.CaptureTimestamp(Mark);
            var list = Gpu.Rd.ComputeListBegin();
            Gpu.Rd.ComputeListBindComputePipeline(list, _pipeline);
            Gpu.Rd.ComputeListBindUniformSet(list, _set, 0);
            Gpu.Rd.ComputeListDispatch(list, 60000, 1, 1);
            Gpu.Rd.ComputeListEnd();
            Gpu.Rd.CaptureTimestamp("e: after burn");
        }
    }
}
