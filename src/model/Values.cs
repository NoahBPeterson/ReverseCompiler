namespace model;

/// <summary>The table of values: every expression has one variable that holds its value, and equal expressions have the same one. An entry (0x14 bytes): +0 next in its bucket, +4 operation, +8 type, +0xc operands, +0x10 the variable.
/// On a variable: +0x1c its entry, +0x3c the entries that read it, +0x40 what its own entry reads (cells: +0 / +4 next, +8 reader, +0xc read), +0x44 the copies into it, +0x48 what is no longer right when it is written, +0x4c the copies and facts
/// that name it</summary>
public sealed class Values(Mem m) {
    const long PLACE = 0x4fe, COPY = 0x510, KEPT = 0x51a, EQ = 0x53f, GE = 0x544, BUCKETS = 0xe0f0;
    static long K(long t) => t >> 12 & 0x1f; static bool whole(long t) => K(t) is >= 1 and <= 4;
    static bool commutes(long op) => op is 0x52c or 0x52e or 0x531 or 0x532 or 0x533 or EQ or 0x540;
    /// <summary>while the table is built (T+0xeab8), what a write through one of the largest alias sets ends is collected and entered once</summary>
    Dictionary<long, HashSet<long>>? late;

    // ---------------------------------------------------------------- finding and entering
    /// <summary>HshOperand 100a5780: an operand that is part of the value; the registers of an address are not</summary>
    public Tu part(Tu a) => a.no || a.kind > 8 || a.kind < 3 && (a.fl & 0x80) != 0 ? m.tu(0) : a;
    /// <summary>HshGetLeafVal 100a57a0</summary>
    uint number(Tu a) => unchecked((uint)(a.kind switch { 4 => m.u32(m.u32(a.p + 0x24) + 0x28), 7 => m.u8(a.p + 0x28), > 7 => m.u32(a.p + 0x24), _ => m.u32(m.u32(a.p + 0x24) + 0x20) }));
    /// <summary>HshGetKey 100a57e0</summary>
    long bucket(long op, long type, List<Tu> L) { uint k = (uint)((type & 0xfff) + op); foreach (var a in L) k = unchecked(k + number(a)); return k % 101; }
    static bool same(List<Tu> A, List<Tu> B) => A.Count == B.Count && A.Zip(B).All(z => z.First.cmp(z.Second) == 0);
    public List<Tu> operands(long entry) { var L = new List<Tu>(); for (var a = m.tu(m.u32(entry + 0xc)); !a.no; a = a.next) L.Add(a); return L; }
    /// <summary>HshFindEntry 100a1f20: conversions ask for operands of exactly one type, and from a real number for the sign of the result; divisions, right shifts and tests for exactly their own type; everything else only for the width</summary>
    long find(long b, long op, long type, List<Tu> L) {
        bool exact = op is 0x534 or 0x535 or 0x536 or 0x537 or 0x53d or >= 0x541 and <= 0x544;
        for (long e = m.T(BUCKETS + b * 4); e != 0; e = m.u32(e)) {
            if (m.u32(e + 4) != op) continue; long t = m.u32(e + 8); if (exact ? t != type : !Leaves.compatible(m, t, type)) continue; var O = operands(e);
            if (op == 0x514) { if (O[0].cmp(L[0]) == 0 && O[0].type == L[0].type && ((K(L[0].type) != 5 || !whole(type)) && m.T(0x123f4) == 0 || K(t) == 1 == (K(type) == 1))) return e; continue; }
            if (same(O, L) || !exact && commutes(op) && O.Count > 1 && L.Count > 1 && O[0].cmp(L[1]) == 0 && O[1].cmp(L[0]) == 0) return e;
        }
        return 0;
    }
    /// <summary>HshInsertEntry 101842e0 with SymMakeHashVar 100a7410: the variable comes out of a block of its own, the number of a freed one is never used again</summary>
    long insert(long b, long op, long type, List<Tu> L) {
        long e = m.alloc(0x14); var v = m.temp(type, 15); m.put(m.T(0xe2b0), v.id); m.w32(e + 0x10, v.p); m.w32(v.p + 0x1c, e); m.w32(e + 4, op); m.w32(e + 8, type);
        long at = e + 0xc; foreach (var a in L) { var u = m.use(a); m.w32(at, u.p); at = u.p + 4; }
        m.w32(at, 0); m.w32(e, m.T(BUCKETS + b * 4)); m.w32(m.tls + BUCKETS + b * 4, e); m.w32(m.tls + 0xe284, m.T(0xe284) + 1);
        if (op == PLACE) { m.w32(v.p + 0x34, m.T(0xe28c)); m.w32(m.tls + 0xe28c, v.p); m.w32(m.tls + 0xe288, m.T(0xe288) + 1); } return e;
    }
    Sy enter(long op, long type, out bool isnew, params Tu[] ops) {
        var L = ops.TakeWhile(a => !a.no).ToList(); long b = bucket(op, type, L), e = find(b, op, type, L); if (isnew = e == 0) e = insert(b, op, type, L); var v = m.sy(m.u32(e + 0x10)); m.w32(v.p + 0x1c, e); return v;
    }
    /// <summary>the variable of a value that is in the table already, or nothing</summary>
    public Sy look(long op, long type, params Tu[] ops) { var L = ops.TakeWhile(a => !a.no).ToList(); long e = find(bucket(op, type, L), op, type, L); return m.sy(e == 0 ? 0 : m.u32(e + 0x10)); }
    /// <summary>HshEnterLocal 100a4ae0</summary>
    public Sy enter(long op, long type, params Tu[] ops) => enter(op, type, out _, ops);
    public Tu leaf(Sy v, long type) { var x = m.make(2, m.reads(v), type); x.sym = v; return x; }
    /// <summary>a variable, or the variable that stands for a place in memory</summary>
    Sy named(Tu a) => a.kind is 1 or 2 or 5 or 6 ? a.sym : m.sy(0);
    void names(Sy x, Sy A) { if (m.u32(x.p + 0x4c) == 0) m.w32(x.p + 0x4c, m.emptySet(0xc)); m.put(m.u32(x.p + 0x4c), A.id); }
    /// <summary>HshEnterAssertion 100a2cf0: a fact about two operands</summary>
    public Sy fact(long op, long type, Tu a, Tu b) { var F = enter(op, type, out bool isnew, a, b); if (isnew) foreach (var x in new[] { named(a), named(b) }) if (!x.no) { reads(x, F); names(x, F); } return F; }
    /// <summary>HshEnter 100cf2e0: a fact, or a value with one or two operands</summary>
    public Sy any(long op, long type, Tu a, Tu b) => op is >= EQ and <= GE ? fact(op, type, a, b) : enter(op, type, a, b);
    /// <summary>HshCompareAssertion 10164f30: the fact a branch asks for, noted on its compare</summary>
    public void compare(Tu x) {
        var u = x.user(); if (u.no || u.kind != 0x11) return; long op = (u.cc & 0x1f) switch { 1 => EQ, 2 => 0x540, 3 => 0x541, 4 => 0x542, 5 => 0x543, _ => GE }; m.w32(x.p + 0x2c, fact(op, x.type, x.src, x.src.next).p);
    }
    /// <summary>HshEnterAssign 100d8d20: the copy `d = s` as a value of its own</summary>
    public Sy assign(Tu x, bool listed) {
        var (d, s) = (x.dst, x.src); var A = enter(COPY, x.type, out bool isnew, d, s);
        if (isnew) {
            var o = m.tu(m.u32(m.u32(A.p + 0x1c) + 0xc)); o.fl &= ~0x2100L; var (q, p) = (d.sym, named(s)); if (!p.no) { reads(p, A); names(p, A); } m.put(m.T(0xe2a8), A.id); reads(q, A); names(q, A);
            if (!p.no && p.cls == 3) m.put(m.T(0xe2ac), A.id); if (listed && p != q) { long c = m.alloc(8); m.w32(c, m.u32(q.p + 0x44)); m.w32(c + 4, A.p); m.w32(q.p + 0x44, c); }
        }
        m.w32(x.p + 0x2c, A.p); if ((x.bd & 0x20) != 0) m.w16(A.p + 0x3a, m.u16(A.p + 0x3a) | 0x100); return A;
    }

    // ---------------------------------------------------------------- what a write ends
    long ends(Sy v) { if (m.u32(v.p + 0x48) == 0) { m.w32(v.p + 0x48, m.emptySet(0xc)); m.put(m.u32(v.p + 0x48), v.id); } return m.u32(v.p + 0x48); }
    /// <summary>SbvOrWithChange</summary>
    bool join(long set, IEnumerable<long> more) { var had = m.members(set).ToHashSet(); int n = had.Count; had.UnionWith(more); if (had.Count == n) return false; m.fill(set, had); return true; }
    /// <summary>HshAddToKillList 1015dcf0, HshInsertKill 100d85a0: the value E is calculated from x</summary>
    public void reads(Sy x, Sy E) {
        for (long c = m.u32(x.p + 0x3c); c != 0; c = m.u32(c)) if (m.u32(c + 8) == E.p) return;
        long z = m.alloc(0x10); m.w32(z + 8, E.p); m.w32(z, m.u32(x.p + 0x3c)); m.w32(x.p + 0x3c, z); m.w32(z + 0xc, x.p); m.w32(z + 4, m.u32(E.p + 0x40)); m.w32(E.p + 0x40, z); ends(E); ends(x); spread(E); stale = true;
    }
    /// <summary>a value was entered since `union` ran. The compiler makes the union anew after every one, outside of HshBuildTable</summary>
    public bool stale;
    /// <summary>HshUpdateKillVectors 10138eb0: what ends with E ends with everything E is calculated from, over any number of steps, with the overlapping parts of a value read in another type, and with every place that may be the same</summary>
    void spread(Sy E) {
        long own = m.u32(E.p + 0x48); for (long c = m.u32(E.p + 0x40); c != 0; c = m.u32(c + 4)) { var x = m.sy(m.u32(c + 0xc)); if (join(m.u32(x.p + 0x48), m.members(own).ToList())) spread(x); }
        var b = E.@base; long e = m.u32(b.p + 0x1c); if (e != 0 && !b.@base.part.no) for (var y = b; !y.no; y = y.part) if (y != E && y.off < E.off + E.size && E.off < y.off + y.size) {
            if (join(ends(y), m.members(own).ToList())) spread(y); if (join(own, m.members(ends(y)).ToList())) spread(E);
        }
        if (m.u32(b.p + 4) != 0) { if (b.cls is 7 or 8 || (b.b9 & 2) != 0) foreach (long k in m.members(m.u32(m.T(0xebc8) + index(b) * 4)).ToList()) join(m.u32(m.T(0xe298) + k * 4), m.members(own)); return; }
        if (e == 0) return; long op = m.u32(e + 4); if (op == PLACE) through(m.u32(m.tu(m.u32(e + 0xc)).next.p + 0x28), own);
        else if (op == 0x545 || op == 0x553 && (m.glob(0x102e767c + 24 * m.u32(m.u32(e + 0xc) + 0x28)) & 1) != 0) foreach (var a in operands(e)) if (a.kind == 0xb) through(m.u32(a.p + 0x24), own);
    }
    /// <summary>the alias number of a variable of the source</summary>
    public long index(Sy v) { long f = m.u32(v.p + 4), e = m.T(0x858 + (m.u32(f + 0x28) & 0x3ff) * 4); while (e != 0 && m.u32(e + 4) != f) e = m.u32(e); return e == 0 ? 0 : m.u32(e + 0xc); }
    void through(long n, long own) {
        if (late is not null && n <= m.T(0xec4c)) { if (!late.TryGetValue(n, out var S)) S = late[n] = []; S.UnionWith(m.members(own)); return; }
        write(n, m.members(own).ToList());
    }
    void write(long n, ICollection<long> S) { foreach (long k in m.members(m.u32(m.T(0xebc8) + n * 4)).ToList()) { long t = m.u32(m.T(0xe294) + k * 4); if (t != 0) join(t, S); join(m.u32(m.T(0xe298) + k * 4), S); } }
    /// <summary>HshRebuildAllAliasIndirKillVector 10139940: everything that lies in memory</summary>
    public void union() { stale = false; long u = m.T(0xe2a4); if (u != 0) m.fill(u, m.members(m.T(0xebfc)).Concat(m.members(m.T(0xec00))).SelectMany(n => m.members(m.u32(m.T(0xe298) + n * 4))).ToHashSet()); }
    /// <summary>HshUpdateKillLists 100cec40: the entry of E is calculated from all its operands; from all variables of an alias set, with their parts</summary>
    public void enlist(Sy E) {
        foreach (var a in operands(m.u32(E.p + 0x1c))) if (!named(a).no) reads(named(a), E); else if (a.kind == 0xb) foreach (var v in m.within(m.u32(a.p + 0x24)).ToList()) for (var y = v; !y.no; y = y.part) reads(y, E);
    }
    /// <summary>HshBuildKillLists 10138c60</summary>
    void enlist() {
        late = []; for (long b = 0; b < 101; b++) for (long e = m.T(BUCKETS + b * 4); e != 0; e = m.u32(e)) enlist(m.sy(m.u32(e + 0x10))); var L = late; late = null; foreach (var (n, S) in L) write(n, S); union();
    }

    // ---------------------------------------------------------------- building
    /// <summary>HshMarkAsConvertedFromSDSU 101a0110: the value took the place of a temporary, once or more often</summary>
    void took(Sy v) { long s = m.T(0xeac0); if (m.has(s, v.id)) m.put(m.T(0xeabc), v.id); else m.put(s, v.id); }
    static bool single(Tu d) => d.kind is 1 or 2 && !d.sym.def.no;
    /// <summary>HshFixDst 101a0020: the instruction sets the value variable; what it set before gets a copy behind it, a temporary with one reader is replaced there</summary>
    public void target(Tu x, Tu v) {
        var d = x.dst; if (!single(d)) { m.line = x.line; m.ins(COPY, x.type, d, m.tu(0), v).after(x); x.replaceDst(d, v); return; }
        var old = d.sym.@base; var u = x.user(out var r); long type = r.type; x.replaceDst(d, v); var w = u.replace(r, v); if (type != m.glob(0x103e79d4) && w.kind is not (3 or 4)) m.recast(w, type); m.free(old); took(w.sym);
    }
    /// <summary>the variables of places by the number of their base (T+0xeac4, IndirMap::AddIndir 100cee50)</summary>
    public void based(Sy v, Sy M) { var B = m.places(); if (!B.TryGetValue(v.id, out var S)) S = B[v.id] = []; S.Add(M.id); }
    /// <summary>HshBuildTable 100a4b80</summary>
    public void build() {
        long INT = m.glob(0x103e81c8);
        for (var x = m.first; !x.no; x = x.next) {
            m.line = x.line; if (!x.instr) continue;
            foreach (var a in x.srcs().Concat(x.dsts()).Where(a => a.kind is 5 or 6).ToList()) { var M = enter(PLACE, a.type, a.@base, m.num(INT, a.aset)); a.sym = M; based(a.@base.sym, M); }
            switch (x.kind) {
                case 0xc: operation(x); break;
                case 0x10: { var c = x.src.sym.def; var s = x.src.next; target(x, leaf(enter(0x552, x.type, part(c.src), part(c.src.next), part(s), part(s.next), m.num(INT, m.u8(x.p + 0x3c)), m.num(INT, c.type)), x.type)); break; }
                case 0x12 when x.shares() && !x.dst.no && !x.dst.effectOfSetting(): target(x, leaf(enter(x.op, x.type, arguments(x, INT)), x.type)); break;
                case 0xd or 0xe or 0x12 or 0x15: address(x); break;
            }
        }
        foreach (var x in m.list()) if (x.op == COPY) assign(x, true); enlist(); m.line = 0;
    }
    /// <summary>a call or an intrinsic whose result is an address that is read next: it stays in a variable, over the ends of blocks too (+0xb bit 2)</summary>
    public void address(Tu x) { if (x.dst.no || !single(x.dst) || x.user(out var r).no || (r.fl & 0x80) == 0) return; plain(x, r); if (x.kind == 0xe) x.dst.sym.bb |= 4; }
    /// <summary>ChangeSDSUtoSDMU 1016c6a0: a temporary with one reader becomes a variable</summary>
    public void plain(Tu x, Tu r) { var v = x.dst.sym; foreach (var a in new[] { x.dst, r }) if (!a.no && a.kind != 2) { a.kind = 2; a.op = 0x4fc; } m.defines(v, m.tu(0)); }
    void operation(Tu x) {
        if (x.op == 0x50d) return; if (x.op == 0x53d) { compare(x); return; } if (x.op == COPY) { if (single(x.dst)) target(x, leaf(enter(KEPT, x.type, part(x.src)), x.type)); return; }
        if (x.op == 0x52d && x.cls == 1 && x.src.next.kind == 7) { x.src.next.val = unchecked(-x.src.next.val); x.op = 0x52c; } if (x.effect(true)) return;
        var a = part(x.src); var b = a.no ? a : part(x.src.next); target(x, leaf(any(x.op, x.type, a, b), x.type));
    }
    /// <summary>102a33a6: what an argument is made of; the end of a state stands for itself, of anything else the value one step further back</summary>
    Tu from(Tu a) { var d = a.sym.def; if (d.op == 0x57a) return a; while (d.op is not (0x50d or 0x524)) { m.hit("arguments: one step further back"); d = d.src.sym.def; if (d.op == 0x57a) break; } return d.src; }
    /// <summary>HshEnterArgList 1019e8e0: an intrinsic is its number and what its arguments are made of; a call its target</summary>
    public Tu[] arguments(Tu x, long INT) {
        var L = new List<Tu>(); IEnumerable<Tu> S = x.srcs(); if (x.kind == 0xe) { L.Add(x.src); S = S.Skip(1); } else { long n = m.u16(x.p + 0x48); L.Add(m.num(INT, n)); if (n == 0xba4) { L.Add(x.src); S = S.Skip(1); } }
        foreach (var a in S) if ((a.fl & 0x80) == 0) L.Add(a.kind == 0xb ? a : from(a)); return L.ToArray();
    }

    // ---------------------------------------------------------------- comparison
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (long s in new[] { 0xe2a4L, 0xe2a8, 0xe2ac, 0xe2b0, 0xeabc, 0xeac0 }) if (!Global.same(a, b, s)) yield return $"T+{s:x}: model {string.Join(' ', a.members(a.T(s)).Except(b.members(b.T(s))).Take(9))}, real {string.Join(' ', b.members(b.T(s)).Except(a.members(a.T(s))).Take(9))}";
        for (long i = 0; i < 101; i++) { string x = row(a, i), y = row(b, i); if (x != y) yield return $"bucket {i}: model {x}, real {y}"; }
        foreach (long t in new[] { 0xe294L, 0xe298 }) for (long n = 0; n <= b.T(0xebc4); n++) { long p = a.u32(a.T(t) + n * 4), q = b.u32(b.T(t) + n * 4); if ((p == 0) != (q == 0) || !a.members(p).SequenceEqual(b.members(q))) yield return $"table {t:x} number {n}"; }
        var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id);
        foreach (var v in a.symbols()) if (v.cls != 0x10) { if (!B.TryGetValue(v.id, out var w)) yield return $"symbol {v.id} is not there"; else { string x = facts(a, v), y = facts(b, w); if (x != y) yield return $"symbol {v.id} {what(a, v)}: model {x}, real {y}"; } }
        static string of(Mem m, Tu x) => string.Join(' ', x.srcs().Concat(x.dsts()).Where(o => o.kind is 5 or 6).Select(o => o.sym.id)) + (x.op is COPY or 0x53d && m.u32(x.p + 0x2c) != 0 ? " of " + m.sy(m.u32(x.p + 0x2c)).id : "");
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr && y.instr && of(a, x) != of(b, y)) yield return $"{x.op:x}: model {of(a, x)}, real {of(b, y)}";
        var (P, Q) = (a.places(), b.places()); foreach (long k in P.Keys.Union(Q.Keys)) if (!P.TryGetValue(k, out var S) || !Q.TryGetValue(k, out var R) || !S.SetEquals(R)) yield return $"places of {k}";
    }
    static string row(Mem m, long b) { var o = new System.Text.StringBuilder(); var V = new Values(m); for (long e = m.T(BUCKETS + b * 4); e != 0; e = m.u32(e)) o.Append($"{m.u32(e + 4):x}:{m.u32(e + 8):x}({string.Join(',', V.operands(e).Select(a => $"{a.kind:x}.{V.number(a):x}"))})={m.sy(m.u32(e + 0x10)).id} "); return o.ToString(); }
    static string what(Mem m, Sy v) { long e = m.u32(v.p + 0x1c); return e == 0 ? "" : $"{m.u32(e + 4):x}({string.Join(',', new Values(m).operands(e).Select(a => $"{a.kind:x}.{new Values(m).number(a):x}"))})"; }
    static string facts(Mem m, Sy v) {
        string set(long at) => m.u32(v.p + at) == 0 ? "-" : string.Join(' ', m.members(m.u32(v.p + at))); string chain(long at, long next, long who) { var o = new List<long>(); for (long c = m.u32(v.p + at); c != 0; c = m.u32(c + next)) o.Add(m.sy(m.u32(c + who)).id); return string.Join(' ', o); }
        return $"c{v.cls} {v.type:x} read by {chain(0x3c, 0, 8)}; reads {chain(0x40, 4, 0xc)}; copies {chain(0x44, 0, 4)}; ends {set(0x48)}; named in {set(0x4c)}; {m.u16(v.p + 0x3a):x}";
    }
}
/// <summary>HshBuildTable 100a4b80: every operation sets the variable of its value, variables of the source get it by a copy behind the operation</summary>
public static class HshBuildTable { public static void run(Mem m) => new Values(m).build(); public static IEnumerable<string> check(Mem a, Mem b) => Values.check(a, b); }
