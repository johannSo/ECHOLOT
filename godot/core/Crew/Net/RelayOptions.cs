using System.Net;

namespace Echolot.Core.Crew.Net;

/// <summary>Where a <see cref="Relay"/> listens and how much it stands (CREW.md 3.7). The defaults are those of the game at home.</summary>
public sealed record RelayOptions
{
    /// <summary>Addresses to listen on. At home every own private address and 127.0.0.1, with the same port.</summary>
    public required IReadOnlyList<IPEndPoint> Listen { get; init; }

    /// <summary>
    /// Server mode: the address players use, for example https://relay.example.com. Only requests with this Host and this Origin are
    /// let in. Null = at home: the Host has to be the address the request arrived at.
    /// </summary>
    public Uri? PublicUrl { get; init; }

    /// <summary>
    /// Reverse proxies whose X-Forwarded-For is believed. From everybody else the header is ignored, otherwise anybody could write a
    /// new address into it for every attempt.
    /// </summary>
    public IReadOnlyList<IPNetwork> Proxies { get; init; } = [];

    public int MaxConnections { get; init; } = 32;
    /// <summary>Per computer other than this one, so that one alone cannot take all places.</summary>
    public int MaxPerAddress { get; init; } = 8;
    /// <summary>Places kept free for this computer.</summary>
    public int KeptForMyself { get; init; } = 4;
    /// <summary>
    /// Joins into a room that does not exist, per minute and address; then nobody new from there gets in for the rest of the minute, so
    /// that codes cannot be guessed. 0 = no limit.
    /// </summary>
    public int EmptyJoinsPerMinute { get; init; }

    /// <summary>Limits of a relay that everybody can reach.</summary>
    public static RelayOptions Server(IPEndPoint listen, Uri publicUrl, IReadOnlyList<IPNetwork> proxies) => new()
    {
        Listen = [listen], PublicUrl = publicUrl, Proxies = proxies, MaxConnections = 128, KeptForMyself = 0, EmptyJoinsPerMinute = 10,
    };
}
