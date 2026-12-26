using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Place in one of the diving capsules, seat(i): where the eye is, and a point it looks at (true positions).</summary>
public sealed record CapsuleSeat(DVec3 Pos, DVec3 Look);

/// <summary>
/// Port of the api and of update() in src/entities/sites/conamara.ts: the dome of the capsule opens and its lights come on;
/// later the capsule is gone and only the rope runs into the shaft.
/// </summary>
public sealed class ConamaraLife(GameCore g)
{
    private bool _open;
    /// <summary>How far the dome is open, 0…1, and how much of the light is on.</summary>
    private double _opened, _on;

    /// <summary>The capsule is on its way below; it is then not an obstacle either.</summary>
    public bool Gone { get; private set; }
    /// <summary>Turn of the dome around its hinge, in rad.</summary>
    public double Dome { get; private set; }
    /// <summary>The gates of the walkway stand this far from the middle, in m.</summary>
    public double Gate => Gone ? 1.62 : 0.72;
    /// <summary>Light of the lenses of the lamps and of the screens in the cabin.</summary>
    public double Lenses { get; private set; }
    public double Screens { get; private set; }

    public void OpenCapsule() => _open = true;

    public void SetGone(bool gone)
    {
        Gone = gone;
        if (gone) _open = false;
        Show();
    }

    /// <summary>The place has been built: everything is at once as the story left it.</summary>
    public void Start()
    {
        Show();
        _opened = _open ? 1 : 0;
    }

    private void Show()
    {
        if (Gone) _opened = 0;
    }

    public void Update(double dt)
    {
        _opened = MathX.Clamp(_opened + (_open ? dt : -dt) / 2.6, 0, 1);
        Dome = 1.25 * (_opened * _opened * (3 - 2 * _opened));
        // Phase G: every capsule of the crew closes its own dome (shut).
        _on = MathX.Damp(_on, _open ? 1 : 0, 3, dt);
        var light = g.Pipeline.RefLum * (0.03 + 0.97 * _on);
        Lenses = light * 7;
        Screens = light * 0.9;
    }
}
