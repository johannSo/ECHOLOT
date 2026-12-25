using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// All letters of one font, plain and bold, in one picture, so that text can be drawn as triangles together with everything
/// else. Godot's own text costs 20 to 40 µs per line, which adds up on a display with sixty of them.
/// </summary>
public sealed class GlyphAtlas
{
    public readonly record struct Glyph(Rect2 Uv, Vector2 Offset, Vector2 Size, float Advance);

    /// <summary>Size of the letters in the picture, in pixels. Smaller text reads its mip levels.</summary>
    private const int Pixels = 48, Gap = 6, Width = 1024;
    private const string Extra = "ÄÖÜäöüß°²·×–−…„“”‚‘’€";

    private readonly Dictionary<char, Glyph>[] _glyphs = [[], []];

    public Texture2D Picture { get; }
    /// <summary>Inside a full pixel: for shapes without letters.</summary>
    public Vector2 White { get; }
    /// <summary>In ems.</summary>
    public float Ascent { get; }
    public float Descent { get; }

    public GlyphAtlas(FontFile font, float embolden)
    {
        var server = TextServerManager.GetPrimaryInterface();
        var size = new Vector2I(Pixels, 0);
        Ascent = font.GetAscent(100) / 100;
        Descent = font.GetDescent(100) / 100;
        var letters = new List<char>();
        for (var c = '!'; c <= '~'; c++) letters.Add(c);
        letters.AddRange(Extra);

        var bold = new FontVariation { BaseFont = font, VariationEmbolden = embolden };
        var cut = new List<(int Style, char C, Image Picture, Rect2I From, Vector2 Offset, float Advance)>();
        for (var style = 0; style < 2; style++)
        {
            var rid = (style == 0 ? (Font)font : bold).GetRids()[0];
            foreach (var c in letters)
            {
                var index = server.FontGetGlyphIndex(rid, Pixels, c, 0);
                if (index == 0) continue;
                server.FontRenderGlyph(rid, size, index);
                var page = server.FontGetGlyphTextureIdx(rid, size, index);
                if (page < 0) continue;
                var uv = server.FontGetGlyphUVRect(rid, size, index);
                // The browser makes letters bold without moving them apart, so both styles share the advance.
                var advance = font.GetStringSize(c.ToString(), HorizontalAlignment.Left, -1, 100).X / 100;
                cut.Add((style, c, server.FontGetTextureImage(rid, size, page), new Rect2I((Vector2I)uv.Position, (Vector2I)uv.Size), server.FontGetGlyphOffset(rid, size, index), advance));
            }
        }

        // Rows of letters
        int x = Gap + 8, y = Gap, row = 8;
        var places = new Vector2I[cut.Count];
        for (var i = 0; i < cut.Count; i++)
        {
            var need = cut[i].From.Size;
            if (x + need.X + Gap > Width)
            {
                (x, y) = (Gap, y + row + Gap);
                row = 0;
            }
            places[i] = new Vector2I(x, y);
            x += need.X + Gap;
            row = Math.Max(row, need.Y);
        }
        var height = Mathf.NearestPo2(y + row + Gap);
        var image = Image.CreateEmpty(Width, height, false, Image.Format.Rgba8);
        image.Fill(new Color(1, 1, 1, 0));
        image.FillRect(new Rect2I(0, 0, 8, 8), Colors.White);
        White = new Vector2(3f / Width, 3f / height);
        for (var i = 0; i < cut.Count; i++)
        {
            var (style, c, page, from, offset, advance) = cut[i];
            for (var py = 0; py < from.Size.Y; py++)
            {
                for (var px = 0; px < from.Size.X; px++)
                {
                    var alpha = page.GetPixel(from.Position.X + px, from.Position.Y + py).A;
                    if (alpha > 0) image.SetPixel(places[i].X + px, places[i].Y + py, new Color(1, 1, 1, alpha));
                }
            }
            var scale = new Vector2(1f / Width, 1f / height);
            _glyphs[style][c] = new Glyph(new Rect2(places[i] * scale, from.Size * scale), offset / Pixels, (Vector2)from.Size / Pixels, advance);
        }
        image.GenerateMipmaps();
        Picture = ImageTexture.CreateFromImage(image);
    }

    public bool Find(char c, bool bold, out Glyph glyph) => _glyphs[bold ? 1 : 0].TryGetValue(c, out glyph);
}
