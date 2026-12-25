using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of the class GasView in src/render/gas.ts: Jupiter, Saturn, Uranus, Neptune and Venus from outside, with their rings.
/// Close up the clouds as a volume take over (system "clouds"), which show the same structure at the same place.
/// </summary>
public sealed class GasView : IBodyView, IGasView
{
    private static readonly StringName MapName = "uMap", Air = "uAir", Night = "uNight", Drift = "uT", Moons = "uMoons";

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly BodyDef _body;
    private readonly Globe _globe;
    private readonly IReadOnlyList<BodyDef> _moons;
    private readonly DVec3[] _moonsAt = new DVec3[GasField.MaxMoons];
    private readonly Load _maps = new(4), _fineMap = new(6), _ultraviolet = new(double.PositiveInfinity), _ringProfile = new(5);
    private ImageTexture? _coarse, _fine;
    private RingsView? _rings;

    /// <summary>A picture that is wanted once; after a failure it is asked for again some seconds later.</summary>
    private sealed class Load(double pause)
    {
        private bool _running, _done;
        private double _again;

        /// <summary>Nothing is on its way.</summary>
        public bool Quiet => !_running;

        /// <summary>True once, if it is time to load.</summary>
        public bool Begin()
        {
            if (_running || _done || Time.GetTicksMsec() / 1000.0 < _again) return false;
            return _running = true;
        }

        public void End(bool success)
        {
            (_running, _done) = (false, success);
            if (!success) _again = Time.GetTicksMsec() / 1000.0 + pause;
        }

        public void Forget() => _done = false;
    }

    public Node3D Node { get; }
    public GasLook Look { get; }
    public bool Ready { get; private set; }
    public bool Complete => _maps.Quiet && _fineMap.Quiet && _ultraviolet.Quiet && _ringProfile.Quiet;
    /// <summary>Colours of the world, the sharpest that is loaded: north at v = 0. The clouds read it, too.</summary>
    public ImageTexture? Map => _fine ?? _coarse;

    public string Id => _body.Id;
    public double Height => _globe.H;
    public bool HideGlobe { get; set; }
    public double RingDepth(double r) => _rings?.Profile.TauAt(r) ?? 0;

    private static string Shader(string id) => id switch
    {
        "saturn" => "gas_rings",
        "venus" => "gas_uv",
        "neptune" => "gas_cirrus",
        _ => "gas",
    };

    public GasView(GameCore game, RenderHost host, GasLook look)
    {
        (g, _host, Look) = (game, host, look);
        _body = Bodies.Get(look.Id);
        _moons = GasField.MoonsOf(look.Id);
        _globe = new Globe(_body, _body.R + look.Deck, Shader(look.Id));
        Node = new Node3D { Name = look.Id, Visible = false };
        Node.AddChild(_globe.Node);
        var m = _globe.Material;
        m.SetShaderParameter("uTN", look.N.ToGodot());
        m.SetShaderParameter("uTA", look.A.ToGodot());
        m.SetShaderParameter("uAmp", look.Amp.ToGodot());
        m.SetShaderParameter("uShear", (float)look.Shear);
        m.SetShaderParameter("uJets", (float)look.Jets);
        m.SetShaderParameter("uMinK", (float)look.MinK);
        m.SetShaderParameter("uRelief", (float)look.Relief);
        m.SetShaderParameter("uSat", (float)look.Saturation);
        m.SetShaderParameter("uGain", look.Gain.ToGodot());
        m.SetShaderParameter("uLo", look.Lo.ToGodot());
        m.SetShaderParameter("uHi", look.Hi.ToGodot());
        m.SetShaderParameter("uRayT", _body.Atmo!.Rayleigh.ToGodot() * (float)_body.Atmo.HR);
    }

    public void Want(double px)
    {
        if (px > 1.2 && _maps.Begin()) LoadMaps();
        if (px > 260 && Ready && Look.FineMap is not null && _fineMap.Begin()) LoadFineMap(Look.FineMap);
        if (px > 20 && Id == "venus" && _ultraviolet.Begin()) LoadUltraviolet();
        if (px < 40 && _fine is not null)
        {
            _globe.Material.SetShaderParameter(MapName, _coarse!);
            _fine.Dispose();
            _fine = null;
            _fineMap.Forget();
        }
        if (px > 2 && Id != "venus" && _ringProfile.Begin()) LoadRings();
    }

    private async void LoadMaps()
    {
        try
        {
            GameTask<ImageTexture> map = Assets.Texture($"bodies/{Id}/{Look.Map}", srgb: true), turbulence = Tiles.Turbulence(), clouds = Tiles.Clouds();
            _coarse = await map;
            _globe.Material.SetShaderParameter(MapName, _coarse);
            _globe.Material.SetShaderParameter("uTurb", await turbulence);
            _globe.Material.SetShaderParameter("uCld", await clouds);
            Ready = true;
            _maps.End(true);
        }
        catch (Exception e)
        {
            Failed(_maps, "map", e);
        }
    }

    private async void LoadFineMap(string file)
    {
        try
        {
            _fine = await Assets.Texture($"bodies/{Id}/{file}");
            _globe.Material.SetShaderParameter(MapName, _fine);
            _fineMap.End(true);
        }
        catch (Exception e)
        {
            Failed(_fineMap, "sharp map", e);
        }
    }

    private async void LoadUltraviolet()
    {
        try
        {
            _globe.Material.SetShaderParameter("uUvp", await Assets.Texture($"bodies/{Id}/clouds_uv.webp"));
            _globe.Material.SetShaderParameter("uUvk", 0.42f);
            _ultraviolet.End(true);
        }
        catch (Exception e)
        {
            Failed(_ultraviolet, "ultraviolet pattern", e);
        }
    }

    private async void LoadRings()
    {
        try
        {
            var (profile, picture) = await Assets.Run(() =>
            {
                var made = Id == "saturn" ? Saturn() : RingProfile.Of(Id)!;
                return (made, RingsView.Picture(made));
            });
            var dust = Id switch { "saturn" => 0, "uranus" => 0.12, "neptune" => 0.75, _ => 0.9 };
            _rings = new RingsView(g, _host.Part<AirVeil>(), _body, profile, picture, dust, arcs: Id == "neptune");
            _rings.AddTo(Node);
            if (Id == "saturn")
            {
                _globe.Material.SetShaderParameter("uProf", picture);
                _globe.Material.SetShaderParameter("uR01", new Vector2((float)profile.R0, (float)profile.R1));
            }
            _ringProfile.End(true);
        }
        catch (Exception e)
        {
            Failed(_ringProfile, "rings", e);
        }
    }

    /// <summary>
    /// The picture of the rings has the cover as alpha, which has no premultiplied colours here. The browser version reads it
    /// through a canvas, which rounds the colours of thin rings a little.
    /// </summary>
    internal static RingProfile Saturn()
    {
        using var image = Assets.ReadImage("bodies/saturn/rings.png", mipmaps: false);
        image.Convert(Image.Format.Rgba8);
        return RingProfile.Saturn(MemoryMarshal.Cast<byte, float>(Assets.Bytes("bodies/saturn/rings_tau.f32.bin")), image.GetData());
    }

    private void Failed(Load load, string what, Exception e)
    {
        load.End(false);
        g.Warn($"{what} of {Id}", e);
    }

    public void Update(bool coarse)
    {
        var w = g.World;
        var above = _globe.Place(w);
        _globe.Node.Visible = above && !(HideGlobe && g.Get<IClouds>("clouds")?.Id == Id);
        _globe.Coarse(coarse);
        var volume = GasField.VolumeShare(_body.Atmo!.HR, _globe.H);
        if (g.Atmos?.Body.Id == Id) _host.Post.Air.Strength = GasField.AirStrength(Look, volume);
        var m = _globe.Material;
        m.SetShaderParameter(Air, (float)GasField.ThinAir(Look, volume));
        m.SetShaderParameter(Night, (float)GasField.NightLight(Look, g.Pipeline.SceneGain));
        m.SetShaderParameter(Drift, (float)GasField.Drift(_host.Seconds));
        GasField.PlaceMoons(w, Id, _moons, _moonsAt);
        m.SetShaderParameter(Moons, new Projection(Moon(0), Moon(1), Moon(2), Moon(3)));
        _rings?.Update(_globe);
    }

    private Vector4 Moon(int i)
    {
        if (i >= _moons.Count) return Vector4.Zero;
        var at = _moonsAt[i].ToGodot();
        return new Vector4(at.X, at.Y, at.Z, (float)_moons[i].R);
    }
}
