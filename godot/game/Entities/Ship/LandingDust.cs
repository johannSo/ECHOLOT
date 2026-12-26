using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>How the ground of a world answers to the blast of the engines.</summary>
/// <param name="Dust">Amount of dust.</param>
/// <param name="Give">How much it gives way under the plates.</param>
/// <param name="Scour">Colour factor where the blast has swept.</param>
/// <param name="Grit">Share of grains.</param>
public sealed record GroundResponse(double Dust, double Give, Vector3 Scour, double Grit)
{
    private static readonly GroundResponse Ice = new(0.6, 0.5, new(1.1f, 1.1f, 1.1f), 0.8);
    private static readonly Dictionary<string, GroundResponse> ByStyle = new()
    {
        ["moon"] = new(1, 1, new(1.24f, 1.23f, 1.21f), 0.35), ["mercury"] = new(1, 1, new(1.22f, 1.2f, 1.18f), 0.35),
        ["mars"] = new(1, 0.8, new(0.74f, 0.7f, 0.68f), 0.3), ["io"] = new(0.7, 0.8, new(0.82f, 0.86f, 0.9f), 0.4),
        ["europa"] = new(0.42, 0.25, new(1.05f, 1.08f, 1.12f), 1), ["ganymede"] = new(0.6, 0.5, new(1.1f, 1.11f, 1.13f), 0.8),
        ["callisto"] = new(0.9, 0.9, new(1.25f, 1.25f, 1.27f), 0.4), ["titan"] = new(0.6, 0.8, new(0.72f, 0.7f, 0.68f), 0.5),
        ["enceladus"] = new(1, 1, new(0.96f, 1, 1.05f), 1), ["miranda"] = new(0.9, 0.9, new(1.16f, 1.16f, 1.17f), 0.6),
        ["triton"] = new(0.8, 0.8, new(0.9f, 0.93f, 0.98f), 0.9), ["ice"] = Ice,
    };

    public static GroundResponse Of(BodyDef body) => ByStyle.GetValueOrDefault(body.Style ?? "ice", Ice);
}

/// <summary>
/// Dust and grit that the lift engines blow over the ground, and the mark that stays. Port of dust() in
/// src/entities/shipView.ts and of the dust in src/entities/ship/fx.ts. The dust, with a rolling cloud where there is air, is
/// a layer of <see cref="ShipAir"/>; the grit is a mesh of lines.
/// </summary>
public sealed class LandingDust
{
    private const int MapSize = 32, HistorySize = 64;
    private const double MapHalf = 64, HistoryStep = 0.05, HistorySpan = HistorySize * HistoryStep;

    private readonly GameCore g;
    private readonly ShipSystems _systems;
    private readonly GroundMark _mark;

    // Strength of the source over time: dust at distance r left at the time t − r / speed, so every change wanders outwards.
    private readonly byte[] _history = new byte[HistorySize];
    private int _head;
    private double _sinceStep;
    private bool _historyChanged = true;

    // Heights of the ground around the impact, filled over several frames
    private readonly float[] _next = new float[MapSize * MapSize];
    private int _nextAt = -1;
    private bool _mapReady, _mapChanged;
    private DVec3 _anchor, _nextAnchor, _east, _up = DVec3.UnitY, _south, _nextEast, _nextUp, _nextSouth;
    private string _body = "";
    private DVec3 _hit;

    private readonly Rid _mapTexture, _historyTexture, _streakTexture, _noise, _repeat;
    private readonly ShaderMaterial _grit = new() { Shader = ModelMaterials.Shader("ship_grains") };
    private readonly Vector4[] _rows = new Vector4[20];
    private Rid _buffer;
    private readonly GpuPass _sheets = new("dust", PassBlend.Over, "sheets"), _billow = new("dust", PassBlend.Over, "cloud");

    public MeshInstance3D Grit { get; }
    /// <summary>The dust has to be drawn.</summary>
    public bool Visible { get; private set; }
    /// <summary>The cloud where there is air.</summary>
    public DustCloud Cloud { get; } = new();

    /// <param name="game">Ship, light and ground.</param>
    /// <param name="systems">Thrust of the lift engines.</param>
    /// <param name="mark">The mark that stays on the ground.</param>
    /// <param name="noise"><see cref="TileNoise"/> on the graphics card.</param>
    /// <param name="repeat">Sampler that repeats in all directions.</param>
    public LandingDust(GameCore game, ShipSystems systems, GroundMark mark, Rid noise, Rid repeat)
    {
        g = game;
        _systems = systems;
        _mark = mark;
        (_noise, _repeat) = (noise, repeat);
        const RenderingDevice.TextureUsageBits usage = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit;
        _mapTexture = Gpu.Texture(MapSize, MapSize, RenderingDevice.DataFormat.R32Sfloat, usage);
        _historyTexture = Gpu.Texture(HistorySize, 1, RenderingDevice.DataFormat.R8Unorm, usage);
        _streakTexture = Streaks();
        _grit.SetShaderParameter("uHistory", Gpu.ForMaterials(_historyTexture));
        _grit.SetShaderParameter("uGround", Gpu.ForMaterials(_mapTexture));
        _grit.RenderPriority = 5;
        Grit = new MeshInstance3D
        {
            Name = "grit", Mesh = Lines(g.Settings.Quality == "niedrig" ? 500 : 1100), MaterialOverride = _grit, Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(-1000, -1000, -1000, 2000, 2000, 2000),
        };
    }

    // ---------- Fixed data, with the random numbers of the browser version ----------

    /// <summary>Grooves in the sheets: soft along the stream, fine across. r fine, g broad.</summary>
    private static Rid Streaks()
    {
        const int w = 256, h = 64;
        long seed = 4711;
        double Next() => (seed = seed * 48271 % 2147483647) / 2147483647.0;
        Func<int, int, double> Lattice(int nu, int nv)
        {
            var a = new float[nu * nv];
            for (var i = 0; i < a.Length; i++) a[i] = (float)Next();
            return (x, y) =>
            {
                double X = (double)x / w * nu, Y = (double)y / h * nv;
                int i = (int)X, j = (int)Y;
                double u = Smooth(X - i), v = Smooth(Y - j);
                double At(int p, int q) => a[q % nv * nu + p % nu];
                return (At(i, j) * (1 - u) + At(i + 1, j) * u) * (1 - v) + (At(i, j + 1) * (1 - u) + At(i + 1, j + 1) * u) * v;
            };
        }
        static double Smooth(double t) => t * t * (3 - 2 * t);
        Func<int, int, double>[] fine = [Lattice(128, 4), Lattice(64, 6), Lattice(32, 5), Lattice(256, 8)], broad = [Lattice(16, 5), Lattice(9, 4), Lattice(40, 9)];
        var data = new byte[w * h * 4];
        for (int y = 0, o = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++, o += 4)
            {
                data[o] = (byte)(255 * (0.34 * fine[0](x, y) + 0.27 * fine[1](x, y) + 0.2 * fine[2](x, y) + 0.19 * fine[3](x, y)));
                data[o + 1] = (byte)(255 * (0.5 * broad[0](x, y) + 0.3 * broad[1](x, y) + 0.2 * broad[2](x, y)));
                data[o + 3] = 255;
            }
        }
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        image.GenerateMipmaps();
        return Gpu.Make(rd => rd.TextureCreate(new RDTextureFormat
        {
            Width = w, Height = h, Mipmaps = (uint)image.GetMipmapCount() + 1, Format = RenderingDevice.DataFormat.R8G8B8A8Unorm,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit,
        }, new RDTextureView(), [image.GetData()]));
    }

    private static ArrayMesh Lines(int count)
    {
        long seed = 77;
        double Next() => (seed = seed * 48271 % 2147483647) / 2147483647.0;
        var phase = new Vector3[count * 2];
        var first = new Vector2[count * 2];
        var second = new Vector2[count * 2];
        for (var i = 0; i < count; i++)
        {
            var p = new Vector3((float)Next(), 0, 0);
            float a = (float)(Next() * 10), b = (float)(Next() * 10), c = (float)(Next() * 10);
            for (var end = 0; end < 2; end++) (phase[i * 2 + end], first[i * 2 + end], second[i * 2 + end]) = (p, new Vector2(a, b), new Vector2(c, end));
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = phase;
        arrays[(int)Mesh.ArrayType.TexUV] = first;
        arrays[(int)Mesh.ArrayType.TexUV2] = second;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
        return mesh;
    }

    // ---------- Simulation ----------

    /// <summary>Dust is still on its way.</summary>
    private bool Lingering => _history.AsSpan().IndexOfAnyExcept((byte)0) >= 0;

    private void Source(double strength, double dt)
    {
        _sinceStep += dt;
        var value = (byte)MathX.Round(Math.Min(1, strength) * 255);
        while (_sinceStep >= HistoryStep)
        {
            _sinceStep -= HistoryStep;
            _head = (_head + 1) % HistorySize;
            Set(_head, value);
        }
        Set((_head + 1) % HistorySize, 0);

        void Set(int i, byte v)
        {
            if (_history[i] == v) return;
            _history[i] = v;
            _historyChanged = true;
        }
    }

    /// <summary>Call in Late.</summary>
    /// <param name="dt">Seconds.</param>
    /// <param name="ship">True position at which the ship is drawn.</param>
    /// <param name="shown">False in the water below the ice.</param>
    public void Late(double dt, in DVec3 ship, bool shown)
    {
        Visible = false;
        Grit.Visible = false;
        if (!shown) return;
        var s = g.Ship;
        var body = g.World.Ref;
        var response = GroundResponse.Of(body);
        if (_body != body.Id)
        {
            _body = body.Id;
            _mapReady = false;
            _nextAt = -1;
            Cloud.Clear();
            Array.Clear(_history);
            _historyChanged = true;
        }
        if (g.Ground is null || !body.Landable || s.Alt > 3000)
        {
            _mapReady = false;
            _nextAt = -1;
            if (dt > 0) Source(0, dt);
            return;
        }

        // Where the axis of the lift engines meets the ground
        var h = Math.Max(0.6, s.RadarAlt + 1.7);
        _hit = ship.AddScaled(DVec3.UnitY.Rotate(s.Quat), -h);
        var lift = _systems.Lift;
        var near = s.RadarAlt < 45 && lift > 0.02;
        if (near && s.RadarAlt < 3.5 && !_mark.Live)
        {
            StartMark(false);
        }
        else if (near && s.RadarAlt < 5)
        {
            if (_mark.Live && _mark.Origin.DistanceToSq(_hit) > 25) StartMark(false);
            _mark.ScourTo(response.Dust * MathX.Smoothstep(5, 1.2, s.RadarAlt));
        }
        var strength = DustCloud.Source(lift, s.RadarAlt);
        if (dt > 0) Source(strength * 1.15, dt);

        if ((near || Cloud.Live) && (!_mapReady || _anchor.DistanceToSq(_hit) > 900) && _nextAt < 0)
        {
            _nextAt = 0;
            _nextAnchor = _hit;
        }
        if (_nextAt >= 0) Fill(_nextAt == 0 && !_mapReady ? 256 : 96);
        Cloud.Update(strength, s.Pressure, dt);
        if (!_mapReady || !(Lingering || Cloud.Live)) return;
        Visible = true;
        Grit.Visible = Lingering && response.Grit > 0;
        Write(response, ship, lift);
    }

    private void Fill(int n)
    {
        var terrain = g.Terrain!;
        var R = g.World.Ref.R;
        if (_nextAt == 0)
        {
            _nextUp = _nextAnchor.Normalized();
            var (east, north) = MathX.EastNorth(_nextUp);
            (_nextEast, _nextSouth) = (east, -north);
            _nextAnchor = _nextUp * (R + terrain.HeightAt(_nextUp));
        }
        const double step = 2 * MapHalf / MapSize;
        for (; n > 0 && _nextAt < _next.Length; n--, _nextAt++)
        {
            var p = _nextAnchor.AddScaled(_nextEast, (_nextAt % MapSize + 0.5) * step - MapHalf).AddScaled(_nextSouth, (_nextAt / MapSize + 0.5) * step - MapHalf);
            _next[_nextAt] = (float)(R + terrain.HeightAt(p.Normalized()) - p.Length);
        }
        if (_nextAt < _next.Length) return;
        _nextAt = -1;
        _mapReady = _mapChanged = true;
        (_anchor, _east, _up, _south) = (_nextAnchor, _nextEast, _nextUp, _nextSouth);
    }

    /// <summary>A mark for the place below the engines, or for the ship that has just come to rest.</summary>
    public void StartMark(bool landed)
    {
        var s = g.Ship;
        var response = GroundResponse.Of(g.World.Ref);
        var center = landed ? s.Pos : _hit;
        var forward = new DVec3(0, 0, -1).Rotate(s.Quat);
        if (!landed || !_mark.Live || _mark.Origin.DistanceToSq(center) > 25 + 16)
        {
            _mark.Start(center, forward, response.Scour, landed ? response.Dust : 0, response.Give);
        }
        else
        {
            _mark.ScourTo(response.Dust);
            _mark.Turn(forward);
        }
        for (var i = 0; i < 4; i++)
        {
            if (landed) _mark.Foot(i, s.Feet[i].Rotate(s.Quat) + s.Pos, i < 2 ? 0.44 : 0.48);
            else _mark.NoFoot(i);
        }
    }

    // ---------- Picture ----------

    private void Write(GroundResponse response, in DVec3 ship, double lift)
    {
        var s = g.Ship;
        var l = g.Light;
        var body = g.World.Ref;
        var j = _hit - _anchor;
        double jx = j.Dot(_east), jz = j.Dot(_south);
        var origin = _anchor.AddScaled(_east, jx).AddScaled(_south, jz) - g.World.Camera;
        // One step behind, so that nothing is ever read beyond the head
        var head = (_head - 0.5) / HistorySize + _sinceStep / HistorySpan;
        var air = s.Pressure > DustCloud.Air;
        var tint = Looks.Get(body.Style).Tint;
        var colour = new DVec3(tint[0], tint[1], tint[2]) * (tint[0] < 0.2 ? 2.1 : tint[0] < 0.4 ? 1.7 : 1.25);
        var place = ship - g.World.Camera;
        var (x, y, z) = s.Quat.ToBasis();
        double speed = air ? 40 : 120, reach = air ? 46 : 60;
        Row(0, origin, head);
        Row(1, _east, jx);
        Row(2, _up, response.Dust * (air ? 1.5 : 2.1));
        Row(3, _south, jz);
        Row(4, place, Cloud.Top(s.Pressure));
        Row(5, x, reach);
        Row(6, y, speed);
        Row(7, z, g.Pipeline.RefLum * lift * 5 * MathX.Smoothstep(30, 4, s.RadarAlt));
        Row(8, colour, g.Settings.Quality switch { "hoch" => 9, "niedrig" => 5, _ => 7 });
        Row(9, l.Sun, 0);
        Row(10, l.AmbientSky, 0);
        Row(11, l.AmbientGround, 0);
        Row(18, l.SunDir, g.Settings.Quality switch { "hoch" => 16, "niedrig" => 8, _ => 12 });
        Row(19, new DVec3(Cloud.Density(s.Pressure), Cloud.Radius, Cloud.Height), Cloud.Age);
        for (var i = 0; i < 2; i++)
        {
            var lamp = g.Lamps[i];
            Row(12 + i, lamp.Position, Math.Cos(lamp.Angle * (1 - lamp.Penumbra)));
            Row(14 + i, (lamp.Target - lamp.Position).Normalized(), Math.Cos(lamp.Angle));
            Row(16 + i, lamp.Color * lamp.Intensity, 0);
        }
        if (!Grit.Visible) return;
        _grit.SetShaderParameter(Names.Origin, origin.ToGodot());
        _grit.SetShaderParameter(Names.East, _east.ToGodot());
        _grit.SetShaderParameter(Names.Normal, _up.ToGodot());
        _grit.SetShaderParameter(Names.South, _south.ToGodot());
        _grit.SetShaderParameter(Names.Impact, new Vector2((float)jx, (float)jz));
        _grit.SetShaderParameter(Names.Flight, new Vector4((float)g.Time, (float)(body.Mu / (body.R * body.R)), s.Pressure > DustCloud.Dense ? 5 : air ? 1.1f : 0, air ? 11 : 20));
        _grit.SetShaderParameter(Names.Head, (float)head);
        _grit.SetShaderParameter(Names.Share, (float)response.Grit);
        _grit.SetShaderParameter(Names.Colour, colour.ToGodot());
        _grit.SetShaderParameter(Names.ShipPos, place.ToGodot());
        _grit.SetShaderParameter(Names.ShipX, x.ToGodot());
        _grit.SetShaderParameter(Names.ShipY, y.ToGodot());
        _grit.SetShaderParameter(Names.ShipZ, z.ToGodot());

        void Row(int i, in DVec3 v, double w) => _rows[i] = new Vector4((float)v.X, (float)v.Y, (float)v.Z, (float)w);
    }

    private static class Names
    {
        public static readonly StringName Origin = "uOrigin", East = "uEast", Normal = "uNormal", South = "uSouth", Impact = "uImpact", Flight = "uFlight", Head = "uHead",
            Share = "uShare", Colour = "uColour", ShipPos = "uShipPos", ShipX = "uShipX", ShipY = "uShipY", ShipZ = "uShipZ";
    }

    /// <summary>Hands the changed numbers to the graphics card; before the layers are drawn.</summary>
    public void Upload()
    {
        var rd = Gpu.Rd;
        if (_mapChanged) rd.TextureUpdate(_mapTexture, 0, MemoryMarshal.AsBytes<float>(_next));
        if (_historyChanged) rd.TextureUpdate(_historyTexture, 0, _history);
        _mapChanged = _historyChanged = false;
        var bytes = MemoryMarshal.AsBytes<Vector4>(_rows);
        if (_buffer.IsValid) rd.BufferUpdate(_buffer, 0, (uint)bytes.Length, bytes);
        else _buffer = Gpu.Keep(rd.UniformBufferCreate((uint)bytes.Length, bytes));
    }

    /// <summary>Worlds with air get the version with the cloud.</summary>
    public void Draw(PostFrame f, long list, Rid target) => Draw(f, list, target, g.World.Ref.Atmo is { P0: > DustCloud.Air });

    /// <summary>Both versions once, so that neither is compiled during a landing.</summary>
    public void Compile(PostFrame f, long list, Rid target)
    {
        Draw(f, list, target, false);
        Draw(f, list, target, true);
    }

    private void Draw(PostFrame f, long list, Rid target, bool cloud)
    {
        var pass = (cloud ? _billow : _sheets).Uniforms(0, f.Uniforms).Texture(1, Gpu.Nearest, f.Depth).Texture(2, Gpu.Linear, _mapTexture).Texture(3, _repeat, _historyTexture)
            .Texture(4, _repeat, _streakTexture).Uniforms(5, _buffer);
        if (cloud) pass.Texture(6, _repeat, _noise);
        pass.Draw(list, target);
    }
}
