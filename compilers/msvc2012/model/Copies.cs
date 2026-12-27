using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>the second half of the unroller (LurUnroll 100866b0): the copies of a loop's body are made, every copy reads the counters as they are in its round, and the alias sets are told that two copies do not touch each other</summary>
public sealed class Copies(Mem m) {
    const long COPY = 0x510, LOAD = 0x512, CONVERT = 0x514, PHI = 0x529, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, SHL = 0x530, DIV = 0x534, COMPARE = 0x53d, IF = 0x546, GOTO = 0x547; const int BLOCK = 0x19, LABEL = 0x1a, BRANCH = 0x11;
    readonly Tu none = m.tu(0); static bool once(Tu o) => Ssa.once(o); static bool same(Sy a, Sy b) => a.@base == b.@base && a.off == b.off;

    // ---------------------------------------------------------------- the frame
    /// <summary>LurInitUnroll 10178f40, LurUnrollNests 1015b8c0, the first part of LurEndUnroll 10162350</summary>
    public void run(Lp first) {
        marks(first); blocks(first); unmark(first); color(); foreach (var x in m.list()) m.w8(x.p + 0x24, 0);
        foreach (long f in new[] { 0xdde4L, 0xddec }) { Tu a = m.make(BLOCK, 0x591, 0), z = m.make(BLOCK, 0x591, 0); a.next = z; z.prev = a; m.w32(m.tls + f, a.p); m.w32(m.tls + f + 4, z.p); } nests(first);
        foreach (var s in m.symbols()) if (s.cls != 0x10) m.w32(s.p + 0x2c, 0); FlowGraph.build(m); FlowGraph.recognize(m); var O = new SingleUse(m); var end = m.last;
        for (var x = m.first.next; x != end;) { var n = x.next; m.line = x.line; O.optimize(x); x = n; } GoptSingleUseCopyPropRebuildCandidateList.run(m);
    }
    /// <summary>LurIntermediateInterfInfo: the counters of the loops with a plan get a mark on their symbols</summary>
    void marks(Lp list) {
        foreach (var l in list.no ? [] : list.row()) { marks(l.child); var P = Plan.of(l); if (!l.child.no || P.no || P.iv.no) continue; void on(Sy s) => m.w16(s.p + 0x3a, m.u16(s.p + 0x3a) | 1); on(P.iv.sym); on(P.iv.sym.@base); foreach (var s in Plan.seconds(l)) on(s.v.sym); }
    }
    /// <summary>LurNullOutIvInformation: the marks go again; the plan of the first loop is asked for all loops beside it</summary>
    void unmark(Lp list) {
        if (list.no) return; var P = Plan.of(list); if (P.no) return; void off(Sy s) => m.w16(s.p + 0x3a, m.u16(s.p + 0x3a) & 0xfffe); foreach (var l in list.row()) { unmark(l.child); if (!P.iv.no) off(P.iv.sym); foreach (var s in Plan.seconds(l)) off(s.v.sym); }
    }
    /// <summary>SsaColor: the list is no SSA form any more</summary>
    void color() { m.w32(m.tls + 0x114e4, 0); foreach (var s in m.symbols()) if (s.cls != 0x10) m.w32(s.p + 0x58, 0); foreach (var b in m.blocks()) { foreach (var x in b.list()) if (x.instr && x.op is PHI or 0x52a) x.remove(); b.fl &= ~2L; } }
    /// <summary>LurUnrollNests 1015b8c0, LurUnrollLoop 1015b780</summary>
    void nests(Lp list) {
        foreach (var l in list.no ? [] : list.row().ToList()) {
            nests(l.child); var P = Plan.of(l); if (!l.child.no || P.no) continue; bool done = false;
            if (P.cls == 1) done = counted(l, P); else if (P.cls == 4 && m.T(0xef98) != 0) { if (divides(P)) few(l, P, true); else rest(l, P, true); } else if (P.cls == 6) done = one(l, P);
            m.w32(P.p + 0x5c, 0); if (done) renumber(l);
        }
    }
    static bool divides(Plan P) => P.count != 0 && P.amount != 0 && P.count % P.amount == 0;
    /// <summary>LurUnrollDoLoop 10172c90</summary>
    bool counted(Lp l, Plan P) {
        void more(long f) => m.w32(m.tls + f, m.T(f) + 1);
        if (P.step.val is not (1 or -1) && (P.iv.sym.bb & 0x20) == 0) { m.hit("unroll: a step that is not 1"); P.cls = 9; return false; } if (idle(l, P)) { m.hit("unroll: nothing but counting"); P.cls = 0xa; return false; }
        if (P.complete != 0 && m.T(0xefa4) != 0) { straight(l, P); more(0xef88); return true; } if (m.T(0xefac) != 0 && divides(P)) { few(l, P, false); more(0xef80); return true; }
        if (m.T(0xefb4) == 0 || P.amount == 0) return false; if (P.floats == 0) { P.cls = 0x11; return false; } rest(l, P, false); more(0xef84); return true;
    }
    /// <summary>LurCanRemoveEntireLoop 10172da0, LurLinearStrideOverhead 10172e00</summary>
    bool idle(Lp l, Plan P) {
        var E = new Expr(m); var S = Plan.seconds(l).Select(s => s.stepAt).Append(P.stepAt).ToList(); Tu label = l.head.first.next, back = l.tail.end.prev, test = back.prev;
        for (var x = label; !x.no && x != back; x = x.next) if (x != label && x != test && !S.Any(s => E.same(x, s) || E.same(x, s.next))) return false; return true;
    }
    /// <summary>InterfInfoFixupProcessLoop 101722e0: in the loop that stays every object value gets a new number, the same for all that had the same</summary>
    void renumber(Lp l) {
        var N = new Dictionary<long, long>(); long depth = m.u16(l.head.p + 0xbe); for (var b = l.head; b != l.tail.next; b = b.next) if (m.u16(b.p + 0xbe) == depth) foreach (var x in b.list()) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) {
            if (o.kind != 6 || Alias.value(m, o.aset) is not (not 0 and var v)) continue; if (!N.TryGetValue(v, out long s)) N[v] = s = Alias.anew(m, o.aset); Alias.follow(o, s);
        }
    }

    // ---------------------------------------------------------------- can the loop phase make a block move of it?
    /// <summary>LurBlockMoveInit 10087290, LurPreferBlockMoveIntrinsics 10088870, LurGenerateBlockMoves 10178380</summary>
    void blocks(Lp list) {
        foreach (var l in list.no ? [] : list.row()) {
            blocks(l.child); var P = Plan.of(l); if (P.no) continue; var L = new List<Tu>(); for (var b = l.head; b != l.tail.next; b = b.next) foreach (var x in b.list()) if (x.op == COPY && candidate(l, P, x)) L.Insert(0, x);
            foreach (var x in L) if (valid(l, P, x)) { m.hit("unroll: left alone for a block move"); P.cls = 0x10; break; }
        }
    }
    /// <summary>LurQualifyAssign 100888f0, LurTempDefIsMoveCandidate 101a8610</summary>
    bool candidate(Lp l, Plan P, Tu x) {
        Tu d = x.dst, s = x.src; if (d.kind != 6 || !dense(l, P, d) || x.effect(true)) return false; if (new Lur(m, l, false).stays(s)) return true;
        if (s.kind is 1 or 2 && s.sym.cls == 3 && by(s) is { no: false, op: LOAD } g && g.src.kind == 6 && dense(l, P, g.src)) return !d.meets(g.src);
        return x.cls is 6 or 7 && s.kind == 6 && dense(l, P, s) && !s.effect(true) && !d.meets(s);
    }
    static Tu by(Tu o) { var f = Ssa.link(o); return f.no ? f : Ssa.link(f); }
    /// <summary>LurIsLinearAddress 100889c0: does the place go up by its own size in every round?</summary>
    bool dense(Lp l, Plan P, Tu o) {
        bool met = false; var b = o.@base; if (b.no || b.kind is not (1 or 2) || by(b) is not { no: false } g) return false; return stride(g) is long s && met && s == o.size;
        long? stride(Tu x) {                                                                                            // LurAddressExpressionIsLinear 10089580
            if (x.op == PHI) { if (step(x.dst.sym) is long k) { met = true; return k; } return null; } if (x.kind == 0x17) return 0; if (x.op is not (ADD or MUL or SHL) && !(x.op == CONVERT && x.dst.size == 8 && x.src.size < 8)) return null;
            if (leaf(x.src) is not long a) return null; if (x.op == CONVERT) return a; var q = x.src.next; if (x.op == ADD) return leaf(q) is long c ? a + c : null;
            if (x.op == MUL && x.src.kind == 7) return leaf(q) is long d ? unchecked(x.src.val * d) : null; if (q.kind != 7) return null; return unchecked(x.op == MUL ? q.val * a : (1L << (int)(q.val & 63)) * a);
        }
        long? leaf(Tu a) => a.kind is 1 or 2 && by(a) is { no: false } g && g.kind != 0x17 && m.blockOf(g).loop == l ? stride(g) : 0;                    // LurAddressExpressionOfOperandIsLinear 100896a0
        long? step(Sy s) { if ((m.u16(s.p + 0x3a) & 1) == 0) return null; if (!P.iv.no && s.@base == P.iv.sym.@base) return P.step.val; foreach (var z in Plan.seconds(l)) if (z.v.sym.@base == s.@base) return z.step.val; return null; }          // LurIsLinearIv 1008b350
    }
    /// <summary>LurBlockCandidateValid 101783d0: the difference of the two addresses must come down to one variable less another one</summary>
    bool valid(Lp l, Plan P, Tu x) {
        if (P.complete != 0 && l.parent.no && x.size >= 8) return false; if (!once(x.src) || x.src.sym.def is not { op: LOAD } g || g.src.kind != 6 || !once(x.dst.@base) || !once(g.src.@base)) return true; m.hit("unroll: a block move on trial");
        Tu top = m.make(BLOCK, 0x591, 0), end = m.make(BLOCK, 0x591, 0); top.next = end; end.prev = top; Tu tree(Tu o) { var (f, z, _) = LoptCalc.again(m, o.sym); for (var y = f; !y.no;) { var n = y.next; y.before(end); y = n; } return z.dst; }
        Tu a = tree(x.dst.@base), b = tree(g.src.@base); var V = m.variable(a.type); var s = m.ins(SUB, a.type, V, end, a, b); m.w32(m.tls + 0x114e4, 0); var r = new Expr(m).whole(s); m.w32(m.tls + 0x114e4, 1); return r.op == SUB && !once(r.src) && !once(r.src.next);
    }

    // ---------------------------------------------------------------- small pieces
    static bool signed(long type) => (type >> 12 & 0x1f) == 1;
    /// <summary>LurGenBinary 1008ac50</summary>
    Tu gen(long op, Tu a, Tu b, Tu at, Sy? to = null) {
        long T = to is null ? b.type : to.type; if (a.kind == 7 && signed(a.type) != signed(T)) a = m.num(T, a.val); if (b.kind == 7 && signed(b.type) != signed(T)) b = m.num(T, b.val); if (to is null) return m.tmp(op, T, at, a, b);
        var r = m.reg(T, to); m.w32(r.p + 0x28, to.p); var x = m.ins(op, T, r, at, a, b); to.def = x; return x;
    }
    /// <summary>MakeTmpCompare 10163110 and MakeBranch 10111740</summary>
    Tu compare(long T, Tu at, Tu a, Tu b) { long F = m.glob(0x103f3870); var f = m.temp(F); var r = m.reg(F, f); m.w32(r.p + 0x28, f.p); var x = m.ins(COMPARE, T, r, at, a, b); f.def = x; return x; }
    Tu branch(long op, long cc, Tu to, Tu test, Tu at) { var x = m.jump(to, at.prev); x.op = op; x.cc = cc; x.src.next = m.use(m.copy(test.dst)); return x.asks(test); }
    Tu put(Tu v, Tu value, Tu at, long line) { var x = m.ins(COPY, value.type, m.copy(v), at, m.copy(value)); x.line = line; return x; }
    /// <summary>`v = v + d` behind `at`; the last instruction comes back</summary>
    Tu ahead(Tu v, long d, Tu at, long line) { var x = m.tmp(ADD, v.type, at.next, m.copy(v), m.num(v.type, d)); x.line = line; return put(v, x.dst, x.next, line); }
    static List<Tu> between(Tu a, Tu z) { var L = new List<Tu>(); for (var x = a; ; x = x.next) { L.Add(x); if (x == z) return L; } }
    static void prefetches(List<Tu> L, long j) {                                                                        // LurRemoveExtraPrefetches 101730e0
        if (j == 0) return; foreach (var x in L.ToList()) { if (x.kind != 0x12 || x.m.u16(x.p + 0x48) != 0x20b) continue; if (j > 0) { var o = x.srcs().Skip(3).FirstOrDefault(); if (o is null || !once(o)) continue; long d = Math.Abs(o.sym.def.src.val); if (j * d / 64 != (j - 1) * d / 64) continue; } Twins.drop(x); }
    }
    /// <summary>LurMultipleExits: more than one block leads out of the loop</summary>
    bool several(Lp l) => m.u32(l.p + 0x24) is not 0 and var c && m.u32(c + 4) != 0;
    /// <summary>LurDeriveExitLabel 10173140: the label of the block behind the last way out</summary>
    Tu exit(Lp l) {
        Bl? to = null; for (long c = m.u32(l.p + 0x24); c != 0; c = m.u32(c + 4)) foreach (var a in new Bl(m, m.u32(c)).to()) if (a.to.loop != l) to = a.to; if (to is null) return none; return to.first.next is { kind: LABEL } x ? x : m.label(to.first, to);
    }
    static void mark(Tu label, long f) { long s = label.m.u32(label.p + 0x2c) + 0x47; label.m.w8(s, label.m.u8(s) | f); }
    static bool leaves(Lp l, Tu x) { var y = x.label(); while (y.kind != BLOCK) y = y.prev; return new Bl(l.m, l.m.u32(y.p + 0x28)).loop != l; }                          // LurEarlyExit 10173b10
    /// <summary>LurRemoveIvStride 101731a0: the steps are taken out of the list</summary>
    void still(Lp l, Plan P) { void go(Tu x) { if (x.next is { op: COPY } c && !c.src.no) c.cut(); x.cut(); } foreach (var s in Plan.seconds(l)) if (s.free) go(s.stepAt); if (!P.stepAt.no) go(P.stepAt); }
    /// <summary>LurRestoreIvStrides 101739c0: they come back, all at the end but those the body wants at the start</summary>
    void back(Lp l, Plan P) {
        var B = l.tail.end.prev; void go(Tu v, Tu x, Tu at, bool line) { x.after(at); var o = m.copy(v); m.recast(o, x.dst.type); var c = m.ins(COPY, x.dst.type, o, x.next, m.copy(x.dst)); c.line = line ? x.line : m.line; }
        foreach (var s in Plan.seconds(l)) if (s.free) go(s.v, s.stepAt, s.first ? B.label() : B.prev.prev, true); go(P.iv, P.stepAt, B.prev.prev, false);
    }
    /// <summary>LurRenameIvs 1008a910, LurRenameInstr 1008a9f0, LurInsertIntermediateIv 1008ab40: what reads a counter reads the value it has `j` rounds later. `L` is the body, new instructions join it</summary>
    void later(Lp l, Plan P, List<Tu> L, long j) {
        if (j > 0 && !P.iv.no) each(P.iv, j * P.step.val); foreach (var s in Plan.seconds(l)) if (s.free && (!s.last || j != 0)) each(s.v, (s.first ? j + 1 : j) * s.step.val);
        void each(Tu v, long d) {
            foreach (var x in L.ToList()) if (x.instr) foreach (var o in x.srcs().ToList()) {
                if (!x.srcs().Contains(o)) continue; bool place = o.kind is 5 or 6; if (place ? o.@base.no || !same(o.@base.sym, v.sym) : o.kind is not (1 or 2) || !same(o.sym, v.sym)) continue; long T = place ? o.@base.type : o.type; var i = v; void add(Tu n) { n.line = x.line; L.Insert(L.IndexOf(x), n); }
                if (!Leaves.compatible(m, v.type, T)) { var c = m.tmp(CONVERT, T, x, m.copy(v)); add(c); i = c.dst; } var y = d >= 0 ? gen(ADD, m.copy(i), m.num(T, d), x) : gen(SUB, m.copy(i), m.num(T, -d), x); add(y);
                if (!place) { x.replace(o, m.copy(y.dst)); continue; } var e = m.ea(6, 0x4fe, o.type, m.sy(0), m.copy(y.dst), none, o.disp, 1); e.aset = o.aset; m.w8(e.p + 0x3c, m.u8(o.p + 0x3c)); x.replace(o, e);
            }
        }
    }
    /// <summary>CopyUniqueList with LurTieDupToOriginal 101730c0: every instruction of the copy knows the one it comes from</summary>
    List<Tu> copy(List<Tu> L) { var C = Copied.list(m, L); for (int i = 0; i < C.Count; i++) { if (i > 0) { C[i].prev = C[i - 1]; C[i - 1].next = C[i]; } if (C[i].instr) { m.w8(C[i].p + 0x26, m.u8(C[i].p + 0x26) | 1); m.w32(C[i].p + 0x2c, L[i].p); } } return C; }
    /// <summary>LurPeelBody 10172c20: the copy begins without the label of the loop</summary>
    List<Tu> peel(Lp l, Tu last) { var L = between(l.head.first, last); L.RemoveAt(1); return copy(L); }
    /// <summary>the copy goes behind `at`</summary>
    static Tu insert(List<Tu> C, Tu at) { var L = new List<Tu>(); for (var x = C[0]; !x.no; x = x.next) L.Add(x); foreach (var x in L) { x.after(at); at = x; } return at; }

    // ---------------------------------------------------------------- the alias sets of the copies
    /// <summary>LurModifyInterf 1008a5e0: `a[i]` and `a[i + 1]` are different places of one object</summary>
    void apart(Lp l, Plan P, List<Tu> C, List<Tu>? plain) {
        foreach (var x in C.ToList()) {
            if (!x.instr || m.u32(x.p + 0x2c) is var t && t == 0) continue; var y = plain is null ? m.tu(t) : plain.FirstOrDefault(z => z.instr && m.u32(z.p + 0x2c) == t); if (y is null) continue;
            foreach (var (a, b) in x.srcs().Zip(y.srcs()).Concat(x.dsts().Zip(y.dsts())).ToList()) if (a.kind == 6 && a.aset >= m.T(0xec48)) place(l, P, a, b, x, y);
        }
    }
    /// <summary>LurProcessIndirInterf 1008a6f0</summary>
    void place(Lp l, Plan P, Tu a, Tu b, Tu x, Tu y) {
        Tu p = a.@base, q = b.@base; static bool kept(Tu o) => o.kind is 1 or 2 && o.sym.def.no && o.sym.cls == 3; Tu? made(Tu o, Tu at) { var c = at.prev; return !c.no && c.instr && c.op == COPY && once(c.src) && o.cmp(c.dst) == 0 ? c.src : null; } void whole() { m.hit("unroll: a copy's place is not known"); a.aset = m.root(a.aset); }
        if (kept(p)) { if (kept(q) && p.sym == q.sym) return; if (made(p, x) is not { } c) { whole(); return; } p = c; } if (kept(q)) { if (made(q, y) is not { } c) { whole(); return; } q = c; }
        if (!once(q) && p.kind == 2 && q.kind == 2 && p.sym == q.sym) return; if (unknown(q)) { whole(); return; }
        var d = once(p) ? p.sym.def : none; long tied = 0; if (!d.no) { tied = m.u32(d.p + 0x2c); m.w32(d.p + 0x2c, 0); }
        var D = new LoptCalc(m, l).distance(p, q, o => P.iv is { no: false } v && o.cmp(v) == 0 ? false : Plan.seconds(l).Any(s => !s.free && o.cmp(s.v) == 0)); long? n = D.op == COPY && D.src.kind is 7 or 8 ? D.src.val : Linear.constant(m, D);
        if (n is null) { m.hit("unroll: a copy's distance is not known"); Alias.follow(a, Alias.anew(m, a.aset)); } else if (n != 0) a.aset = m.piece(a.aset, unchecked((int)n.Value), a.size); if (!d.no) m.w32(d.p + 0x2c, tied);
        bool unknown(Tu o) {                                                                                            // LurHasUnknownLeaf 1008a4f0
            if (o.kind is 3 or 4 or 7 or 8) return false; if (once(o)) return o.sym.def.srcs().Any(unknown);
            if (o.kind == 2 && (!P.iv.no && o.sym.cmp(P.iv.sym) == 0 || Plan.seconds(l).Any(s => s.free && o.sym.cmp(s.v.sym) == 0))) return false; return P.changed().Any(c => c.meets(o));
        }
    }

    // ---------------------------------------------------------------- straight code
    /// <summary>LurCompletelyUnrollLoop 10172e90</summary>
    void straight(Lp l, Plan P) {
        var B = l.tail.end.prev; var c = B.prev; long cc = B.cc & 0x1f, n = P.complete; if (several(l)) { m.hit("unroll: a known count, but several ways out"); return; } m.hit("unroll: straight code"); exit(l); if (n > 1) still(l, P); var last = c.prev; B.unhook(); B.remove(); c.remove();
        var L = between(l.head.first, last); var plain = copy(L); later(l, P, plain, 0); var at = last; for (long j = 1; j < n; j++) { var C = copy(L); later(l, P, C, j); apart(l, P, C, plain); prefetches(C, -1); at = insert(C, at); }
        if (n > 1) final(l, P, cc, at.next); later(l, P, L, 0); var o = l.parent; if (o.no) return;
        for (var b = l.head; b != l.tail.next; b = b.next) { m.w16(b.p + 0xbe, m.u16(b.p + 0xbe) - 1); b.loop = o; } if (o.child == l) o.child = l.next; else foreach (var k in o.child.row()) if (k.next == l) { k.next = l.next; break; }
    }
    /// <summary>LurCalculateFinalValues 1008ad50: what the counters are behind the loop</summary>
    void final(Lp l, Plan P, long cc, Tu at) {
        Tu s = P.start, e = P.limit, k = P.step; long line = at.line, st = k.val; Tu set(Tu x) { x.line = line; return x; } var up = cc is 5 or 3; var by = up ? k : m.num(k.type, -st); Tu d = up ? set(gen(SUB, e, s, at)) : gen(SUB, s, e, at);
        d = set(gen(ADD, d.dst, cc is 5 or 6 ? by : m.num(k.type, up ? st - 1 : st + 1), at)); var n = set(gen(DIV, d.dst, by, at)); d = gen(MUL, n.dst, k, at); d = set(gen(ADD, d.dst, s, at)); GoptRebuildHashTable.plain(m, n);
        var last = put(P.iv, d.dst, d.next, line); foreach (var z in Plan.seconds(l)) if (z.free) {
            Tu c = n.dst, by2 = z.step; if ((c.type & 0x1ffff) != (z.v.type & 0x1ffff)) { last = m.tmp(CONVERT, z.v.type, last.next, m.copy(c)); c = last.dst; } by2 = signed(c.type) != signed(by2.type) ? m.num(c.type, by2.val) : m.copy(by2);
            var x = set(m.tmp(MUL, c.type, last.next, m.copy(c), by2)); var y = set(m.tmp(ADD, z.v.type, x.next, m.copy(z.v), m.copy(x.dst))); last = put(z.v, y.dst, y.next, line);
        }
    }

    // ---------------------------------------------------------------- a known count: fewer rounds
    /// <summary>LurUnrollDoFixedAmount 10173b60</summary>
    void few(Lp l, Plan P, bool sums) {
        m.hit("unroll: fewer rounds"); var X = exit(l); still(l, P); Tu B = l.tail.end.prev, c = B.prev, last = c.prev, at = last; reset(sums); bool more = several(l); var L = between(l.head.first, last);
        for (long j = 1; j < P.amount; j++) { var C = peel(l, last); ways(l, P, C, X, j); later(l, P, C, j); if (sums) parts(P, C); apart(l, P, C, null); prefetches(C, j); at = insert(C, at); }
        at = ahead(P.iv, P.amount * P.step.val, at, at.line); foreach (var s in Plan.seconds(l)) if (s.free) at = ahead(s.v, P.amount * s.step.val, at, at.line); if (sums) { total(P, B); zero(P, l.pad.end.prev, false); }
        if (more) m.jump(X, B); later(l, P, L, 0); foreach (var x in L) if (x.kind == BRANCH && x.label() == X) leave(l, P, x, X, 0);
    }
    /// <summary>the ways out in the middle of a copy: LurGenFinalValueCode 101ad630 gives the counters their value in front of the exit</summary>
    void ways(Lp l, Plan P, List<Tu> C, Tu X, long j) { if (m.T(0xefb0) != 0 && several(l)) foreach (var x in C) if (x.kind == BRANCH && leaves(l, x)) leave(l, P, x, X, j); }
    void leave(Lp l, Plan P, Tu x, Tu X, long j) {
        if (j == 0 && !Plan.seconds(l).Any()) return; m.hit("unroll: a way out of a copy"); var y = m.label(X.prev, new(m, 0)); y.line = X.line; x.lead(y); var at = y; if (j > 0 && !P.iv.no) at = ahead(P.iv, j * P.step.val, at, x.line);
        foreach (var s in Plan.seconds(l)) if (s.free) at = ahead(s.v, (s.last ? j : j + 1) * s.step.val, at, at.line); m.jump(X, at);
    }

    // ---------------------------------------------------------------- any count: a new loop in front, the old one does the rest
    /// <summary>LurUnrollModuloDoLoop 10171200, LurGuardAndPeel 101728a0</summary>
    void rest(Lp l, Plan P, bool sums) {
        m.hit("unroll: a loop for the rest"); reset(sums); long k = P.amount; var X = exit(l); bool more = several(l); if (more) m.jump(X, l.tail.end); var E = l.pad.from().First().from; var count = rounds(l, P, E); var (N, ask) = guard(l, E); var R = m.label(N, new(m, 0)); mark(R, 0x10);
        var B = E.end.prev; var G = B.prev; B.cc = B.cc & ~0x1fL | 3; G.replace(G.src, m.copy(count)); G.replace(G.src.next, m.num(count.type, k)); G.type = count.type; B.lead(R); still(l, P); var last = l.tail.end.prev.prev.prev; var at = B;
        for (long j = 0; j < k; j++) { var C = peel(l, last); ways(l, P, C, X, j); later(l, P, C, j); apart(l, P, C, null); prefetches(C, j); if (sums) parts(P, C); at = insert(C, at); }
        if (sums) { var Z = ask.label(); var r = m.u32(Z.p + 0x30); if (m.u32(r + 0x10) != ask.p || m.u32(r + 4) != 0) { var b = m.blockOf(X); var n = FlowGraph.split(b.prev, b.first); foreach (long o in new[] { 0xbeL, 0xc0 }) m.w16(n.p + o, m.u16(b.p + o)); n.loop = b.loop; Z = m.label(n.first, n); ask.lead(Z); } total(P, Z); zero(P, E.first, true); }
        back(l, P); long line = at.line; var t = m.tmp(ADD, P.iv.type, at.next, m.copy(P.iv), m.num(P.iv.type, k * P.step.val)); t.line = line; at = put(P.iv, t.dst, t.next, line);                    // LurGenerateNewStrideCode 10173850
        foreach (var s in Plan.seconds(l)) if (s.free) { var y = m.tmp(ADD, s.v.type, t, m.copy(s.v), m.num(s.v.type, k * s.step.val)); y.line = line; put(s.v, y.dst, y.next, line); }
        var u = m.tmp(SUB, P.limit.type, at.next, m.copy(P.limit), m.num(P.limit.type, (k - 1) * P.step.val)); var T = m.label(B.next, new(m, 0)); T.line = B.line; mark(T, 4); var old = l.tail.end.prev;
        var c = compare(P.iv.type, u.next, m.copy(P.iv), m.copy(u.dst)); c.line = u.line; var w = branch(IF, old.cc & 0x1f, T, c, c.next); w.bd |= old.bd & 0x80; w.line = c.line;
        var H = old.label(); var S = new List<(long from, long to)>(); foreach (var x in between(H, old)) {
            if (!x.instr) continue; if (x.kind == 0x12 && m.u16(x.p + 0x48) == 0x20b) { Twins.drop(x); continue; }
            foreach (var o in x.srcs().Concat(x.dsts())) if (o.kind == 6 && Alias.value(m, o.aset) is not 0 and var v) { int i = S.FindIndex(s => Alias.value(m, s.from) == v); if (i >= 0) Alias.follow(o, S[i].to); else { long n = Alias.anew(m, o.aset); S.Add((o.aset, n)); o.aset = n; } }
        }
        if (k == 2) { FgDoEarlyLateFlowOptsOnce.drop(old); if (m.u32(H.p + 0x30) == 0) m.w32(H.p + 0x38, 0); } else mark(H, 0x10);
    }
    /// <summary>LurInsertTripCountCode 10173320: how often the loop runs, in front of the question whether it runs at all</summary>
    Tu rounds(Lp l, Plan P, Bl E) {
        var B = E.end.prev; var G = B.prev; long T = 0x1000 | (P.step.size > 4 ? 8 : 4), cc = l.tail.end.prev.cc & 0x1f; if (P.iv.cmp(G.src) != 0) { m.hit("unroll: the question is asked the other way round"); cc = cc switch { 3 => 4, 4 => 3, 5 => 6, 6 => 5, _ => cc }; }
        var r = m.temp(T); Tu wide(Tu o) => (o.type & 0x1ffff) == (T & 0x1ffff) ? o : m.tmp(CONVERT, T, G, o).dst; Tu s = wide(P.start), e = wide(P.limit); long st = P.step.val; if (twice(P, cc)) { m.hit("unroll: asked twice"); var c = compare(G.type, G, G.src, G.src.next); branch(B.op, B.cc, B.label(), c, G); }
        bool up = cc is 3 or 5; var by = up ? P.step : m.num(T, -st); var d = up ? gen(SUB, e, s, G) : gen(SUB, s, e, G); d = gen(ADD, cc is 5 or 6 ? by : m.num(T, up ? st - 1 : -st - 1), d.dst, G); return gen(DIV, d.dst, by, G, r).dst;
    }
    /// <summary>LurNeedDuplicateZeroTripTest 101735e0: could the number of rounds be wrong for a loop that does not run at all?</summary>
    static bool twice(Plan P, long cc) {
        if (P.count > 0) return false; long size = P.step.size; if (size is not (4 or 8)) return true; long cut(long v) => size == 4 ? unchecked((int)v) : v; long st = cut(P.step.val); bool is1(Tu o, long v) => o.kind == 7 && cut(o.val) == cut(v);
        return !(cc switch { 5 or 6 => is1(P.start, st) || is1(P.limit, -st), 3 => is1(P.start, st - 1) || is1(P.limit, 1 - st), _ => is1(P.start, st + 1) || is1(P.limit, -st - 1) });
    }
    /// <summary>LurCreatePeelGuard 10173250: the question in front of the loop once more, between the new loop and the old one</summary>
    (Tu mark, Tu ask) guard(Lp l, Bl E) {
        var B = E.end.prev; var G = B.prev; if (E.first.next != G) foreach (var o in G.srcs().ToList()) if (once(o)) GoptRebuildHashTable.plain(m, o.sym.def); var C = Copied.list(m, [E.first, G, B]); var at = B; foreach (var x in C) { x.after(at); at = x; } m.w32(E.p + 0x20, C[0].p); return (C[0], C[2]);
    }

    // ---------------------------------------------------------------- sums
    List<Tu>[] pieces = [];
    void reset(bool sums) { if (!sums) return; m.hit("unroll: a sum in parts"); m.w32(m.tls + 0xf058, 0); for (long i = 0; i < 32; i++) m.w32(m.tls + 0xf05c + i * 4, 0); pieces = Enumerable.Range(0, 32).Select(_ => new List<Tu>()).ToArray(); }
    /// <summary>LurRenameReductions 101ac130: every copy adds up in a variable of its own</summary>
    void parts(Plan P, List<Tu> C) {
        int q = 0; foreach (var (_, copy, _) in P.sums()) {
            var s = copy.dst.sym; var w = m.variable(copy.dst.type); Promoted.variable(m, w.sym, true); foreach (var x in C) if (x.instr) { foreach (var o in x.srcs().ToList()) if (o.kind == 2 && same(o.sym, s)) x.replace(o, m.copy(w)); foreach (var o in x.dsts().ToList()) if (o.kind == 2 && same(o.sym, s)) x.replaceDst(o, m.copy(w)); } pieces[q++].Insert(0, w);
        }
    }
    /// <summary>LurInitialReductionCode 101b2b10, LurInitialModuloReductionCode 101b1030</summary>
    void zero(Plan P, Tu at, bool labels) {
        if (labels) while (at.next.kind == LABEL) at = at.next; var stop = at.next; int q = 0; foreach (var (_, copy, _) in P.sums()) { var d = copy.dst; if (d.cls == 5) throw new NotImplementedException("a sum of real numbers in parts"); foreach (var w in pieces[q++]) m.ins(COPY, d.type, m.copy(w), labels ? at.next : stop, m.num(d.type, 0)); }
    }
    /// <summary>LurFinalReductionCode 101b1120</summary>
    void total(Plan P, Tu at) {
        int q = 0; foreach (var (_, copy, _) in P.sums()) { var s = copy.dst; Tu x = none; var y = at; var from = s; foreach (var w in pieces[q++]) { x = m.tmp(ADD, s.type, y.next, m.copy(from), m.copy(w)); y = x; from = x.dst; } m.ins(COPY, s.type, m.copy(s), y.next, m.copy(from)); }
    }

    // ---------------------------------------------------------------- a loop with one `if`
    /// <summary>LurTransformDoLoopWithOneIfIteration 101d3580: `for (..) if (i == c) ..` runs its body once</summary>
    bool one(Lp l, Plan P) {
        static Tu up(Tu x) { x = x.prev; while (!x.no && !x.instr && x.kind != BLOCK) x = x.prev; return x.no || !x.instr ? x.m.tu(0) : x; } long asked(Tu j) => m.u32(j.p + 0x3c) is > 1 and var a ? a : 0;
        var i = P.iv; var c = m.tu(m.u32(l.p + 0x48)); var G = up(l.before.end); if (G.no || G.kind != BRANCH || asked(G) is var r && (r == 0 || m.u32(r + 4) != 0)) return false; var test = m.tu(m.u32(asked(G) + 0x10)); if (test.no || test.op != COMPARE || test.cls is not (>= 1 and <= 4)) return false;
        var set = up(test); for (; !set.no; set = up(set)) { if (!set.dst.no && i.cmp(set.dst) == 0) break; if (set.dsts().Any(d => i.meets(d))) return false; } if (set.no || set.op != COPY) return false; var start = set.src;
        for (var x = set.next; x != test; x = x.next) if (x.instr && x.dsts().Any(d => d.meets(start))) return false; bool rising = P.step.val == 1; var B = l.tail.end.prev; var T = l.tail.first.next; var end = m.tu(m.u32(asked(B) + 0x10));
        Tu limit; if (i.cmp(end.src) == 0) limit = end.src.next; else if (i.cmp(end.src.next) == 0) limit = end.src; else return false; m.hit("unroll: a loop with one if runs once"); var at = G.next; long both = LoptCalc.common(m, c.type, start.type);
        var q = compare(both, at, m.copy(c), m.copy(limit)); branch(IF, G.cc & 0x1f, T, q, at); q = compare(both, at, m.copy(c), m.copy(start)); branch(IF, rising ? 3 : 4, T, q, at); var top = l.pad.first; m.ins(COPY, i.type, m.copy(i), top.next, m.copy(c));
        foreach (var s in Plan.seconds(l)) {
            Tu a = m.copy(c), b = m.copy(P.start); var d = m.tmp(SUB, 0x2000 | i.size, top.next, rising ? a : b, rising ? b : a); if (s.v.size != i.size) d = m.tmp(CONVERT, s.v.type, d.next, d.dst); d = m.tmp(MUL, s.v.type, d.next, d.dst, m.copy(s.step)); d = m.tmp(ADD, s.v.type, d.next, d.dst, m.copy(s.v)); m.ins(COPY, s.v.type, m.copy(s.v), d.next, d.dst);
        }
        B.lead(T); return true;
    }
}

/// <summary>DisamLinearizedLevelZero 101b1860: a tree as a sum of constants and variables. A product always ends it: DisamParseMultTerms 101d1dd0 looks for a term it has met before and never begins one. A negation ends it too (DisamParseExpr 101b18f0)</summary>
public static class Linear {
    public static long? constant(Mem m, Tu x) {
        bool minus = false; long sum = 0; Sy? v = null; return expr(x) && v is null && sum != 0 ? sum : null; bool side(Tu o) => Ssa.once(o) ? expr(o.sym.def) : leaf(o);
        bool expr(Tu t) { if (t.op == 0x52c) return side(t.src) && side(t.src.next); if (t.op != 0x52d || !side(t.src)) return false; minus = !minus; if (side(t.src.next)) return true; minus = !minus; return false; }
        bool leaf(Tu o) { if (o.kind is 7 or 8) { sum = unchecked(minus ? sum - o.val : sum + o.val); return true; } if (o.kind != 2) return false; if (v is null) { v = o.sym; return true; } if (!minus) return false; if (v == o.sym) v = null; return true; }
    }
}
