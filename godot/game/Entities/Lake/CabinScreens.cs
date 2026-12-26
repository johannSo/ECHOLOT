using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>
/// The two displays of the capsule as pictures (src/entities/dive/cabin.ts). What they show is drawn by <see cref="CapsulePages"/>;
/// both share one <see cref="Canvas2D"/>, so one is drawn per frame.
/// </summary>
/// <remarks>They stay for the whole session: only a few hundred kilobytes, and the cabin comes and goes with Europa.</remarks>
public sealed class CabinScreens
{
    private readonly Canvas2D _canvas;
    private readonly CapsulePages _pages;
    private readonly MipPicture?[] _pictures = new MipPicture?[CapsulePages.Count];
    private readonly ulong[] _fingerprints = new ulong[CapsulePages.Count];
    private readonly bool[] _due = new bool[CapsulePages.Count];
    /// <summary>Display that Godot has drawn in the last frame and that has to be copied now, or −1.</summary>
    private int _drawn = -1;
    /// <summary>The first page comes at once.</summary>
    private double _since = 9;

    /// <summary>For tests: pages laid out so far.</summary>
    public int Layouts { get; private set; }
    /// <summary>Nothing waits to be drawn or copied.</summary>
    public bool Settled => _drawn < 0 && !_due[0] && !_due[1];

    /// <param name="parent">Carries the viewport.</param>
    public CabinScreens(Node parent)
    {
        _canvas = new Canvas2D(parent, new Vector2I(CapsulePages.Width, CapsulePages.Height), "b612-mono-latin-400-normal.woff2");
        _pages = new CapsulePages(_canvas);
        if (GroundTextures.Rd is null) return; // without a graphics card (checks) they are laid out, but not shown
        for (var i = 0; i < _pictures.Length; i++) _pictures[i] = new MipPicture(CapsulePages.Width, CapsulePages.Height, 1);
    }

    public Texture2D? Picture(int i) => _pictures[i]?.Texture;

    /// <summary>Once per frame while somebody sits in the cabin.</summary>
    public void Update(double dt, Dive dive)
    {
        _since += dt;
        if (_since >= CapsulePages.Every)
        {
            _since = 0;
            Array.Fill(_due, true);
        }
        if (_drawn >= 0)
        {
            // Both share one canvas: the next one waits until this one has been drawn and copied.
            if (_pictures[_drawn] is { } picture)
            {
                if (!_canvas.Drawn) return;
                picture.TakeFrom(_canvas.Picture);
            }
            _drawn = -1;
        }
        var i = Array.IndexOf(_due, true);
        if (i < 0) return;
        _due[i] = false;
        Layouts++;
        _canvas.Begin(1);
        _pages.Draw(i, dive.Panel, dive.Echoes);
        if (_canvas.End(ref _fingerprints[i])) _drawn = i;
    }
}
