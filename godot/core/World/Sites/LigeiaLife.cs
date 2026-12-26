using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>The gust front as the sea sees it: direction of the wind (true), distance ahead of the camera in m, strength 0…1.</summary>
public readonly record struct GustFront(DVec3 Wind, double Ahead, double Strength);

/// <summary>Port of late() in src/entities/sites/ligeia.ts: ripples with the beat while the measurement runs, and what the storm does.</summary>
public sealed class LigeiaLife(GameCore g)
{
    /// <summary>Period of the faster beat in s.</summary>
    private const double Beat = 1.15;

    private double _beat, _sunk;

    public CreatureContext Context { get; } = new();
    /// <summary>The long measurement runs.</summary>
    public bool Measures { get; set; }
    /// <summary>uF.z: strength of the ripples, 0…1.</summary>
    public double Ripples { get; private set; }
    /// <summary>uBeat: beats, wrapped after 64.</summary>
    public double Phase => _beat % 64;
    /// <summary>uWd: direction of the wind along x and z of the place.</summary>
    public (double X, double Z) Wind { get; private set; } = (1, 0);
    /// <summary>Height of the rafts in the axes of the place: in the storm they sink below the waves.</summary>
    public double FilmY { get; private set; }
    public bool FilmVisible { get; private set; }
    /// <summary>Azimuth in rad in which the player looks across the film; 0 = north, east is positive.</summary>
    public double Azimuth { get; private set; }

    /// <summary>The place has been built.</summary>
    public void Start(LigeiaPlan plan) => FilmY = plan.FilmY;

    public void Late(double dt, LigeiaPlan plan, TitanFilm film, in GustFront front)
    {
        if (front.Strength > 0.002)
        {
            var wind = front.Wind.Rotate(plan.Quat.Inverse());
            var l = MathX.Hypot(wind.X, wind.Z);
            if (l > 0) Wind = (wind.X / l, wind.Z / l);
        }
        var at = plan.ToWorld(new DVec3(LigeiaPlan.FilmX, FilmY, LigeiaPlan.FilmZ)) - g.World.Camera;
        var player = g.Mode == "eva" && g.Get<Eva>("eva") is { Active: true } eva ? eva.Pos : g.View.Pos;
        Context.Fill(g, at, plan.Quat, 3, player - g.World.Camera);
        var p = Context.PlayerPos;
        FilmVisible = p.LengthSq < 2500.0 * 2500;
        var hides = front.Strength > 0.002 && front.Ahead + at.Dot(front.Wind) < 60;
        _sunk = MathX.Damp(_sunk, hides ? front.Strength : 0, 0.45, dt);
        FilmY = plan.FilmY - 0.42 * _sunk;
        Ripples = MathX.Damp(Ripples, Measures ? 1 : 0, Measures ? 0.8 : 0.5, dt);
        _beat += dt / Beat;
        if (!FilmVisible) return;

        var pulse = Math.Pow(0.5 + 0.5 * Math.Cos(_beat * Math.PI * 2), 3);
        film.Swell[1] = LigeiaPlan.Swell[1] with { Amp = LigeiaPlan.Swell[1].Amp + Ripples * (0.004 + 0.012 * pulse) };
        film.Swell[2] = LigeiaPlan.Swell[2] with { Amp = LigeiaPlan.Swell[2].Amp + Ripples * (0.002 + 0.006 * pulse) };
        Azimuth = Math.Atan2(-p.X, p.Z);
        film.Update(dt, Context);
    }

    /// <summary>The place was taken down.</summary>
    public void Clear()
    {
        Measures = false;
        Ripples = 0;
    }
}
