using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>Port of src/render/earth.ts: the Earth from outside, with airglow. Phase D: the aurora belongs into Node, too.</summary>
public sealed class EarthView : IBodyView, IDisposable
{
    private static readonly StringName MoonB = "uMoonB", MoonE = "uMoonE", Drift = "uDrift", AirT = "uAirT";

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Globe _globe, _glow;
    private readonly Texture2Drd _air = new();
    private bool _started;

    public Node3D Node { get; } = new() { Name = "earth", Visible = false };
    public bool Ready { get; private set; }

    public EarthView(GameCore game, RenderHost host)
    {
        g = game;
        _host = host;
        var earth = Bodies.Get("earth");
        _globe = new Globe(earth, earth.R, "earth");
        _glow = new Globe(earth, earth.R + 104e3, "airglow");
        _glow.Material.SetShaderParameter(AirT, _air);
        Node.AddChild(_globe.Node);
        Node.AddChild(_glow.Node);
    }

    /// <summary>The picture of the air is about to be freed.</summary>
    public void Dispose()
    {
        Node.Visible = false;
        _air.TextureRdRid = default;
    }

    public void Want(double px)
    {
        if (_started || px <= 1.5) return;
        _started = true;
        Load();
    }

    private async void Load()
    {
        try
        {
            GameTask<ImageTexture> day = Assets.Texture("bodies/earth/day.ktx2"), clouds = Assets.Texture("bodies/earth/clouds.ktx2"),
                night = Assets.Texture("bodies/earth/night.webp", srgb: true), water = Assets.Texture("bodies/earth/water.webp"), tile = Tiles.Clouds();
            _globe.Material.SetShaderParameter("uDay", await day);
            _globe.Material.SetShaderParameter("uCloud", await clouds);
            _globe.Material.SetShaderParameter("uNight", await night);
            _globe.Material.SetShaderParameter("uWater", await water);
            _globe.Material.SetShaderParameter("uTile", await tile);
            Ready = true;
        }
        catch (Exception e)
        {
            g.Warn("maps of the Earth", e);
        }
    }

    public void Update(bool coarse)
    {
        var w = g.World;
        _globe.Node.Visible = _globe.Place(w);
        _globe.Coarse(coarse);
        DVec3 earth = w.BodyPos("earth"), moon = (w.BodyPos("moon") - earth).Normalized(), sun = (w.BodyPos("sun") - earth).Normalized();
        double phase = 0.5 - 0.5 * moon.Dot(sun), e = _globe.SunE * 5e-4 * phase * phase;
        _globe.Material.SetShaderParameter(MoonB, moon.Rotate(_globe.Back).ToGodot());
        _globe.Material.SetShaderParameter(MoonE, new Vector3((float)(e * 0.75), (float)(e * 0.86), (float)e));
        _globe.Material.SetShaderParameter(Drift, (float)(_host.Seconds * 12 / 4.0e7 % 1));

        _glow.Node.Visible = _glow.Place(w) && _glow.H < 6e6;
        _glow.Coarse(coarse);
        if (_air.TextureRdRid != _host.Post.AirTransmission) _air.TextureRdRid = _host.Post.AirTransmission;
    }
}

/// <summary>Port of loadTiles in src/render/globe.ts: pictures of structure for Earth and the cloud worlds, loaded once.</summary>
public static class Tiles
{
    private static readonly Shared<ImageTexture> All = new(Load);

    public static GameTask<ImageTexture> Clouds() => All.Get();

    private static async GameTask<ImageTexture> Load() => ImageTexture.CreateFromImage(await Assets.Run(Unstack));

    /// <summary>Three grey pictures one below the other become the channels of one.</summary>
    private static Image Unstack()
    {
        var stacked = Assets.ReadImage("gas/clouds.webp", mipmaps: false);
        stacked.Convert(Image.Format.Rgb8);
        int n = stacked.GetWidth(), third = n * n * 3;
        var from = stacked.GetData();
        var to = new byte[third];
        for (var i = 0; i < third; i += 3)
        {
            to[i] = from[i];
            to[i + 1] = from[i + third];
            to[i + 2] = from[i + 2 * third];
        }
        var image = Image.CreateFromData(n, n, false, Image.Format.Rgb8, to);
        image.GenerateMipmaps();
        return image;
    }
}
