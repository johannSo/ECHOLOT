using System.Globalization;

namespace Echolot.Core.Crew;

/// <summary>
/// Canonical composition (NFC) of Unicode text, for names that come from other computers: "e" and an accent become one character.
/// The game runs without the globalisation data of the system (InvariantGlobalization), and there string.Normalize changes nothing.
/// </summary>
internal static class Nfc
{
    // Hangul is composed by calculation: first consonant, vowel, last consonant.
    private const int HangulBase = 0xAC00, LBase = 0x1100, VBase = 0x1161, TBase = 0x11A7, LCount = 19, VCount = 21, TCount = 28;
    private const int HangulCount = LCount * VCount * TCount;

    private sealed class Tables
    {
        public readonly Dictionary<int, int[]> Parts = [];
        public readonly Dictionary<(int, int), int> Pairs = [];
        /// <summary>Order in which marks stand behind their letter.</summary>
        public readonly Dictionary<int, int> Classes = [];
    }

    private static readonly Lazy<Tables> Data = new(Read);

    private static Tables Read()
    {
        var t = new Tables();
        using var stream = typeof(Nfc).Assembly.GetManifestResourceStream("nfc.txt") ?? throw new InvalidOperationException("nfc.txt is not embedded");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var words = line.Split(' ');
            switch (words[0])
            {
                case "d": t.Parts[Hex(words[1])] = [.. words[2..].Select(w => Hex(w))]; break;
                case "p": t.Pairs[(Hex(words[1]), Hex(words[2]))] = Hex(words[3]); break;
                case "c":
                    foreach (var range in words[2..])
                    {
                        var ends = range.Split('-');
                        for (var c = Hex(ends[0]); c <= Hex(ends[^1]); c++) t.Classes[c] = int.Parse(words[1], CultureInfo.InvariantCulture);
                    }
                    break;
            }
        }
        return t;
    }

    private static int Hex(ReadOnlySpan<char> text) => int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    /// <summary>Characters of the composed text. Halves of characters stay as they are.</summary>
    public static List<int> Compose(string text)
    {
        var characters = new List<int>(text.Length);
        var plain = true;
        for (var i = 0; i < text.Length; i++)
        {
            int c = text[i];
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) c = char.ConvertToUtf32(text[i], text[++i]);
            characters.Add(c);
            // Below the first accent nothing can change.
            plain &= c < 0x300;
        }
        return plain ? characters : Join(Sort(Split(characters)));
    }

    private static List<int> Split(List<int> characters)
    {
        var parts = new List<int>(characters.Count * 2);
        foreach (var c in characters)
        {
            var s = c - HangulBase;
            if (s is >= 0 and < HangulCount)
            {
                parts.Add(LBase + s / (VCount * TCount));
                parts.Add(VBase + s % (VCount * TCount) / TCount);
                if (s % TCount > 0) parts.Add(TBase + s % TCount);
            }
            else if (Data.Value.Parts.TryGetValue(c, out var split)) parts.AddRange(split);
            else parts.Add(c);
        }
        return parts;
    }

    private static int ClassOf(int c) => Data.Value.Classes.GetValueOrDefault(c);

    /// <summary>Puts marks behind a letter into their order; marks of the same class stay as they stand.</summary>
    private static List<int> Sort(List<int> parts)
    {
        for (var i = 1; i < parts.Count; i++)
        {
            var c = parts[i];
            var order = ClassOf(c);
            if (order == 0) continue;
            var k = i;
            while (k > 0 && ClassOf(parts[k - 1]) > order)
            {
                parts[k] = parts[k - 1];
                k--;
            }
            parts[k] = c;
        }
        return parts;
    }

    private static List<int> Join(List<int> parts)
    {
        var joined = new List<int>(parts.Count);
        int start = -1, last = 0;
        foreach (var c in parts)
        {
            var order = ClassOf(c);
            // A mark of the same or a higher class in between keeps the two apart.
            var free = start >= 0 && (joined.Count - 1 == start || (last < order && last != 0));
            if (free && Pair(joined[start], c) is { } one)
            {
                joined[start] = one;
                continue;
            }
            if (order == 0) start = joined.Count;
            last = order;
            joined.Add(c);
        }
        return joined;
    }

    private static int? Pair(int a, int b)
    {
        int l = a - LBase, v = b - VBase, s = a - HangulBase, t = b - TBase;
        if (l is >= 0 and < LCount && v is >= 0 and < VCount) return HangulBase + (l * VCount + v) * TCount;
        if (s is >= 0 and < HangulCount && s % TCount == 0 && t is > 0 and < TCount) return a + t;
        return Data.Value.Pairs.TryGetValue((a, b), out var one) ? one : null;
    }
}
