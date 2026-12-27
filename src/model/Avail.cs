namespace model;

/// <summary>GdfAvailableExpressions 10057fc0 (first block, last block): which values and copies are known at the start and at the end of every block. Per block, sets of numbers of variables: +0x44 made in it, +0x48 ended in it,
/// +0x4c touched at all, +0x50 known at its start, +0x54 known at its end. The list stays as it is</summary>
public static class GdfAvailableExpressions {
    public static void run(Mem m) => new Avail(m).all(new(m, m.arg[0]), new(m, m.arg[1]));
    public static IEnumerable<string> check(Mem a, Mem b) {
        if (a.T(0xde4c) != b.T(0xde4c)) yield return $"stamp: model {a.T(0xde4c)}, real {b.T(0xde4c)}"; string show(IEnumerable<long> s) => string.Join(" ", s.Order().Take(40));
        foreach (var x in b.blocks()) foreach (long f in new[] { 0x44L, 0x48, 0x4c, 0x50, 0x54 }) {
            var p = a.members(a.u32(x.p + f)).ToHashSet(); var q = b.members(b.u32(x.p + f)).ToHashSet(); if (!p.SetEquals(q)) yield return $"block {x.id} +{f:x}: only model {show(p.Except(q))}; only real {show(q.Except(p))}";
        }
        foreach (var s in b.symbols()) if (a.u32(s.p + 0x50) != b.u32(s.p + 0x50)) yield return $"symbol {s.id} stamp: model {a.u32(s.p + 0x50)}, real {b.u32(s.p + 0x50)}";
    }
}

sealed class Avail(Mem m) {
    const long COPY = 0x510, ARTIFICIAL = 1, SOURCE = 0xe, ASIDE = 0x12;
    HashSet<long> made = [], killed = [], touched = []; long stamp; readonly Values V = new(m);
    static bool variable(Tu a) => a.kind is 1 or 2; static bool single(Tu a) => variable(a) && !a.sym.def.no; long entry(Sy v) => m.u32(v.p + 0x1c); bool induction(Sy v) => (m.u8(v.p + 0x3a) & 1) != 0;
    static bool overlap(Sy a, Sy b) => a.off < b.off + b.size && b.off < a.off + a.size;
    IEnumerable<Sy> parts(Sy v) { for (var y = v.@base; !y.no; y = y.part) if (y != v && overlap(y, v)) yield return y; }

    public void all(Bl first, Bl last) {
        stamp = m.T(0xde4c); var stop = last.next;
        for (var b = first; b.p != stop.p; b = b.next) { made = []; killed = []; touched = []; foreach (var x in b.list()) if (x.instr) step(x); m.fill(m.u32(b.p + 0x44), made); m.fill(m.u32(b.p + 0x48), killed); m.fill(m.u32(b.p + 0x4c), touched); }
        m.w32(m.tls + 0xde4c, stamp); foreach (long f in new[] { 0xdd64L, 0xdd68, 0xdd6c }) m.w32(m.tls + f, 0); spread(first, stop);
    }
    /// <summary>GdfUpdateRangeAvail 1018dd00, GdfUpdateAvail 1018dd60: the blocks are looked at again, but what is known at their start can only get less</summary>
    public void again(Bl first, Bl last) {
        stamp = m.T(0xde4c); var L = new List<Bl>(); for (var b = first; b.p != last.next.p; b = b.next) L.Add(b); foreach (var b in L) { made = []; killed = []; touched = []; foreach (var x in b.list()) if (x.instr) step(x); m.fill(m.u32(b.p + 0x44), made); m.fill(m.u32(b.p + 0x48), killed); m.fill(m.u32(b.p + 0x4c), touched); }
        m.w32(m.tls + 0xde4c, stamp); foreach (long f in new[] { 0xdd64L, 0xdd68, 0xdd6c }) m.w32(m.tls + f, 0); HashSet<long> get(Bl b, long f) => [.. m.members(m.u32(b.p + f))];
        for (bool more = true; more;) { more = false; foreach (var b in L) { var s = get(b, 0x50); foreach (var a in b.from()) s.IntersectWith(get(a.from, 0x54)); m.fill(m.u32(b.p + 0x50), s); s = get(b, 0x50); s.ExceptWith(get(b, 0x48)); s.UnionWith(get(b, 0x44)); if (!s.SetEquals(get(b, 0x54))) { more = true; m.fill(m.u32(b.p + 0x54), s); } } }
    }
    void end(long set) { foreach (long n in m.members(set)) { touched.Add(n); killed.Add(n); made.Remove(n); } }
    void make(long n) { made.Add(n); killed.Remove(n); }
    /// <summary>GdfKillExprList 10194dc0, GdfKillExpr 10194d50: all values that are calculated from `v`, once for every instruction, and those of the parts that overlap it</summary>
    void expression(Sy v) { void one(Sy s) { if (m.u32(s.p + 0x48) != 0) { end(m.u32(s.p + 0x48)); m.w32(s.p + 0x50, stamp); } } if (m.u32(v.p + 0x50) == stamp) return; one(v); foreach (var y in parts(v).ToList()) if (m.u32(y.p + 0x50) != stamp) one(y); }
    /// <summary>GdfKillAssigns 101a55d0: only the copies and facts that name it</summary>
    void assignments(Sy v) { end(m.u32(v.p + 0x4c)); foreach (var y in parts(v).ToList()) end(m.u32(y.p + 0x4c)); }
    /// <summary>GoptIsCompromisedExpression 100592b0, only while sweep 2 works: another copy into the value variable that is set may get this far (T+0xde10)</summary>
    bool compromised(Tu x) {
        if (m.u8(m.tls + 0xde58) == 0 || x.dst.no || !variable(x.dst) || entry(x.dst.sym) == 0) return false; var v = x.dst.sym; var L = new List<Sy>(); for (long c = m.u32(v.p + 0x44); c != 0; c = m.u32(c)) L.Add(m.sy(m.u32(c + 4)));
        if (L.Count == 0 || L.Count == 1 && m.u32(entry(v) + 4) is 0x51a or COPY) return false; bool gets(Sy a) => m.has(m.T(0xde10), a.id); return x.op == COPY ? gets(v) || L.Any(A => A.p != m.u32(x.p + 0x2c) && gets(A)) : L.Any(gets);
    }
    /// <summary>GdfUpdateGenKillForAvail 10058150</summary>
    void step(Tu x) {
        long k = m.u8(x.p + 0x25); if (k == ASIDE) return; stamp++; Sy to = m.sy(0), from = to; bool had = false, had2 = false, seen = false, seen2 = false;
        if (x.op == COPY) {                                                                                                // `*p = v`, `v = *p`: the address counts as known while the instruction runs
            if (x.dst.kind == 6 && !single(x.dst.@base)) { to = x.dst.@base.sym; had = made.Contains(to.id); seen = touched.Contains(to.id); made.Add(to.id); }
            if (x.src.kind == 6 && !single(x.src.@base)) { from = x.src.@base.sym; had2 = made.Contains(from.id); seen2 = touched.Contains(from.id); made.Add(from.id); }
        }
        foreach (var d in x.dsts().ToList()) {
            if (d.kind == 0xa) throw new NotImplementedException("GdfUpdateGenKillForAvail: a set of registers");
            if (d.kind == 0xb) end(m.u32(m.T(0xe298) + m.u32(d.p + 0x24) * 4)); else if (d.kind == 6) { end(m.u32(m.T(0xe298) + d.aset * 4)); make(d.sym.id); }
            if (!variable(d) || k == ARTIFICIAL) continue; var v = d.sym;
            if (entry(v) == 0 || induction(v) || k == SOURCE || compromised(x)) expression(v); else assignments(v);
            if (v.cls is 7 or 8 || (v.b9 & 2) != 0) end(m.u32(m.T(0xe294) + V.index(v.@base) * 4));
        }
        bool good = true; void leave(Sy p, bool was, bool before) { if (p.no) return; if (!made.Contains(p.id)) good = false; else if (!was) made.Remove(p.id); if (!before) touched.Remove(p.id); }
        if (!x.dst.no && variable(x.dst) && entry(x.dst.sym) != 0) { if (!induction(x.dst.sym)) make(x.dst.sym.id); } else leave(to, had, seen);
        leave(from, had2, seen2); if (x.op == COPY && good && m.u32(x.p + 0x2c) is var A && A != 0) make(m.sy(A).id);
        if ((x.kind == 0x14 || x.op == 0x548) && x.op is 0x548 or 0x56f or 0x570 or 0x571 or 0x573 or 0x575 or 0x576 or 0x57e or 0x586 or 0x587 or 0x589) end(m.T(0xe2b0));
    }
    /// <summary>GdfCalcAvail 100d5210: known at the start is what is known at the end of every block in front; a block that closes a regular loop starts with everything. In list order, until nothing changes</summary>
    void spread(Bl first, Bl stop) {
        var L = new List<Bl>(); for (var b = first; b.p != stop.p; b = b.next) L.Add(b); var pool = m.T(0x11534); var S = new Dictionary<long, HashSet<long>>(); HashSet<long> of(long set) { if (!S.TryGetValue(set, out var s)) S[set] = s = [.. m.members(set)]; return s; }
        long at(Bl b, long f) => m.u32(b.p + f); var changed = new HashSet<long>();
        foreach (var b in L) if (at(b, 0xac) is var l && l != 0 && (m.u32(l + 0x4c) & 1) == 0 && b.to().Any(w => w.to.id <= b.id)) { long s = at(b, 0x54); S[s] = [.. Enumerable.Range(0, (int)m.u32(pool)).Select(n => (long)n)]; changed.Add(s); }
        for (bool again = true; again;) {
            again = false;
            foreach (var b in L) {
                long i = at(b, 0x50), o = at(b, 0x54); var P = b.from().Select(w => at(w.from, 0x54)).ToList();
                if (P.Count > 0 && (b.fl & 0x100000) == 0) { var s = new HashSet<long>(of(P[0])); foreach (long p in P.Skip(1)) s.IntersectWith(of(p)); S[i] = s; changed.Add(i); }
                var n = new HashSet<long>(of(i)); n.ExceptWith(of(at(b, 0x48))); n.UnionWith(of(at(b, 0x44))); if (!n.SetEquals(of(o))) { S[o] = n; changed.Add(o); again = true; }
            }
        }
        foreach (long s in changed) m.fill(s, S[s]);
    }
}
