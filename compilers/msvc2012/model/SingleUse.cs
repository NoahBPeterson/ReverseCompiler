namespace model;

/// <summary>GoptSingleUseCopyProp 1010c770: a variable that is set once and read once before it is set again is replaced by its value, which is calculated in front of the reader then</summary>
public static class GoptSingleUseCopyProp {
    public static void run(Mem m) => new SingleUse(m).all();
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s;
        foreach (var (x, y) in a.list().Zip(b.list())) {
            if (!x.instr) continue; string at = $"{x.op:x} line {x.line}"; long f(Tu t, long o) => t.m.u8(t.p + o);
            if (x.line != y.line) yield return $"line of {at}: real {y.line}";
            if (f(x, 0x24) != f(y, 0x24)) yield return $"+0x24 of {at}: model {f(x, 0x24):x}, real {f(y, 0x24):x}"; if (f(x, 0x25) != f(y, 0x25)) yield return $"sharing mark of {at}: model {f(x, 0x25):x}, real {f(y, 0x25):x}";
            if (a.u32(x.p + 0x2c) != b.u32(y.p + 0x2c)) yield return $"block of {at}";
            foreach (var (s, t) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (s.kind == 2 && ((a.u16(s.sym.@base.p + 0x3a) ^ b.u16(t.sym.@base.p + 0x3a)) & 0x18) != 0) yield return $"candidate, {at}";
        }
        if (a.members(a.T(0xde3c)).Any() || b.members(b.T(0xde3c)).Any()) yield return "candidates";
    }
}

/// <summary>GoptSingleUseCopyPropRebuildCandidateList 1009b790: every variable that a copy writes, by the number of its base</summary>
public static class GoptSingleUseCopyPropRebuildCandidateList {
    public static void run(Mem m) {
        var C = m.list().Where(x => x.op == 0x510 && x.dst.kind == 2).Select(x => x.dst.sym.@base.id).ToList(); long s = 0; if (C.Count > 0) { s = m.alloc(8); m.w8(s + 4, 8); m.fill(s, C); } m.w32(m.tls + 0xde3c, s);
    }
    public static IEnumerable<string> check(Mem a, Mem b) { string text(Mem m) => m.T(0xde3c) == 0 ? "none" : string.Join(",", m.members(m.T(0xde3c))); if (text(a) != text(b)) yield return $"candidates: model {text(a)}, real {text(b)}"; if (text(a) != "none") a.hit("candidates"); else a.hit("no candidates"); }
}

public sealed class SingleUse(Mem m) {
    const long COPY = 0x510, CONVERT = 0x514, PAREN = 0x517, ARG = 0x50d, REAL = 5;
    /// <summary>the mark (+0x25) of a definition on its way: read once so far, given up for good. Every other value: not read yet</summary>
    const long ONCE = 0xa, NEVER = 0xb;
    static long mark(Tu x) => x.m.u8(x.p + 0x25); static void mark(Tu x, long v) => x.m.w8(x.p + 0x25, v); static void never(IEnumerable<Tu> L) { foreach (var x in L) mark(x, NEVER); }
    /// <summary>+0x24: how many values the instruction still waits for</summary>
    static long waits(Tu x) => x.m.u8(x.p + 0x24); static void wait(Tu x, long n) => x.m.w8(x.p + 0x24, waits(x) + n);
    /// <summary>what is known of a variable at one place: the definitions that reach it, and who has read it since, the last one first</summary>
    sealed class Reach { public List<Tu> defs = new(); public List<(Tu x, Tu leaf)> uses = new(); }
    readonly List<(Sy v, Tu d, Tu u)> pairs = new(); readonly Dictionary<long, Dictionary<long, Reach>> saved = new(); Dictionary<long, Reach> now = new(); List<Sy> wanted = new(); readonly List<Tu> tops = new();

    static bool made(Tu a) => !a.def.no; static bool obj(long type) => (type >> 12 & 0x1f) is 6 or 7;
    static bool overlap(Sy a, Sy b) => a == b || a.@base == b.@base && a.off < b.off + b.size && b.off < a.off + a.size;
    /// <summary>FindSrcSym 10060880</summary>
    static Tu leaf(IEnumerable<Tu> L, Sy v) => L.First(a => a.kind is 1 or 2 && overlap(a.sym, v));
    Bl home(Tu x) => new(m, m.u32(x.p + 0x2c)); void home(Tu x, long b) => m.w32(x.p + 0x2c, b);
    /// <summary>+0x3a of a variable: 8 a candidate, 0x10 global or its address is taken. Nobody wipes this: a candidate of the first run is looked after in the second one too, but not replaced any more</summary>
    long flags(Sy v) => m.u16(v.p + 0x3a); bool candidate(Sy v) => (flags(v) & 8) != 0; bool aliased(Sy v) => (flags(v) & 0x10) != 0;
    bool candidate(Tu a) => a.kind == 2 && candidate(a.sym.@base);
    Reach at(Sy v) { if (!now.TryGetValue(v.@base.p, out var r)) now[v.@base.p] = r = new(); return r; }

    public void all() {
        long set = m.T(0xde3c); if (set == 0) return; foreach (var x in m.list()) m.w8(x.p + 0x24, 0);
        var names = m.symbols().Where(s => s.cls != 0x10).ToDictionary(s => s.id); wanted = m.members(set).Select(n => names[n]).ToList(); m.w32(m.tls + 0xde3c, 0); if (wanted.Count == 0) return; foreach (var v in wanted) m.w16(v.p + 0x3a, flags(v) & ~0x10L | 8 | (m.has(m.T(0xec14), v.id) ? 0x10 : 0));
        long b = 0; foreach (var x in m.list()) { if (x.kind == 0x19) b = m.u32(x.p + 0x28); if (x.instr) home(x, b); }
        foreach (var k in m.blocks()) block(k);
        replace(pairs.Where(p => wanted.Contains(p.v)).OrderBy(p => p.v.id).Where(p => mark(p.d) == ONCE && (leaf(p.u.srcs(), p.v).fl & 0x4000) != 0).ToList());
        foreach (var x in m.list()) { if (x.instr) home(x, 0); if (mark(x) is ONCE or NEVER) mark(x, 0); }
    }

    // ---------------------------------------------------------------- which definition reaches which reader
    void block(Bl b) {
        now = new(); foreach (var a in b.from()) if (a.from.id < b.id) foreach (var (v, r) in saved[a.from.p]) {
                    var n = at(m.sy(v)); foreach (var d in r.defs) if (!n.defs.Contains(d)) n.defs.Insert(0, d);
                    foreach (var u in r.uses) if (n.uses.Count < 2) { if (n.uses.Count == 1 && n.uses[0].x == u.x) n.uses[0] = u; else n.uses.Insert(0, u); }
                }
        if (b.from().Take(2).Count() != 1) foreach (var r in now.Values) if (r.defs.Count != 1 || r.uses.Count != 1) { if (r.defs.Any(d => mark(d) != ONCE)) m.hit("A2 given up at a join"); never(r.defs.Where(d => mark(d) != ONCE)); }
        foreach (var x in b.list()) {
            if (x.kind == 0x17) foreach (var v in wanted.Where(v => v.cls == 5)) { var a = m.make(2, 0x4fc, v.type); a.sym = v; var d = m.make(0xc, COPY, v.type); d.dst = a; mark(d, NEVER); home(d, b.p); at(v).defs.Add(d); }          // what the caller hands over
            if (!x.instr) continue;
            foreach (var a in x.srcs()) if (candidate(a)) { if (restricted(a.sym.@base)) m.hit("A4 restrict"); else use(x, a); } else memory(a);
            foreach (var a in x.dsts()) if (candidate(a)) {
                    var r = at(a.sym); foreach (var d in r.defs) if (!a.covers(d.dst)) { m.hit("A4 set in part"); mark(d, NEVER); }
                    r.defs.Clear(); r.uses.Clear(); if (x.op != COPY) mark(x, NEVER); r.defs.Add(x);
                } else memory(a);
            if (x.op == 0x548 || x.kind == 0x14 && x.op != 0x58f && !(x.op == 0x577 && (m.u8(x.p + 0x3c) & 1) != 0)) { m.hit("A5 wall " + x.op.ToString("x")); foreach (var r in now.Values) never(r.defs.Where(d => mark(d) != ONCE || made(d.src))); }
        }
        Bl? loop = b.to().Where(a => a.to.id <= b.id).Select(a => a.to).FirstOrDefault();
        foreach (var (p, r) in now) {
            var v = m.sy(p); if (m.has(m.u32(b.p + 0x30), v.id)) { if (r.defs.Any(d => mark(d) == ONCE)) m.hit("A6 read later"); never(r.defs.Where(d => mark(d) == ONCE)); }
            if (aliased(v)) { m.hit("A6 global or aliased"); never(r.defs); r.defs.Clear(); r.uses.Clear(); }
            else if (loop is not null) for (var x = v; !x.no; x = x.part) if (overlap(x, v) && m.has(m.u32(loop.p + 0x2c), x.id)) { m.hit("A6 around a loop"); never(r.defs); break; }
        }
        saved[b.p] = now;
    }
    /// <summary>GoptSingleUseCpropUse 1010d710</summary>
    void use(Tu x, Tu a) {
        var r = at(a.sym); r.uses.Insert(0, (x, a));
        if (r.defs.Count == 1 && r.uses.Count == 1 && fits(r.defs[0], x, a)) { var d = r.defs[0]; m.hit(mark(d) == 0 ? "A4 pair" : "A4 second reader"); pairs.Add((a.sym.@base, d, x)); mark(d, mark(d) == 0 ? ONCE : NEVER); } else never(r.defs);
        if (r.uses.Count > 1) foreach (var u in r.uses) u.leaf.fl &= ~0x4000L;
    }
    /// <summary>may the value of `d` stand for the operand `a` of `x`?</summary>
    bool fits(Tu d, Tu x, Tu a) {
        var t = d.dst; if (mark(d) == NEVER) return false; if (!t.covers(a) || t.sym.off != a.sym.off) { m.hit("A4 another part"); return false; } if (obj(t.type) || obj(a.type)) { m.hit("A4 object"); return false; }
        if (!ReverseCopy.narrows(t.type, a.type)) { m.hit("A4 types"); return false; } if (t.effect(false) || t.kind == 2 && (t.sym.ba & 1) != 0 || a.effect(true)) { m.hit("A4 volatile"); return false; } if (!d.ahead(x)) { m.hit("A4 other loop"); return false; }
        if (!Num.allowed(m, 0x15) && real(d)) { m.hit("A4 strict real"); return false; } return true;
    }
    /// <summary>SduHasFloat 101e4620</summary>
    static bool real(Tu x) => x.cls == REAL || x.srcs().Any(a => a.cls == REAL || made(a) && real(a.def));
    /// <summary>GoptSingleUseCpropAliasRefIndex 1010da20: a place of memory is read or written, and with it every variable of its alias set</summary>
    void memory(Tu a) {
        if (a.kind is not (6 or 0xb)) return; long s = a.kind == 6 ? a.aset : m.u32(a.p + 0x24), n = m.T(0xec48); if (s >= n) s = m.u32(m.T(0xec1c) + (s - n) * 0x10);
        foreach (long v in list(m.u32(m.T(0xebf0) + s * 4))) if (now.TryGetValue(v, out var r)) never(r.defs);
        IEnumerable<long> list(long c) { for (; c != 0; c = m.u32(c)) { var v = m.sy(m.u32(c + 4)); if (v.cls != 0xc) yield return v.p; else for (long i = m.u32(v.p + 0x38); i != 0; i = m.u32(i)) yield return m.u32(i + 4); } }
    }
    /// <summary>WpaSymIsUserRestrict 1010dab0, WpaSymCanBeRestrict 1010e0e0, SSGetIsWpaNoRestrict 1010e5e0: a pointer declared as `__restrict`, or one that may still turn out to be the only way to its object</summary>
    bool restricted(Sy v) {
        long f = m.u32(v.p + 4); if (f == 0 || (v.bb & 0x20) == 0 || m.u8(f + 0x34) != 1) return false; if ((m.u8(f + 0x3f) & 1) != 0) return true;
        if (m.T(0xdcf4) == 0 || m.glob(FWVM) != 0 || (v.b9 & 4) != 0 || !v.part.no || (m.u32(f + 0x3b) & 0x1e0) == 0x40 || (m.u32(f + 0x20) & 0x2080) != 0 || m.glob(LTCG) == 0 && v.cls is < 3 or > 6) return false;
        if ((m.u8(f + 0x40) & 4) != 0) return false; if (m.T(0x6ec) != 0) for (long e = m.T(0x858 + (m.u32(f + 0x28) & 0x3ff) * 4); e != 0; e = m.u32(e)) if (m.u32(e + 4) == f) return (m.u8(e + 0x10) & 1) == 0; return true;
    }
    const long FWVM = 0x103f99a4, LTCG = 0x103e78a4;

    // ---------------------------------------------------------------- the value goes to its reader
    void replace(List<(Sy v, Tu d, Tu u)> todo) {
        foreach (var p in todo) wait(p.u, 1);
        while (todo.Count > 0) {
            var later = new List<(Sy, Tu, Tu)>(); foreach (var p in todo) { if (waits(p.d) != 0) { m.hit("C later"); later.Insert(0, p); continue; } wait(p.u, -1); if (legal(p.d, p.u, p.d.dst.sym)) move(p.d, p.u, p.d.dst.sym); } todo = later;
        }
        foreach (var t in tops.ToList()) { if (m.swept.Contains(t.p) && m.hit("C went away with its block")) continue; var x = optimize(t); foreach (var y in x.tree().Reverse()) Canon.cheap(y); if (x.kind == 0x11) x = x.src.next.def; new ConstFold(m).fold(x, m.blockOf(x)); }
    }
    /// <summary>GoptSingleUseCopyPropLegal 1009b880, ItfMovableInRange 100dd090: may `d` be calculated where `u` stands? Nothing between them, and nothing in the expression `u` belongs to, may write what `d` needs or touch what it writes</summary>
    bool legal(Tu d, Tu u, Sy v) {
        if (u.kind == 0x10) { m.hit("C a select"); return false; } bool near = home(d) == home(u);
        if (whole(d, false, near) is not { } a) { m.hit("C an effect in the value"); return false; } if (whole(u.top(), true, true) is not { } b) { m.hit("C an effect in the expression"); return false; } b.reads.Remove(leaf(b.reads, v));
        bool free(IEnumerable<Tu> from, IEnumerable<Tu> to) => !to.Any(x => a.reads.Any(x.meets) || a.writes.Any(x.meets)) && !from.Any(x => a.writes.Any(x.meets));
        if (!free(b.reads, b.writes)) { m.hit("C the expression is in the way"); return false; }
        for (var x = d.next; x != u; x = x.next) if (x.instr && !free(x.srcs(), x.dsts())) { m.hit("C something between"); return false; }
        return true;
    }
    /// <summary>GoptSummarizeExpression 100bd950: what an expression reads and writes besides its temporaries, nothing when a part of it has an effect. Of the instruction at the top of the reader's expression only the operands count.
    /// The address registers of its memory operands count twice there, with the operand and for themselves</summary>
    (List<Tu> reads, List<Tu> writes)? whole(Tu x, bool top, bool near) {
        if (!top && x.effect(true)) return null; List<Tu> reads = new(), writes = new(); var todo = new Queue<Tu>(); if (!top) writes.AddRange(x.dsts());
        foreach (var a in x.srcs()) if (a.kind is not (3 or 4)) take(a);
        while (todo.Count > 0) {
            var a = todo.Dequeue(); if (!made(a)) { reads.Add(a); continue; }
            var d = a.def; if (d.kind == 0xe && near ? d.src.effect(true) : d.effect(true)) return null;
            foreach (var o in d.srcs()) if ((o.fl & 0x80) == 0) take(o); writes.AddRange(d.dsts().Where(o => !made(o)));
        }
        return (reads, writes);
        void take(Tu a) { todo.Enqueue(a); if (a.kind is 5 or 6 && (a.fl & 0x8000) == 0) foreach (var r in new[] { a.@base, a.index }) if (!r.no && r.kind != 7) todo.Enqueue(r); }
    }
    void move(Tu d, Tu u, Sy v) {
        m.hit(home(d) == home(u) ? "C moved" : "C moved to another block"); m.moveTree(d, u); if (home(d) != home(u)) foreach (var x in d.tree().ToList()) home(x, home(u).p);
        var s = m.copy(d.src); var by = leaf(u.srcs(), v);
        if (s.type != by.type) { m.hit("C converted"); var c = m.tmp(CONVERT, by.type, u, s); Canon.cheap(c); s = c.dst; }
        if ((by.fl & 0x80) != 0 && s.kind is not (1 or 2)) { m.hit("C a register for the address"); s = m.tmp(COPY, s.type, u, s).dst; }
        if (s.cls == REAL && u.op != ARG && (u.op != COPY || made(u.dst))) { m.hit("C parentheses"); var c = m.tmp(PAREN, s.type, u, s); c.line = u.line; Canon.cheap(c); s = c.dst; }
        u.replace(by, s); d.remove(); tops.Remove(d);
        if (alone(u, v) && u.op is not (0x528 or 0x53d or 0x546 or 0x550 or 0x58d)) {
            Tu a = u.dst; if (!a.no && made(a)) { m.defines(a.sym, m.tu(0)); u = optimize(u); m.defines(u.dst.sym, u); } else u = optimize(u);
        }
        var t = u.top(); if (!tops.Contains(t)) tops.Insert(0, t);
    }
    /// <summary>GoptSingleUseCopyPropOptimizeExprOk 10196680: nothing waits below, and no variable but this one is read</summary>
    static bool alone(Tu x, Sy v) => waits(x) == 0 && x.srcs().All(a => a.kind is not (1 or 2) || (made(a) ? alone(a.def, v) : a.sym == v));
    /// <summary>OptInstrExpr 10162470: from the vectorizer on (TLS+0xf5b4) the expression optimizer goes over an instruction that is the top of its tree. What stands there afterwards comes back, for a branch the comparison</summary>
    public Tu optimize(Tu x) {
        m.w8(m.tls + 0xf6fc, 0); if (m.u8(m.tls + 0xf5b4) == 0) return x; var ex = new Expr(m) { mode = m.T(0xf6f4) };
        if (x.kind == 0x12 && m.T(0x123f4) == 0 && Num.allowed(m, 0x1f) && x.type == m.glob(0x103e81f0)) { m.hit("C intrinsic of a double"); ex.demote(x); }
        if (x.kind is < 0xc or > 0x14 || x.kind is not (0xf or 0x11 or 0x13) && !x.dst.no && made(x.dst)) return x; m.hit("C optimized " + x.kind.ToString("x"));
        var r = x.op switch { 0x528 => (x.src.kind == 6 ? x.src.@base : x.src).def, 0x546 => x.src.next.def, 0x58d => m.tu(0), _ => x }; var at = r.no ? r : r.next; ex.whole(x); return r.no ? x : at.prev;
    }
}
