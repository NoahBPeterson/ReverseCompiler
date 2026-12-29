// Python's built-in functions with Python's results, under their Python names (`global using static Py`).
using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;

public static partial class Py {
    // ---- positions and slices

    /// <summary>bounds of s[from:to] of n elements: negative ones count from the end, outside ones are cut</summary>
    public static (int, int) clip(long? from, long? to, int n) {
        long a = from ?? 0, b = to ?? n;
        if (a < 0) a = Math.Max(a + n, 0);
        if (b < 0) b = Math.Max(b + n, 0);
        a = Math.Min(a, n); b = Math.Min(b, n);
        return ((int)a, (int)Math.Max(a, b));
    }
    /// <summary>the positions of s[from:to:step] of n elements</summary>
    public static IEnumerable<long> steps(long? from, long? to, long step, long n) {
        if (step == 0) throw new ValueError("slice step cannot be zero");
        long lo = step < 0 ? -1 : 0, hi = step < 0 ? n - 1 : n;
        long a = from is long x ? x < 0 ? Math.Max(x + n, lo) : Math.Min(x, hi) : step < 0 ? hi : lo;
        long b = to is long y ? y < 0 ? Math.Max(y + n, lo) : Math.Min(y, hi) : step < 0 ? lo : hi;
        for (long i = a; step > 0 ? i < b : i > b; i += step) yield return i;
    }
    public static Numbers range(long n) => new(0, n, 1);
    public static Numbers range(long a, long b, long step = 1) => step == 0 ? throw new ValueError("range() arg 3 must not be zero") : new(a, b, step);

    // ---- order

    /// <summary>order of two values as Python's `&lt;`: texts by code, tuples and lists element by element</summary>
    public static int cmp<T>(T a, T b) => a is string s && b is string t ? string.CompareOrdinal(s, t) : Comparer<T>.Default.Compare(a, b);
    sealed class By<T> : IComparer<T> { public static readonly By<T> I = new(); public int Compare(T? a, T? b) => cmp(a, b); }
    /// <summary>a &lt; b for texts and tuples</summary>
    public static bool lt<T>(T a, T b) => cmp(a, b) < 0;
    /// <summary>a &lt;= b for texts and tuples</summary>
    public static bool le<T>(T a, T b) => cmp(a, b) <= 0;

    /// <summary>a new sorted list; stable, also with reverse (equal ones keep their order)</summary>
    public static Lst<T> sorted<T>(IEnumerable<T> s, bool reverse = false) => new(reverse ? s.OrderByDescending(x => x, By<T>.I) : s.OrderBy(x => x, By<T>.I));
    public static Lst<T> sorted<T, K>(IEnumerable<T> s, Func<T, K> key, bool reverse = false) => new(reverse ? s.OrderByDescending(key, By<K>.I) : s.OrderBy(key, By<K>.I));

    /// <summary>the first largest one; ValueError when there is none</summary>
    public static T max<T>(IEnumerable<T> s) => best(s, x => x, 1);
    public static T max<T, K>(IEnumerable<T> s, Func<T, K> key) => best(s, key, 1);
    /// <summary>max(s, default=dflt)</summary>
    public static T maxOr<T>(IEnumerable<T> s, T dflt) => bestOr(s, x => x, 1, dflt);
    public static T maxOr<T, K>(IEnumerable<T> s, Func<T, K> key, T dflt) => bestOr(s, key, 1, dflt);
    public static T min<T>(IEnumerable<T> s) => best(s, x => x, -1);
    public static T min<T, K>(IEnumerable<T> s, Func<T, K> key) => best(s, key, -1);
    public static T minOr<T>(IEnumerable<T> s, T dflt) => bestOr(s, x => x, -1, dflt);
    public static T minOr<T, K>(IEnumerable<T> s, Func<T, K> key, T dflt) => bestOr(s, key, -1, dflt);
    static T best<T, K>(IEnumerable<T> s, Func<T, K> key, int way) {
        using var e = s.GetEnumerator(); if (!e.MoveNext()) throw new ValueError("arg is an empty sequence");
        var b = e.Current; var k = key(b);
        while (e.MoveNext()) { var x = e.Current; var q = key(x); if (cmp(q, k) * way > 0) (b, k) = (x, q); }
        return b;
    }
    static T bestOr<T, K>(IEnumerable<T> s, Func<T, K> key, int way, T dflt) { foreach (var _ in s) return best(s, key, way); return dflt; }
    public static long max(long a, long b) => Math.Max(a, b);
    public static long min(long a, long b) => Math.Min(a, b);
    public static long max(long a, long b, long c) => Math.Max(Math.Max(a, b), c);
    public static long min(long a, long b, long c) => Math.Min(Math.Min(a, b), c);
    public static Int max(Int a, Int b) => Int.Max(a, b);
    public static Int min(Int a, Int b) => Int.Min(a, b);
    public static double max(double a, double b) => b > a ? b : a;
    public static double min(double a, double b) => b < a ? b : a;

    // ---- walking

    public static IEnumerable<(long i, T x)> enumerate<T>(IEnumerable<T> s, long start = 0) { long i = start; foreach (var x in s) yield return (i++, x); }
    public static Numbered<T> enumerate<T>(Lst<T> s, long start = 0) => new(s, start);
    /// <summary>zip: ends with the shorter one</summary>
    public static IEnumerable<(A a, B b)> zip<A, B>(IEnumerable<A> a, IEnumerable<B> b) => a.Zip(b);
    public static IEnumerable<(A a, B b, C c)> zip<A, B, C>(IEnumerable<A> a, IEnumerable<B> b, IEnumerable<C> c) => a.Zip(b, c);
    public static IEnumerable<(A a, B b, C c, D d)> zip<A, B, C, D>(IEnumerable<A> a, IEnumerable<B> b, IEnumerable<C> c, IEnumerable<D> d) => a.Zip(b, c).Zip(d, (x, y) => (x.First, x.Second, x.Third, y));
    public static IEnumerable<T> reversed<T>(IEnumerable<T> s) { var a = s as IList<T> ?? s.ToArray(); for (int i = a.Count - 1; i >= 0; i--) yield return a[i]; }
    /// <summary>list(s)</summary>
    public static Lst<T> list<T>(IEnumerable<T> s) => new(s);
    public static Lst<T> ToLst<T>(this IEnumerable<T> s) => new(s);
    public static Set<T> set<T>(IEnumerable<T> s) => new(s);
    public static Set<T> ToSet<T>(this IEnumerable<T> s) => new(s);
    /// <summary>dict((k, v), ..)</summary>
    public static Dict<K, V> dict<K, V>(IEnumerable<(K, V)> s) => new(s);
    /// <summary>{key(x): val(x) for x in s}</summary>
    public static Dict<K, V> ToDict<T, K, V>(this IEnumerable<T> s, Func<T, K> key, Func<T, V> val) { var d = new Dict<K, V>(); foreach (var x in s) d[key(x)] = val(x); return d; }
    /// <summary>list(dict.fromkeys(s)): each once, in the order of the first time</summary>
    public static Lst<T> once<T>(IEnumerable<T> s) => new(new Set<T>(s));
    /// <summary>next(s); StopIteration when there is none</summary>
    public static T next<T>(IEnumerable<T> s) { foreach (var x in s) return x; throw new StopIteration(); }
    /// <summary>next(s, dflt)</summary>
    public static T next<T>(IEnumerable<T> s, T dflt) { foreach (var x in s) return x; return dflt; }
    /// <summary>`x in (a, b, c)`</summary>
    public static bool In<T>(this T x, params ReadOnlySpan<T> s) { foreach (var y in s) if (EqualityComparer<T>.Default.Equals(x, y)) return true; return false; }
    public static bool any<T>(IEnumerable<T> s, Func<T, bool> f) { foreach (var x in s) if (f(x)) return true; return false; }
    public static bool all<T>(IEnumerable<T> s, Func<T, bool> f) { foreach (var x in s) if (!f(x)) return false; return true; }
    public static bool any(IEnumerable<bool> s) { foreach (bool x in s) if (x) return true; return false; }
    public static bool all(IEnumerable<bool> s) { foreach (bool x in s) if (!x) return false; return true; }
    public static long sum(IEnumerable<long> s) { long n = 0; foreach (long x in s) n += x; return n; }
    public static long sum(IEnumerable<bool> s) { long n = 0; foreach (bool x in s) if (x) n++; return n; }
    public static double sum(IEnumerable<double> s) { double n = 0; foreach (double x in s) n += x; return n; }
    public static long sum<T>(IEnumerable<T> s, Func<T, long> f) { long n = 0; foreach (var x in s) n += f(x); return n; }
    /// <summary>number of elements f holds for</summary>
    public static long count<T>(IEnumerable<T> s, Func<T, bool> f) { long n = 0; foreach (var x in s) if (f(x)) n++; return n; }
    /// <summary>[x for part in s for x in part]</summary>
    public static Lst<T> flat<T>(IEnumerable<IEnumerable<T>> s) { var r = new Lst<T>(); foreach (var p in s) r.AddRange(p); return r; }
    public static long len(string s) => s.Length;
    public static long len(ICount c) => c.Count;
    public static long len<T>(T[] a) => a.Length;
    public static long len(Tup t) => t.Count;

    // ---- truth of containers and texts (`if x:`)

    /// <summary>`if s:` of a text: neither None nor empty</summary>
    public static bool on([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? s) => !string.IsNullOrEmpty(s);
    /// <summary>`if c:` of a list, dict, set: neither None nor empty</summary>
    public static bool on([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] ICount? c) => c is not null && c.Count > 0;
    /// <summary>`if n:` of a number that can be None: neither None nor 0</summary>
    public static bool on([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] long? n) => n is long x && x != 0;
    public static bool on([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] Int? n) => n is Int x && x != 0;
    public static bool on(bool? b) => b == true;
    public static bool on(Val v) => v.Truth;

    // ---- numbers

    /// <summary>a // b: rounded down, also for negative numbers</summary>
    public static long fdiv(long a, long b) { if (b == 0) throw new ZeroDivisionError(); long q = a / b; return a % b != 0 && (a < 0) != (b < 0) ? q - 1 : q; }
    /// <summary>a % b: has the sign of b</summary>
    public static long mod(long a, long b) { if (b == 0) throw new ZeroDivisionError(); if (b == -1) return 0; long r = a % b; return r != 0 && (r < 0) != (b < 0) ? r + b : r; }
    public static Int fdiv(Int a, Int b) { if (b == 0) throw new ZeroDivisionError(); Int q = a / b; return a - q * b != 0 && (a < 0) != (b < 0) ? q - 1 : q; }
    public static Int mod(Int a, Int b) { if (b == 0) throw new ZeroDivisionError(); Int r = a - a / b * b; return r != 0 && (r < 0) != (b < 0) ? r + b : r; }
    public static BigInteger fdiv(BigInteger a, BigInteger b) { var q = BigInteger.DivRem(a, b, out var r); return !r.IsZero && r.Sign != b.Sign ? q - 1 : q; }
    public static BigInteger mod(BigInteger a, BigInteger b) { var r = BigInteger.Remainder(a, b); return !r.IsZero && r.Sign != b.Sign ? r + b : r; }
    /// <summary>a &lt;&lt; n for any n; OverflowException when the result has no room in 128 bits</summary>
    public static Int shl(Int a, long n) {
        if (n < 0) throw new ValueError("negative shift count");
        if (a == 0) return 0;
        if (n > 127) throw new OverflowException($"{a} << {n}");
        Int r = unchecked(a << (int)n); return r >> (int)n == a ? r : throw new OverflowException($"{a} << {n}");
    }
    /// <summary>a >> n for any n (rounds down)</summary>
    public static Int shr(Int a, long n) => n < 0 ? throw new ValueError("negative shift count") : n > 127 ? a < 0 ? -1 : 0 : a >> (int)n;
    public static long shr(long a, long n) => n < 0 ? throw new ValueError("negative shift count") : n > 63 ? a < 0 ? -1 : 0 : a >> (int)n;
    /// <summary>(1 &lt;&lt; bits) - 1; for 128 bits and more all bits (-1: `x &amp; mask` leaves x as it is)</summary>
    public static Int mask(long bits) => bits >= 128 ? -1 : bits == 127 ? Int.MaxValue : (Int.One << (int)bits) - 1;
    /// <summary>bin(x).count("1") for x >= 0</summary>
    public static long popcount(Int x) => (long)Int.PopCount(x);
    public static long bitlen(Int x) { x = x < 0 ? -x : x; long n = 0; while (x != 0) { x >>= 1; n++; } return n; }
    public static long abs(long a) => Math.Abs(a);
    public static Int abs(Int a) => Int.Abs(a);
    public static double abs(double a) => Math.Abs(a);
    /// <summary>round(x): to the even one when it lies in the middle</summary>
    public static long round(double x) => (long)Math.Round(x, MidpointRounding.ToEven);
    /// <summary>round(x, n)</summary>
    public static double round(double x, long n) => double.IsFinite(x) ? double.Parse(Fmt.Fixed(x, (int)n), CultureInfo.InvariantCulture) : x;
    /// <summary>int(s, b): blanks around, a sign, 0x / 0o / 0b for that base (or b = 0) and `_` between digits are taken; ValueError otherwise</summary>
    public static BigInteger bigint(string s, int b = 10) {
        string t = s.Trim(), w = t; bool neg = false;
        if (t.Length > 0 && (t[0] == '-' || t[0] == '+')) { neg = t[0] == '-'; t = t[1..]; }
        if (t.Length > 1 && t[0] == '0') {
            int p = char.ToLowerInvariant(t[1]) switch { 'x' => 16, 'o' => 8, 'b' => 2, _ => 0 };
            if (p != 0 && (b == p || b == 0)) { b = p; t = t[2..]; if (t.Length > 1 && t[0] == '_') t = t[1..]; }
        }
        if (b == 0) { b = 10; if (t.Length > 1 && t[0] == '0' && t.Trim('0', '_').Length > 0) throw new ValueError($"invalid literal for int() with base 0: {repr(s)}"); }
        if (t.Length == 0 || t[0] == '_' || t[^1] == '_' || t.Contains("__")) throw new ValueError($"invalid literal for int() with base {b}: {repr(s)}");
        ulong small = 0; BigInteger v = 0; int n = 0;
        foreach (char c in t) {
            if (c == '_') continue;
            int d = c is >= '0' and <= '9' ? c - '0' : c is >= 'a' and <= 'z' ? c - 'a' + 10 : c is >= 'A' and <= 'Z' ? c - 'A' + 10 : 99;
            if (d >= b) throw new ValueError($"invalid literal for int() with base {b}: {repr(s)}");
            if (++n <= 12) small = small * (ulong)b + (ulong)d; else { if (n == 13) v = small; v = v * b + d; }
        }
        if (n <= 12) v = small;
        return neg ? -v : v;
    }
    /// <summary>int(s, b) as long; OverflowException when it is larger (use int128 where 64 unsigned bits can come)</summary>
    public static long int64(string s, int b = 10) => (long)bigint(s, b);
    /// <summary>int(s, b) with up to 128 bits</summary>
    public static Int int128(string s, int b = 10) => (Int)bigint(s, b);
    public static long int64(bool x) => x ? 1 : 0;
    /// <summary>int(x) of a float: cut towards 0</summary>
    public static long int64(double x) => checked((long)Math.Truncate(x));
    /// <summary>float(s)</summary>
    public static double float64(string s) {
        string t = re.sub(@"(?<=\d)_(?=\d)", "", s.Trim().ToLowerInvariant()).TrimStart('+');
        if (t is "inf" or "infinity") return double.PositiveInfinity; if (t is "-inf" or "-infinity") return double.NegativeInfinity; if (t is "nan" or "-nan") return BitConverter.Int64BitsToDouble(0x7ff8000000000000);
        return double.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out double d) ? d : throw new ValueError($"could not convert string to float: {repr(s)}");
    }

    // ---- texts

    /// <summary>s[i] as a character; IndexError outside</summary>
    public static char At(this string s, long i) => i < -s.Length || i >= s.Length ? throw new IndexError("string index out of range") : s[(int)(i < 0 ? i + s.Length : i)];
    /// <summary>s[from:to]; bounds outside are cut, negative ones count from the end</summary>
    public static string Cut(this string s, long? from = null, long? to = null) { var (a, b) = clip(from, to, s.Length); return s[a..b]; }
    /// <summary>s[from:to:step]</summary>
    public static string Step(this string s, long? from, long? to, long step) { var b = new StringBuilder(); foreach (long i in steps(from, to, step, s.Length)) b.Append(s[(int)i]); return b.ToString(); }
    /// <summary>s.find(t, from, to): -1 when it is not there</summary>
    public static long Find(this string s, string t, long? from = null, long? to = null) { if (from > s.Length) return -1; var (a, b) = clip(from, to, s.Length); int i = s.AsSpan(a, b - a).IndexOf(t); return i < 0 ? -1 : i + a; }
    public static long RFind(this string s, string t, long? from = null, long? to = null) { if (from > s.Length) return -1; var (a, b) = clip(from, to, s.Length); int i = s.AsSpan(a, b - a).LastIndexOf(t); return i < 0 ? -1 : t.Length == 0 ? b : i + a; }
    /// <summary>s.index(t, from, to): ValueError when it is not there</summary>
    public static long Index(this string s, string t, long? from = null, long? to = null) { long i = s.Find(t, from, to); return i < 0 ? throw new ValueError("substring not found") : i; }
    public static long RIndex(this string s, string t, long? from = null, long? to = null) { long i = s.RFind(t, from, to); return i < 0 ? throw new ValueError("substring not found") : i; }
    /// <summary>is the address of the variable v taken in this text?  `&amp;v1` counts, `&amp;v12` does not</summary>
    public static bool Takes(this string s, string? v) {
        if (string.IsNullOrEmpty(v)) return s.Contains('&');
        for (int i = s.IndexOf(v, StringComparison.Ordinal); i >= 0; i = s.IndexOf(v, i + 1, StringComparison.Ordinal)) if (i > 0 && s[i - 1] == '&' && (i + v.Length == s.Length || !(char.IsLetterOrDigit(s[i + v.Length]) || s[i + v.Length] == '_'))) return true;
        return false;
    }
    /// <summary>s.count(t), not overlapping</summary>
    public static long CountOf(this string s, string t) { if (t.Length == 0) return s.Length + 1; long n = 0; for (int i = 0; (i = s.IndexOf(t, i, StringComparison.Ordinal)) >= 0; i += t.Length) n++; return n; }
    /// <summary>s.startswith((a, b, ..))</summary>
    public static bool StartsWith(this string s, params ReadOnlySpan<string> t) { foreach (string x in t) if (s.StartsWith(x, StringComparison.Ordinal)) return true; return false; }
    public static bool EndsWith(this string s, params ReadOnlySpan<string> t) { foreach (string x in t) if (s.EndsWith(x, StringComparison.Ordinal)) return true; return false; }
    /// <summary>s.startswith(t, at)</summary>
    public static bool StartsAt(this string s, string t, long at) { if (at > s.Length) return false; var (a, _) = clip(at, null, s.Length); return s.AsSpan(a).StartsWith(t); }
    /// <summary>s.replace(a, b, n): at most the first n.  (A name of its own: s.Replace(a, b, 0) would be another method of C#)</summary>
    public static string ReplaceN(this string s, string a, string b, long n) {
        if (n < 0) return a.Length == 0 ? re.sub("", b.Replace("\\", "\\\\"), s) : s.Replace(a, b, StringComparison.Ordinal);
        var r = new StringBuilder(); int p = 0;
        for (long k = 0; k < n; k++) { int i = p <= s.Length ? s.IndexOf(a, p, StringComparison.Ordinal) : -1; if (i < 0) break; r.Append(s, p, i - p).Append(b); p = i + a.Length; if (a.Length == 0) { if (p < s.Length) r.Append(s[p]); p++; } }
        return p < s.Length ? r.Append(s, p, s.Length - p).ToString() : r.ToString();
    }
    static bool white(char c) => char.IsWhiteSpace(c) || c is >= '\x1c' and <= '\x1f';
    /// <summary>s.split(): the words between blanks</summary>
    public static Lst<string> Words(this string s, long max = -1) {
        var r = new Lst<string>(); int i = 0, n = s.Length;
        while (true) {
            while (i < n && white(s[i])) i++;
            if (i >= n) return r;
            if (max >= 0 && r.Count == max) { r.Add(s[i..]); return r; }
            int a = i; while (i < n && !white(s[i])) i++;
            r.Add(s[a..i]);
        }
    }
    /// <summary>s.split(sep, max) with a separator: empty parts stay</summary>
    public static Lst<string> SplitBy(this string s, string sep, long max = -1) => sep.Length == 0 ? throw new ValueError("empty separator") : new(max < 0 ? s.Split(sep) : s.Split(sep, (int)Math.Min(max, int.MaxValue - 1) + 1));
    /// <summary>s.rsplit(sep, max)</summary>
    public static Lst<string> RSplitBy(this string s, string sep, long max = -1) {
        if (max < 0) return s.SplitBy(sep);
        var r = new Lst<string>(); int e = s.Length;
        while (r.Count < max) { int i = e < sep.Length ? -1 : s.LastIndexOf(sep, e - 1, StringComparison.Ordinal); if (i < 0) break; r.Add(s[(i + sep.Length)..e]); e = i; }
        r.Add(s[..e]); r.Reverse(); return r;
    }
    /// <summary>s.splitlines()</summary>
    public static Lst<string> Lines(this string s, bool keep = false) {
        var r = new Lst<string>(); int i = 0, n = s.Length;
        while (i < n) {
            int a = i; while (i < n && !(s[i] is '\n' or '\r' or '\v' or '\f' or '\x1c' or '\x1d' or '\x1e' or '\x85' or '\u2028' or '\u2029')) i++;
            int e = i; if (i < n) i += s[i] == '\r' && i + 1 < n && s[i + 1] == '\n' ? 2 : 1;
            r.Add(s[a..(keep ? i : e)]);
        }
        return r;
    }
    /// <summary>s.partition(sep): (before, sep, after) or (s, "", "")</summary>
    public static (string, string, string) Partition(this string s, string sep) { int i = s.IndexOf(sep, StringComparison.Ordinal); return i < 0 ? (s, "", "") : (s[..i], sep, s[(i + sep.Length)..]); }
    public static (string, string, string) RPartition(this string s, string sep) { int i = s.LastIndexOf(sep, StringComparison.Ordinal); return i < 0 ? ("", "", s) : (s[..i], sep, s[(i + sep.Length)..]); }
    /// <summary>s.strip(), s.strip(chars)</summary>
    public static string Strip(this string s, string? chars = null) => s.LStrip(chars).RStrip(chars);
    public static string LStrip(this string s, string? chars = null) { int i = 0; while (i < s.Length && (chars is null ? white(s[i]) : chars.Contains(s[i]))) i++; return s[i..]; }
    public static string RStrip(this string s, string? chars = null) { int i = s.Length; while (i > 0 && (chars is null ? white(s[i - 1]) : chars.Contains(s[i - 1]))) i--; return s[..i]; }
    /// <summary>sep.join(parts)</summary>
    public static string Join(this string sep, IEnumerable<string> parts) => string.Join(sep, parts);
    /// <summary>s * n</summary>
    public static string Times(this string s, long n) => n <= 0 ? "" : n == 1 ? s : new StringBuilder(s.Length * (int)n).Insert(0, s, (int)n).ToString();
    public static bool IsDigit(this string s) => s.Length > 0 && s.All(char.IsDigit);
    public static bool IsAlpha(this string s) => s.Length > 0 && s.All(char.IsLetter);
    public static bool IsAlnum(this string s) => s.Length > 0 && s.All(char.IsLetterOrDigit);
    public static bool IsIdentifier(this string s) => s.Length > 0 && (char.IsLetter(s[0]) || s[0] == '_') && s.All(c => char.IsLetterOrDigit(c) || c == '_');
    public static string Capitalize(this string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();
    public static string LJust(this string s, long n) => s.PadRight((int)Math.Max(n, 0));
    public static string RJust(this string s, long n) => s.PadLeft((int)Math.Max(n, 0));
    /// <summary>s.encode() / s.encode("latin1")</summary>
    public static Bytes Encode(this string s, string enc = "utf-8") => new(enc is "latin1" or "latin-1" ? Encoding.Latin1.GetBytes(s) : Encoding.UTF8.GetBytes(s));
    public static long ord(char c) => c;
    public static long ord(string s) => s.Length == 1 ? s[0] : throw new TypeError("ord() expected a character");
    public static string chr(long c) => char.ConvertFromUtf32((int)c);
    /// <summary>hex(x): "0x1f", "-0x1f"</summary>
    public static string hex(Int x) => Fmt.F("%#x", x);
    /// <summary>"%x" % x</summary>
    public static string x(Int v) => v < 0 ? "-" + Fmt.Hex(-v) : Fmt.Hex(v);
    /// <summary>bin(x)</summary>
    public static string bin(Int v) { if (v < 0) return "-" + bin(-v); var b = new StringBuilder(); do { b.Insert(0, (char)('0' + (int)(v & 1))); v >>= 1; } while (v != 0); return "0b" + b; }

    /// <summary>text % (args..) of Python: %s %d %x %#x %+d %08x %-12s %.1f %g %r %c %i %% ..</summary>
    public static string F(string format, params ReadOnlySpan<object?> args) => Fmt.F(format, args);

    // ---- repr and str

    public static string str(string s) => s;
    public static string str(object? x) => x is string s ? s : x is Val v && v.IsStr ? (string)v : x is char c ? c.ToString() : x is Exception e ? e.Message : repr(x);
    public static string repr(object? x) { var b = new StringBuilder(); put(b, x); return b.ToString(); }
    static void put(StringBuilder b, object? x) {
        switch (x) {
            case null: b.Append("None"); break;
            case Val v: put(b, v.Obj); break;
            case bool t: b.Append(t ? "True" : "False"); break;
            case string s: quote(b, s); break;
            case char c: quote(b, c.ToString()); break;
            case double d: b.Append(Fmt.Repr(d)); break;
            case float d: b.Append(Fmt.Repr(d)); break;
            case IRepr r: b.Append(r.Repr()); break;
            case long or int or Int or BigInteger or uint or ulong or byte or short or ushort or sbyte: b.Append(((IFormattable)x).ToString(null, CultureInfo.InvariantCulture)); break;
            case Bytes y: bytes(b, y); break;
            case Tup t: b.Append('('); { int i = 0; foreach (var y in t) { if (i++ > 0) b.Append(", "); put(b, y.Obj); } if (i == 1) b.Append(','); } b.Append(')'); break;
            case ITuple t: b.Append('('); for (int i = 0; i < t.Length; i++) { if (i > 0) b.Append(", "); put(b, t[i]); } if (t.Length == 1) b.Append(','); b.Append(')'); break;
            case IDict d: b.Append('{'); { int i = 0; foreach (var (k, v) in d.Pairs()) { if (i++ > 0) b.Append(", "); put(b, k); b.Append(": "); put(b, v); } } b.Append('}'); break;
            case ISet s: { int i = 0; foreach (var y in s.All()) { b.Append(i++ > 0 ? ", " : "{"); put(b, y); } b.Append(i == 0 ? "set()" : "}"); } break;
            case IEnumerable l: b.Append('['); { int i = 0; foreach (var y in l) { if (i++ > 0) b.Append(", "); put(b, y); } } b.Append(']'); break;
            default: b.Append('<').Append(x.GetType().FullName!.Replace('+', '.')).Append(" object>"); break;
        }
    }
    /// <summary>str.isprintable: Python writes the other characters as escapes</summary>
    static bool plain(UnicodeCategory c) => c is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.SpaceSeparator);
    static void quote(StringBuilder b, string s) {
        char q = s.Contains('\'') && !s.Contains('"') ? '"' : '\''; b.Append(q);
        for (int i = 0; i < s.Length; i++) {
            char c = s[i];
            if (c == q || c == '\\') b.Append('\\').Append(c);
            else if (c is >= ' ' and < '\x7f') b.Append(c);
            else if (c == '\n') b.Append("\\n"); else if (c == '\r') b.Append("\\r"); else if (c == '\t') b.Append("\\t");
            else if (char.IsSurrogatePair(s, i)) { int u = char.ConvertToUtf32(s, i++); if (plain(CharUnicodeInfo.GetUnicodeCategory(u))) b.Append(char.ConvertFromUtf32(u)); else b.Append("\\U").Append(u.ToString("x8")); }
            else if (plain(CharUnicodeInfo.GetUnicodeCategory(c))) b.Append(c);
            else if (c < 256) b.Append("\\x").Append(((int)c).ToString("x2")); else b.Append("\\u").Append(((int)c).ToString("x4"));
        }
        b.Append(q);
    }
    static void bytes(StringBuilder b, Bytes y) {
        bool sq = y.b.Contains((byte)'\''), dq = y.b.Contains((byte)'"'); char q = sq && !dq ? '"' : '\''; b.Append('b').Append(q);
        foreach (byte c in y.b)
            if (c == q || c == '\\') b.Append('\\').Append((char)c);
            else if (c == 10) b.Append("\\n"); else if (c == 13) b.Append("\\r"); else if (c == 9) b.Append("\\t");
            else if (c is < 32 or >= 127) b.Append("\\x").Append(c.ToString("x2")); else b.Append((char)c);
        b.Append(q);
    }

    // ---- errors

    /// <summary>`except IndexError`: ours and the one of C#'s own arrays and texts</summary>
    public static bool isIndex(Exception e) => e is IndexError or IndexOutOfRangeException or ArgumentOutOfRangeException;
    /// <summary>`except KeyError`</summary>
    public static bool isKey(Exception e) => e is KeyError or KeyNotFoundException;
    /// <summary>`except ValueError`</summary>
    public static bool isValue(Exception e) => e is ValueError or FormatException;
    /// <summary>assert c, text</summary>
    public static void assert(bool c, string text = "") { if (!c) throw new AssertionError(text); }
    /// <summary>type(e).__name__ of an exception: our own names, Python's names for those of C#</summary>
    public static string errname(Exception e) => e switch {
        IndexOutOfRangeException or ArgumentOutOfRangeException => "IndexError", NullReferenceException => "AttributeError", InvalidCastException => "TypeError", FormatException => "ValueError",
        KeyNotFoundException => "KeyError", FileNotFoundException or DirectoryNotFoundException => "FileNotFoundError", OutOfMemoryException => "MemoryError", OverflowException => "OverflowError", _ => e.GetType().Name
    };

    // ---- output: "\n" as line end, UTF-8

    static readonly StreamWriter OUT = new(Console.OpenStandardOutput(), new UTF8Encoding(false), 1 << 16) { NewLine = "\n", AutoFlush = false };
    static readonly StreamWriter ERR = new(Console.OpenStandardError(), new UTF8Encoding(false), 1 << 12) { NewLine = "\n", AutoFlush = true };
    /// <summary>takes what print writes when it is set (worker processes hand it to their parent)</summary>
    internal static Action<string>? tap;
    /// <summary>print(a, b, ..): str of each, one blank between</summary>
    public static void print(params ReadOnlySpan<object?> a) { var b = new StringBuilder(); for (int i = 0; i < a.Length; i++) { if (i > 0) b.Append(' '); b.Append(str(a[i])); } write(b.Append('\n').ToString()); }
    /// <summary>print(s, end="")</summary>
    public static void write(string s) { if (tap is not null) { tap(s); return; } lock (OUT) { OUT.Write(s); if (!Console.IsOutputRedirected) OUT.Flush(); } }
    public static void warn(string s) { OUT.Flush(); ERR.Write(s + "\n"); }
    public static void flush() => OUT.Flush();
}
