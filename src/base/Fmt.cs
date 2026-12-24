// Numbers as text exactly as Python writes them: repr of a float, %-formats.
using System.Globalization;
using System.Numerics;
using System.Text;

public static class Fmt {
    /// <summary>repr(float): the shortest digits that give the number back, "1.0", "1e-05", "1e+16"</summary>
    public static string Repr(double d) {
        if (double.IsNaN(d)) return "nan"; if (double.IsInfinity(d)) return d > 0 ? "inf" : "-inf";
        if (d == 0) return double.IsNegative(d) ? "-0.0" : "0.0";
        string s = d.ToString("E16", CultureInfo.InvariantCulture), r = d.ToString("R", CultureInfo.InvariantCulture);
        var (dig, e) = Digits(r); string sign = d < 0 ? "-" : "";
        if (e is < -4 or >= 16) return sign + dig[0] + (dig.Length > 1 ? "." + dig[1..] : "") + "e" + (e < 0 ? "-" : "+") + Math.Abs(e).ToString("00");
        if (e < 0) return sign + "0." + new string('0', -e - 1) + dig;
        return sign + (dig.Length <= e + 1 ? dig.PadRight(e + 1, '0') + ".0" : dig[..(e + 1)] + "." + dig[(e + 1)..]);
    }
    /// <summary>digits without zeros around and the exponent of the first one, of a text like 1.5E-07</summary>
    static (string, int) Digits(string r) {
        r = r.TrimStart('-'); int e = 0, k = r.IndexOf('E'); if (k >= 0) { e = int.Parse(r[(k + 1)..], CultureInfo.InvariantCulture); r = r[..k]; }
        int p = r.IndexOf('.'); if (p < 0) p = r.Length; else r = r.Remove(p, 1);
        int z = 0; while (z < r.Length - 1 && r[z] == '0') z++;
        string d = r[z..].TrimEnd('0'); return (d.Length == 0 ? "0" : d, e + p - z - 1);
    }
    /// <summary>|v| as an exact fraction</summary>
    static (BigInteger, BigInteger) Exact(double v) {
        long b = BitConverter.DoubleToInt64Bits(Math.Abs(v)); int e = (int)(b >> 52); long m = b & 0xfffffffffffff;
        if (e == 0) e = 1; else m |= 1L << 52;
        e -= 1075; return e >= 0 ? (new BigInteger(m) << e, 1) : (m, BigInteger.One << -e);
    }
    /// <summary>n / d rounded, the middle to the even one</summary>
    static BigInteger Near(BigInteger n, BigInteger d) { var q = BigInteger.DivRem(n, d, out var r); int c = (r * 2).CompareTo(d); return c > 0 || c == 0 && !q.IsEven ? q + 1 : q; }
    static string Special(double v) => double.IsNaN(v) ? "nan" : v > 0 ? "inf" : "-inf";
    static bool Neg(double v) => double.IsNegative(v) && !double.IsNaN(v);
    /// <summary>"%.nf"</summary>
    public static string Fixed(double v, int n) {
        if (!double.IsFinite(v)) return Special(v);
        var (a, b) = Exact(v); string s = Near(n >= 0 ? a * BigInteger.Pow(10, n) : a, n >= 0 ? b : b * BigInteger.Pow(10, -n)).ToString();
        if (n > 0) { s = s.PadLeft(n + 1, '0'); s = s[..^n] + "." + s[^n..]; } else if (n < 0 && s != "0") s += new string('0', -n);
        return (Neg(v) ? "-" : "") + s;
    }
    /// <summary>n + 1 digits and the exponent</summary>
    static (string, int) Sci(double v, int n) {
        if (v == 0) return (new string('0', n + 1), 0);
        var (a, b) = Exact(v); int e = (int)Math.Floor(Math.Log10(Math.Abs(v)));
        for (e--; ; e++) {                                              // the estimate can be one off
            int k = n - e; var q = Near(k >= 0 ? a * BigInteger.Pow(10, k) : a, k >= 0 ? b : b * BigInteger.Pow(10, -k));
            string s = q.ToString(); if (s.Length == n + 1) return (s, e);
        }
    }
    static string Exp(int e, string c) => c + (e < 0 ? "-" : "+") + Math.Abs(e).ToString("00");
    /// <summary>"%.ne"</summary>
    public static string E(double v, int n, string c = "e") {
        if (!double.IsFinite(v)) return Special(v);
        var (s, e) = Sci(v, n); return (Neg(v) ? "-" : "") + s[0] + (n > 0 ? "." + s[1..] : "") + Exp(e, c);
    }
    /// <summary>"%.pg"</summary>
    public static string G(double v, int p, bool alt = false, string c = "e") {
        if (!double.IsFinite(v)) return Special(v);
        if (p == 0) p = 1; var (s, e) = Sci(v, p - 1); string r;
        if (e >= -4 && e < p) { r = Fixed(Math.Abs(v), p - 1 - e); if (alt) { if (!r.Contains('.')) r += "."; } else if (r.Contains('.')) r = r.TrimEnd('0').TrimEnd('.'); }
        else { string f = alt ? s[1..] : s[1..].TrimEnd('0'); r = s[0] + (f.Length > 0 || alt ? "." + f : "") + Exp(e, c); }
        return (Neg(v) ? "-" : "") + r;
    }
    /// <summary>x >= 0 in lower-case hexadecimal digits</summary>
    public static string Hex(Int x) => x <= long.MaxValue ? ((long)x).ToString("x") : x.ToString("x").TrimStart('0');

    /// <summary>format % args</summary>
    public static string F(string f, params ReadOnlySpan<object?> a) {
        var b = new StringBuilder(f.Length + 16); int k = 0, i = 0, n = f.Length;
        while (i < n) {
            int p = f.IndexOf('%', i); if (p < 0) { b.Append(f, i, n - i); break; }
            b.Append(f, i, p - i); i = p + 1;
            if (i >= n) throw new ValueError("incomplete format");
            if (f[i] == '%') { b.Append('%'); i++; continue; }
            bool left = false, zero = false, plus = false, blank = false, alt = false; int w = 0, pr = -1;
            for (; i < n; i++) if (f[i] == '-') left = true; else if (f[i] == '0') zero = true; else if (f[i] == '+') plus = true; else if (f[i] == ' ') blank = true; else if (f[i] == '#') alt = true; else break;
            if (i < n && f[i] == '*') { w = (int)L(Arg(a, k++)); i++; if (w < 0) { left = true; w = -w; } } else while (i < n && char.IsAsciiDigit(f[i])) w = w * 10 + f[i++] - '0';
            if (i < n && f[i] == '.') { i++; pr = 0; if (i < n && f[i] == '*') { pr = (int)L(Arg(a, k++)); i++; } else while (i < n && char.IsAsciiDigit(f[i])) pr = pr * 10 + f[i++] - '0'; }
            if (i >= n) throw new ValueError("incomplete format");
            char c = f[i++]; object? v = Arg(a, k++); if (v is Val vv) v = vv.Obj; string s, sign = "";
            switch (c) {
                case 's': s = Py.str(v); if (pr >= 0) s = s.Cut(0, pr); zero = false; break;
                case 'r' or 'a': s = Py.repr(v); if (pr >= 0) s = s.Cut(0, pr); zero = false; break;
                case 'c': s = v is string t ? t : v is char h ? h.ToString() : Py.chr((long)L(v)); zero = false; break;
                case 'd' or 'i' or 'u' or 'x' or 'X' or 'o': {
                    var x = L(v); if (c is 'x' or 'X' or 'o' && v is double or float) throw new TypeError("%x format: an integer is required");
                    if (x.Sign < 0) { sign = "-"; x = -x; }
                    s = c is 'x' or 'X' ? HexBig(x) : c == 'o' ? Oct(x) : x.ToString(CultureInfo.InvariantCulture); if (c == 'X') s = s.ToUpperInvariant();
                    if (pr > s.Length) s = s.PadLeft(pr, '0');
                    if (sign == "") sign = plus ? "+" : blank ? " " : "";
                    if (alt && c is 'x' or 'X' && alt) sign += "0" + c; else if (alt && c == 'o') sign += "0o";
                    break;
                }
                case 'f' or 'F' or 'e' or 'E' or 'g' or 'G': {
                    double d = v switch { double q => q, float q => q, _ => (double)L(v) }; if (pr < 0) pr = 6;
                    s = c is 'f' or 'F' ? Fixed(d, pr) : c is 'e' or 'E' ? E(d, pr, c.ToString()) : G(d, pr, alt, c == 'G' ? "E" : "e");
                    if (s[0] == '-') { sign = "-"; s = s[1..]; } else sign = plus ? "+" : blank ? " " : "";
                    break;
                }
                default: throw new ValueError($"unsupported format character '{c}'");
            }
            int fill = w - s.Length - sign.Length;
            if (fill > 0 && !left && !zero) b.Append(' ', fill);
            b.Append(sign); if (fill > 0 && zero && !left) b.Append('0', fill);
            b.Append(s); if (fill > 0 && left) b.Append(' ', fill);
        }
        return k < a.Length ? throw new TypeError("not all arguments converted during string formatting") : b.ToString();
    }
    static object? Arg(ReadOnlySpan<object?> a, int k) => k < a.Length ? a[k] : throw new TypeError("not enough arguments for format string");
    static BigInteger L(object? v) => v switch {
        long x => x, int x => x, Int x => (BigInteger)x, bool x => x ? 1 : 0, BigInteger x => x, double x => new BigInteger(Math.Truncate(x)), float x => new BigInteger(Math.Truncate(x)),
        uint x => x, ulong x => x, byte x => x, ushort x => x, short x => x, sbyte x => x, Val x => L(x.Obj), _ => throw new TypeError($"%d format: a real number is required, not {Py.repr(v)}")
    };
    static string HexBig(BigInteger x) { if (x <= long.MaxValue) return ((long)x).ToString("x"); string s = x.ToString("x").TrimStart('0'); return s == "" ? "0" : s; }
    static string Oct(BigInteger x) { var b = new StringBuilder(); do { b.Insert(0, (char)('0' + (int)(x & 7))); x >>= 3; } while (!x.IsZero); return b.ToString(); }
}
