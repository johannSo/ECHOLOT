using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

/// <summary>Values of the co-op part in the form in which the reference data hold them, and back.</summary>
internal static class CrewJson
{
    /// <summary>Enumerations by the texts of the browser version, also as names of fields.</summary>
    private sealed class Names<T>(params string[] names) : JsonConverter<T> where T : struct, Enum
    {
        private T Find(string? text) => Array.IndexOf(names, text) is >= 0 and var i ? (T)Enum.ToObject(typeof(T), i) : throw new JsonException(text);
        private string NameOf(T value) => names[Convert.ToInt32(value)];
        public override T Read(ref Utf8JsonReader r, Type type, JsonSerializerOptions o) => Find(r.GetString());
        public override void Write(Utf8JsonWriter w, T value, JsonSerializerOptions o) => w.WriteStringValue(NameOf(value));
        public override T ReadAsPropertyName(ref Utf8JsonReader r, Type type, JsonSerializerOptions o) => Find(r.GetString());
        public override void WriteAsPropertyName(Utf8JsonWriter w, T value, JsonSerializerOptions o) => w.WritePropertyName(NameOf(value));
    }

    /// <summary>Vectors, quaternions and pairs as lists of numbers.</summary>
    private sealed class Numbers<T>(Func<double[], T> make, Func<T, double[]> split) : JsonConverter<T>
    {
        public override T Read(ref Utf8JsonReader r, Type type, JsonSerializerOptions o) => make(JsonSerializer.Deserialize<double[]>(ref r)!);

        public override void Write(Utf8JsonWriter w, T value, JsonSerializerOptions o)
        {
            w.WriteStartArray();
            foreach (var x in split(value)) w.WriteNumberValue(x);
            w.WriteEndArray();
        }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, IncludeFields = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters =
        {
            new Names<Who>("mika", "robin", "kim", "sascha"),
            new Names<Lang>("de", "en"),
            new Names<Signal>("skip", "cruise", "seat", "rot", "ready", "launch", "course"),
            new Names<EventKind>("ping", "phrase", "power", "help", "air", "sonar", "pulse", "crash", "sight", "repair"),
            new Names<EvaState>("ground", "air", "slide", "ladder"),
            new Names<Station>("none", "pilot", "mast", "belly", "stern", "down"),
            new Names<MachinePhase>("schlaf", "fahrt", "anker", "schlag", "horcht", "aus"),
            new Numbers<DVec3>(n => new DVec3(n[0], n[1], n[2]), v => [v.X, v.Y, v.Z]),
            new Numbers<DQuat>(n => new DQuat(n[0], n[1], n[2], n[3]), q => [q.X, q.Y, q.Z, q.W]),
            new Numbers<ClockPair>(n => new ClockPair(n[0], n[1]), p => [p.N, p.Ms]),
        },
    };

    public static JsonNode? Of<T>(T value)
    {
        var node = JsonSerializer.SerializeToNode(value, Options);
        Rename(node, "fallX", "fallY", "fall");
        return node;
    }

    /// <summary>All parts of a checked packet; missing ones stay away.</summary>
    public static JsonObject Of(Packet p)
    {
        var o = new JsonObject();
        void Add<T>(string name, T? part)
        {
            if (part is not null) o[name] = Of(part);
        }
        Add("h", p.H);
        Add("p", p.P);
        Add("m", p.M);
        Add("e", p.E);
        Add("a", p.A);
        Add("u", p.U);
        Add("c", p.C);
        Add("o", p.O);
        Add("r", p.R);
        Add("s", p.S);
        Add("l", p.L);
        Add("storm", p.Storm);
        Add("ice", p.Ice);
        Add("i", p.I);
        Add("z", p.Z);
        Add("T", p.Answers);
        if (o["s"] is JsonObject s)
        {
            s["run"] = s["no"]!.DeepClone();
            s.Remove("no");
        }
        return o;
    }

    public static T Read<T>(JsonElement e)
    {
        var node = JsonNode.Parse(e.GetRawText())!;
        if (node is JsonObject o && o["fall"] is JsonArray fall)
        {
            (o["fallX"], o["fallY"]) = (fall[0]!.DeepClone(), fall[1]!.DeepClone());
            o.Remove("fall");
        }
        return node.Deserialize<T>(Options)!;
    }

    private static void Rename(JsonNode? node, string x, string y, string pair)
    {
        if (node is JsonArray a) foreach (var item in a) Rename(item, x, y, pair);
        if (node is not JsonObject o || !o.ContainsKey(x)) return;
        o[pair] = new JsonArray(o[x]!.DeepClone(), o[y]!.DeepClone());
        o.Remove(x);
        o.Remove(y);
    }

    /// <summary>Asserts the same content; a missing field equals null. Numbers may differ by tolerance (relative above 1).</summary>
    public static void Same(JsonNode? expected, JsonNode? actual, Func<string, double> tolerance, string at = "")
    {
        switch (expected)
        {
            case JsonObject e:
                var a = Assert.IsType<JsonObject>(actual);
                foreach (var name in e.Select(f => f.Key).Union(a.Select(f => f.Key))) Same(e[name], a[name], tolerance, $"{at}.{name}");
                break;
            case JsonArray e:
                var list = Assert.IsType<JsonArray>(actual);
                Assert.True(e.Count == list.Count, $"{at}: {list.Count} instead of {e.Count}");
                for (var i = 0; i < e.Count; i++) Same(e[i], list[i], tolerance, $"{at}.{i}");
                break;
            default:
                if (JsJson.Number(expected) is { } x && JsJson.Number(actual) is { } y)
                {
                    Assert.True(Math.Abs(x - y) <= tolerance(at) * Math.Max(1, Math.Abs(x)), $"{at}: {y:R} instead of {x:R}");
                    break;
                }
                Assert.True(JsJson.Write(expected) == JsJson.Write(actual), $"{at}: {JsJson.Write(actual)} instead of {JsJson.Write(expected)}");
                break;
        }
    }

    public static JsonNode? Node(this JsonElement e) => JsonNode.Parse(e.GetRawText());
}
