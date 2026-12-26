using System.Net.Sockets;
using System.Text;

namespace Echolot.Core.Crew.Net;

/// <summary>Head of an HTTP request, read by hand: the relay needs nothing else of HTTP than the handshake of a WebSocket.</summary>
internal sealed class HttpRequest
{
    private const int MaxHead = 8192;

    private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);

    public string Method { get; private init; } = "";
    public string Path { get; private init; } = "";
    /// <summary>What came behind the head already.</summary>
    public byte[] Rest { get; private set; } = [];

    public string? this[string name] => _headers.GetValueOrDefault(name);

    public bool Is(string name, string value) => value.Equals(this[name], StringComparison.OrdinalIgnoreCase);

    /// <summary>Null = the other side has hung up, or what it says is no request.</summary>
    public static async Task<HttpRequest?> Read(Socket socket, CancellationToken stop)
    {
        var buffer = new byte[MaxHead];
        var length = 0;
        while (length < MaxHead)
        {
            var n = await socket.ReceiveAsync(buffer.AsMemory(length), SocketFlags.None, stop);
            if (n == 0) return null;
            var from = Math.Max(0, length - 3);
            length += n;
            var end = buffer.AsSpan(from, length - from).IndexOf("\r\n\r\n"u8);
            if (end < 0) continue;
            var request = Parse(Encoding.Latin1.GetString(buffer, 0, from + end));
            if (request is not null) request.Rest = buffer[(from + end + 4)..length];
            return request;
        }
        return null;
    }

    private static HttpRequest? Parse(string head)
    {
        var lines = head.Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return null;
        var request = new HttpRequest { Method = first[0], Path = first[1] };
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':');
            if (colon <= 0) return null;
            var name = lines[i][..colon];
            var value = lines[i][(colon + 1)..].Trim();
            if (request._headers.TryAdd(name, value)) continue;
            // Several proxies may each add their own line; everything else twice is a trick.
            if (!name.Equals("X-Forwarded-For", StringComparison.OrdinalIgnoreCase)) return null;
            request._headers[name] += "," + value;
        }
        return request;
    }
}
