using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of src/render/sky.ts: real stars (Hipparcos), the Milky Way and the planets as points, all at infinite distance.
/// Drawn by ourselves before the atmosphere, only where nothing stands in front, because Godot's own additive objects come after it.
/// </summary>
public sealed class StarSky : IRenderPart, IPostStage
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Star
    {
        public Vector4 Direction, Colour;   // Colour.W = magnitude
    }

    private const double SunMagnitude = -26.74, Invisible = 99;

    private readonly GameCore g;
    private readonly GpuPass _milkyWay = new("milkyway") { OnlySky = true };
    private readonly GpuPass _stars = new("stars", PassBlend.Add) { OnlySky = true, Points = true }, _planets = new("stars", PassBlend.Add) { OnlySky = true, Points = true };
    private readonly Star[] _planetData = new Star[Bodies.All.Count];
    private readonly double[] _strongest = [.. Bodies.All.Select(b => b.Albedo.Max())];
    private Rid _starBuffer, _planetBuffer, _map;
    private ImageTexture? _mapTexture;
    private int _starCount;

    /// <summary>Bodies that somebody else draws, such as the target of a cruise.</summary>
    public HashSet<string> Hidden { get; } = [];
    /// <summary>Off below ground and under ice.</summary>
    public bool Enabled { get; set; } = true;
    public bool Ready => _starCount > 0 && _mapTexture is not null;

    public StarSky(GameCore game)
    {
        g = game;
        Load();
    }

    private async void Load()
    {
        try
        {
            var map = Assets.Texture("sky/milkyway.webp", srgb: true);
            var stars = await Assets.Run(ReadStars);
            var bytes = MemoryMarshal.AsBytes<Star>(stars);
            if (Gpu.Present) _starBuffer = Gpu.Keep(Gpu.Rd.StorageBufferCreate((uint)bytes.Length, bytes, 0, 0));
            _starCount = stars.Length;
            _mapTexture = await map;
            if (Gpu.Present) _map = RenderingServer.TextureGetRdTexture(_mapTexture.GetRid(), srgb: true);
        }
        catch (Exception e)
        {
            g.Warn("stars", e);
        }
    }

    /// <summary>stars.bin: seven floats per star, direction, magnitude and colour.</summary>
    private static Star[] ReadStars()
    {
        var v = MemoryMarshal.Cast<byte, float>(Assets.Bytes("sky/stars.bin"));
        var stars = new Star[v.Length / 7];
        for (var i = 0; i < stars.Length; i++)
        {
            var s = v.Slice(i * 7, 7);
            stars[i] = new Star { Direction = new Vector4(s[0], s[1], s[2], 0), Colour = new Vector4(s[4], s[5], s[6], s[3]) };
        }
        return stars;
    }

    public void FrameDone(double real)
    {
        var w = g.World;
        var fovPx = g.Pipeline.Height / Math.Tan(g.View.Fov * Math.PI / 360);
        for (var i = 0; i < _planetData.Length; i++)
        {
            var b = Bodies.All[i];
            var r = w.BodyPos(b.Id) - w.Camera;
            var d = r.Length;
            if (b.Kind == "star" || b.R / d * fovPx > 1.2 || b.Id == w.Ref.Id || Hidden.Contains(b.Id))
            {
                _planetData[i].Colour.W = (float)Invisible;
                continue;
            }
            // Brightness from size, albedo and phase, as a magnitude relative to the sun
            var toSun = w.BodyPos("sun") - w.BodyPos(b.Id);
            var sunDistance = toSun.Length;
            var a = Math.Acos(MathX.Clamp(-toSun.Dot(r) / (sunDistance * d), -1, 1));
            var phase = (Math.Sin(a) + (Math.PI - a) * Math.Cos(a)) / Math.PI;
            double size = b.R / d, near = Bodies.AU / sunDistance;
            var flux = b.GeoAlbedo * size * size * Math.Max(phase, 1e-4) * near * near;
            var magnitude = SunMagnitude - 2.5 * Math.Log10(Math.Max(flux, 1e-30));
            var dir = (r / d).ToGodot();
            var c = b.Albedo.ToGodot() / (float)_strongest[i];
            _planetData[i] = new Star { Direction = new Vector4(dir.X, dir.Y, dir.Z, 0), Colour = new Vector4(c.X, c.Y, c.Z, (float)Math.Max(-5, magnitude)) };
        }
    }

    public void Render(PostFrame f)
    {
        if (!Ready) return;
        PostProfile.Mark("stars");
        // The tone near the ground must not brighten the sky, too
        var gain = Math.Pow(Math.Max(1, g.Pipeline.SceneGain), g.World.Ref.Id == "enceladus" ? -1.4 : -1);
        var bytes = MemoryMarshal.AsBytes<Star>(_planetData);
        if (_planetBuffer.IsValid) Gpu.Rd.BufferUpdate(_planetBuffer, 0, (uint)bytes.Length, bytes);
        else _planetBuffer = Gpu.Keep(Gpu.Rd.StorageBufferCreate((uint)bytes.Length, bytes, 0, 0));

        var turn = g.World.InertialToRef;
        var target = f.TargetWithDepth;
        Span<float> constants = stackalloc float[8];
        var list = Gpu.Rd.DrawListBegin(target);
        Turn(constants, turn.Inverse());
        constants[4] = (float)(0.012 * g.Pipeline.RefLum * gain);
        _milkyWay.Uniforms(0, f.Uniforms).Texture(1, Gpu.Repeat, _map).Draw(list, target, constants);
        Turn(constants, turn);
        constants[4] = (float)(0.42 * g.Pipeline.RefLum * gain);
        constants[5] = (float)(f.Size.Y / 900.0);
        _stars.Uniforms(0, f.Uniforms).Storage(1, _starBuffer).Draw(list, target, constants, _starCount);
        Turn(constants, DQuat.Identity);
        _planets.Uniforms(0, f.Uniforms).Storage(1, _planetBuffer).Draw(list, target, constants, _planetData.Length);
        Gpu.Rd.DrawListEnd();
    }

    private static void Turn(Span<float> to, in DQuat q) => (to[0], to[1], to[2], to[3]) = ((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
}
