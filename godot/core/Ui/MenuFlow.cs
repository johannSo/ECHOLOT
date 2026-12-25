using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>Port of the parts of src/ui/menus.ts behind the menus: the way from the main menu into the game and back, and the picture behind the title.</summary>
public sealed class MenuFlow(GameCore g, UiState state)
{
    private double _t, _angle;

    /// <summary>The picture fades, a new or saved game begins.</summary>
    public bool Leaving { get; private set; }

    /// <summary>To the title picture: Kormoran above the Earth.</summary>
    public void ToMenu()
    {
        g.SetMode("menu");
        if (g.World.Ref.Id != "earth") g.SetRef("earth");
        if (g.Get<Flight>("flight") is { } flight) flight.Cam = "chase";
        g.Pipeline.ResetExposure = true;
        _t = 0;
    }

    /// <summary>Fades out, closes the menu, starts the game and fades in, unless the beginning of the story does that itself.</summary>
    public async GameTask Leave(Func<GameTask>? start, Action closeMenu)
    {
        if (Leaving) return;
        Leaving = true;
        try
        {
            await state.Fade(0, 0.95);
            closeMenu();
            if (g.Get<Flight>("flight") is { } flight) flight.Cam = "cockpit";
            g.Pipeline.ExposureBias = 1;
            g.Pipeline.ResetExposure = true;
            try
            {
                if (start is not null) await start();
            }
            catch (Exception e)
            {
                g.Warn("start", e);
            }
            if (g.Mode == "menu") g.SetMode("flight");
            if (g.Pipeline.Fade < 0.02 && !StoryFadesIn) _ = state.Fade(1, 2.2);
        }
        finally
        {
            Leaving = false;
        }
    }

    /// <summary>The first stage opens with a black picture and a voice.</summary>
    public Func<bool>? Opening { get; set; }
    private bool StoryFadesIn => Opening?.Invoke() == true;

    public void Update(double step)
    {
        if (g.Mode == "menu") Camera(step);
    }

    /// <summary>The Kormoran above the border of day and night, the sun just above the edge of the Earth, everything drifting slowly.</summary>
    private void Camera(double step)
    {
        _t += step;
        if (g.World.Ref.Id != "earth") return;
        // The renderer adds: sunOcclusion 0.2 in this mode (src/ui/menus.ts sets it here).
        g.Pipeline.ExposureBias = 0.72;
        _angle = 0.35 + _t * 0.0007;
        var sun = g.World.SunDir;
        var axis = new DVec3(0, 1, 0).AddScaled(sun, -sun.Y).Normalized();
        var side = axis.Cross(sun).Normalized();
        const double fromSun = 101 * MathX.Deg;
        var up = ((axis * Math.Cos(_angle)).AddScaled(side, Math.Sin(_angle)) * Math.Sin(fromSun)).AddScaled(sun, Math.Cos(fromSun)).Normalized();
        const double alt = 4.2e5;
        var v = g.View;
        v.Pos = up * (g.World.Ref.R + alt);
        var toSun = sun.AddScaled(up, -sun.Dot(up)).Normalized();
        var right = toSun.Cross(up).Normalized();
        // The view passes the sun on the left, the horizon lies in the lower third.
        var yaw = -0.34 + 0.03 * Math.Sin(_t * 0.05);
        var pitch = -0.27 + 0.012 * Math.Sin(_t * 0.037);
        var dir = ((toSun * Math.Cos(yaw)).AddScaled(right, Math.Sin(yaw)) * Math.Cos(pitch)).AddScaled(up, Math.Sin(pitch)).Normalized();
        v.Quat = MathX.LookQuat(dir, up);
        v.Fov = 42;
        v.Near = 0.3;
        var ship = g.Ship;
        var x = dir.Cross(up).Normalized();
        var y = x.Cross(dir);
        ship.Pos = v.Pos.AddScaled(dir, 44).AddScaled(x, 12.4 + 0.35 * Math.Sin(_t * 0.11)).AddScaled(y, -8.6 + 0.25 * Math.Sin(_t * 0.083));
        var nose = (x * -0.62).AddScaled(dir, 0.72).AddScaled(y, 0.12).Normalized();
        ship.Quat = MathX.LookQuat(nose, up.AddScaled(x, 0.16 + 0.02 * Math.Sin(_t * 0.07)).Normalized());
        ship.Vel = DVec3.Zero;
        ship.ThrMain = ship.ThrLift = 0;
        ship.Gear = ship.GearTarget = 0;
        ship.Landed = false;
        ship.Alt = alt;
        v.Focus = ship.Pos;
        v.FocusOn = true;
    }
}
