// Values without a fixed type, with Python's equality, hash, order and truth.
// Val: None, int, float, bool, str, tuple (Tup) or any object.  Where Python always has one type use that type instead (long, string, a class).
using System.Collections;
using System.Runtime.CompilerServices;

/// <summary>a tuple of mixed values: compares, hashes and orders element by element</summary>
public sealed class Tup : IEquatable<Tup>, IComparable<Tup>, IEnumerable<Val> {
    readonly Val[] a;
    public Tup(params Val[] a) => this.a = a;
    public int Count => a.Length;
    public Val this[long i] => i < -a.Length || i >= a.Length ? throw new IndexError("tuple index out of range") : a[i < 0 ? i + a.Length : i];
    public Tup Cut(long? from = null, long? to = null) { var (x, y) = Py.clip(from, to, a.Length); return new(a[x..y]); }
    public static Tup operator +(Tup x, Tup y) => new([.. x.a, .. y.a]);
    public bool Equals(Tup? o) => o is not null && a.AsSpan().SequenceEqual(o.a);
    public override bool Equals(object? o) => o is Tup t && Equals(t);
    public static bool operator ==(Tup? x, Tup? y) => x is null ? y is null : x.Equals(y);
    public static bool operator !=(Tup? x, Tup? y) => !(x == y);
    public override int GetHashCode() { var h = new HashCode(); foreach (var x in a) h.Add(x); return h.ToHashCode(); }
    public int CompareTo(Tup? o) {
        for (int i = 0; i < a.Length && i < o!.a.Length; i++) { int c = a[i].CompareTo(o.a[i]); if (c != 0) return c; }
        return a.Length.CompareTo(o!.a.Length);
    }
    public IEnumerator<Val> GetEnumerator() => ((IEnumerable<Val>)a).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => a.GetEnumerator();
    public override string ToString() => Py.repr(this);
    /// <summary>a C# tuple as Tup</summary>
    public static Tup Of(ITuple t) { var r = new Val[t.Length]; for (int i = 0; i < r.Length; i++) r[i] = Val.Of(t[i]); return new(r); }
}

public readonly struct Val : IEquatable<Val>, IComparable<Val> {
    sealed class Kind;
    static readonly object INT = new Kind(), BOOL = new Kind();
    readonly long n; readonly object? o;
    Val(long n, object? o) { this.n = n; this.o = o; }

    public static readonly Val None = default;
    public static implicit operator Val(long v) => new(v, INT);
    public static implicit operator Val(int v) => new(v, INT);
    public static implicit operator Val(Int v) => v >= long.MinValue && v <= long.MaxValue ? new((long)v, INT) : new(0, v);
    public static implicit operator Val(long? v) => v is long x ? new(x, INT) : default;
    public static implicit operator Val(Int? v) => v is Int x ? (Val)x : default;
    public static implicit operator Val(string? s) => new(0, s);
    public static implicit operator Val(bool b) => new(b ? 1 : 0, BOOL);
    public static implicit operator Val(double d) => new(0, d);
    public static implicit operator Val(Tup? t) => new(0, t);
    /// <summary>any object as a value; C# tuples become Tup</summary>
    public static Val Of(object? x) => x switch {
        null => default, Val v => v, long l => l, int i => i, Int b => b, bool b => b, string s => s, double d => d, Tup t => t,
        ITuple t => Tup.Of(t), uint u => (long)u, byte c => (long)c, char c => c.ToString(), _ => new(0, x)
    };

    public bool IsNone => o is null;
    public bool IsInt => ReferenceEquals(o, INT) || o is Int;           // not for a bool (Python: isinstance(True, int) is true: ask IsInt || IsBool there)
    public bool IsBool => ReferenceEquals(o, BOOL);
    public bool IsFloat => o is double;
    public bool IsStr => o is string;
    public bool IsTup => o is Tup;
    public bool Is<T>() where T : class => o is T;
    /// <summary>the object behind it, null when it is of another type</summary>
    public T? As<T>() where T : class => o as T;
    public object? Obj => ReferenceEquals(o, INT) ? n : ReferenceEquals(o, BOOL) ? n != 0 : o;

    static TypeError Wrong(Val v, string t) => new($"{Py.repr(v)} is no {t}");
    public static explicit operator long(Val v) => ReferenceEquals(v.o, INT) || ReferenceEquals(v.o, BOOL) ? v.n : v.o is Int i ? checked((long)i) : throw Wrong(v, "int");
    public static explicit operator Int(Val v) => ReferenceEquals(v.o, INT) || ReferenceEquals(v.o, BOOL) ? v.n : v.o is Int i ? i : throw Wrong(v, "int");
    public static explicit operator double(Val v) => v.o is double d ? d : (double)(Int)v;
    public static explicit operator bool(Val v) => ReferenceEquals(v.o, BOOL) ? v.n != 0 : throw Wrong(v, "bool");
    public static explicit operator string(Val v) => v.o as string ?? throw Wrong(v, "str");
    public static explicit operator Tup(Val v) => v.o as Tup ?? throw Wrong(v, "tuple");

    /// <summary>element of a tuple, a list or a text</summary>
    public Val this[long i] => o switch {
        Tup t => t[i], Lst<Val> l => l[i], string s => s.At(i).ToString(), _ => throw new TypeError($"{Py.repr(this)} has no elements")
    };

    // truth as in Python: None, 0, "" and empty containers are false
    public static bool operator true(Val v) => v.Truth;
    public static bool operator false(Val v) => !v.Truth;
    public static bool operator !(Val v) => !v.Truth;
    public bool Truth => o switch {
        null => false, Kind => n != 0, string s => s.Length > 0, Tup t => t.Count > 0, double d => d != 0, Int => true, ICount c => c.Count > 0, ICollection c => c.Count > 0, _ => true
    };

    bool Number => o is Kind or Int or double;
    public bool Equals(Val v) {
        if (ReferenceEquals(o, v.o) && o is not double) return n == v.n;
        if (o is string a && v.o is string b) return a == b;
        if (o is Kind && v.o is Kind) return n == v.n;
        if (Number && v.Number) return o is double || v.o is double ? (double)this == (double)v : (Int)this == (Int)v;
        return o is null ? v.o is null : v.o is not null && o.Equals(v.o);
    }
    public override bool Equals(object? x) => x is Val v ? Equals(v) : Equals(Of(x));
    public static bool operator ==(Val a, Val b) => a.Equals(b);
    public static bool operator !=(Val a, Val b) => !a.Equals(b);
    public override int GetHashCode() => o switch {
        null => 0, Kind => n.GetHashCode(), double d => d == Math.Floor(d) && Math.Abs(d) < 9e18 ? ((long)d).GetHashCode() : d.GetHashCode(), _ => o.GetHashCode()
    };
    public int CompareTo(Val v) {
        if (o is Kind && v.o is Kind) return n.CompareTo(v.n);
        if (Number && v.Number) return o is double || v.o is double ? ((double)this).CompareTo((double)v) : ((Int)this).CompareTo((Int)v);
        if (o is string a && v.o is string b) return string.CompareOrdinal(a, b);
        if (o is Tup s && v.o is Tup t) return s.CompareTo(t);
        if (o is IComparable c && v.o is not null && o.GetType() == v.o.GetType()) return c.CompareTo(v.o);
        throw new TypeError($"no order between {Py.repr(this)} and {Py.repr(v)}");
    }
    public static bool operator <(Val a, Val b) => a.CompareTo(b) < 0;
    public static bool operator >(Val a, Val b) => a.CompareTo(b) > 0;
    public static bool operator <=(Val a, Val b) => a.CompareTo(b) <= 0;
    public static bool operator >=(Val a, Val b) => a.CompareTo(b) >= 0;
    public override string ToString() => Py.str(this);
}

/// <summary>id(x) of Python: the identity of an object as a key.  Two texts or lists with the same content are two objects.</summary>
public readonly struct Id(object? o) : IEquatable<Id> {
    public readonly object? o = o;
    public bool Equals(Id x) => ReferenceEquals(o, x.o);
    public override bool Equals(object? x) => x is Id i && Equals(i);
    public override int GetHashCode() => RuntimeHelpers.GetHashCode(o);
    public static bool operator ==(Id a, Id b) => ReferenceEquals(a.o, b.o);
    public static bool operator !=(Id a, Id b) => !ReferenceEquals(a.o, b.o);
}

/// <summary>a sequence of bytes that never changes (Python's bytes); equality by content</summary>
public sealed class Bytes : IEquatable<Bytes>, IComparable<Bytes>, ICount {
    public readonly byte[] b;
    public Bytes(byte[] b) => this.b = b;
    public Bytes(ReadOnlySpan<byte> s) => b = s.ToArray();
    public static readonly Bytes Empty = new([]);
    public static implicit operator ReadOnlySpan<byte>(Bytes x) => x.b;
    public int Count => b.Length;
    public long this[long i] => i < -b.Length || i >= b.Length ? throw new IndexError("index out of range") : b[i < 0 ? i + b.Length : i];
    public Bytes Cut(long? from = null, long? to = null) { var (x, y) = Py.clip(from, to, b.Length); return new(b[x..y]); }
    public string Hex() => Convert.ToHexStringLower(b);
    public static Bytes FromHex(string s) { try { return new(Convert.FromHexString(s.Replace(" ", ""))); } catch (FormatException) { throw new ValueError("no hex text: " + s); } }
    public bool StartsWith(ReadOnlySpan<byte> s) => b.AsSpan().StartsWith(s);
    public bool EndsWith(ReadOnlySpan<byte> s) => b.AsSpan().EndsWith(s);
    public long Find(ReadOnlySpan<byte> s, long from = 0) { var (x, _) = Py.clip(from, null, b.Length); int i = b.AsSpan(x).IndexOf(s); return i < 0 ? -1 : i + x; }
    /// <summary>like Find, ValueError when it is not there</summary>
    public long Index(ReadOnlySpan<byte> s, long from = 0) { long i = Find(s, from); return i < 0 ? throw new ValueError("subsection not found") : i; }
    ReadOnlySpan<byte> At(long o, int n) => o < 0 || o + n > b.Length ? throw new StructError($"{n} bytes at {o} of {b.Length}") : b.AsSpan((int)o, n);
    // struct.unpack_from: StructError outside
    public long U8(long o) => At(o, 1)[0];
    public long I8(long o) => unchecked((sbyte)At(o, 1)[0]);
    public long U16(long o) => BitConverter.ToUInt16(At(o, 2));
    public long I16(long o) => BitConverter.ToInt16(At(o, 2));
    public long U32(long o) => BitConverter.ToUInt32(At(o, 4));
    public long I32(long o) => BitConverter.ToInt32(At(o, 4));
    public Int U64(long o) => BitConverter.ToUInt64(At(o, 8));
    public long I64(long o) => BitConverter.ToInt64(At(o, 8));
    public double F32(long o) => BitConverter.ToSingle(At(o, 4));
    public double F64(long o) => BitConverter.ToDouble(At(o, 8));
    /// <summary>int.from_bytes(x, "little", signed=..)</summary>
    public Int ToInt(bool signed = false) {
        if (b.Length == 0) return 0;
        Int v = 0; for (int i = b.Length - 1; i >= 0; i--) v = unchecked(v << 8) | b[i];
        return signed && b.Length < 16 && b[^1] >= 128 ? v - (Int.One << (8 * b.Length)) : v;
    }
    public string Latin1() => System.Text.Encoding.Latin1.GetString(b);
    public string Utf8() => System.Text.Encoding.UTF8.GetString(b);
    public static Bytes operator +(Bytes x, Bytes y) => new([.. x.b, .. y.b]);
    public bool Equals(Bytes? o) => o is not null && b.AsSpan().SequenceEqual(o.b);
    public override bool Equals(object? o) => o is Bytes x && Equals(x);
    public static bool operator ==(Bytes? x, Bytes? y) => x is null ? y is null : x.Equals(y);
    public static bool operator !=(Bytes? x, Bytes? y) => !(x == y);
    public override int GetHashCode() { var h = new HashCode(); h.AddBytes(b); return h.ToHashCode(); }
    public int CompareTo(Bytes? o) => b.AsSpan().SequenceCompareTo(o!.b);
}

/// <summary>anything with a number of elements (truth of a container)</summary>
public interface ICount { int Count { get; } }

/// <summary>an object that prints itself as Python's __repr__ does</summary>
public interface IRepr { string Repr(); }

// the exceptions of Python the project raises or catches by type
public class PyError(string m) : Exception(m);
public class ValueError(string m) : PyError(m);
public class TypeError(string m) : PyError(m);
public class AssertionError(string m = "") : PyError(m);
public class LookupError(string m) : PyError(m);
public class IndexError(string m) : LookupError(m);
public class KeyError(string m) : LookupError(m);
public class StopIteration(string m = "") : PyError(m);
public class RuntimeError(string m) : PyError(m);
public class AttributeError(string m) : PyError(m);
public class MemoryError(string m = "") : PyError(m);
public class ZeroDivisionError(string m = "division by zero") : PyError(m);
public class StructError(string m) : PyError(m);
/// <summary>sys.exit: ends the program with a code or a text for stderr</summary>
public class SystemExit(int code = 0, string? text = null) : Exception(text) { public readonly int code = code; public readonly string? text = text; }
