using System.Text.RegularExpressions;

namespace Echolot.Core.Ui;

/// <summary>Part of a text: plain, or the name of a key that is drawn in a frame. A key stays on one line with the word after it.</summary>
public readonly record struct TextPiece(string Text, bool Key);

/// <summary>Where a piece of text stands in its line.</summary>
public readonly record struct TextRun(string Text, bool Key, double X, double Width);

public sealed record FlowLine(IReadOnlyList<TextRun> Runs, double Width, bool HasKey);

/// <summary>Widths of texts, from the font of the display or from a test.</summary>
public interface ITextMeasure
{
    double Text(string text);
    /// <summary>Width of a key with its frame and margins.</summary>
    double Key(string name);
}

/// <summary>Ports the text helpers of src/ui/ui.ts (rich, split) and does the line breaks that the browser did.</summary>
public static partial class RichText
{
    [GeneratedRegex(@"(^|\s)([A-ZÄÖÜ0-9]{1,6}) {2}(?=\S)")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"[^.!?…]+[.!?…]+[""“”»]?\s*|[^.!?…]+\z")]
    private static partial Regex Sentence();

    /// <summary>"F  Öffnen" or "… dann T  Reiseflug": capitals followed by two spaces become a key.</summary>
    public static List<TextPiece> Parse(string text)
    {
        var pieces = new List<TextPiece>();
        var i = 0;
        foreach (Match m in KeyPattern().Matches(text))
        {
            var start = m.Index + m.Groups[1].Length;
            if (start > i) pieces.Add(new TextPiece(text[i..start], false));
            pieces.Add(new TextPiece(KeyNames.InText(m.Groups[2].Value), true));
            i = m.Index + m.Length;
        }
        if (i < text.Length) pieces.Add(new TextPiece(text[i..], false));
        return pieces;
    }

    /// <summary>Breaks a text into lines. balanced = lines of about the same length, as few as possible (text-wrap: balance).</summary>
    public static List<FlowLine> Layout(string text, double width, ITextMeasure measure, bool rich = true, bool balanced = false) =>
        Layout(rich ? Parse(text) : [new TextPiece(text, false)], width, measure, balanced);

    public static List<FlowLine> Layout(List<TextPiece> pieces, double width, ITextMeasure measure, bool balanced = false)
    {
        var words = Words(pieces, measure);
        CutLong(words, width, measure);
        var space = measure.Text(" ");
        var limit = width;
        if (balanced && words.Count > 1)
        {
            var lines = Count(words, space, width);
            double low = 0, high = width;
            while (lines > 1 && high - low > 0.5)
            {
                var middle = (low + high) / 2;
                if (Fits(words, middle) && Count(words, space, middle) == lines) high = middle;
                else low = middle;
            }
            limit = high;
        }
        return Build(words, space, limit, measure);
    }

    private readonly record struct Word(string? Key, string Text, double KeyWidth, double Width);

    private static List<Word> Words(List<TextPiece> pieces, ITextMeasure measure)
    {
        var words = new List<Word>();
        string? key = null;
        foreach (var piece in pieces)
        {
            if (piece.Key)
            {
                if (key is not null) words.Add(new Word(key, "", measure.Key(key), measure.Key(key)));
                key = piece.Text;
                continue;
            }
            // Only the plain space separates words; a protected one holds them together.
            foreach (var part in piece.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var keyWidth = key is null ? 0 : measure.Key(key);
                var word = key is null ? part : Fmt.Nbsp + part;
                words.Add(new Word(key, word, keyWidth, keyWidth + measure.Text(word)));
                key = null;
            }
        }
        if (key is not null) words.Add(new Word(key, "", measure.Key(key), measure.Key(key)));
        return words;
    }

    /// <summary>Words wider than a line (file names, addresses) are cut where the line ends.</summary>
    private static void CutLong(List<Word> words, double width, ITextMeasure measure)
    {
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i];
            if (w.Width <= width || w.Key is not null || w.Text.Length < 2) continue;
            var n = w.Text.Length - 1;
            while (n > 1 && measure.Text(w.Text[..n]) > width) n--;
            words[i] = new Word(null, w.Text[..n], 0, measure.Text(w.Text[..n]));
            words.Insert(i + 1, new Word(null, w.Text[n..], 0, measure.Text(w.Text[n..])));
        }
    }

    private static bool Fits(List<Word> words, double width)
    {
        foreach (var w in words) if (w.Width > width) return false;
        return true;
    }

    private static int Count(List<Word> words, double space, double width)
    {
        int lines = 1;
        double x = 0;
        foreach (var w in words)
        {
            if (x > 0 && x + space + w.Width > width)
            {
                lines++;
                x = 0;
            }
            x += (x > 0 ? space : 0) + w.Width;
        }
        return lines;
    }

    private static List<FlowLine> Build(List<Word> words, double space, double width, ITextMeasure measure)
    {
        var lines = new List<FlowLine>();
        var runs = new List<TextRun>();
        var plain = "";
        double plainX = 0, x = 0;
        var hasKey = false;

        void Flush()
        {
            if (plain.Length > 0) runs.Add(new TextRun(plain, false, plainX, measure.Text(plain)));
            plain = "";
        }

        void EndLine()
        {
            Flush();
            if (runs.Count == 0) return;
            lines.Add(new FlowLine(runs.ToArray(), runs[^1].X + runs[^1].Width, hasKey));
            runs.Clear();
            hasKey = false;
            x = 0;
        }

        foreach (var w in words)
        {
            if (x > 0 && x + space + w.Width > width) EndLine();
            var gap = x > 0 ? space : 0;
            if (w.Key is not null)
            {
                Flush();
                runs.Add(new TextRun(w.Key, true, x + gap, w.KeyWidth));
                hasKey = true;
                plainX = x + gap + w.KeyWidth;
                plain = w.Text;
            }
            else if (plain.Length == 0)
            {
                plainX = x + gap;
                plain = w.Text;
            }
            else plain += " " + w.Text;
            x += gap + w.Width;
        }
        EndLine();
        return lines;
    }

    /// <summary>Splits a subtitle into pages of at most two lines, preferably at the end of a sentence.</summary>
    public static List<string> Pages(string text, int max = 96)
    {
        text = text.Trim();
        if (text.Length <= max) return [text];
        var pages = new List<string>();
        var current = "";

        void Add(string s)
        {
            if ((current + s).Trim().Length <= max)
            {
                current += s;
                return;
            }
            if (current.Trim().Length > 0) pages.Add(current.Trim());
            current = s;
        }

        var sentences = Sentence().Matches(text).Select(m => m.Value).ToList();
        if (sentences.Count == 0) sentences.Add(text);
        foreach (var sentence in sentences)
        {
            var rest = sentence.Trim();
            if (rest.Length <= max)
            {
                Add(sentence);
                continue;
            }
            // A long sentence: at commas, otherwise between words, in parts of about the same length.
            var aim = rest.Length / Math.Ceiling(rest.Length / (double)max);
            while (rest.Length > max)
            {
                var cut = -1;
                for (var i = 0; i < Math.Min(max, rest.Length); i++)
                {
                    if (rest[i] is ',' or ':' or ';' && i + 1 < rest.Length && rest[i + 1] == ' ' && i > aim * 0.55) cut = i + 1;
                }
                if (cut < 0) cut = rest.LastIndexOf(' ', (int)Math.Min(max, aim + 10));
                // Differs from the original, which would never end here: a word longer than a page is cut.
                if (cut <= 0) cut = max;
                Add(rest[..cut] + " ");
                rest = rest[cut..].Trim();
            }
            Add(rest + " ");
        }
        if (current.Trim().Length > 0) pages.Add(current.Trim());
        return pages;
    }
}
