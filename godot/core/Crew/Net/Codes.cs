using System.Security.Cryptography;

namespace Echolot.Core.Crew.Net;

/// <summary>Port of the codes in src/crew/net/transport.ts: five letters that a friend types in.</summary>
public static class Codes
{
    /// <summary>Without I, L, O, 0 and 1.</summary>
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int Length = 5;

    public static bool Valid(string? code)
    {
        if (code?.Length != Length) return false;
        foreach (var c in code) if (!Alphabet.Contains(c)) return false;
        return true;
    }

    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);

    /// <summary>Name of the room at the relay.</summary>
    public static string RoomOf(string code) => "crew-" + code.ToLowerInvariant();
}
