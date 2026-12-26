using System.Globalization;
using System.Text;

namespace Echolot.Core.Crew;

public static partial class Check
{
    /// <summary>
    /// Name without control characters, invisible ones and those that turn the direction of writing, 1 to 16 characters; null = not
    /// usable. Show it only as plain text, never as markup.
    /// </summary>
    public static string? CleanName(string? text)
    {
        if (text is not { Length: <= 200 }) return null;
        var clean = new List<int>();
        foreach (var c in Nfc.Compose(text))
        {
            var kind = CharUnicodeInfo.GetUnicodeCategory(c);
            if (kind is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) continue;
            // Several spaces count as one, and none at the beginning.
            if (kind != UnicodeCategory.SpaceSeparator) clean.Add(c);
            else if (clean.Count > 0 && clean[^1] != ' ') clean.Add(' ');
        }
        var name = new StringBuilder();
        foreach (var c in clean.Take(16)) name.Append(char.ConvertFromUtf32(c));
        return name.ToString().TrimEnd(' ') is { Length: > 0 } done ? done : null;
    }
}
