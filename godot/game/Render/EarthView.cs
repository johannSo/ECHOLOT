using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>Port of src/render/earth.ts: the Earth from outside, with airglow and polar light.</summary>
public sealed class EarthView : IBodyView
{
    private static readonly StringName MoonB = "uMoonB", MoonE = "uMoonE", Drift = "uDrift";

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Globe _globe, _glow;
    private readonly AuroraView _aurora;
    private readonly RetryLoad _maps = new(5);

    public Node3D Node { get; } = new() { Name = "earth", Visible = false };
    public bool Ready { get; private set; }
    public double SoftRim => _globe.R;
    public bool Complete => _maps.Quiet;

    public EarthView(GameCore game, RenderHost host)
    {
        g = game;
        _host = host;
        var earth = Bodies.Get("earth");
        _globe = new Globe(earth, earth.R, "earth");
        _glow = new Globe(earth, earth.R + 104e3, "airglow");
        _glow.Material.RenderPriority = -28;
        var veil = host.Part<AirVeil>();
        veil.Attach(_glow.Material);
        _aurora = new AuroraView(veil);
        Node.AddChild(_globe.Node);
        Node.AddChild(_glow.Node);
        _aurora.AddTo(Node);
    }

    public void Want(double px)
    {
        if (px > 1.5 && _maps.Begin()) Load();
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
            _maps.End(true);
        }
        catch (Exception e)
        {
            _maps.End(false);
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

        _glow.Node.Visible = _glow.Place(w) && _globe.H < 6e6;
        _glow.Coarse(coarse);
        _aurora.Update(_globe);
    }
}
