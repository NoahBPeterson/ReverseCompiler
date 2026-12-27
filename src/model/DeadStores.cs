namespace model;

/// <summary>GoptDeadStores 1009cb80, GdfRemoveDeadStores 1009ea20: every instruction whose result nobody needs goes. One walk from the last instruction to the first; what a removed instruction would have read is not needed in front of it any more</summary>
public static class GoptDeadStores {
    public static void run(Mem m) { m.w8(m.tls + 0xde64, 0); m.w8(m.tls + 0xde62, 0); new DeadStores(m).all(); }
    /// <summary>besides the list: the switches for later passes, the four sets of every block, the marks of the symbols</summary>
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s;
        foreach (long f in new[] { 0xde50L, 0xde64, 0xde66 }) if (a.u8(a.tls + f) != b.u8(b.tls + f)) yield return $"T+{f:x}: real {b.u8(b.tls + f)}";
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) foreach (long at in new[] { 0x2cL, 0x30, 0x3c, 0x40 }) if (!a.members(a.u32(x.p + at)).SequenceEqual(b.members(b.u32(y.p + at)))) yield return $"block {x.id} +{at:x}: only model {Global.names(a, a.members(a.u32(x.p + at)).Except(b.members(b.u32(y.p + at))))}, only real {Global.names(b, b.members(b.u32(y.p + at)).Except(a.members(a.u32(x.p + at))))}";
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) {
                if (mark(x) != mark(y)) yield return $"sharing mark of {x.op:x}: real {mark(y):x}"; if (x.line != y.line) yield return $"line of {x.op:x}: real {y.line}";
                string row(Tu z) => string.Join(" ", z.srcs().Select(q => q.kind + (q.kind is 1 or 2 ? ":" + q.sym.id : ""))) + " / " + string.Join(" ", z.dsts().Select(q => q.kind)); if (string.Concat(x.srcs().Concat(x.dsts()).Select(q => q.kind + ",")) != string.Concat(y.srcs().Concat(y.dsts()).Select(q => q.kind + ","))) { yield return $"order of the operands of {x.op:x}: model {row(x)}, real {row(y)}"; continue; }
                foreach (var (s, t) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (s.kind is 1 or 2) { if (((s.sym.bb ^ t.sym.bb) & 4) != 0) yield return $"lives across blocks, {x.op:x}"; if (a.u32(s.sym.p + 0x38) != b.u32(t.sym.p + 0x38)) yield return $"marks of {s.sym.id}, {x.op:x} line {x.line}: model {a.u32(s.sym.p + 0x38):x} real {b.u32(t.sym.p + 0x38):x}"; }
            }
        static long mark(Tu x) => x.m.u8(x.p + 0x25);
        static IEnumerable<long> work(Mem m) { for (long c = m.T(0xde44); c != 0; c = m.u32(c)) yield return m.tu(m.u32(c + 4)).line; } if (!work(a).SequenceEqual(work(b))) yield return "the work list T+de44";
    }
}

public sealed class DeadStores(Mem m) {
    const long COPY = 0x510, ADDRESS = 0x50d, INTRINSIC = 0x553, CALL = 0x545, COMPARE = 0x53d, SUB = 0x52d, NOTHING = 0x577, MEMCPY = 0xac, MEMSET = 0xad, PLACE = 0xde, PLACED = 0xdf, POPSTATE = 0xba4, GOTO = 0x547, LAST = 0x4000;
    /// <summary>what is known about the variables in front of and behind a block. live: somebody may read it later; dead: it is written on every way before anybody reads it</summary>
    sealed class Known { public HashSet<long> live = new(), dead = new(); }
    /// <summary>what a block does by itself: read before it is written, written first; the same for "dead"</summary>
    sealed class Own { public readonly HashSet<long> read = new(), set = new(), gone = new(), kept = new(); }
    readonly Dictionary<long, Known> into = new(), behind = new(); readonly Dictionary<long, Sy> names = new(); HashSet<long> L = new(), D = new(), members = new(), ends = new(); List<Sy> later = new(); bool looping; int stamp;

    static long mark(Tu x) => x.m.u8(x.p + 0x25); static bool named(Tu a) => a.kind is 1 or 2; static bool made(Tu a) => named(a) && !a.sym.def.no;
    static bool overlap(Sy a, Sy b) => a == b || a.off < b.off + b.size && b.off < a.off + a.size;
    static bool holds(Sy a, Sy b) => a.off <= b.off && b.off + b.size <= a.off + a.size;
    static IEnumerable<Sy> parts(Sy v) { for (var x = v.@base; !x.no; x = x.part) yield return x; }
    static long fe(Sy v) => v.m.u32(v.p + 4);
    /// <summary>managed code only: the variable is left out of everything</summary>
    static bool apart(Sy v) => fe(v.@base) is var f && f != 0 && (v.m.u32(f + 0x20) & 0x400) != 0;
    bool on(long flag) => m.u8(m.tls + flag) != 0;
    // GdfIsSymLive 101a2dc0, GdfIsSymDead 101aa510: a temporary with one definition has a byte of its own, everything else a bit in the set
    bool live(Sy v) => v.def.no ? L.Contains(v.id) : m.u8(v.p + 0x38) != 0; bool dead(Sy v) => v.def.no ? D.Contains(v.id) : m.u8(v.p + 0x39) != 0;
    /// <summary>is a value written to `v` needed by nobody?</summary>
    bool lost(Sy v) => dead(v) || !parts(v).Any(x => overlap(x, v) && live(x));

    public void all() { var B = m.blocks().ToList(); range(B[0], B[^1]); }
    /// <summary>GdfRemoveDeadStores 1009ea20: from the block `last` back to `first`</summary>
    public void range(Bl first, Bl last) {
        var B = m.blocks().ToList(); int from = B.IndexOf(first), to = B.IndexOf(last); foreach (var s in m.symbols()) if (s.cls != 0x10) names[s.id] = s;
        HashSet<long> set(Bl b, long at) => new(m.members(m.u32(b.p + at))); foreach (var b in B) { into[b.p] = new() { live = set(b, 0x2c), dead = set(b, 0x3c) }; behind[b.p] = new() { live = set(b, 0x30), dead = set(b, 0x40) }; }
        ends = new(m.members(m.T(0xdd4c))); if (last.next.no) behind[last.p].live = new(ends);
        foreach (var x in B.Skip(from).Take(to - from + 1).SelectMany(b => b.list())) if (x.instr) { if (x.op == INTRINSIC && number(x) == PLACE) place(x); foreach (var a in x.srcs().Concat(x.dsts())) if (named(a)) { var v = a.sym; m.w16(v.p + 0x3a, m.u16(v.p + 0x3a) & ~0x60L); m.w16(v.p + 0x38, 0); a.fl &= ~LAST; } else if (a.kind == 6 && hash(a) is { no: false } h) m.w16(h.p + 0x38, 0); }
        aliased(); pieces();
        for (int i = to; i >= from; i--) {
            var b = B[i]; looping = m.u32(b.p + 0xac) != 0; bool bottom = b.to().Any(a => a.to.id <= b.id); if (bottom) around(b);
            if (b.to().Any()) { join(b); if (bottom && on(0xde61) && (b.fl & 0x200000) == 0) counters(b); }
            L = new(behind[b.p].live); D = new(behind[b.p].dead); foreach (var h in later) m.w8(h.p + 0x39, 0); later.Clear(); bool copies = false;
            for (var x = b.end.prev; x != b.first;) if (x.instr) { copies |= x.kind == 0xc; x = step(x); } else x = x.prev;
            D.IntersectWith(members); into[b.p] = new() { live = L, dead = D }; if (copies && !b.list().Any(x => x.instr)) { m.hit("f empty block"); m.w8(m.tls + 0xde50, 1); }
        }
        store(B);
    }
    void store(List<Bl> B) { foreach (var b in B) { m.fill(m.u32(b.p + 0x2c), into[b.p].live); m.fill(m.u32(b.p + 0x3c), into[b.p].dead); if ((b.fl & 0x200000) == 0) { m.fill(m.u32(b.p + 0x30), behind[b.p].live); m.fill(m.u32(b.p + 0x40), behind[b.p].dead); } } }
    /// <summary>GdfCalcUserNonEquivBaseSyms 1009ba10: all parts that are smaller than their variable</summary>
    void pieces() { var pool = m.T(0x11534); foreach (long at in new[] { 0x40L, 0x44L }) foreach (long i in m.members(m.u32(pool + at))) if (names[i] is var v && v != v.@base && (v.@base.off < v.off || v.off + v.size < v.@base.off + v.@base.size)) members.Add(i); }
    static long number(Tu x) => x.m.u16(x.p + 0x48); Sy hash(Tu a) => m.sy(m.u32(a.p + 0x24));
    /// <summary>a nameless local of the front end</summary>
    bool nameless(Sy v) { long f = fe(v.@base); return f != 0 && m.u8(f + 0x34) == 1 && (m.u8(f + 0x3f) >> 1 & 7) == 1 && m.u32(f + 4) == 0; }
    /// <summary>1029f8be: the place of an object that is passed by value. The nameless local its address goes to is marked</summary>
    void place(Tu x) { var u = x.user(); if (u.op == COPY && named(u.dst) && nameless(u.dst.sym)) { m.hit("2 place"); long f = fe(u.dst.sym) + 0x40; m.w8(f, m.u8(f) | 2); } }
    /// <summary>a block with flag 0x200000 and the one behind it share their sets (GdfInitFlowGraphNode 10127d70), so nothing is joined there; it comes to the same</summary>
    void join(Bl b) { var S = b.to().Select(a => into[a.to.p]).ToList(); var k = behind[b.p]; k.live = new(S.SelectMany(s => s.live)); k.dead = new(S[0].dead); foreach (var s in S.Skip(1)) k.dead.IntersectWith(s.dead); }

    // ---------------------------------------------------------------- alias sets
    readonly Dictionary<long, HashSet<long>> more = new();
    /// <summary>GdfUpdateDeadKillForAliasedSyms 1014c640: reading through an alias set touches all parts of every variable that may be in it</summary>
    void aliased() {
        foreach (long i in m.members(m.T(0xec14)).ToList()) {
            long f = fe(names[i]), e = m.T(0x858 + (m.u32(f + 0x28) & 0x3ff) * 4); while (e != 0 && m.u32(e + 4) != f) e = m.u32(e); long sets = m.u32(m.T(0xebc8) + (e == 0 ? 0 : m.u32(e + 0xc)) * 4); if (sets == 0) continue;
            foreach (long s in m.members(sets)) if (m.u32(m.T(0xe2a0) + s * 4) != 0) { if (!more.TryGetValue(s, out var to)) more[s] = to = new(); for (var x = names[i]; !x.no; x = x.part) to.Add(x.id); }
        }
    }
    /// <summary>the variables an alias set makes live, and those it takes out of "dead" (the tables of 07.50)</summary>
    IEnumerable<long> sees(long s) => m.members(m.u32(m.T(0xe29c) + s * 4)); IEnumerable<long> hides(long s) => m.members(m.u32(m.T(0xe2a0) + s * 4)).Concat(more.TryGetValue(s, out var x) ? x : []);
    long root(long s) => m.root(s);
    IEnumerable<Sy> inside(long s) => m.inside(s);
    Sy? only(long s) => m.only(s);

    // ---------------------------------------------------------------- loops
    static Bl? back(Bl b) { Bl? t = null; foreach (var a in b.to()) if (a.to.id <= b.id && (t is null || a.to.id < t.id)) t = a.to; return t; }                  // FgFindBackArcDest 1018a1f0
    /// <summary>GdfFindStartOfLoop 1018a190: the first block of all loops that end here or overlap with one that does; then the block in front of the loop</summary>
    Bl start(Bl b) {
        var s = back(b)!; for (var x = b; x != s; x = x.prev) if (back(x) is { } t && t.id < s.id) s = t;
        long loop = m.u32(s.p + 0xac); return loop != 0 && m.u32(loop + 0x14) == s.p && m.u32(loop + 0x10) != 0 ? new Bl(m, m.u32(loop + 0x10)) : s;
    }
    /// <summary>GdfLiveVariableAnalysis 100d6bc0 for the whole function, as GoptRebuildSdsu asks for it</summary>
    public void everywhere() {
        foreach (var v in m.symbols()) if (v.cls != 0x10) names[v.id] = v; ends = new(m.members(m.T(0xdd4c))); pieces(); var B = m.blocks().Reverse().ToList(); region(B); B.Reverse(); store(B);
    }
    void around(Bl b) {
        var B = new List<Bl>(); var S = start(b); m.hit(m.u32(S.p + 0xac) == m.u32(b.p + 0xac) ? "b loop" : "b loop, from the block in front or another loop"); for (var x = b; ; x = x.prev) { B.Add(x); if (x == S) break; } region(B);
    }
    /// <summary>GdfLiveVariableAnalysis 100d6bc0: the blocks from the last to the first</summary>
    void region(List<Bl> B) {
        var own = new Dictionary<long, Own>();
        foreach (var k in B) {
            into[k.p] = new(); behind[k.p] = new(); if (k.next.no) behind[k.p].live = new(ends); var o = own[k.p] = new();
            foreach (var x in k.list().Reverse()) {
                if (!x.instr || x.op == 0x529 || on(0xde62) && mark(x) == 4 || mark(x) is 1 or 2 || mark(x) == 0x12 && !on(0xde65)) continue;
                foreach (var a in x.dsts()) if (named(a) && !made(a) && !apart(a.sym)) kill(o, a.sym);
                foreach (var a in x.srcs())
                    if (named(a)) { if (made(a) || apart(a.sym)) continue; o.read.Add(a.sym.id); foreach (var v in parts(a.sym)) if (overlap(a.sym, v)) { o.gone.Remove(v.id); o.kept.Add(v.id); } }
                    else if ((a.kind == 6 ? a.aset : a.kind == 0xb ? m.u32(a.p + 0x24) : -1) is var s && s >= 0) { o.read.UnionWith(sees(s)); foreach (long v in hides(s)) { o.gone.Remove(v); o.kept.Add(v); } }
            }
            o.gone.IntersectWith(members);
        }
        // GdfCalcLiveDead 100d59e0. The first block of a loop starts with "everything dead", when the block that jumps back has another way out
        foreach (var k in B) if (m.u32(k.p + 0xac) is var l && l != 0 && (m.u8(l + 0x4c) & 1) == 0 && k.from().Any(a => k.id <= a.from.id && a.from.to().Count() > 1)) into[k.p].dead = new(members);
        for (bool again = true; again;) {
            again = false; foreach (var k in B) {
                var o = own[k.p]; if (k.to().Any()) join(k); var e = behind[k.p]; var n = into[k.p];
                var l = new HashSet<long>(e.live); l.ExceptWith(o.set); l.UnionWith(o.read); var d = new HashSet<long>(e.dead); d.ExceptWith(o.kept); d.UnionWith(o.gone); if (!l.SetEquals(n.live) || !d.SetEquals(n.dead)) again = true; n.live = l; n.dead = d;
            }
        }
    }
    void kill(Own o, Sy v) {
        foreach (var x in parts(v)) if (holds(v, x)) { o.set.Add(x.id); o.read.Remove(x.id); o.gone.Add(x.id); o.kept.Remove(x.id); }
        long h = m.u32(v.p + 0x1c); if (h != 0 && m.u32(h + 4) == 0x4fe) for (long c = m.u32(v.p + 0x3c); c != 0; c = m.u32(c)) if (m.sy(m.u32(c + 8)) is var u && !apart(u)) { m.hit("b loop, memory symbol"); kill(o, u); }        // GdfKillSymList 101c2c30, GdfKillSym 10179400
    }
    /// <summary>GdfModifyLoopBottomLiveOut 1009cd10: a variable that a loop only needs for its own next value is not needed</summary>
    void counters(Bl b) {
        long loop = m.u32(b.p + 0xac); var head = back(b)!; if (loop == 0 || m.u32(head.p + 0xac) != loop || m.u32(loop + 0x18) != b.p || (m.u8(loop + 0x4c) & 1) != 0) return; var k = behind[b.p];
        var C = new HashSet<long>(k.live); C.IntersectWith(m.members(m.u32(m.T(0x11534) + 0x40))); void no(Sy v) { foreach (var x in parts(v)) if (overlap(x, v)) C.Remove(x.id); }
        foreach (long i in m.members(m.T(0xec14))) no(names[i]); if (C.Count == 0) return;
        for (long e = m.u32(loop + 0x24); e != 0; e = m.u32(e + 4)) foreach (var a in new Bl(m, m.u32(e)).to()) if (m.u32(a.to.p + 0xac) != loop) foreach (long i in into[a.to.p].live) no(names[i]);                  // GoptCalcLoopLiveOut 1015d0e0
        for (var q = head; C.Count > 0; q = q.next) {
            foreach (var x in q.list()) if (x.instr) {
                    foreach (var a in x.srcs()) if (named(a)) { if (!C.Contains(a.sym.id)) { if (fe(a.sym.@base) != 0) no(a.sym); } else if (x.top() is var t && (t.no || t.op != COPY || t.dst.cmp(a) != 0 || acts(x, a))) no(a.sym); }
                    foreach (var a in x.dsts()) if (named(a)) { if (!C.Contains(a.sym.id)) { if (fe(a.sym.@base) != 0) no(a.sym); } else if (x.op != COPY) no(a.sym); }
                }
            if (q == b) break;
        }
        foreach (long i in C) { m.hit("e counter"); k.live.Remove(i); k.dead.Add(i); }
    }
    /// <summary>GoptCoveredBySideEffect 1019b170: has reading `a` or one of the instructions its value goes through a side effect? Of a call only the target counts, of an intrinsic everything, of others only the instruction itself</summary>
    bool acts(Tu x, Tu a) {
        bool it() { if (x.kind == 0x12) return x.effect(true); var s = x.src; if (x.kind == 0xe) { var n = s.next; s.next = m.tu(0); bool r = x.effect(true); s.next = n; return r; } x.src = m.tu(0); bool e = x.effect(true); x.src = s; return e; }
        return a.effect(true) | it() || made(x.dst) && x.user(out var by) is { no: false } u && acts(u, by);
    }

    // ---------------------------------------------------------------- one instruction (GdfInstrLiveDead 100a0490)
    bool keep;
    /// <summary>where the walk goes on comes back</summary>
    Tu step(Tu x) {
        if (mark(x) is 1 or 2) return x.prev; stamp++; m.w32(m.tls + 0xde4c, m.T(0xde4c) + 1);
        if (!on(0xde62) || mark(x) != 3) switch (needless(x)) { case Way.gone: if (gone(x) is { } p) return p; break; case Way.done: return x.prev; }
        if (join(x) && gone(x) is { } q) return q;
        update(x); return x.prev;
    }
    enum Way { stays, gone, done }
    Tu? gone(Tu x) {
        if (on(0xde04) && x.dsts().Any(a => named(a) && m.has(m.T(0xdd90), a.sym.id))) return null; if (looping) m.w8(m.tls + 0xde66, 1); m.w8(m.tls + 0xde64, 1); var p = x.prev; if (x.kind == 0x12 && number(x) == POPSTATE && (m.u32(m.func + 0xe4) & 0x200000) != 0) { while (p.op == 0x57a && !p.dst.no && p.dst.kind is (1 or 2) && !p.dst.sym.def.no && p.user() == x) p = p.prev; DeadPopState.rewrite(m, x); }          // GoptFindPrevTupNoArgPopState 101b2f60
        for (long at = m.tls + 0xde44, c = m.u32(at); c != 0; at = c, c = m.u32(c)) if (m.u32(c + 4) == x.p) { m.hit("A6 work list"); m.w32(at, m.u32(c)); break; }
        if (x.kind is 0x11 or 0x13) x.unhook(); x.remove(); return p;
    }
    Way needless(Tu x) {
        for (; ; ) {
            var d = x.dst;
            if (d.no) {
                if (x.op == NOTHING && x.src.no) { m.hit("A2 577"); return Way.gone; }
                return x.kind == 0x11 && (m.u32(x.p + 0x3c) != 0 || x.op == 0x54d) && (x.bd & 8) == 0 ? branch(x) : Way.stays;
            }
            if (x.op == COPY && d.cmp(x.src) == 0 && !x.effect(true)) { m.hit("A3 copy of itself"); return Way.gone; }
            keep = false; if (d.kind == 6 && named(d.@base) && nameless(d.@base.sym) && (m.u8(fe(d.@base.sym.@base) + 0x40) & 2) != 0) { m.hit("A3 place of an object"); d = d.@base; }
            if (!named(d)) {
                if (d.kind == 6 && !hash(d).no) { if (m.u8(hash(d).p + 0x39) == 0 || made(d.@base) || !forward(x, d) || x.effect(true)) return Way.stays; m.hit("A4 memory"); return Way.gone; }
                if (d.kind == 0xb && x.kind == 0x12 && number(x) is MEMSET or MEMCPY && only(m.u32(d.p + 0x24)) is { } v) { if (!lost(v)) { keep = true; return Way.stays; } if (x.srcs().Any(a => made(a) && a.sym.def.effect(true))) { m.hit("A4 memset, an argument acts"); return Way.stays; } m.hit("A4 memset"); return Way.gone; }
                if (d.kind != 0xb || x.kind != 0xe) return Way.stays;
                foreach (var a in x.srcs().Skip(1)) if (made(a) && a.sym.def is var t && t.op == 0x524 && made(t.src) && t.src.sym.def is var u && u.kind == 0x12 && number(u) == PLACED) return Way.stays;
                foreach (var a in x.dsts()) { if (a.kind != 0xb || m.T(0xecdc) != 0 && m.has(m.T(0xecdc), root(m.u32(a.p + 0x24))) || only(m.u32(a.p + 0x24)) is not { } w || x.changes() > 1 || !lost(w)) return Way.stays; }
                m.hit("A4 call"); x.dst = m.tu(0); return Way.gone;
            }
            if (!lost(d.sym)) { keep = true; return Way.stays; }
            if (!(x.kind == 0xe ? noreturn(x) || !constructor(x) && x.acts() : x.effect(true))) { m.hit("A5 removed"); return Way.gone; }
            if (x.op == 0x583 || x.op == INTRINSIC && number(x) is PLACED or PLACE) { if (d.effectOfSetting()) return Way.stays; if (x.op == INTRINSIC && number(x) == PLACED) unplace(x); m.hit("A5 place"); return Way.gone; }
            if (x.kind == 0x15) throw new NotImplementedException("GdfInstrLiveDead: inline assembler");
            if (x.kind is 0xe or 0x12) {
                if (d.effectOfSetting()) { m.hit("A5 volatile result"); if (named(d) && d.sym.cls == 3) { if (d.sym.@base.part.no) d.sym.def = m.tu(0); else m.defines(d.sym, m.tu(0)); if (d.kind == 1) { d.phys = m.sy(0); d.kind = 2; d.op = 0x4fc; } } return Way.stays; }
                m.hit("A5 result dropped"); x.drop(d); if (x.dst.no) return Way.stays; continue;
            }
            if (!d.effectOfSetting() && x.kind is 0xc or 0xd) { m.hit("A5 load"); var s = m.temp(d.type); s.def = x; x.drop(d); /* in front of the alias sets: AppendDst 100bfc70 */ d = m.use(m.reg(s.type, s)); d.phys = s; d.next = x.dst; x.dst = d; }
            if (d.kind == 1 && !d.phys.no && d.sym.cls == 3 && !d.sym.def.no) { var y = m.make(0x14, NOTHING, d.type); m.w8(y.p + 0xd, 1); y.line = m.line; y.append(d); y.after(x); if (x.op == COMPARE) { m.hit("A5 compare"); x.op = SUB; } }
            return Way.stays;
        }
    }
    /// <summary>a callee marked as "does not come back", or one whose body never does</summary>
    bool noreturn(Tu x) { long f = x.callee(); return f != 0 && ((m.u8(f + 0x20) & 0x80) != 0 || Effects.noreturn(m, f)); }
    /// <summary>the constructor of System::Object (managed code)</summary>
    bool constructor(Tu x) { long f = x.callee(); return m.T(0xdd2c) == 0 && f != 0 && m.u8(f + 0x34) == 4 && (m.u8(f + 0x3f) & 4) != 0; }
    void unplace(Tu x) {
        var c = x.src.sym.def; if (!made(c.src) || c.src.sym.def is not { op: CALL } call || !call.effect(true)) return;
        var a = call.src.next.sym.def; m.hit("A5 place, the constructor stays"); long size = a.src.sym.def.src.sym.def.src.val; var v = m.fresh(4); v.type = 0x6000 | size; v.size = size; v.@base = v; var o = m.make(3, 0x4fc, m.glob(0x103f3874)); o.sym = v; a.replace(a.src, o);
    }

    /// <summary>a branch around a place nobody can reach</summary>
    Way branch(Tu x) {
        var to = x.label(); bool skipped = false; static bool wall(Tu y) => y.op is 0x54e or 0x54c;
        Tu next(Tu y, bool count) { for (y = y.next; !y.no; y = y.next) { if (mark(y) is 1 or 2 or 0x12 || y.op == 0x5a0 || y.kind == 0x14 && y.op == 0x58f && m.u32(m.u32(y.p + 0x28) + 4) == 5) { skipped |= count; continue; } if (y.instr || y.kind == 0x1a) break; } return y; }
        for (var y = next(x, true); !y.no; y = next(y, true)) {
            if (y == to) { m.hit(skipped ? "A2 branch to the next, something between" : "A2 branch to the next"); return exit(x, skipped); }
            if (wall(y)) { m.hit("A2 cannot fall through"); return exit(x, true); } if (y.instr) break;
        }
        for (var y = next(to, false); !y.no; y = next(y, false)) { if (wall(y)) { m.hit("A2 cannot jump"); return exit(x, false); } if (y.instr) break; }
        return Way.stays;
    }
    /// <summary>GdfHandleExitGoto 10155f50</summary>
    Way exit(Tu x, bool jump) {
        var b = m.blockOf(x); m.cut(b, jump ? b.next : m.blockOf(x.label())); m.w32(x.p + 0x3c, 0); if (!jump) return Way.gone;
        x.op = GOTO; x.drop(x.src.next); x.cc &= 0xe0; return Way.done;
    }
    /// <summary>x = e; y = x becomes y = e</summary>
    bool join(Tu x) {
        var p = x.prev; if (x.op != COPY || p.op != COPY || p.dst.kind != 2 || x.src.kind != 2 || made(x.dst) || mark(p) != 0 || mark(x) != 0) return false; var d = p.dst; Sy s = x.src.sym, t = d.sym;
        if (t.@base != s.@base || !holds(s, t) || s.size != t.size || !lost(s) || d.effectOfSetting() || x.effect(true) || x.srcs().Skip(1).Any(a => (a.fl & 0x80) != 0 && a.sym == s)) return false;
        if (on(0xde04) && named(x.dst) && m.has(m.T(0xdd90), x.dst.sym.id) || (t.type >> 12 & 0x1f) is 6 or 7 && fe(t.@base) != 0 && p.src.kind == 6 && x.dst.kind == 6 && p.src.meets(x.dst)) return false;
        m.hit("B two copies"); long type = d.type; var n = p.replaceDst(d, m.copy(x.dst));
        if (n.kind == 2) {
            var o = n.sym; var e = m.part(o, 0, type, n.type & 0xfff); n.sym = e;
            if (e.cls == 3) { if (e != o) { if (e.def.no) { e.bb |= 4; o.bb |= 4; } } else if (e.def.no && (fe(s.@base) != 0 || s.cls == 3 && s.def.no && (s.bb & 4) != 0) && !Num.allowed(m, 0x15)) e.bb |= 4; }
        }
        n.type = type; if (n.kind == 6 && m.u32(n.p + 0x24) != 0) new Sweep(m).places(p); if (m.u32(p.p + 0x2c) != 0) { m.hit("B two copies, value table"); new Values(m).assign(p, true); }
        if (m.u32(x.p + 0x2c) is var A && A != 0 && named(x.dst)) for (long at = x.dst.sym.p + 0x44, c = m.u32(at); c != 0; at = c, c = m.u32(c)) if (m.u32(c + 4) == A) { m.w32(at, m.u32(c)); break; }                // HshRemoveFromAssignList 101ad580
        if (!named(n) || n.sym.cls != 3) p.line = x.line; return true;
    }

    // ---------------------------------------------------------------- what is needed in front of the instruction
    void update(Tu x) {
        foreach (var d in x.dsts())
            if (named(d)) { forget(d); if (later.Count > 0 && x.op == COPY) uses(d.sym); }
            else if (d.kind == 6) { if (hash(d) is { no: false } h && m.u8(h.p + 0x39) == 0) { m.w8(h.p + 0x39, 1); later.Insert(0, h); } }
            else if (x.kind == 0x12 && number(x) is MEMSET or MEMCPY && only(m.u32(d.p + 0x24)) is { } v && x.src.sym.def.src is var a && a.sym.@base == v.@base && x.src.next.next.sym.def.src is { kind: 7 } n && m.u32(n.p + 0x28) == a.sym.size) { m.hit("C whole variable"); forget(a); }
        foreach (var a in x.srcs())
            if (named(a)) {
                var v = a.sym; if (!live(v)) { a.fl |= LAST; if (v.def.no) L.Add(v.id); else m.w8(v.p + 0x38, 1); }
                foreach (var o in parts(v)) if (overlap(o, v)) if (v.def.no) D.Remove(o.id); else m.w8(o.p + 0x39, 0);
            } else if (a.kind == 6) reads(a.aset); else if (a.kind == 0xb) reads(m.u32(a.p + 0x24)); else if (a.kind == 0xa) throw new NotImplementedException("GdfInstrLiveDead: a register set");
    }
    /// <summary>GdfSetSymDead 101a2d20</summary>
    void forget(Tu d) {
        var v = d.sym; if (!keep && !live(v)) d.fl |= LAST;
        foreach (var x in parts(v)) if (holds(v, x)) if (v.def.no) { L.Remove(x.id); D.Add(x.id); } else m.w16(x.p + 0x38, 0x100);
    }
    void reads(long s) {
        foreach (var v in inside(s)) if (!apart(v)) { if (!live(v)) L.Add(v.id); foreach (var x in parts(v)) D.Remove(x.id); }
        foreach (var h in later.ToList()) if (s == 0 || m.meets(s, leafOf(h).aset)) { m.w8(h.p + 0x39, 0); later.Remove(h); m.hit("C stored later, read"); }
    }

    // ---------------------------------------------------------------- places in memory that are written again (from HshBuildTable on)
    Tu leafOf(Sy h) => m.tu(m.u32(m.u32(m.u32(h.p + 0x1c) + 0xc) + 4));
    /// <summary>GdfUpdateDeadIndirList 1018f780, GdfMarkNonDeadIndirs 1018f7f0: a variable gets a new value: places whose address uses it are other places in front of this</summary>
    void uses(Sy v) {
        var seen = new HashSet<long>(); void go(Sy s) {
            if (!seen.Add(s.p)) return; long h = m.u32(s.p + 0x1c); if (h != 0 && m.u32(h + 4) is var op) { if (op == 0x4fe) { m.w8(s.p + 0x39, 0); return; } if (op is COPY or 0x51a) return; }
            for (long c = m.u32(s.p + 0x3c); c != 0; c = m.u32(c)) go(m.sy(m.u32(c + 8)));
        }
        if (v.@base == v) for (var x = v; !x.no; x = x.part) go(x); else go(v); if (later.RemoveAll(h => m.u8(h.p + 0x39) == 0) > 0) m.hit("C stored later, the address changes");
    }
    /// <summary>is the same place written again behind `x`, with the address unchanged and nobody reading the place between? The sets of 07.78 (T+0xdd6c, GdfUpdateGenKillForAvail 10058150)</summary>
    bool forward(Tu x, Tu d) {
        var K = new HashSet<long>(); long id = d.@base.sym.id; kills(K, x);
        for (var y = x.next; !y.no; y = y.next) {
            if (!y.instr) continue;
            foreach (var w in y.dsts()) if (w.kind == 6) { if (w.cmp(d) != 0) continue; if (K.Contains(id)) { m.hit("A4 memory, another address"); return false; } for (var z = x.next; ; z = z.next) { if (z.instr && z.srcs().Any(a => a.meets(w))) { m.hit("A4 memory, read between"); return false; } if (z == y) return true; } } else if (named(w)) kills(K, w.sym, m.sy(0));
            kills(K, y);
        }
        throw new NotImplementedException("GdfInstrLiveDead: no second store");
    }
    readonly Dictionary<long, int> when = new();
    void add(HashSet<long> K, long set) { if (set != 0) K.UnionWith(m.members(set)); }
    void kills(HashSet<long> K, Sy v, Sy but) {                                             // GdfKillExpr 10194d50
        if (when.TryGetValue(v.p, out int t) && t == stamp) return; if (m.u32(v.p + 0x48) is var s && s != 0) { add(K, s); when[v.p] = stamp; }
        if (v.@base != but) foreach (var x in parts(v)) if (x != v && overlap(x, v)) kills(K, x, v.@base);
    }
    void kills(HashSet<long> K, Tu y) {
        if (mark(y) == 0x12) return; stamp++; long a = 0, b = 0; bool hadA = false, hadB = false;
        if (y.op == COPY) { if (y.dst.kind == 6 && !made(y.dst.@base)) { a = y.dst.@base.sym.id; hadA = K.Contains(a); } if (y.src.kind == 6 && !made(y.src.@base)) { b = y.src.@base.sym.id; hadB = K.Contains(b); } }
        foreach (var w in y.dsts()) {
            if (w.kind == 6) { add(K, m.u32(m.T(0xe298) + w.aset * 4)); m.hit("F memory"); continue; } if (w.kind == 0xb) { m.hit("F alias set"); add(K, m.u32(m.T(0xe298) + m.u32(w.p + 0x24) * 4)); continue; } if (!named(w) || mark(y) == 1) continue; var v = w.sym;
            if (m.u32(v.p + 0x1c) == 0 || (m.u8(v.p + 0x3a) & 1) != 0 || mark(y) == 0xe || compromised(y)) { m.hit("F variable"); if (!(when.TryGetValue(v.p, out int t) && t == stamp)) { if (m.u32(v.p + 0x48) is var s && s != 0) { add(K, s); when[v.p] = stamp; } foreach (var o in parts(v)) if (o != v && overlap(o, v)) kills(K, o, v.@base); } }
            else { m.hit("F temporary"); add(K, m.u32(v.p + 0x4c)); foreach (var o in parts(v)) if (o != v && overlap(o, v)) { add(K, m.u32(o.p + 0x4c)); } }
            if (v.cls is 7 or 8 || (v.b9 & 2) != 0) { m.hit("F global or aliased"); long f = fe(v.@base), e = m.T(0x858 + (m.u32(f + 0x28) & 0x3ff) * 4); while (e != 0 && m.u32(e + 4) != f) e = m.u32(e); add(K, m.u32(m.T(0xe294) + (e == 0 ? 0 : m.u32(e + 0xc)) * 4)); }    // GdfKillAliasesSym 1018f8a0
        }
        if (a != 0 && !hadA && !(named(y.dst) && m.u32(y.dst.sym.p + 0x1c) != 0)) K.Remove(a); if (b != 0 && !hadB) K.Remove(b);
        if ((y.kind == 0x14 || y.op == 0x548) && y.op is 0x548 or 0x56f or 0x570 or 0x571 or 0x573 or 0x575 or 0x576 or 0x57e or 0x586 or 0x587 or 0x589) { m.hit("F other"); add(K, m.T(0xe2b0)); }
    }
    /// <summary>GoptIsCompromisedExpression 100592b0: only in the second sweep (T+0xde58)</summary>
    bool compromised(Tu y) => on(0xde58) ? throw new NotImplementedException("GoptIsCompromisedExpression") : false;
}
