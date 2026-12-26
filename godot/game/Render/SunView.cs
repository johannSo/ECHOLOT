using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>Disc of the sun from src/render/sky.ts, and close up its surface and corona from src/render/sun.ts.</summary>
public sealed class SunView : IRenderPart
{
    private static readonly StringName B = "uB", Dim = "uDim", Nearby = "uNearby", Limb = "uLimb", Axis = "uAxis";
    private static readonly double R = Bodies.Get("sun").R;

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly ShaderMaterial _material = FarMesh.Material("sun"), _haloMaterial = FarMesh.Material("sun_halo");
    private readonly MeshInstance3D _disc, _halo;
    private readonly RetryLoad _surfaceMaps = new(8);
    private bool _surface, _biased;

    public SunView(GameCore game, RenderHost host)
    {
        g = game;
        _host = host;
        _disc = FarMesh.Create("sun", FarMesh.Ball(48, 32), _material);
        _halo = FarMesh.Create("sun_halo", new QuadMesh { Size = new Vector2(7, 7) }, _haloMaterial);
        _haloMaterial.RenderPriority = -79;   // before rings and auroras, which stand in front of it
        host.Part<AirVeil>().Attach(_haloMaterial);
        host.AddChild(_disc);
        host.AddChild(_halo);
    }

    public bool Ready => _surfaceMaps.Quiet;

    public void FrameDone(double real)
    {
        var w = g.World;
        var at = w.BodyPos("sun") - w.Camera;
        var px = 6.957e8 / at.Length * g.Pipeline.Height / Math.Tan(g.View.Fov * Math.PI / 360);
        _disc.Visible = g.Mode != "dive";
        _disc.Transform = new Transform3D(w.BodyQuat("sun").ToGodotBasis().Scaled(Vector3.One * (float)6.957e8), at.ToGodot());
        var brightness = Math.Min(6e4, g.Pipeline.RefLum * 9000);
        _material.SetShaderParameter(B, (float)brightness);
        if (px > 14 && _surfaceMaps.Begin()) Load();
        if (!_surface) return;

        // Large disc: bring its luminance back to what a picture can show, like a filter for the sun
        var n = MathX.Saturate((px - 30) / 110);
        var dim = Math.Pow(0.0009, n);
        _material.SetShaderParameter(Dim, (float)dim);
        _material.SetShaderParameter(Nearby, (float)n);
        g.Pipeline.FlareK = 1 - 0.985 * n;
        _halo.Visible = n > 0.02 && _disc.Visible;
        if (_halo.Visible)
        {
            var q = 6.957e8 / at.Length;
            _halo.Transform = new Transform3D(g.View.Quat.ToGodotBasis().Scaled(Vector3.One * (float)6.957e8), at.ToGodot());
            _haloMaterial.SetShaderParameter(B, (float)brightness);
            _haloMaterial.SetShaderParameter(Dim, (float)dim);
            _haloMaterial.SetShaderParameter(Nearby, (float)n);
            _haloMaterial.SetShaderParameter(Limb, (float)(1 / Math.Sqrt(Math.Max(0.05, 1 - q * q))));
            _haloMaterial.SetShaderParameter(Axis, DVec3.UnitY.Rotate(w.BodyQuat("sun")).Rotate(g.View.Quat.Inverse()).ToGodot());
        }
        if (n > 0)
        {
            _biased = true;
            g.Pipeline.ExposureBias = 1 + 3.2 * n;
        }
        else if (_biased)
        {
            _biased = false;
            g.Pipeline.ExposureBias = 1;
        }
    }

    private async void Load()
    {
        try
        {
            GameTask<ImageTexture> photosphere = Assets.Texture("bodies/sun/photosphere.webp"), faculae = Assets.Texture("bodies/sun/faculae.webp"), granulation = Assets.Texture("bodies/sun/granulation.webp");
            _material.SetShaderParameter("uPhotosphere", await photosphere);
            _material.SetShaderParameter("uFaculae", await faculae);
            _material.SetShaderParameter("uGranulation", await granulation);
            _material.SetShaderParameter("uSurface", true);
            _disc.Mesh = FarMesh.Ball(192, 96);
            _surface = true;
            _surfaceMaps.End(true);
        }
        catch (Exception e)
        {
            _surfaceMaps.End(false);
            g.Warn("surface of the sun", e);
        }
    }
}
