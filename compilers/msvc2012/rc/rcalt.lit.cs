using System; using System.Linq; using System.Collections.Generic;

/// <summary>A float constant in the bytes is a literal or a variable of the source (`static const float`, `extern const float`, a member of a template).  The linker keeps equal read-only data once, so both lie at the same address and the address does not tell.
/// The compiler treats them differently: a literal is a constant, GrgIdentifyCandidates 100de7e0 gives it a register for the whole way or the operand stays in memory; a variable is a place in memory, loaded once per stretch (GoptCommonSubExpression 101565b0)
/// and again behind every call and every store that may reach it (ItfBuildCallInterf 100d0d40).  Steps: one value of the function is a variable, everywhere or at one of its uses</summary>
public static partial class rcalt {
    static readonly Dictionary<long, List<(double v, long n, long at)>> _LITS = new();
    static readonly System.Text.RegularExpressions.Regex FLIT = new(@"(?<![\w.])(?:(?<=[(,=<>?:] ?)-)?\d+\.\d*(?:e[+-]?\d+)?f?(?![\w.])", System.Text.RegularExpressions.RegexOptions.Compiled);
    /// <summary>the scalar floats the function reads from read-only data: value, size, address</summary>
    static List<(double v, long n, long at)> litsof(long va, long size) {
        if (_LITS.TryGetValue(va, out var L)) return L; L = []; var f = new rcfn.Fn(va, size); var ro = f.im.secs.Where(q => q.Item1 == ".rdata").Select(q => (a: f.im.@base + q.Item2, z: q.Item3)).FirstOrDefault();
        foreach (var y in f.ins) if (y.mn.EndsWith("ss") || y.mn.EndsWith("sd")) foreach (var o in y.ops) if (o is { k: "m", @base: "rip", target: long t } && t >= ro.a && t < ro.a + ro.z) {
            long n = y.mn.EndsWith("ss") ? 4 : 8; var raw = f.im.read(t, n); double v = n == 4 ? raw.F32(0) : raw.F64(0); if (!double.IsNaN(v) && !double.IsInfinity(v) && !L.Any(x => x.at == t)) L.Add((v, n, t));
        }
        return _LITS[va] = L;
    }
    static bool isit(string w, double v, long n) => n == 4 ? w.EndsWith('f') && (float)double.Parse(w[..^1], System.Globalization.CultureInfo.InvariantCulture) == (float)v : !w.EndsWith('f') && double.Parse(w, System.Globalization.CultureInfo.InvariantCulture) == v;
    /// <summary>the value v as the variable at its address, at all its uses or only at the k-th</summary>
    static rcread.Src? variable(rcread.Src s, double v, long n, long at, int k) {
        string name = "DAT_" + at.ToString("x"), ty = n == 4 ? "f4" : "f8"; if (s.head.Any(h => h.Contains(name) && !h.Contains($"const {ty} {name};"))) return null; int seen = 0; bool did = false;
        var r = s.copy(); r.body = new(s.body.Select(l => FLIT.Replace(l, m => isit(m.Value, v, n) && (k < 0 || seen++ == k) ? (did = true, name).Item2 : m.Value))); if (!did) return null;
        if (!s.head.Any(h => h.Contains(name))) { r.head = new(s.head); r.head.Insert(r.head.Count - 1, $"extern \"C\" const {ty} {name};"); } return r;
    }
    public static IEnumerable<(string kind, string name, Func<rcread.Src, rcread.Src?> f)> variables(rcread.Src s, long va, long size) {
        foreach (var (v, n, at) in litsof(va, size)) {
            int uses = s.body.Sum(l => FLIT.Matches(l).Count(m => isit(m.Value, v, n))); if (uses == 0) continue; string w = v.ToString("R", System.Globalization.CultureInfo.InvariantCulture); yield return ("variable", $"{w} is a variable", x => variable(x, v, n, at, -1));
            if (uses > 1) for (int k = 0; k < Math.Min(uses, 8); k++) { int j = k; yield return ("variable", $"{w} is a variable at use {k + 1}", x => variable(x, v, n, at, j)); }
        }
    }
}
