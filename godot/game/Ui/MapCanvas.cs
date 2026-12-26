using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Draws the map of <see cref="SystemMap"/>: what src/ui/map.ts drew on its canvas.</summary>
public sealed partial class MapCanvas : Control, IMapCanvas
{
    private static readonly Color Paper = new(Style.Ink, 0.86f), DimInk = new(Style.Ink, 0.66f);

    private readonly SystemMap _map;
    private readonly Dictionary<int, Letters> _text = [], _medium = [];
    private Vector2[] _points = new Vector2[256];
    private float _alpha = 1, _px = 1, _rem = 16;

    public MapCanvas(SystemMap map)
    {
        _map = map;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    public void Fit(in Metrics m)
    {
        Size = new Vector2(m.Width, m.Height);
        _rem = m.Rem;
        _px = Mathf.Max(1, m.Rem / 16);
        _text.Clear();
        _medium.Clear();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        _map.Draw(this);
    }

    double IMapCanvas.Alpha { set => _alpha = (float)value; }

    private Color Faded(Color c) => new(c, c.A * _alpha);

    private Letters Font(double size, bool medium)
    {
        var fonts = medium ? _medium : _text;
        var px = Mathf.Max(1, Mathf.RoundToInt((float)size));
        if (!fonts.TryGetValue(px, out var letters)) fonts[px] = letters = new Letters(medium ? Style.Medium : Style.Text, px);
        return letters;
    }

    double IMapCanvas.Width(string text, double size, bool medium) => Font(size, medium).Width(text);

    // ---------- Lines ----------

    private int _count;

    private void Put(Vector2 point)
    {
        if (_count == _points.Length) Array.Resize(ref _points, _points.Length * 2);
        _points[_count++] = point;
    }

    /// <summary>Collects the dashes of a line into pairs of points; carry is the way already gone through the pattern.</summary>
    private float Dash(Vector2 a, Vector2 b, float dash, float gap, float carry)
    {
        var length = a.DistanceTo(b);
        if (length <= 0) return carry;
        var way = (b - a) / length;
        for (var x = -carry; x < length; x += dash + gap)
        {
            float from = Mathf.Max(0, x), to = Mathf.Min(length, x + dash);
            if (to <= from) continue;
            Put(a + way * from);
            Put(a + way * to);
        }
        return (carry + length) % (dash + gap);
    }

    void IMapCanvas.Ring(ReadOnlySpan<MapPoint> points)
    {
        _count = 0;
        var carry = 0f;
        for (var i = 1; i < points.Length; i++) carry = Dash(At(points[i - 1]), At(points[i]), _px, 5 * _px, carry);
        if (_count > 0) DrawMultiline(_points.AsSpan(0, _count), Faded(new Color(Style.Ink, 0.2f)), 0.9f * _px);
    }

    private static Vector2 At(in MapPoint p) => new((float)p.X, (float)p.Y);

    void IMapCanvas.Dot(double x, double y) => DrawRect(new Rect2((float)x, (float)y, 0.8f * _px, 0.8f * _px), Faded(new Color(200 / 255f, 188 / 255f, 166 / 255f, 0.5f)));

    void IMapCanvas.Orbit(ReadOnlySpan<MapPoint> points, bool chosen, double alpha)
    {
        _count = 0;
        foreach (ref readonly var p in points) Put(At(p));
        DrawPolyline(_points.AsSpan(0, _count), Faded(new Color(chosen ? Style.Sig : Style.Ink, (float)Math.Min(1, alpha))), 0.9f * _px, true);
    }

    void IMapCanvas.Course(in MapPoint from, in MapPoint bend, in MapPoint to, double phase)
    {
        Vector2 a = At(from), b = At(bend), c = At(to), before = a;
        float dash = 0.3f * _rem, carry = Mathf.PosMod(-(float)phase, 2 * dash);
        _count = 0;
        for (var i = 1; i <= 48; i++)
        {
            var t = i / 48f;
            var point = a.Lerp(b, t).Lerp(b.Lerp(c, t), t);
            carry = Dash(before, point, dash, dash, carry);
            before = point;
        }
        if (_count > 0) DrawMultiline(_points.AsSpan(0, _count), Faded(Style.Sig), 0.9f * _px, true);
    }

    // ---------- Bodies ----------

    void IMapCanvas.Sun(double x, double y, double r)
    {
        var half = 3.2f * (float)r;
        DrawTextureRect(Thumbs.Glow, new Rect2((float)x - half, (float)y - half, 2 * half, 2 * half), false, new Color(1, 1, 1, _alpha));
    }

    void IMapCanvas.Body(string id, double x, double y, double half)
    {
        var h = (float)half;
        if (Thumbs.Of(id) is { } picture) DrawTextureRect(picture, new Rect2((float)x - h, (float)y - h, 2 * h, 2 * h), false, new Color(1, 1, 1, _alpha));
        else DrawCircle(new Vector2((float)x, (float)y), h, Faded(Style.Ink), antialiased: true);
    }

    void IMapCanvas.Choice(double x, double y, double r) => DrawArc(new Vector2((float)x, (float)y), (float)r, 0, Mathf.Tau, 48, Faded(Style.Sig), 1.2f * _px, true);

    void IMapCanvas.Post(double x, double y)
    {
        var at = new Vector2((float)x, (float)y);
        DrawCircle(at, 0.1f * _rem, Faded(Style.Ear), antialiased: true);
        DrawArc(at, 0.24f * _rem, 0, Mathf.Tau, 24, Faded(Style.Ear), 0.9f * _px, true);
    }

    private readonly Vector2[] _bob = new Vector2[5];

    void IMapCanvas.Ship(double x, double y)
    {
        float cx = (float)x, cy = (float)y, u = _rem;
        (_bob[0], _bob[1], _bob[2], _bob[3], _bob[4]) = (new Vector2(cx - 0.24f * u, cy - 0.62f * u), new Vector2(cx + 0.24f * u, cy - 0.62f * u), new Vector2(cx + 0.24f * u, cy - 0.36f * u), new Vector2(cx, cy), new Vector2(cx - 0.24f * u, cy - 0.36f * u));
        Pen.Shape(this, _bob, Faded(Style.Sig));
        DrawRect(new Rect2(cx - 0.6f * _px, cy - 2 * u, 1.2f * _px, 1.4f * u), Faded(Style.Sig));
    }

    // ---------- Texts ----------

    void IMapCanvas.Wish(string name, string color, double x, double y, double width, double? line)
    {
        float u = _rem, left = (float)(x - width / 2) - 0.4f * u, top = (float)y - 0.62f * u;
        var ink = Faded(new Color(color));
        DrawRect(new Rect2(left, top, (float)width + 0.8f * u, 1.24f * u), Faded(new Color(0, 0, 0, 0.7f)));
        DrawRect(new Rect2(left, top, 0.18f * u, 1.24f * u), ink);
        var font = Font(0.88 * u, true);
        Pen.Text(this, font, (float)(x - width / 2) + 0.08f * u, font.Baseline(top, 1.24f * u), name, Faded(Style.Ink), Halo.None);
        if (line is { } end) DrawLine(new Vector2((float)x, top + 1.24f * u), new Vector2((float)x, (float)end), ink, 1.4f * _px);
    }

    void IMapCanvas.Label(string text, double x, double y, double size, double align, double width, MapInk ink)
    {
        float w = (float)width, left = (float)(x - width * align), middle = (float)y;
        var (margin, half, dark, color) = ink switch
        {
            MapInk.Distance => (3f, 0.5f * _rem, 1f, DimInk),
            MapInk.Ship => (3f, 0.5f * _rem, 0.6f, Style.GoalInk),
            _ => (2f, 0.62f * (float)size, 0.6f, ink == MapInk.Chosen ? Style.Ink : ink == MapInk.Major ? Paper : DimInk),
        };
        DrawRect(new Rect2(left - margin, middle - half, w + 2 * margin, 2 * half), Faded(new Color(0, 0, 0, dark)));
        var font = Font(size, ink == MapInk.Chosen);
        Pen.Text(this, font, left, font.Baseline(middle - half, 2 * half), text, Faded(color), Halo.None);
    }
}

/// <summary>Small pictures of the bodies for map and logbook (src/ui/thumbs).</summary>
public static class Thumbs
{
    private static readonly Dictionary<string, Texture2D?> Loaded = [];

    private static string Path(string id) => $"ui/thumbs/{id}.webp";

    /// <summary>Loads all of them beside the game, so that map and logbook open without a stop.</summary>
    public static async GameTask Load()
    {
        foreach (var body in Core.World.Bodies.All)
        {
            if (body.Id != "sun" && !Loaded.ContainsKey(body.Id)) Loaded[body.Id] = await Render.Assets.Texture(Path(body.Id), srgb: true);
        }
    }

    /// <summary>Null for the Sun, which has none.</summary>
    public static Texture2D? Of(string id)
    {
        if (id == "sun") return null;
        if (Loaded.TryGetValue(id, out var picture)) return picture;
        using var image = Render.Assets.ReadImage(Path(id), srgb: true);
        return Loaded[id] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>The Sun has no picture, but a disc in its colours.</summary>
    public static readonly Texture2D Disc = Round(Mathf.Sqrt2, (0.4f, new Color("fffdf6")), (0.62f, new Color("ffe9bd")), (0.7f, new Color("f3b765")), (0.71f, new Color("f3b765", 0)));
    /// <summary>The Sun on the map with its glow.</summary>
    public static readonly Texture2D Glow = Round(1, (0, new Color(1, 252 / 255f, 240 / 255f)), (0.27f, new Color(1, 248 / 255f, 228 / 255f)), (0.33f, new Color(1, 214 / 255f, 150 / 255f, 0.4f)), (1, new Color(1, 190 / 255f, 120 / 255f, 0)));

    private static GradientTexture2D Round(float reach, params (float At, Color Color)[] stops) => new()
    {
        Width = 256,
        Height = 256,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.5f),
        FillTo = new Vector2(0.5f + 0.5f * reach, 0.5f),
        Gradient = new Gradient { Offsets = [.. stops.Select(s => s.At)], Colors = [.. stops.Select(s => s.Color)] },
    };
}
