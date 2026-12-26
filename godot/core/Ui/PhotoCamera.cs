using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>
/// Port of the camera in src/ui/photo.ts: time stands still (not with a crew), the view circles freely around ship, person or a point in front
/// of the capsule. Tick has to come after all systems, because it overwrites the view they have set.
/// </summary>
public sealed class PhotoCamera
{
    private const double Steepest = 1.45;

    private readonly GameCore g;
    private readonly DVec3 _up;
    private DVec3 _focus;
    private DVec3? _was;
    private string? _place;
    private readonly bool _ship;
    private readonly double _nearest, _bias;
    /// <summary>What the cameras of ship and suit were before; null = untouched.</summary>
    private readonly string? _camera, _view;
    private readonly HashSet<string> _keys = [];
    private double _yaw, _pitch, _distance, _yawGoal, _pitchGoal, _distanceGoal;
    private DVec3 _offset, _offsetGoal;

    public PhotoCamera(GameCore game)
    {
        g = game;
        var v = g.View;
        _bias = g.Pipeline.ExposureBias;
        _ship = g.Mode == "flight";
        _up = g.Mode == "dive" ? DVec3.UnitY : v.Pos.Normalized();
        var forward = new DVec3(0, 0, -1).Rotate(v.Quat);
        if (_ship)
        {
            _focus = g.Ship.Pos;
            if (g.Get<Flight>("flight") is { } flight)
            {
                _camera = flight.Cam;
                flight.Cam = "chase";
                g.Events.Emit("camera", "chase");
            }
            _distance = _camera == "chase" ? v.Pos.DistanceTo(g.Ship.Pos) : 30;
            _nearest = 9;
        }
        else if (g.Mode == "eva" && g.Get<Eva>("eva") is { } eva)
        {
            _focus = eva.Pos.AddScaled(_up, 1.1);
            _view = eva.View;
            eva.View = "third";
            _distance = _view == "third" ? Math.Max(2, v.Pos.DistanceTo(_focus)) : 3.6;
            _nearest = 0.9;
        }
        else
        {
            _distance = 6;
            _focus = v.Pos.AddScaled(forward, 6);
            _nearest = 0.5;
        }
        _distanceGoal = _distance;
        var (east, north) = MathX.EastNorth(_up);
        var back = v.Pos - _focus;
        if (back.Length < 1 || (_ship && _camera == "cockpit") || _view == "first") back = (-forward).AddScaled(_up, 0.25);
        back = back.Normalized();
        _yaw = _yawGoal = Math.Atan2(back.Dot(east), back.Dot(north));
        _pitch = _pitchGoal = Math.Asin(MathX.Clamp(back.Dot(_up), -1, 1));
        // The slider of the browser keeps to its ends from the beginning.
        FocalLength = MathX.Clamp(MathX.Round(12 / Math.Tan(v.Fov * MathX.Deg / 2)), 14, 200);
    }

    /// <summary>In mm, as with 24 mm of film height; 14…200.</summary>
    public double FocalLength { get; set; }
    /// <summary>Steps of exposure, −3…3.</summary>
    public double Exposure { get; set; }
    /// <summary>Degrees, −45…45.</summary>
    public double Tilt { get; set; }
    private double Fov => 2 * Math.Atan(12 / FocalLength) / MathX.Deg;

    /// <summary>The three sliders of the bar.</summary>
    public IReadOnlyList<RangeRow> Sliders() =>
    [
        new(Loc.L("Brennweite", "Focal length"), 14, 200, 1, () => FocalLength, v => FocalLength = v, v => Fmt.Number(v) + " mm"),
        new(Loc.L("Belichtung", "Exposure"), -3, 3, 0.1, () => Exposure, v => Exposure = v, v => (v > 0 ? "+" : "") + Fmt.Number(v, 1) + " EV"),
        new(Loc.L("Neigung", "Tilt"), -45, 45, 1, () => Tilt, v => Tilt = v, v => Fmt.Number(v) + "°"),
    ];

    public string FileName(string unique) => $"echolot-{g.World.Ref.Id}-{Loc.L("tag", "day")}{Fmt.Day(g.World.Jd)}-{unique}.png";

    // ---------- Input ----------

    /// <summary>W A S D Q E move the section, arrows turn. Returns false for other keys.</summary>
    public bool KeyDown(string code)
    {
        if (code is not ("KeyW" or "KeyA" or "KeyS" or "KeyD" or "KeyQ" or "KeyE" or "ArrowUp" or "ArrowDown" or "ArrowLeft" or "ArrowRight")) return false;
        _keys.Add(code);
        return true;
    }

    public void KeyUp(string code) => _keys.Remove(code);
    public void ReleaseAll() => _keys.Clear();

    public void Drag(double dx, double dy)
    {
        var k = 0.004 * Math.Min(1.4, Fov / 50);
        _yawGoal -= dx * k;
        _pitchGoal = MathX.Clamp(_pitchGoal + dy * k, -Steepest, Steepest);
    }

    /// <summary>In px as browsers count it, 100 per step; positive = away.</summary>
    public void Wheel(double delta) => _distanceGoal = MathX.Clamp(_distanceGoal * Math.Exp(delta * 0.001), _nearest, _ship ? 400 : 60);

    /// <summary>Left stick of the gamepad, −1…1. New: in the browser version the gamepad cannot move the camera.</summary>
    public (double X, double Y) Stick { get; set; }

    private double Axis(string positive, string negative) => (_keys.Contains(positive) ? 1 : 0) - (_keys.Contains(negative) ? 1 : 0);

    // ---------- Frame ----------

    /// <summary>
    /// With a crew the world goes on: the section goes along with ship or person. False = the photo is over, because somebody has got in
    /// or out or has come to another body.
    /// </summary>
    private bool Follow()
    {
        var place = g.Mode + ":" + g.World.Ref.Id;
        if (_place is not null && place != _place) return false;
        _place = place;
        DVec3? now = g.Mode switch
        {
            "flight" => g.Ship.Pos,
            "eva" => g.Get<IEva>("eva")?.Pos,
            _ => null,
        };
        if (now is not { } at) return true;
        if (_was is { } was) _focus += at - was;
        _was = at;
        return true;
    }

    /// <summary>Returns false if the photo mode has to end.</summary>
    public bool Tick(double dt)
    {
        if (g.Crew is not null && !Follow()) return false;
        var v = g.View;
        var step = dt * _distance * 0.5;
        _yaw = MathX.Damp(_yaw, _yawGoal, 12, dt);
        _pitch = MathX.Damp(_pitch, _pitchGoal, 12, dt);
        _distance = MathX.Damp(_distance, _distanceGoal, 10, dt);
        var (east, north) = MathX.EastNorth(_up);
        var flat = Math.Cos(_pitch);
        var back = (north * (Math.Cos(_yaw) * flat)).AddScaled(east, Math.Sin(_yaw) * flat).AddScaled(_up, Math.Sin(_pitch));
        var forward = -back;
        var right = forward.Cross(_up).Normalized();
        _offsetGoal = _offsetGoal.AddScaled(right, Axis("KeyD", "KeyA") * step).AddScaled(_up, Axis("KeyE", "KeyQ") * step)
            .AddScaled(_up.Cross(right), Axis("KeyW", "KeyS") * step).ClampLength(0, _ship ? 120 : 12);
        _yawGoal += (Axis("ArrowLeft", "ArrowRight") - Stick.X) * dt;
        _pitchGoal = MathX.Clamp(_pitchGoal + (Axis("ArrowUp", "ArrowDown") - Stick.Y) * dt, -Steepest, Steepest);
        _offset = _offset.Lerp(_offsetGoal, 1 - Math.Exp(-9 * dt));
        var middle = _focus + _offset;
        v.Pos = middle.AddScaled(back, _distance);
        if (g.Ground is { } ground && g.Mode != "dive" && v.Pos.Length < g.World.Ref.R + 3e4)
        {
            var height = ground.Altitude(v.Pos);
            var least = _ship ? 1 : 0.25;
            if (height < least) v.Pos = v.Pos.AddScaled(_up, least - height);
            forward = (middle - v.Pos).Normalized();
        }
        v.Quat = MathX.LookQuat(forward, _up) * DQuat.FromAxisAngle(DVec3.UnitZ, Tilt * MathX.Deg);
        v.Fov = Fov;
        v.Near = _ship ? 0.3 : 0.05;
        g.Pipeline.ExposureBias = _bias * Math.Pow(2, Exposure);
        return true;
    }

    /// <summary>Gives everything back that has been changed.</summary>
    public void Close()
    {
        g.Pipeline.ExposureBias = _bias;
        if (_camera is not null && g.Get<Flight>("flight") is { } flight)
        {
            flight.Cam = _camera;
            g.Events.Emit("camera", _camera);
        }
        if (_view is not null && g.Get<Eva>("eva") is { } eva) eva.View = _view;
    }
}
