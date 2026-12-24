// JSON with the results of Python's json: objects keep their order, dumps writes the same text.
using System.Buffers.Text;
using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

/// <summary>an object of a JSON file: Dict&lt;string, Val> under a shorter name</summary>
public sealed class Obj : Dict<string, Val> {
    public Obj() { }
    public Obj(IEnumerable<(string, Val)> s) : base(s) { }
    public long Long(string k) => (long)this[k];
    public long Long(string k, long dflt) => TryGet(k, out var v) && !v.IsNone ? (long)v : dflt;
    public long? Opt(string k) => TryGet(k, out var v) && !v.IsNone ? (long)v : null;
    public string Str(string k) => (string)this[k];
    public string? StrOr(string k, string? dflt = null) => TryGet(k, out var v) && !v.IsNone ? (string)v : dflt;
    public bool Bool(string k) => TryGet(k, out var v) && v.Truth;
    public Obj Sub(string k) => this[k].As<Obj>() ?? throw new TypeError(k + " is no object");
    public Lst<Val> List(string k) => this[k].As<Lst<Val>>() ?? throw new TypeError(k + " is no list");
}

public static class Json {
    /// <summary>json.loads</summary>
    public static Val loads(string s) => loads(Encoding.UTF8.GetBytes(s));
    /// <summary>json.load of a file</summary>
    public static Val load(string path) => loads(File.ReadAllBytes(path));
    public static Obj obj(string path) => load(path).As<Obj>() ?? throw new TypeError(path + " holds no object");
    public static Val loads(ReadOnlySpan<byte> b) {
        if (b.StartsWith("\ufeff"u8)) b = b[3..];
        if (b.IndexOf("NaN"u8) >= 0 || b.IndexOf("Infinity"u8) >= 0) return Loose(Encoding.UTF8.GetString(b));
        try {
            var r = new Utf8JsonReader(b, new JsonReaderOptions { MaxDepth = 4096 }); if (!r.Read()) throw new ValueError("Expecting value");
            var v = Read(ref r); if (r.Read()) throw new ValueError("Extra data"); return v;
        }
        catch (JsonException e) { throw new ValueError("JSON: " + e.Message); }
    }
    static Val Read(ref Utf8JsonReader r) {
        switch (r.TokenType) {
            case JsonTokenType.StartObject: { var o = new Obj(); while (r.Read() && r.TokenType != JsonTokenType.EndObject) { string k = r.GetString()!; r.Read(); o[k] = Read(ref r); } return Val.Of(o); }
            case JsonTokenType.StartArray: { var l = new Lst<Val>(); while (r.Read() && r.TokenType != JsonTokenType.EndArray) l.Add(Read(ref r)); return Val.Of(l); }
            case JsonTokenType.String: return r.GetString();
            case JsonTokenType.True: return true;
            case JsonTokenType.False: return false;
            case JsonTokenType.Null: return default;
            default: return Number(Encoding.ASCII.GetString(r.ValueSpan));
        }
    }
    static Val Number(string t) => long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n) ? n
        : t.AsSpan().IndexOfAny('.', 'e', 'E') >= 0 ? double.Parse(t, CultureInfo.InvariantCulture) : Int.Parse(t, CultureInfo.InvariantCulture);
    /// <summary>Python writes NaN and Infinity without quotes; the reader of .NET refuses them</summary>
    static Val Loose(string s) {
        var m = re.compile("\"(?:[^\"\\\\]|\\\\.)*\"|-?Infinity|NaN"); const string mark = "\u0001";
        var v = loads(Encoding.UTF8.GetBytes(m.sub(x => x.g()[0] == '"' ? x.g() : "\"\\u0001" + x.g() + "\"", s).Replace("NaN", "N\\u0061N").Replace("Infinity", "Infinit\\u0079")));
        Val Fix(Val x) {
            if (x.IsStr && ((string)x).StartsWith(mark)) return Py.float64(((string)x)[1..]);
            if (x.As<Obj>() is Obj o) foreach (string k in o.ToArray()) o[k] = Fix(o[k]); else if (x.As<Lst<Val>>() is Lst<Val> l) for (int i = 0; i < l.Count; i++) l[i] = Fix(l[i]);
            return x;
        }
        return Fix(v);
    }

    /// <summary>json.dumps.  indent as in Python; sep = (",", ":") for no blanks; ascii: everything over 0x7f as \u....</summary>
    public static string dumps(object? x, int? indent = null, bool sort = false, bool ascii = true, (string, string)? sep = null, Func<object, object?>? dflt = null) {
        var b = new StringBuilder(); var (a, c) = sep ?? (indent is null ? ", " : ",", ": ");
        void Text(string s) {
            b.Append('"');
            foreach (char h in s)
                switch (h) {
                    case '"': b.Append("\\\""); break; case '\\': b.Append("\\\\"); break; case '\n': b.Append("\\n"); break; case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break; case '\f': b.Append("\\f"); break; case '\b': b.Append("\\b"); break;
                    default: if (h < ' ' || h > '~' && ascii) b.Append("\\u").Append(((int)h).ToString("x4")); else b.Append(h); break;
                }
            b.Append('"');
        }
        void Line(int d) { if (indent is int n) b.Append('\n').Append(' ', n * d); }
        void Key(object? k) => Text(k switch { null => "null", Val v => Name(v.Obj), _ => Name(k) });
        string Name(object? k) => k switch { null => "null", string s => s, bool t => t ? "true" : "false", _ => Py.str(k) };
        void Seq(IEnumerable<object?> s, int d) { b.Append('['); int i = 0; foreach (var y in s) { if (i++ > 0) b.Append(a); Line(d + 1); Put(y, d + 1); } if (i > 0) Line(d); b.Append(']'); }
        void Put(object? y, int d) {
            switch (y) {
                case null: b.Append("null"); break;
                case Val v: Put(v.Obj, d); break;
                case string s: Text(s); break;
                case char h: Text(h.ToString()); break;
                case bool t: b.Append(t ? "true" : "false"); break;
                case double f: b.Append(double.IsNaN(f) ? "NaN" : double.IsInfinity(f) ? f > 0 ? "Infinity" : "-Infinity" : Fmt.Repr(f)); break;
                case long or int or Int or uint or byte: b.Append(((IFormattable)y).ToString(null, CultureInfo.InvariantCulture)); break;
                case IDict m: {
                    var L = m.Pairs(); if (sort) L = L.OrderBy(p => Name(p.Item1 is Val v ? v.Obj : p.Item1), StringComparer.Ordinal);
                    b.Append('{'); int i = 0; foreach (var (k, v) in L) { if (i++ > 0) b.Append(a); Line(d + 1); Key(k); b.Append(c); Put(v, d + 1); }
                    if (i > 0) Line(d); b.Append('}'); break;
                }
                case Tup t: Seq(t.Select(v => v.Obj), d); break;
                case ITuple t: Seq(Enumerable.Range(0, t.Length).Select(i => t[i]), d); break;
                case ISet: throw new TypeError("Object of type set is not JSON serializable");
                case IEnumerable l: Seq(l.Cast<object?>(), d); break;
                default: if (dflt is null) throw new TypeError($"Object of type {y.GetType().Name} is not JSON serializable"); Put(dflt(y), d); break;
            }
        }
        Put(x, 0); return b.ToString();
    }
    /// <summary>json.dump into a file</summary>
    public static void dump(object? x, string path, int? indent = null, bool sort = false, bool ascii = true, (string, string)? sep = null) => File.WriteAllText(path, dumps(x, indent, sort, ascii, sep));
}

/// <summary>a large file that holds one JSON object: the places of its values are found once, a value is read when it is asked for.  The file stays mapped into memory, all processes share its pages</summary>
public sealed unsafe class Big {
    readonly byte* p; readonly Dictionary<string, (long, int)> at = []; readonly Dictionary<string, Val> got = [];
    public Big(string path) {
        var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); long n = f.Length;
        var v = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateFromFile(f, null, 0, System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read, HandleInheritability.None, false)
            .CreateViewAccessor(0, 0, System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read);
        v.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
        var r = new Utf8JsonReader(new ReadOnlySpan<byte>(p, checked((int)n)), new JsonReaderOptions { MaxDepth = 4096 });
        if (!r.Read() || r.TokenType != JsonTokenType.StartObject) throw new TypeError(path + " holds no object");
        while (r.Read() && r.TokenType == JsonTokenType.PropertyName) { string k = r.GetString()!; r.Read(); long a = r.TokenStartIndex; r.Skip(); at[k] = (a, (int)(r.BytesConsumed - a)); }
    }
    public int Count => at.Count;
    public bool Has(string k) => at.ContainsKey(k);
    /// <summary>the value of a key, None when it is missing</summary>
    public Val Get(string k) { if (got.TryGetValue(k, out var v)) return v; if (!at.TryGetValue(k, out var t)) return default; return got[k] = Json.loads(new ReadOnlySpan<byte>(p + t.Item1, t.Item2)); }
    /// <summary>the keys in the order of the file</summary>
    public IEnumerable<string> Keys => at.Keys;
}
