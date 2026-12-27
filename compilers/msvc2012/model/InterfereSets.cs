namespace model;

/// <summary>Third part of ItfBuildInterference 10052840: every number gets its set, as a list of variables (T+ebf0) and as bits (T+ebf4) (ch05.md 05.8)</summary>
public sealed partial class Interference {
    long lists, sets, size; long list(long n) => m.u32(lists + n * 4); void list(long n, long v) => m.w32(lists + n * 4, v); long bits(long n) => m.u32(sets + n * 4); void bits(long n, long v) => m.w32(sets + n * 4, v);
    long dense() { long s = m.alloc(8); m.w32(s, m.alloc((size + 63) / 64 * 8)); m.w32(s + 4, size << 8 | 1); return s; }
    void add(long s, long n, int _) { long w = m.u32(s) + n / 32 * 4; m.w32(w, m.u32(w) | 1L << (int)(n % 32)); } void or(long s, long o) { if (o == 0) return; long n = (m.u32(o + 4) >> 8) + 63 >> 6; for (long i = 0; i < n * 8; i += 4) m.w32(m.u32(s) + i, m.u32(m.u32(s) + i) | m.u32(m.u32(o) + i)); }
    IEnumerable<Sy> cells(long c) { for (; c != 0; c = m.u32(c)) yield return m.sy(m.u32(c + 4)); } long inside(long s) => m.u32(s + 0x38); static long nr(Sy v) => v.m.u32(v.p + 0x3c);
    long filled(long s, bool zeroth = false) { long v = dense(); foreach (var x in cells(inside(s))) add(v, nr(x), 0); if (zeroth) add(v, 0, 0); return v; }

    /// <summary>ComputeDefAliasesClosure 10052240: a pointer copied from a pointer points at the same things</summary>
    void closure() {
        var outer = m.sy(T(0xec30)); bool more = true;
        for (int pass = 0; more; pass++) {
            more = false; for (long i = first; i < total; i++) {
                var D = defs[i]; if (D.copied is null) continue; long own = m.u32(info(D.sym) + 0xc); int n = D.points.Count;
                foreach (int s in D.copied.all()) {
                    if (s < first) { if (pass == 0) joins(D.points, outer); }
                    else for (int k = 0; k < defs[s].points.Count; k++) { var v = defs[s].points[k]; int c = D.points.Count; joins(D.points, v); if (D.points.Count > c && s == i) k++; if (D.points.Count > c && v.cls == 0xe && own != 0 && own != v.@base.p) m.hit("sets: an object behind an object"); }
                }
                more |= D.points.Count != n;
            }
        }
        for (long i = first; i < total; i++) if (defs[i].outside) foreach (var v in defs[i].points) if ((v.b9 & 2) != 0) v.b9 |= 4;
    }
    /// <summary>RemoveAddressTrackableLocals 10051f40: what never leaves the function is in no worst set</summary>
    void inner() { for (long s = T(0xec44); s != 0; s = m.u32(s + 0x34)) for (long at = s + 0x38; m.u32(at) is var c && c != 0;) if ((m.sy(m.u32(c + 4)).b9 & 4) != 0) at = c; else m.w32(at, m.u32(c)); }

    /// <summary>ComputeSymPointsAtSets 100708f0: the sets of all numbers of one pointer. True: all of them only its own object</summary>
    bool named(Sy? v, IEnumerable<Rec> L) {
        bool alone = true; long outer = T(0xec30), far = T(0xec84);
        foreach (var r in L) {
            long k = r.number; if (list(k) != 0) continue; bool own = v is not null && tracked(v) && v.cls != 0xc && restricted(v), any = false, mark = false; long s = dense(); bits(k, s); long at = m.alloc(4);
            foreach (int d in r.defs.all()) {
                if (r.pointers && !m.has(T(0xec8c), d)) continue; if (d < first) { any = mark = true; continue; }
                foreach (var p in defs[d].points) { if (p.cls == 0xc) { mark = true; if (p.p != outer && inside(p.p) == 0) continue; } if (p.cls == 0xe) { own = true; for (long o = p.p; o != 0; o = m.u32(o + 0x10)) add(s, m.u32(o + 0x3c), 0); } else if (p.p == outer) any = true; else member(at, p); }
            }
            if (!own) { alone = false; if (mark) m.put(far, k); if (any) member(at, m.sy(outer)); } if (m.u32(at) == 0 && !own) { member(at, m.sy(outer)); m.put(far, k); }
            list(k, m.u32(at)); foreach (var p in cells(m.u32(at))) if (p.cls == 0xc) or(s, nr(p)); else add(s, nr(p), 0);
        }
        return alone;
    }
    /// <summary>ComputePointsAtSets 1006fe90</summary>
    void contents() {
        size = T(0xec50); long n = T(0xec48), A = T(0xec30), B = T(0xec34), C = T(0xec38), far = T(0xec84); lists = m.alloc(n * 4); sets = m.alloc(n * 4); set(0xebf0, lists); set(0xebf4, sets); foreach (long k in new[] { 6L, 1, 4, 5 }) bits(k, dense()); if (T(0xec6c) != 0) bits(T(0xec6c), dense());
        long v = filled(A, true); m.w32(A + 0x3c, v); if (inside(B) != 0) { v = filled(B); bits(T(0xec3c), v); list(T(0xec3c), inside(B)); m.w32(B + 0x3c, v); } long w = 0; if (inside(A) != 0) m.w32(A + 0x3c, w = filled(A));
        if (inside(C) != 0) { long z = dense(); or(z, v); or(z, w); bits(T(0xec40), z); list(T(0xec40), inside(C)); m.w32(C + 0x3c, z); }
        long top = worst - 1; for (long s = T(0xec44); s != 0; s = m.u32(s + 0x34), top -= 3) {
            if (inside(s) != 0) m.w32(s + 0x3c, filled(s));
            for (long k = top; k > top - 3; k--) { m.put(far, k); bits(k, dense()); void with(long x) { member(lists + k * 4, m.sy(x)); or(bits(k), m.u32(x + 0x3c)); } if (inside(s) != 0) with(s); with(A); if (inside(B) != 0 && T(0xec74) != 0) with(B); }
        }
        m.put(far, 6); m.put(far, 1);
        foreach (var x in live.ToList()) {
            if (x.@base == x && x.cls is 4 or 5 or 7 or 8 && x.@base == x) { long k = number(fe(x)); list(k, 0); member(lists + k * 4, x); if (bits(k) == 0) bits(k, dense()); add(bits(k), nr(x), 0); }
            if (tracked(x)) named(x, of(x)); else if (x.@base == x && T(0xebe0) != 0 && nr(x) != 0) member(lists + 4, x);
        }
        named(null, several); foreach (var (from, r) in loaded) if (!named(null, [r]) && from != 0) { foreach (var x in cells(list(from)).ToList()) member(lists + r.number * 4, x); or(bits(r.number), bits(from)); }
        records(far, A, B);
        foreach (var (from, to) in split) { bits(to, dense()); foreach (var x in cells(list(from)).ToList()) if (x.cls is not (0xe or 0xc)) { member(lists + to * 4, x); add(bits(to), nr(x), 0); } }
        for (long a = T(0xecd8); a != 0; a = m.u32(a)) { long k = m.u32(a + 4); if (bits(k) == 0) bits(k, dense()); foreach (long i in m.members(m.u32(a + 8)).ToList()) { foreach (var x in cells(list(i)).ToList()) member(lists + k * 4, x); or(bits(k), bits(i)); } }
        foreach (long s in new[] { far, T(0xec14) }) foreach (long k in m.members(s).ToList()) m.take(T(0xecf8), k); foreach (long k in m.members(T(0xecf8)).ToList()) if (list(k) == 0) nameless(k);
    }
    /// <summary>a number without a variable behind it (the object of a restrict pointer) gets a made one, `RestrictPAS_n` (newnametabwithname 10122d40, datalloc 100649a0)</summary>
    void nameless(long k) {
        m.hit("sets: a made variable"); long f = m.alloc(0x80), c = m.alloc(0x21); string text = $"RestrictPAS_{k}"; for (int i = 0; i < text.Length; i++) m.w8(c + i, text[i]);
        m.w32(f + 4, c); m.w32(f + 0x1c, 8); m.w32(f + 0x20, 0x2000); m.w32(f + 0x28, m.key()); m.w8(f + 0x34, 1); m.w8(f + 0x35, 0x26); m.w32(f + 0x3b, 4 << 5 | 2); m.w8(f + 0x3f, 2); m.w8(f + 0x40, 3 << 4); m.w32(f + 0x18, StkStackAlloc.place(m, 8, 8)); m.w32(f + 0x20, m.u32(f + 0x20) | 0x800);
        long n = m.alloc(8); m.w32(n, T(0x108c0)); m.w32(n + 4, f); set(0x108c0, n); number(f, k); var v = variable(f); v.b9 |= 2; member(lists + k * 4, v); m.w32(v.p + 0x3c, bits(k)); m.w32(v.p + 0x38, list(k)); m.put(T(0xecfc), k);
    }

    /// <summary>from the walk to the sets</summary>
    public void third() {
        closure(); inner(); foreach (long f in new[] { 0xeca4L, 0xecac }) set(f, T(0xec48)); foreach (long f in new[] { 0xeca8L, 0xecb0 }) set(f, T(0xec50)); set(0xec48, T(0xec48) + 16); set(0xec50, T(0xec50) + 16); set(0xec84, m.emptySet(0)); contents(); returned(); set(0xecd4, 0);
    }
}

/// <summary>three parts, up to ItfFlagParamsGoingGlobal 10051b90</summary>
public static class InterferenceSets {
    public const long at = 0x10052840; public const string until = "ItfFlagParamsGoingGlobal"; public const bool chain = true;
    public static void run(Mem m) { var i = new Interference(m); i.begin(); i.second(); i.third(); Interference.kept.AddOrUpdate(m, i); }
    static string name(Sy v) => v.cls is 0xc or 0xe ? $"s{v.cls:x}" : $"{v.id}"; internal static string list(Mem m, long c) { var L = new List<string>(); for (; c != 0; c = m.u32(c)) L.Add(name(m.sy(m.u32(c + 4)))); return string.Join(" ", L); }
    internal static string dense(Mem m, long s) { if (s == 0) return "-"; var L = new List<long>(); long n = m.u32(s + 4) >> 8; for (long i = 0; i < (n + 31) / 32; i++) { long w = m.u32(m.u32(s) + i * 4); for (int k = 0; k < 32; k++) if ((w >> k & 1) != 0) L.Add(i * 32 + k); } return $"({n}) " + string.Join(" ", L); }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (long f in new[] { 0xec48L, 0xec50, 0xeca4, 0xeca8 }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}: model {a.T(f):x}, real {b.T(f):x}";
        static string set(Mem m, long s) => string.Join(" ", m.members(s)); foreach (long f in new[] { 0xec84L, 0xecf8, 0xecfc, 0xec14 }) if (set(a, a.T(f)) is var x && set(b, b.T(f)) is var y && x != y) yield return $"set T+{f:x}: model {x}, real {y}";
        for (long k = 0; k < b.T(0xec48); k++) { string x = list(a, a.u32(a.T(0xebf0) + k * 4)), y = list(b, b.u32(b.T(0xebf0) + k * 4)); if (x != y) yield return $"list {k}: model {x}, real {y}"; x = dense(a, a.u32(a.T(0xebf4) + k * 4)); y = dense(b, b.u32(b.T(0xebf4) + k * 4)); if (x != y) yield return $"bits {k}: model {x}, real {y}"; }
        foreach (var (p, q) in a.symbols().Zip(b.symbols())) if (q.cls != 0x10 && (p.b9 != q.b9 || p.cls != q.cls || p.type != q.type || p.align != q.align || p.id != q.id)) yield return $"symbol {q.id}: model {p.cls:x} {p.b9:x} {p.type:x} {p.align}, real {q.cls:x} {q.b9:x} {q.type:x} {q.align}";
        if (a.T(0xdd14) != b.T(0xdd14)) yield return $"places on the stack: model {a.T(0xdd14)}, real {b.T(0xdd14)}";
    }
}
