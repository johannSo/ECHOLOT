using System.Security.Cryptography;

namespace Echolot.Core.Crew;

/// <summary>
/// Port of src/crew/hash.ts: mark of a key for coming back (CREW.md 7.4), 12 characters from SHA-256. The
/// browser version calculates SHA-256 itself, because a page without https has none.
/// </summary>
public static class Marks
{
    private const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz0123456789";
    private const int Length = 12;

    /// <summary>12 characters from random or hashed numbers.</summary>
    public static string Word(IReadOnlyList<int> numbers)
    {
        Span<char> word = stackalloc char[Length];
        for (var i = 0; i < Length; i++) word[i] = Letters[numbers[i] % Letters.Length];
        return new string(word);
    }

    public static string MarkOf(string key)
    {
        var hash = Sha("echolot|" + key);
        var numbers = new int[Length];
        for (var i = 0; i < Length; i++) numbers[i] = (hash[2 * i] << 8) | hash[2 * i + 1];
        return Word(numbers);
    }

    /// <summary>SHA-256 of the lower bytes of the characters, as in the browser version.</summary>
    internal static byte[] Sha(string text) => SHA256.HashData([.. text.Select(c => (byte)c)]);
}
