using System.Runtime.InteropServices;
using Echolot.Core.Ui;
using Godot;
using Flat = System.Numerics.Vector2;

namespace Echolot.Game.Render;

/// <summary>
/// Drawing with the methods of the browser's CanvasRenderingContext2D, so that code written for it can be ported line by
/// line. Works in a small viewport of its own that Godot only draws when asked to.
/// </summary>
/// <remarks>
/// A page is drawn between <see cref="Begin"/> and <see cref="End"/>. Everything is recorded first; if nothing differs from
/// what End was told is already there, Godot draws nothing. Not covered, because nobody needs it: images, shadows, curves
/// other than arcs, clipping to anything but a circle or an upright rectangle. A clip ends with Restore.
/// </remarks>
public sealed class Canvas2D : ICanvas
{
    private struct State
    {
        public Transform2D Matrix;
        public Color Fill, Stroke;
        public float LineWidth, Alpha;
        public int Clip;
    }

    /// <summary>One order to Godot: triangles from Start on, all with the same clip.</summary>
    private record struct Order(int Clip, int Start, int Count);

    /// <summary>Radius above 0: circle, otherwise rectangle. In pixels.</summary>
    private readonly record struct ClipArea(Rect2 Rect, Vector2 Center, float Radius);

    private const float Limit = 0.35f;
    private static readonly StringName ClipCircle = "uCircle";

    private readonly SubViewport _viewport;
    private readonly Rid _root;
    private readonly List<Rid> _items = [];
    private readonly List<ShaderMaterial> _circles = [];
    private readonly GlyphAtlas _letters;

    private readonly List<Vector2> _points = [];
    private readonly List<Color> _colors = [];
    private readonly List<Vector2> _uvs = [];
    private readonly List<int> _indices = [];
    private readonly List<Order> _orders = [];
    private readonly List<ClipArea> _clips = [];
    private readonly List<Vector2> _path = [];
    private readonly List<(int Start, bool Closed)> _parts = [];
    private readonly Stack<State> _saved = new();
    private State _s;
    private float[] _dash = [];

    /// <summary>Colour of the next fill or stroke.</summary>
    public Rgba FillStyle { set => _s.Fill = Of(value); }
    public Rgba StrokeStyle { set => _s.Stroke = Of(value); }
    public double LineWidth { set => _s.LineWidth = (float)value; }
    public double GlobalAlpha { set => _s.Alpha = (float)value; }
    /// <summary>Text size in units of the page.</summary>
    public double FontSize { get; set; } = 20;
    public bool FontBold { get; set; }
    public TextAlign Align { get; set; }
    public bool OnBaseline { get; set; }

    /// <summary>What has been drawn; valid from the frame after End returned true.</summary>
    public Rid Picture => RenderingServer.ViewportGetTexture(_viewport.GetViewportRid());

    /// <param name="parent">Node that carries the viewport.</param>
    /// <param name="size">Largest page in pixels.</param>
    /// <param name="font">Font below assets/fonts. A bold one is made from it, as the browser does if there is none.</param>
    public Canvas2D(Node parent, Vector2I size, string font)
    {
        _viewport = new SubViewport
        {
            Size = size,
            Disable3D = true,
            Msaa2D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
            GuiDisableInput = true,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.LinearWithMipmaps,
        };
        parent.AddChild(_viewport);
        _root = RenderingServer.CanvasItemCreate();
        RenderingServer.CanvasItemSetParent(_root, _viewport.World2D.Canvas);
        _viewport.TreeExiting += Free;
        _letters = new GlyphAtlas(Assets.Keep<FontFile>("res://assets/fonts/" + font), 0.55f);
    }

    private void Free()
    {
        foreach (var item in _items) RenderingServer.FreeRid(item);
        RenderingServer.FreeRid(_root);
        _items.Clear();
    }

    // ---------- Page ----------

    /// <summary>Starts a page. scale = pixels per unit.</summary>
    public void Begin(double scale)
    {
        _points.Clear();
        _colors.Clear();
        _uvs.Clear();
        _indices.Clear();
        _orders.Clear();
        _clips.Clear();
        _saved.Clear();
        _dash = [];
        _s = new State { Matrix = Transform2D.Identity.Scaled(Vector2.One * (float)scale), Fill = Colors.Black, Stroke = Colors.Black, LineWidth = 1, Alpha = 1, Clip = -1 };
    }

    /// <summary>Hands the page to Godot, unless it equals the one with this fingerprint. True = it will be drawn in this frame.</summary>
    public bool End(ref ulong fingerprint)
    {
        var print = Fingerprint();
        if (print == fingerprint) return false;
        fingerprint = print;
        var used = 0;
        var clip = -2;
        var item = default(Rid);
        foreach (var order in CollectionsMarshal.AsSpan(_orders))
        {
            if (order.Clip != clip)
            {
                clip = order.Clip;
                item = Item(used++, clip < 0 ? null : _clips[clip]);
            }
            Hand(item, order);
        }
        for (; used < _items.Count; used++) RenderingServer.CanvasItemClear(_items[used]);
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _handedOver = Engine.GetFramesDrawn();
        return true;
    }

    private ulong Fingerprint()
    {
        var hash = 14695981039346656037ul;
        Mix(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_points)));
        Mix(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_colors)));
        Mix(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_uvs)));
        return hash;

        void Mix(ReadOnlySpan<byte> bytes)
        {
            foreach (var word in MemoryMarshal.Cast<byte, uint>(bytes)) hash = (hash ^ word) * 1099511628211ul;
            hash = (hash ^ (uint)bytes.Length) * 1099511628211ul;
        }
    }

    /// <summary>One canvas item per change of the clip, in the order of drawing.</summary>
    private Rid Item(int i, ClipArea? clip)
    {
        if (i == _items.Count)
        {
            var made = RenderingServer.CanvasItemCreate();
            RenderingServer.CanvasItemSetParent(made, _root);
            RenderingServer.CanvasItemSetDrawIndex(made, i);
            _items.Add(made);
            _circles.Add(new ShaderMaterial { Shader = ModelMaterials.Shader("canvas_circle") });
        }
        var item = _items[i];
        RenderingServer.CanvasItemClear(item);
        var circle = clip is { Radius: > 0 };
        RenderingServer.CanvasItemSetClip(item, clip is not null && !circle);
        RenderingServer.CanvasItemSetCustomRect(item, clip is not null && !circle, clip?.Rect ?? default);
        RenderingServer.CanvasItemSetMaterial(item, circle ? _circles[i].GetRid() : default);
        if (circle) _circles[i].SetShaderParameter(ClipCircle, new Vector3(clip!.Value.Center.X, clip.Value.Center.Y, clip.Value.Radius));
        return item;
    }

    private void Hand(Rid item, in Order order)
    {
        var indices = CollectionsMarshal.AsSpan(_indices).Slice(order.Start, order.Count);
        int from = int.MaxValue, to = 0;
        foreach (var i in indices)
        {
            from = Math.Min(from, i);
            to = Math.Max(to, i);
        }
        var own = new int[indices.Length];
        for (var i = 0; i < own.Length; i++) own[i] = indices[i] - from;
        var points = CollectionsMarshal.AsSpan(_points).Slice(from, to - from + 1).ToArray();
        var colors = CollectionsMarshal.AsSpan(_colors).Slice(from, to - from + 1).ToArray();
        var uvs = CollectionsMarshal.AsSpan(_uvs).Slice(from, to - from + 1).ToArray();
        RenderingServer.CanvasItemAddTriangleArray(item, own, points, colors, uvs, null, null, _letters.Picture.GetRid());
    }

    // ---------- State ----------

    public void Save() => _saved.Push(_s);
    public void Restore() => _s = _saved.Pop();
    public void Translate(double x, double y) => _s.Matrix = _s.Matrix.TranslatedLocal(new Vector2((float)x, (float)y));
    public void Rotate(double angle) => _s.Matrix = _s.Matrix.RotatedLocal((float)angle);
    public void Scale(double x, double y) => _s.Matrix = _s.Matrix.ScaledLocal(new Vector2((float)x, (float)y));

    /// <summary>Lengths of dash and gap; nothing = solid.</summary>
    public void SetLineDash(params float[] lengths) => _dash = lengths;

    public void ClipToCircle(double x, double y, double r)
    {
        _clips.Add(new ClipArea(default, Pixel(x, y), (float)r * Factor));
        _s.Clip = _clips.Count - 1;
    }

    public void ClipToRect(double x, double y, double w, double h)
    {
        var from = Pixel(x, y);
        _clips.Add(new ClipArea(new Rect2(from, Pixel(x + w, y + h) - from), default, 0));
        _s.Clip = _clips.Count - 1;
    }

    /// <summary>Pixels per unit; pages are scaled evenly.</summary>
    private float Factor => _s.Matrix.X.Length();
    private Vector2 Pixel(double x, double y) => _s.Matrix * new Vector2((float)x, (float)y);

    // ---------- Shapes ----------

    public void FillRect(double x, double y, double w, double h) => Quad(Pixel(x, y), Pixel(x + w, y), Pixel(x + w, y + h), Pixel(x, y + h), Faded(_s.Fill));

    public void StrokeRect(double x, double y, double w, double h)
    {
        BeginPath();
        MoveTo(x, y);
        LineTo(x + w, y);
        LineTo(x + w, y + h);
        LineTo(x, y + h);
        ClosePath();
        Stroke();
    }

    /// <summary>Rectangle whose colour changes evenly from top to bottom.</summary>
    public void FillRectVertical(double x, double y, double w, double h, Rgba top, Rgba bottom)
    {
        var first = _points.Count;
        Point(Pixel(x, y), Of(top));
        Point(Pixel(x + w, y), Of(top));
        Point(Pixel(x + w, y + h), Of(bottom));
        Point(Pixel(x, y + h), Of(bottom));
        Triangle(first, first + 1, first + 2);
        Triangle(first, first + 2, first + 3);
    }

    /// <summary>
    /// Disc filled with a radial gradient (createRadialGradient): from a circle inside to the outer circle, which is the edge
    /// of the disc. The inner circle is filled with the first colour unless hollow.
    /// </summary>
    public void FillDisc(double x0, double y0, double r0, Rgba inside, double x1, double y1, double r1, Rgba outside, bool hollow = false)
    {
        const int sides = 48;
        var first = _points.Count;
        for (var i = 0; i < sides; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / sides);
            Point(Pixel(x0 + r0 * cos, y0 + r0 * sin), Of(inside));
            Point(Pixel(x1 + r1 * cos, y1 + r1 * sin), Of(outside));
        }
        for (var i = 0; i < sides; i++)
        {
            int a = first + i * 2, b = first + (i + 1) % sides * 2;
            Triangle(a, a + 1, b + 1);
            Triangle(a, b + 1, b);
            if (!hollow && i is > 0 and < sides - 1) Triangle(first, a, b);
        }
    }

    /// <summary>Area between two lines with equally many points; the colour comes from a function of the place.</summary>
    public void FillBetween(ReadOnlySpan<Flat> upper, ReadOnlySpan<Flat> lower, int rows, Func<Flat, Rgba> color)
    {
        var first = _points.Count;
        for (var i = 0; i < upper.Length; i++)
        {
            for (var k = 0; k <= rows; k++)
            {
                var p = Flat.Lerp(upper[i], lower[i], (float)k / rows);
                Point(_s.Matrix * new Vector2(p.X, p.Y), Of(color(p)));
                if (i == 0 || k == 0) continue;
                int here = first + i * (rows + 1) + k, before = here - rows - 1;
                Triangle(before - 1, here - 1, here);
                Triangle(before - 1, here, before);
            }
        }
    }

    // ---------- Paths ----------

    public void BeginPath()
    {
        _path.Clear();
        _parts.Clear();
    }

    public void MoveTo(double x, double y)
    {
        _parts.Add((_path.Count, false));
        _path.Add(Pixel(x, y));
    }

    public void LineTo(double x, double y)
    {
        if (_parts.Count == 0) MoveTo(x, y);
        else _path.Add(Pixel(x, y));
    }

    public void ClosePath()
    {
        if (_parts.Count > 0) _parts[^1] = (_parts[^1].Start, true);
    }

    /// <summary>Clockwise from one angle to a larger one; joined to the path by a line, as in the browser. A full circle is closed.</summary>
    public void Arc(double x, double y, double r, double from, double to)
    {
        var steps = Math.Max(3, (int)Math.Ceiling((to - from) / Math.Tau * Math.Clamp(r * Factor * 0.9, 12, 72)));
        var full = to - from >= Math.Tau - 1e-6;
        for (var i = 0; i < (full ? steps : steps + 1); i++)
        {
            var (sin, cos) = Math.SinCos(from + (to - from) * i / steps);
            LineTo(x + r * cos, y + r * sin);
        }
        if (full) ClosePath();
    }

    /// <summary>Every part of the path has to be a simple polygon (it may be hollow).</summary>
    public void Fill()
    {
        var color = Faded(_s.Fill);
        for (var i = 0; i < _parts.Count; i++)
        {
            var part = Part(i);
            if (part.Length >= 3) Polygon(part, color);
        }
    }

    public void Stroke()
    {
        var color = Faded(_s.Stroke);
        var half = _s.LineWidth * Factor / 2;
        for (var i = 0; i < _parts.Count; i++)
        {
            var part = Part(i);
            if (part.Length < 2) continue;
            if (_dash.Length > 0) Dashed(part, half, color);
            else Band(part, _parts[i].Closed, half, color);
        }
    }

    private ReadOnlySpan<Vector2> Part(int i)
    {
        var start = _parts[i].Start;
        return CollectionsMarshal.AsSpan(_path)[start..(i + 1 < _parts.Count ? _parts[i + 1].Start : _path.Count)];
    }

    /// <summary>Cuts off ears; enough for symbols with a dozen corners.</summary>
    private void Polygon(ReadOnlySpan<Vector2> p, Color color)
    {
        var first = _points.Count;
        Span<int> left = p.Length <= 256 ? stackalloc int[p.Length] : new int[p.Length];
        float area = 0;
        for (var i = 0; i < p.Length; i++)
        {
            Point(p[i], color, false);
            left[i] = i;
            area += p[i].Cross(p[(i + 1) % p.Length]);
        }
        var sign = area < 0 ? -1 : 1;
        var n = p.Length;
        for (var misses = 0; n > 3 && misses < n;)
        {
            var cut = false;
            for (var i = 0; i < n && !cut; i++)
            {
                int a = left[(i + n - 1) % n], b = left[i], c = left[(i + 1) % n];
                if ((p[b] - p[a]).Cross(p[c] - p[b]) * sign < 0) continue;
                var ear = true;
                for (var k = 0; k < n && ear; k++)
                {
                    var q = left[k];
                    if (q != a && q != b && q != c && Inside(p[q], p[a], p[b], p[c], sign)) ear = false;
                }
                if (!ear) continue;
                Triangle(first + a, first + b, first + c);
                left[(i + 1)..n].CopyTo(left[i..]);
                n--;
                cut = true;
            }
            misses = cut ? 0 : n;
        }
        if (n == 3) Triangle(first + left[0], first + left[1], first + left[2]);

        static bool Inside(Vector2 q, Vector2 a, Vector2 b, Vector2 c, int sign) =>
            (b - a).Cross(q - a) * sign > 0 && (c - b).Cross(q - b) * sign > 0 && (a - c).Cross(q - c) * sign > 0;
    }

    /// <summary>A line of even width. Gentle bends share their corners, sharp ones get a round joint.</summary>
    private void Band(ReadOnlySpan<Vector2> p, bool closed, float half, Color color)
    {
        int n = p.Length, last = -1;
        for (var i = 0; i < (closed ? n + 1 : n); i++)
        {
            var here = p[i % n];
            var before = closed || i > 0 ? (here - p[(i + n - 1) % n]).Normalized() : Vector2.Zero;
            var after = closed || i < n - 1 ? (p[(i + 1) % n] - here).Normalized() : Vector2.Zero;
            if (before == Vector2.Zero) before = after;
            if (after == Vector2.Zero) after = before;
            var middle = (before + after).Normalized();
            var cos = middle.Dot(before);
            if (cos > Limit)
            {
                var side = new Vector2(-middle.Y, middle.X) * (half / cos);
                last = Pair(here, side, last);
                continue;
            }
            Pair(here, new Vector2(-before.Y, before.X) * half, last);
            Joint(here, half, color);
            last = Pair(here, new Vector2(-after.Y, after.X) * half, -1);
        }

        int Pair(Vector2 at, Vector2 side, int previous)
        {
            var first = _points.Count;
            Point(at + side, color, false);
            Point(at - side, color, false);
            if (previous >= 0)
            {
                Triangle(previous, first, first + 1);
                Triangle(previous, first + 1, previous + 1);
            }
            return first;
        }
    }

    private void Joint(Vector2 at, float half, Color color)
    {
        const int sides = 10;
        var first = _points.Count;
        for (var i = 0; i < sides; i++) Point(at + Vector2.Right.Rotated(i * Mathf.Tau / sides) * half, color, false);
        for (var i = 2; i < sides; i++) Triangle(first, first + i - 1, first + i);
    }

    private void Dashed(ReadOnlySpan<Vector2> p, float half, Color color)
    {
        Span<Vector2> piece = stackalloc Vector2[2];
        var k = 0;
        var rest = _dash[0] * Factor;
        for (var i = 0; i + 1 < p.Length; i++)
        {
            var way = p[i + 1] - p[i];
            var length = way.Length();
            for (float at = 0; at < length;)
            {
                var step = Math.Min(rest, length - at);
                if (k % 2 == 0)
                {
                    piece[0] = p[i] + way * (at / length);
                    piece[1] = p[i] + way * ((at + step) / length);
                    Band(piece, false, half, color);
                }
                at += step;
                rest -= step;
                if (rest > 1e-3f) continue;
                k++;
                rest = _dash[k % _dash.Length] * Factor;
            }
        }
    }

    /// <summary>What End handed over has been drawn, so Picture shows it. The game may step several times between two frames.</summary>
    public bool Drawn => Engine.GetFramesDrawn() > _handedOver;
    private int _handedOver;

    private static Color Of(in Rgba c) => new(c.R, c.G, c.B, c.A);
    private Color Faded(Color c) => c with { A = c.A * _s.Alpha };

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
    {
        var first = _points.Count;
        Point(a, color, false);
        Point(b, color, false);
        Point(c, color, false);
        Point(d, color, false);
        Triangle(first, first + 1, first + 2);
        Triangle(first, first + 2, first + 3);
    }

    private void Point(Vector2 p, Color c, bool fade = true)
    {
        _points.Add(p);
        _colors.Add(fade ? Faded(c) : c);
        _uvs.Add(_letters.White);
    }

    private void Triangle(int a, int b, int c)
    {
        if (_orders.Count == 0 || _orders[^1].Clip != _s.Clip) _orders.Add(new Order(_s.Clip, _indices.Count, 0));
        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
        CollectionsMarshal.AsSpan(_orders)[^1].Count += 3;
    }

    // ---------- Text ----------

    /// <summary>Signs the font lacks, in ems.</summary>
    private const float Subscript = 0.62f, SubscriptWidth = 0.65f * Subscript, InfinityWidth = 0.8f, ThinSpace = 0.2f, Space = 0.65f;

    private float Advance(char c) => c switch
    {
        '₂' or '₄' => SubscriptWidth, '∞' => InfinityWidth, '\u2009' => ThinSpace,
        _ => _letters.Find(c, false, out var glyph) ? glyph.Advance : Space,
    };

    /// <summary>The font of the displays has this letter.</summary>
    internal bool Knows(char c) => _letters.Find(c, false, out _);

    /// <summary>Width in units of the page.</summary>
    public double MeasureText(string text)
    {
        float width = 0;
        foreach (var c in text) width += Advance(c);
        return width * FontSize;
    }

    /// <summary>One line of text; y is its middle (textBaseline "middle"), or the base line.</summary>
    public void FillText(string text, double x, double y)
    {
        x -= Align switch { TextAlign.Center => MeasureText(text) / 2, TextAlign.Right => MeasureText(text), _ => 0 };
        if (!OnBaseline) y += FontSize * (_letters.Ascent - _letters.Descent) / 2;
        var color = Faded(_s.Fill);
        foreach (var c in text)
        {
            if (c is '₂' or '₄') Letter((char)(c - '₀' + '0'), x, y + FontSize * 0.16, FontSize * Subscript, false, color);
            else if (c == '∞') Letter('8', x + FontSize * 0.04, y - FontSize * 0.66, FontSize, true, color);
            else Letter(c, x, y, FontSize, false, color);
            x += Advance(c) * FontSize;
        }
    }

    /// <param name="c">Sign; one the font lacks leaves a gap.</param>
    /// <param name="x">Left end of the base line.</param>
    /// <param name="y">Base line.</param>
    /// <param name="size">In units of the page.</param>
    /// <param name="lying">Turned to the right by a quarter.</param>
    /// <param name="color">Final colour.</param>
    private void Letter(char c, double x, double y, double size, bool lying, Color color)
    {
        if (!_letters.Find(c, FontBold, out var glyph)) return;
        var first = _points.Count;
        for (var i = 0; i < 4; i++)
        {
            var corner = new Vector2(i is 1 or 2 ? 1 : 0, i >= 2 ? 1 : 0);
            var p = (glyph.Offset + glyph.Size * corner) * (float)size;
            if (lying) p = new Vector2(-p.Y, p.X);
            _points.Add(Pixel(x + p.X, y + p.Y));
            _colors.Add(color);
            _uvs.Add(glyph.Uv.Position + glyph.Uv.Size * corner);
        }
        Triangle(first, first + 1, first + 2);
        Triangle(first, first + 2, first + 3);
    }
}
