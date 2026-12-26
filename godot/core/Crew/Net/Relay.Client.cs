using System.Buffers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Echolot.Core.Crew.Net;

public sealed partial class Relay
{
    [GeneratedRegex("^crew-[a-z0-9]{5}\\z")] private static partial Regex RoomName { get; }
    [GeneratedRegex("^[A-Za-z0-9_-]{16,64}\\z")] private static partial Regex KeyName { get; }

    /// <summary>The game needs far less. Without a limit of its own a state could be too deep for those who get it, wrapped once more.</summary>
    private static readonly JsonReaderOptions NotTooDeep = new() { MaxDepth = 32 };

    private static readonly byte[] BeatFrame = Frame(1, "{}"u8);
    private static readonly byte[] PingFrame = Frame(9, []);

    private static byte[] Frame(int op, ReadOnlySpan<byte> body)
    {
        var frame = new byte[Head(body.Length) + body.Length];
        WriteHead(frame, op, body.Length);
        body.CopyTo(frame.AsSpan(Head(body.Length)));
        return frame;
    }

    private static int Head(int length) => length < 126 ? 2 : length < 65536 ? 4 : 10;

    private static void WriteHead(Span<byte> to, int op, int length)
    {
        to[0] = (byte)(0x80 | op);
        if (length < 126)
        {
            to[1] = (byte)length;
        }
        else if (length < 65536)
        {
            to[1] = 126;
            to[2] = (byte)(length >> 8);
            to[3] = (byte)length;
        }
        else
        {
            to[1] = 127;
            to[2..6].Clear();
            to[6] = (byte)(length >> 24);
            to[7] = (byte)(length >> 16);
            to[8] = (byte)(length >> 8);
            to[9] = (byte)length;
        }
    }

    /// <summary>
    /// One connection. Read runs in one task, Write in another; at most one send is under way, and what changes meanwhile is only
    /// remembered as "changed", so a slow reader costs no memory. Everything but the two loops is called inside the gate.
    /// </summary>
    private sealed class Client(Relay relay, Socket socket, string from, string? wide, bool mine)
    {
        private readonly SemaphoreSlim _work = new(0, 1);
        private readonly HashSet<string> _changed = [];
        private readonly byte[] _in = new byte[MaxFrame + 8];
        private byte[]? _pong;
        private bool _beat, _ping, _greet;
        private int? _code;
        private double _left = Burst;
        private long _last = Now, _sent;

        public string From => from;
        public string? Wide => wide;
        /// <summary>From this computer.</summary>
        public bool Mine => mine;
        public string Id = "";
        public string? Room;
        /// <summary>Newest state as it came, JSON in UTF-8.</summary>
        public byte[] Data = Empty;
        public bool Shut;
        public long Seen = Now;
        public readonly long Born = Now;

        private void Wake()
        {
            // At most one wish is remembered; somebody else may have woken the writer in the same moment.
            try
            {
                if (_work.CurrentCount == 0) _work.Release();
            }
            catch (SemaphoreFullException)
            {
            }
        }

        public void Greet(Dictionary<string, Client> room)
        {
            _greet = true;
            foreach (var id in room.Keys) if (id != Id) _changed.Add(id);
            Wake();
        }

        public void Mark(string id)
        {
            _changed.Add(id);
            // Somebody floods the room with new faces while this one does not read.
            if (_changed.Count > 64) Drop();
            else Wake();
        }

        public void Beat(bool ping)
        {
            _beat = true;
            _ping |= ping;
            Wake();
        }

        /// <summary>Says why and ends; the socket is closed after the last message, at the latest after a second.</summary>
        public void Close(int code)
        {
            if (Shut) return;
            _code = code;
            relay.Gone(this);
            Wake();
            _ = DropLater();
        }

        private async Task DropLater()
        {
            await Task.Delay(1000);
            Drop();
        }

        /// <summary>Ends at once.</summary>
        public void Drop() => socket.Dispose();

        /// <summary>The other side has hung up: ends the writer.</summary>
        public void Finish()
        {
            lock (relay._gate)
            {
                relay.Gone(this);
                Wake();
            }
        }

        private void Fail(int code)
        {
            lock (relay._gate) Close(code);
        }

        // ---------- Out ----------

        public async Task Write()
        {
            var buffer = new ArrayBufferWriter<byte>(1024);
            try
            {
                while (true)
                {
                    await _work.WaitAsync();
                    // Up to 30 times a second, newest states only.
                    var wait = FlushMs - (Now - _sent);
                    if (wait > 0 && !Shut) await Task.Delay((int)wait);
                    buffer.ResetWrittenCount();
                    bool last;
                    lock (relay._gate)
                    {
                        Collect(buffer);
                        last = Shut;
                    }
                    if (buffer.WrittenCount > 0) await SendAll(socket, buffer.WrittenMemory, CancellationToken.None);
                    if (!last) continue;
                    socket.Shutdown(SocketShutdown.Send);
                    return;
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                // Gone; the reader notices it as well.
            }
        }

        private void Collect(ArrayBufferWriter<byte> to)
        {
            if (!Shut && (_greet || _changed.Count > 0)) States(to);
            else if (!Shut && _beat) to.Write(BeatFrame);
            if (!Shut && _ping) to.Write(PingFrame);
            if (!Shut && _pong is { } pong) to.Write(Frame(10, pong));
            _beat = _ping = false;
            _pong = null;
            if (_code is { } code) to.Write(Frame(8, [(byte)(code >> 8), (byte)code]));
            _code = null;
        }

        private void States(ArrayBufferWriter<byte> to)
        {
            var room = relay._rooms.GetValueOrDefault(Room!);
            // Length first, it stands in front.
            var length = (_greet ? "{\"w\":\"\",\"s\":{}}".Length + Id.Length : "{\"s\":{}}".Length) + Math.Max(0, _changed.Count - 1);
            foreach (var id in _changed) length += id.Length + 3 + (room?.GetValueOrDefault(id)?.Data.Length ?? 4);
            WriteHead(to.GetSpan(Head(length)), 1, length);
            to.Advance(Head(length));
            if (_greet)
            {
                to.Write("{\"w\":\""u8);
                Encoding.ASCII.GetBytes(Id, to);
                to.Write("\",\"s\":{"u8);
            }
            else
            {
                to.Write("{\"s\":{"u8);
            }
            var first = true;
            foreach (var id in _changed)
            {
                to.Write(first ? "\""u8 : ",\""u8);
                first = false;
                Encoding.ASCII.GetBytes(id, to);
                to.Write("\":"u8);
                to.Write(room?.GetValueOrDefault(id)?.Data ?? "null"u8);
            }
            to.Write("}}"u8);
            _greet = false;
            _changed.Clear();
            _sent = Now;
        }

        // ---------- In ----------

        /// <summary>Until the other side hangs up or does something it must not do.</summary>
        public async Task Read(byte[] rest)
        {
            // What came with the handshake may be more than one frame can be.
            for (var at = 0; at < rest.Length && !Shut;)
            {
                var n = Math.Min(rest.Length - at, _in.Length - _used);
                rest.AsSpan(at, n).CopyTo(_in.AsSpan(_used));
                at += n;
                _used += n;
                Take();
            }
            while (!Shut)
            {
                var n = await socket.ReceiveAsync(_in.AsMemory(_used), SocketFlags.None);
                if (n == 0) return;
                _used += n;
                Take();
            }
        }

        private int _used;

        /// <summary>Every whole frame in the buffer; the buffer is large enough for the largest one allowed.</summary>
        private void Take()
        {
            Seen = Now;
            var at = 0;
            while (!Shut && _used - at >= 2)
            {
                var b = _in.AsSpan(at, _used - at);
                int op = b[0] & 15, length = b[1] & 127, head = 2;
                if ((b[0] & 0x70) != 0 || (b[1] & 0x80) == 0 || op is not (0 or 1 or 2 or 8 or 9 or 10) || (op > 7 && length > 125))
                {
                    Fail(1002);
                    return;
                }
                // No pieces, no binary data.
                if ((b[0] & 0x80) == 0 || op is 0 or 2)
                {
                    Fail(1003);
                    return;
                }
                if (length == 126)
                {
                    if (b.Length < 4) break;
                    length = b[2] << 8 | b[3];
                    head = 4;
                }
                if (length > MaxFrame || (b[1] & 127) == 127)
                {
                    Fail(1009);
                    return;
                }
                if (b.Length < head + 4 + length) break;
                var now = Now;
                _left = Math.Min(Burst, _left + (now - _last) / 1000.0 * Rate);
                _last = now;
                if (--_left < 0)
                {
                    Fail(1008);
                    return;
                }
                var mask = b.Slice(head, 4);
                var body = b.Slice(head + 4, length);
                for (var i = 0; i < length; i++) body[i] ^= mask[i & 3];
                at += head + 4 + length;
                Handle(op, body);
            }
            _in.AsSpan(at, _used - at).CopyTo(_in);
            _used -= at;
        }

        private void Handle(int op, ReadOnlySpan<byte> body)
        {
            if (op == 8)
            {
                Fail(1000);
            }
            else if (op == 9)
            {
                lock (relay._gate)
                {
                    _pong = body.ToArray();
                    Wake();
                }
            }
            else if (op == 1 && (Utf8.IsValid(body) ? Message(body) : 1007) is { } code)
            {
                Fail(code);
            }
        }

        /// <summary>Null = all right, otherwise the code to close with.</summary>
        private int? Message(ReadOnlySpan<byte> text)
        {
            try
            {
                var json = new Utf8JsonReader(text, NotTooDeep);
                json.Read();
                if (json.TokenType != JsonTokenType.StartObject)
                {
                    json.Skip();
                    json.Read();
                    return 1008;
                }
                string? room = null, key = null;
                bool leaves = false, odd = false;
                (int From, int To) state = default;
                while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
                {
                    var name = json.ValueTextEquals("j"u8) ? 'j' : json.ValueTextEquals("k"u8) ? 'k' : json.ValueTextEquals("p"u8) ? 'p' : json.ValueTextEquals("l"u8) ? 'l' : ' ';
                    json.Read();
                    var from = (int)json.TokenStartIndex;
                    switch (name)
                    {
                        case 'j' when json.TokenType == JsonTokenType.String:
                            room = Plain(ref json);
                            break;
                        case 'k':
                            key = json.TokenType == JsonTokenType.String ? Plain(ref json) : null;
                            odd |= key is null;
                            break;
                        case 'p' when json.TokenType == JsonTokenType.StartObject:
                            json.Skip();
                            state = (from, (int)json.BytesConsumed);
                            break;
                        case 'l' when json.TokenType == JsonTokenType.Number:
                            leaves = json.TryGetInt32(out var one) && one == 1;
                            break;
                        default:
                            json.Skip();
                            break;
                    }
                }
                // Nothing may stand behind the object; Read throws if something does.
                json.Read();
                if (room is not null && Room is null) return odd || !RoomName.IsMatch(room) || (key is not null && !KeyName.IsMatch(key)) ? 1008 : relay.Join(this, room, key);
                if (Room is null) return 1008;
                if (state.To > 0) relay.Show(this, text[state.From..state.To].ToArray());
                else return leaves ? 1000 : 1008;
                return null;
            }
            // The second one: a key with half a character.
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                return 1007;
            }
        }

        /// <summary>Room and key are plain ASCII; anything written in another way is not one.</summary>
        private static string Plain(ref Utf8JsonReader json) => json.ValueIsEscaped || json.ValueSpan.Length > 64 ? "" : Encoding.UTF8.GetString(json.ValueSpan);
    }
}
