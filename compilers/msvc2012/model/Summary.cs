using System; using System.Collections.Generic; using System.Linq;
namespace model;

/// <summary>ItfFuncInterf2 1004fff0, asked behind the global optimizer: what the finished list writes and reads outside the function, for the callers compiled later; calls of the function to itself lose their alias sets when nothing outside is touched (ch05.md 05.12)</summary>
public static class ItfFuncInterf2 {
    /// <summary>One side, writes or reads. `unknown` anything may be touched, `outer` state of the program is touched, `complete` the list of the hidden globals (their address is taken nowhere in the file) says everything</summary>
    sealed class Side { public bool unknown, outer, complete = true; public HashSet<long> known = [], hidden = [], numbers = []; public bool nothing => !unknown && !outer && known.Count == 0 && hidden.Count == 0; }
    static void keys(Mem m, long tree, HashSet<long> into) { if (tree == 0) return; if (m.u32(tree + 4) is var s && s != 0) into.UnionWith(m.members(s)); for (long t = m.u32(tree); t != 0; t = m.u32(t)) keys(m, m.u32(t + 4), into); }
    /// <summary>`for (;;) ;`: a jump to the label right in front of it, or a call of a function that has such a loop</summary>
    static bool endless(Mem m, Tu x) {
        if (x.kind == 0x11 && m.u32(x.p + 0x3c) == 0 && x.op != 0x54d && x.op is < 0x5bc or > 0x71c or 0x627 or 0x63f or 0x6ae or 0x6af) { var t = x.prev; while (!t.no && t.kind != 0x1a && !t.instr) t = t.prev; if (!t.no && !x.src.no && t.p == m.u32(m.u32(x.src.p + 0x24) + 0x37)) return true; }
        return x.kind == 0xe && x.callee() is var f && f != 0 && (m.u16(f + 0x3b) & 0x8000) != 0 && m.u32(f + 0x58) is var n && n != 0 && (m.u8(n + 0x8b) & 2) != 0;
    }
    public static void run(Mem m) {
        if (m.T(0xebcc) == 0) return; if (m.T(0x1073c) == 1) throw new NotImplementedException("ItfFuncInterf2: a profile is made");
        long F = m.u32(m.func), N = m.u32(F + 0x58); Side W = new(), R = new(); long bits = m.u8(N + 0x89) | m.u8(N + 0x8a) << 8; W.unknown = (bits & 1) == 0; R.unknown = (bits & 2) == 0; W.outer = (bits & 0x80) == 0; R.outer = (bits & 0x100) == 0;
        keys(m, m.u32(N + 0x50), W.known); keys(m, m.u32(N + 0x54), R.known); bool other = false, loop = false; var own = new List<Tu>(); bool some = m.u32(m.T(0xec34) + 0x38) != 0;
        void incomplete() { W.complete = R.complete = false; W.hidden.Clear(); R.hidden.Clear(); }
        void named(Side s, Sy v) { if (v.cls is not (7 or 8) || m.u32(v.@base.p + 4) is not (> 0 and var f)) return; if ((m.u32(f + 0x20) & 0x2000) == 0 && some) { if (s.complete) s.hidden.Add(m.u32(f + 0x28)); } else if (!s.unknown) s.known.Add(m.u32(f + 0x28)); }
        void touched(Side s, IEnumerable<Tu> O) {
            foreach (var o in O) {
                bool wild = o.kind is 6 or 2 && (o.fl & 0x100) != 0; if (wild) { m.hit("summary 2: volatile"); if (s == W) W.unknown = true; else W.outer = true; incomplete(); }
                if (o.kind == 2) named(s, o.sym); else if (o.kind is 6 or 0xb && !wild) {
                    long k = m.root(o.kind == 6 ? o.aset : m.u32(o.p + 0x24)); s.numbers.Add(k);
                    if (m.T(0xecdc) != 0 && m.has(m.T(0xecdc), k)) for (long a = m.T(0xecd8); a != 0; a = m.u32(a)) if (m.u32(a + 4) == k) { s.numbers.UnionWith(m.members(m.u32(a + 8))); break; }
                    if (s.complete || !s.unknown) for (long n = m.u32(m.T(0xebf0) + k * 4); n != 0; n = m.u32(n)) named(s, m.sy(m.u32(n + 4)));
                }
            }
        }
        for (var x = m.first; !x.no; x = x.next) {
            if (!x.instr) continue; m.line = x.line; if (x.op == 0x58d) { do x = x.next; while (x.op != 0x58d); continue; }
            if (x.op is 0x555 or 0x584 || x.kind == 0x12 && m.u16(x.p + 0x48) is not (0x96 or 0x97 or 0xac or 0xad) && x.effect(true)) W.unknown = R.unknown = true;
            if (x.kind == 0xe) {
                long f = x.callee(); if (f == F) { own.Add(x); continue; }
                if (f != 0 && (m.u16(f + 0x3b) & 0x8000) != 0) {
                    m.hit("summary 2: a function that is known"); long n = m.u32(f + 0x58), b = m.u8(n + 0x89) | m.u8(n + 0x8a) << 8; if ((b & 4) == 0) W.complete = false; if ((b & 8) == 0) R.complete = false; if ((b & 0x80) == 0) W.outer = true; if ((b & 0x100) == 0) R.outer = true;
                    if (!W.unknown) keys(m, m.u32(n + 0x50), W.known); if (!R.unknown) keys(m, m.u32(n + 0x54), R.known); if (W.complete) keys(m, m.u32(n + 0x58), W.hidden); if (R.complete) keys(m, m.u32(n + 0x5c), R.hidden);
                    if ((m.u32(f + 0x5c) & 0x20000) != 0) W.unknown = R.unknown = true; if ((b & 0x20) == 0) other = true;
                } else { W.unknown = R.unknown = true; W.complete = R.complete = false; }
            } else if (x.op == 0x555 || x.kind == 0x12 && ((m.glob(0x102e7678 + 24 * m.u16(x.p + 0x48)) & 0x200000) != 0 || (m.glob(0x102e767c + 24 * m.u16(x.p + 0x48)) & 2) != 0)) incomplete();
            else if (x.kind == 0x12 && !x.shares()) other = true;
            if (!W.outer || !W.unknown || W.complete) touched(W, x.dsts()); if (!R.unknown || !R.outer || R.complete) touched(R, x.srcs()); loop = loop || endless(m, x);
        }
        if (loop) { m.hit("summary 2: an endless loop"); m.w8(N + 0x8b, m.u8(N + 0x8b) | 2); } if (m.glob(0x103e5f30) != 0 && m.T(0xdd00) == 0) { m.w32(N + 0x50, tree(W.known, !W.unknown)); m.w32(N + 0x54, tree(R.known, !R.unknown)); m.w32(N + 0x58, tree(W.hidden, W.complete)); m.w32(N + 0x5c, tree(R.hidden, R.complete)); }
        m.w8(N + 0x89, m.u8(N + 0x89) & 0x70 | (W.unknown ? 0 : 1) | (R.unknown ? 0 : 2) | (W.complete ? 4 : 0) | (R.complete ? 8 : 0) | (W.nothing ? 0x80 : 0) | (other ? 0 : 0x20)); m.w8(N + 0x8a, m.u8(N + 0x8a) & 0xfe | (R.nothing ? 1 : 0));
        if (!W.unknown && !W.outer) gone(m.u32(N + 0x6c), W); if (!R.unknown && !R.outer) gone(m.u32(N + 0x70), R);
        void gone(long set, Side s) { foreach (long k in m.members(set).ToList()) if (!m.members(m.u32(m.T(0xecd0) + k * 4)).Any(s.numbers.Contains)) { m.hit("summary 2: nothing goes through the parameter any more"); m.take(set, k); } }
        if (W.nothing && !m.members(m.u32(N + 0x6c)).Any()) foreach (var c in own) foreach (var o in c.dsts().Where(o => o.kind == 0xb).ToList()) { m.hit("summary 2: a call to itself writes nothing"); c.dropDst(o); }
        if (R.nothing && !m.members(m.u32(N + 0x70)).Any()) foreach (var c in own) foreach (var o in c.srcs().Where(o => o.kind == 0xb).ToList()) { m.hit("summary 2: a call to itself reads nothing"); c.drop(o); }
        m.line = 0;
        long tree(HashSet<long> S, bool says) { if (!says || S.Count == 0) return 0; long t = m.alloc(8), s = m.emptySet(5); foreach (long k in S.Order()) m.put(s, k); m.w32(t + 4, s); return t; }
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        long p = a.u32(a.u32(a.func) + 0x58), q = b.u32(b.u32(b.func) + 0x58); if (q == 0) yield break; static string all(Mem m, long tree) { var S = new HashSet<long>(); keys(m, tree, S); return string.Join(" ", S.Order()); }
        foreach (long f in new[] { 0x50L, 0x54, 0x58, 0x5c }) if (all(a, a.u32(p + f)) is var x && all(b, b.u32(q + f)) is var y && x != y) yield return $"summary: list +{f:x}: model {x}, real {y}";
        foreach (long f in new[] { 0x6cL, 0x70 }) if (a.u32(p + f) is var s && b.u32(q + f) is var t && (s == 0) == (t == 0) && s != 0 && string.Join(" ", a.members(s)) is var x && string.Join(" ", b.members(t)) is var y && x != y) yield return $"summary: parameters +{f:x}: model {x}, real {y}";
        foreach (long f in new[] { 0x89L, 0x8a, 0x8b }) if (a.u8(p + f) != b.u8(q + f)) yield return $"summary: byte +{f:x}: model {a.u8(p + f):x}, real {b.u8(q + f):x}";
    }
}
