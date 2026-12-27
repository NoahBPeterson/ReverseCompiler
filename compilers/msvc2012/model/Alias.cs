namespace model;

/// <summary>which places may be the same: the questions of the passes to the alias sets (chapter 05 of the notes)</summary>
public static class Alias {
    /// <summary>a sparse set of numbers: 64 bits a cell (+0 first number, +4 bits, +0xc next cell), sorted</summary>
    public static IEnumerable<long> members(this Mem m, long set) {
        if (set != 0) for (long c = m.u32(set); c != 0; c = m.u32(c + 0xc)) for (int i = 0; i < 64; i++) if ((m.u32(c + 4 + i / 32 * 4) >> i % 32 & 1) != 0) yield return m.u32(c) + i;
    }
    public static bool has(this Mem m, long set, long n) { if (set != 0) for (long c = m.u32(set); c != 0 && m.u32(c) <= n; c = m.u32(c + 0xc)) if (n - m.u32(c) < 64) return (m.u32(c + 4 + (n - m.u32(c)) / 32 * 4) >> (int)((n - m.u32(c)) % 32) & 1) != 0; return false; }
    /// <summary>the set gets these members and no others</summary>
    public static void fill(this Mem m, long set, IEnumerable<long> members) {
        long at = set; m.w32(at, 0); foreach (var g in members.Distinct().GroupBy(n => n & ~63L).OrderBy(g => g.Key)) { long c = m.alloc(0x10); m.w32(c, g.Key); foreach (long n in g) { long w = c + 4 + (n & 32) / 8; m.w32(w, m.u32(w) | 1L << (int)(n & 31)); } m.w32(at, c); at = c + 0xc; }
    }
    /// <summary>SbvSetBit, SbvClrBit: one member more or less</summary>
    public static void put(this Mem m, long set, long n) { long at = set, k = n & ~63L; while (m.u32(at) is var c && c != 0 && m.u32(c) < k) at = c + 0xc; long x = m.u32(at); if (x == 0 || m.u32(x) != k) { long z = m.alloc(0x10); m.w32(z, k); m.w32(z + 0xc, x); m.w32(at, z); x = z; } x += 4 + (n & 32) / 8; m.w32(x, m.u32(x) | 1L << (int)(n & 31)); }
    public static void take(this Mem m, long set, long n) { long at = set, k = n & ~63L; while (m.u32(at) is var c && c != 0 && m.u32(c) < k) at = c + 0xc; long x = m.u32(at); if (x == 0 || m.u32(x) != k) return; long w = x + 4 + (n & 32) / 8; m.w32(w, m.u32(w) & ~(1L << (int)(n & 31))); if (m.u32(x + 4) == 0 && m.u32(x + 8) == 0) m.w32(at, m.u32(x + 0xc)); }
    static bool memory(Tu a) => a.kind is 6 or 0xb; static long set(Tu a) => a.kind == 6 ? a.aset : a.m.u32(a.p + 0x24);

    /// <summary>the set a number stands for: a piece of an object has a number of its own</summary>
    public static long root(this Mem m, long s) => s >= m.T(0xec48) ? m.u32(m.T(0xec1c) + (s - m.T(0xec48)) * 0x10) : s;
    /// <summary>the variables of an alias set, one by one; an entry of class 0xc is a list itself</summary>
    public static IEnumerable<Sy> inside(this Mem m, long s) { for (long x = m.u32(m.T(0xebf0) + m.root(s) * 4); x != 0; x = m.u32(x)) { var v = m.sy(m.u32(x + 4)); if (v.cls != 0xc) yield return v; else for (long y = m.u32(v.p + 0x38); y != 0; y = m.u32(y)) yield return m.sy(m.u32(y + 4)); } }

    /// <summary>ItfPartialInterf 100ddb70: may the two operands be one place, wholly or in part? Constants and addresses touch nothing</summary>
    public static bool meets(this Tu a, Tu b) {
        var m = a.m; if (a == b) return true; if (b.kind is 1 or 2) return m.touches(a, b); if (a.kind is 1 or 2) return m.touches(b, a);
        return memory(a) && memory(b) && m.meets(set(a), set(b));
    }
    /// <summary>ItfPasInterf 100de4f0: may two alias sets hold the same place? A number behind TLS+0xec48 is a piece of an object: two pieces of one object are compared by their place, otherwise it stands for its set. A set only floats are in
    /// and one only pointers are in have nothing to do with each other</summary>
    public static bool meets(this Mem m, long a, long b) {
        if (a == 2 || b == 2) return false; if (a == 3 || b == 3) return a == b; if (a == b || a == 1 || b == 1) return true;
        long n = m.T(0xec48); long piece(long x) => m.T(0xec1c) + (x - n) * 0x10;
        if (a >= n && b >= n && m.u8(m.tls + 0xec7c) != 0) { long p = piece(a), q = piece(b); if (m.u32(p + 4) == m.u32(q + 4)) return m.i32(q + 0xc) < m.i32(p + 0xc) + m.i32(p + 8) && m.i32(p + 0xc) < m.i32(q + 0xc) + m.i32(q + 8); }
        if (a >= n) a = m.u32(piece(a)); if (b >= n) b = m.u32(piece(b));
        long x = m.u32(m.T(0xebf4) + a * 4), y = m.u32(m.T(0xebf4) + b * 4), words = (m.u32(x + 4) >> 8) + 63 >> 6; bool common = false;
        for (long i = 0; i < words * 8 && !common; i += 4) common = (m.u32(m.u32(x) + i) & m.u32(m.u32(y) + i)) != 0;
        if (!common) return m.T(0xebdc) != 0 && m.lodgers(a).Any(v => m.sharers(v).Any(o => (o.b9 & 2) != 0 && m.member(o, b)));
        bool only(long table, long s) => m.u8(m.T(table) + s) == 1;
        return !(only(0xec0c, a) && only(0xec10, b)) && !(only(0xec0c, b) && only(0xec10, a));
    }
    /// <summary>ItfNewPAS 101724a0: the number for `size` bytes that begin `off` bytes behind the start of the place `n`. Only a piece of an object (a number from TLS+0xec48 on) has numbers for its own pieces, everything else stays what it is</summary>
    public static long piece(this Mem m, long n, long off, long size) {
        long first = m.T(0xec48); if (m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0 || m.T(0xebc0) == 0 || n < first) return n;
        long line(long x) => m.T(0xec1c) + (x - first) * 0x10; long root = m.u32(line(n) + 4), set = m.u32(line(n)); return part(m, n, root, set, off + m.i32(line(n) + 0xc), size);
    }
    /// <summary>ItfNewPASAux 10055470: the number of a part of `root`, a new one when it has none</summary>
    internal static long part(Mem m, long n, long root, long set, long off, long size, long from = 0) {
        long first = m.T(0xec48); long line(long x) => m.T(0xec1c) + (x - first) * 0x10;
        if (from == 0) for (long x = m.T(0xebc4); x >= first; x--) if (m.u32(line(x) + 4) == root && m.i32(line(x) + 0xc) == off && m.u32(line(x) + 8) == size) return x;
        long z = m.T(0xebc4) + 1; m.hit("a piece of a place gets a number");
        void grow(long table, long count, long entry) { long had = m.T(count), more = had / 4 + 1, t = m.alloc((had + more) * entry); for (long i = 0; i < had * entry; i += 4) m.w32(t + i, m.u32(m.T(table) + i)); m.w32(m.tls + table, t); m.w32(m.tls + count, had + more); }
        if (z - first == m.T(0xec20)) grow(0xec1c, 0xec20, 0x10); m.w32(m.tls + 0xebc4, z); m.w32(line(z), set); m.w32(line(z) + 4, root); m.w32(line(z) + 0xc, off); m.w32(line(z) + 8, size); if (z == m.T(0xebd0)) grow(0xebc8, 0xebd0, 4);
        long touched(long x) => m.u32(m.T(0xebc8) + 4 * x); var T = new List<long>(); for (long x = z; x >= first; x--) if (from != 0 ? x == z || m.u32(line(x) + 4) == from : m.u32(line(x) + 4) == root && m.meets(z, x)) T.Add(x);
        T.AddRange(m.members(touched(n)).Where(x => from != 0 || x < first || m.u32(line(x) + 4) != root).ToList());
        void add(long at, long x) { if (m.u32(at) == 0) { m.w32(at, m.alloc(8)); m.w8(m.u32(at) + 4, 0); } long s = m.u32(at); if (!m.has(s, x)) m.fill(s, m.members(s).Append(x).ToList()); }
        foreach (long x in T.Distinct().OrderBy(x => x).ToList()) { add(m.T(0xebc8) + 4 * x, z); add(m.T(0xebc8) + 4 * z, x); }
        void also(long at, bool when) { if (when) m.fill(m.T(at), m.members(m.T(at)).Append(z).ToList()); }
        also(0xebf8, true); also(0xebfc, m.has(m.T(0xebfc), n)); also(0xec00, m.has(m.T(0xec00), n)); return z;
    }
    /// <summary>ItfGetValueNum 10172410: which object value a place belongs to, 0 for a whole set</summary>
    public static long value(Mem m, long n) => n >= m.T(0xec48) ? m.u32(m.T(0xec1c) + (n - m.T(0xec48)) * 0x10 + 4) : 0;
    /// <summary>ItfNewValuePas 10172510: the same place of another object value</summary>
    public static long anew(Mem m, long n) {
        if (n < m.T(0xec48)) return n; m.w32(m.tls + 0xec9c, m.T(0xec9c) + 1); long c = m.T(0xec1c) + (n - m.T(0xec48)) * 0x10; return part(m, n, m.T(0xec9c), m.u32(c), m.i32(c + 0xc), m.u32(c + 8), m.u32(c + 4));
    }
    /// <summary>ItfUpdatePasIndex 10172440: a memory operand goes over to the object value of the place `n`</summary>
    public static void follow(Tu o, long n) { var m = o.m; long first = m.T(0xec48); if (n < first) return; long at(long x) => m.i32(m.T(0xec1c) + (x - first) * 0x10 + 0xc); o.aset = m.piece(n, at(o.aset) - at(n), o.size); }
    /// <summary>ItfTotalInterf 100e49e0: does the first operand cover the second one completely?</summary>
    public static bool covers(this Tu a, Tu b) {
        var m = a.m; if (a == b) return true; static bool free(Tu x) => x.kind == 2 || x.kind == 1 && (x.phys.no || x.phys.cls == 2); static bool holds(Sy x, Sy y) => x.@base == y.@base && x.off <= y.off && y.off + y.size <= x.off + x.size;
        if (a.kind is 1 or 2) return free(a) ? free(b) && m.covers(a.sym, b.sym) : b.kind == 1 && !b.phys.no && holds(a.phys, b.phys);
        return a.kind == 6 && b.kind == 6 && a.aset == b.aset && a.aset >= m.T(0xec2c) && within(a, b);
    }
    /// <summary>ItfSymsTotalInterf 100e4610</summary>
    public static bool covers(this Mem m, Sy a, Sy b) { if (a.@base == b.@base) return a.off <= b.off && b.off + b.size <= a.off + a.size; if (m.T(0xebdc) == 0 || !lodger(a) || !lodger(b)) return false; long p = m.spot(a), q = m.spot(b); return p <= q && q + b.size <= p + a.size; }
    /// <summary>ItfSymsPartialInterf 100e50f0: behind the packing of the frame two variables can stand in the same place</summary>
    public static bool overlaps(this Mem m, Sy a, Sy b) { if (a.@base == b.@base) return a == b || a.off < b.off + b.size && b.off < a.off + a.size; if (m.T(0xebdc) == 0 || !lodger(a) || !lodger(b)) return false; long p = m.spot(a), q = m.spot(b); return p < q + b.size && q < p + a.size; }
    /// <summary>a variable with a place on the stack</summary>
    public static bool lodger(Sy v) => v.cls is 3 or 4 or 5 or 6;
    /// <summary>where on the stack the packing of the frame has put it</summary>
    public static long spot(this Mem m, Sy v) { var b = v.@base; return v.off - b.off + (b.cls == 3 ? m.i32(b.p + 0x2c) : m.i32(m.u32(b.p + 4) + 0x18)); }
    /// <summary>StkGetOverlayedSyms 100914e0: the variables that share a stretch of the stack with this one, itself included; the list holds the stretches (+0 start, +4 length, +8 variables, +0xc next)</summary>
    public static IEnumerable<Sy> sharers(this Mem m, Sy v) {
        var b = v.@base; long at = m.spot(b);
        for (long r = m.T(0x11500); r != 0; r = m.u32(r + 0xc)) if (at < m.i32(r) + m.i32(r + 4) && m.i32(r) < at + b.size) { var L = new List<Sy>(); for (long x = m.u32(r + 8); x != 0; x = m.u32(x)) L.Add(m.sy(m.u32(x + 4))); if (L.Contains(b)) return L; }
        return [];
    }
    /// <summary>the variables of a set with a place on the stack; the two lists of everything that lives outside (TLS+0xec30, 0xec34) are not opened</summary>
    static IEnumerable<Sy> lodgers(this Mem m, long s) { for (long x = m.u32(m.T(0xebf0) + s * 4); x != 0; x = m.u32(x)) { var v = m.sy(m.u32(x + 4)); if (v.cls != 0xc || v.p == m.T(0xec30) || v.p == m.T(0xec34)) { if (lodger(v)) yield return v; } else for (long y = m.u32(v.p + 0x38); y != 0; y = m.u32(y)) if (m.sy(m.u32(y + 4)) is var w && lodger(w)) yield return w; } }
    /// <summary>ItfStackLocIsMemberOfPas 100dcf70: the variable is in the set, or another one is that shares its place and has its address taken</summary>
    public static bool resident(this Mem m, Sy v, long s) => m.member(v, s) || m.T(0xebdc) != 0 && lodger(v) && m.sharers(v).Any(o => (o.b9 & 2) != 0 && m.member(o, s));
    /// <summary>IndirCompleteOverlap 101cc630: both addresses are a variable the sets know (+9 bit 8) and constants</summary>
    static bool within(Tu a, Tu b) {
        if (!a.index.no || !b.index.no) return false; if (place(a) is not { } p || place(b) is not { } q) return false; return p <= q && q + b.size <= p + a.size;
        static long? place(Tu x) {
            var v = x.@base; long at = x.disp; if (v.def.no || v.kind == 1 && !v.phys.no && v.phys.cls == 1) return (v.sym.b9 & 8) != 0 ? at : null;
            var d = v.sym.def; if (d.op is not (0x52c or 0x52d)) return null; var s = x.m.sy(0);
            foreach (var o in d.srcs()) if (o.kind is 1 or 2) { if (!s.no) return null; s = o.sym; } else if (o.kind != 7 || d.op == 0x52d && o == d.src) return null; else at += d.op == 0x52c ? unchecked((int)o.val) : -unchecked((int)o.val);
            return !s.no && (s.b9 & 8) != 0 ? at : null;
        }
    }

    /// <summary>GoptQuickInstrDominates 1018eae0: does every way to `b` come by `a`, inside one loop? Both have their block at +0x2c</summary>
    public static bool ahead(this Tu a, Tu b) {
        var m = a.m; Bl p = new(m, m.u32(a.p + 0x2c)), q = new(m, m.u32(b.p + 0x2c)); if (p == q) { for (var x = a; !x.no && x.kind != 0x19; x = x.next) if (x == b) return true; return false; }
        return q.under(p) && m.u32(p.p + 0xac) == m.u32(q.p + 0xac);
    }
    static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    /// <summary>an instruction and all that is calculated for it, the instruction itself first</summary>
    public static IEnumerable<Tu> tree(this Tu x) { yield return x; foreach (var a in x.srcs()) if (made(a)) foreach (var y in tree(a.sym.def)) yield return y; }
    /// <summary>GoptFindTreeTop 1009bd00: the instruction a value is calculated for in the end</summary>
    public static Tu top(this Tu x) { while (!x.dst.no && made(x.dst) && x.user() is { no: false } u) x = u; return x; }
    /// <summary>ItfSimplePasIndex 10179f00: the only variable of an alias set; a piece of memory stands for the set it was cut from</summary>
    public static Sy? only(this Mem m, long s) {
        if (s >= m.T(0xec48)) s = m.u32(m.T(0xec1c) + (s - m.T(0xec48)) * 0x10); long bits = m.u32(m.T(0xebf4) + s * 4), l = m.u32(m.T(0xebf0) + s * 4); if (bits == 0 || l == 0 || m.u32(l) != 0) return null; var v = m.sy(m.u32(l + 4)); if (v.cls == 0xc) return null;
        long words = m.u32(bits), n = m.u32(bits + 4) >> 8, c = 0; for (long i = 0; i < n; i += 32) c += System.Numerics.BitOperations.PopCount((uint)m.u32(words + i / 8)); return c == 1 ? v : null;
    }
}
