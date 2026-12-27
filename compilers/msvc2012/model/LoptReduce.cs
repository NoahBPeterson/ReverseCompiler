using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>strength reduction: i * 4, a + i * 4 .. become variables of their own that are stepped like the counter they come from</summary>
public sealed class Reduce(Mem m) {
    const long COPY = 0x510, CONVERT = 0x514, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, END = 0xffffffff; readonly Values V = new(m); readonly Tu none = m.tu(0);
    long entry(Sy v) => m.u32(v.p + 0x1c); long T(long at) => m.T(at); void at(long line) { m.line = line; if (line != 0) m.w32(m.tls + 0xdcb0, line + m.u32(m.func + 0x48)); } static bool whole(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4;

    // ---------------------------------------------------------------- lists of definitions and uses
    /// <summary>GoptListPush, GoptListRemove 1015f130</summary>
    public void push(Sy v, long f, Tu x) { long c = m.alloc(8); m.w32(c, m.u32(v.p + f)); m.w32(c + 4, x.p); m.w32(v.p + f, c); }
    public void take(Sy v, long f, Tu x) { for (long a = v.p + f, c = m.u32(a); c != 0; a = c, c = m.u32(c)) if (m.u32(c + 4) == x.p) { m.w32(a, m.u32(c)); return; } }

    /// <summary>LoptRegenIV 101a6480: a counter that had gone is made again: start value in front of the loop, a step behind every step of `y`. For the search of counters to join (`start`) the start value becomes a candidate and is the answer</summary>
    public Tu regen(Lp l, Tu b, Tu step, long T, long op, Sy y, bool start) {
        m.hit("a counter is made again"); Tu end = m.tu(m.T(0xde54)), a = m.make(0x19, 0x591, 0), z = m.make(0x19, 0x591, 0), first = m.tu(0), none = m.tu(0); var s = b.sym; a.before(end); var t = LoptGenExpression.of(m, b, end, T, false); m.ins(0x510, T, m.copy(b), end, m.copy(t)); z.before(end); LoptOptimizeLandingPadPhase1.range(l, a, z);
        if (start && z.prev is { op: 0x510 } q) { long c = m.alloc(8); m.w32(c, m.T(0xddc0)); m.w32(c + 4, q.p); m.w32(m.tls + 0xddc0, c); b = q.dst; first = q; } a.remove(); z.remove();
        foreach (var d in LoptCalcDefUse.cells(m, m.u32(y.p + 0x5c)).ToList()) { var p = m.tmp(op, T, none, m.copy(b), m.copy(step)); p.after(d); var c = m.ins(0x510, T, m.copy(b), none, m.copy(p.dst)); c.after(p); m.w8(p.p + 0x25, 4); m.w8(c.p + 0x25, 4); push(s, 0x60, p); push(s, 0x5c, c); }
        return first;
    }

    // ---------------------------------------------------------------- a variable for `x op y`
    /// <summary>LoptRegionConstRequiresReg 1015d3f0</summary>
    bool register(Tu o) => o.kind != 7 && !(o.kind == 3 && o.sym.cls is 7 or 8) && !(Counters.variable(o) && (m.u8(o.sym.p + 0x3a) & 6) == 2);
    /// <summary>LoptMakeIVorRC 1015e210: the variable for `x op y`: a counter of the loop, or something that stays the same in it. A new one goes to the end of the chain TLS+0xddd0 (+0x34)</summary>
    public Tu make(long op, Tu x, long type, Tu y) {
        var s = V.enter(LoptGenExpression.translate(op), type, V.part(x), V.part(y)); var r = V.leaf(s, type); long marks = m.u16(s.p + 0x3a); if ((marks & 3) != 0) return r;
        if (T(0xddd0) == END) m.w32(m.tls + 0xddd0, s.p); else m.w32(T(0xddd4) + 0x34, s.p); m.w32(m.tls + 0xddd4, s.p); m.w32(s.p + 0x34, END);
        if (!Counters.stays(x) || !y.no && !Counters.stays(y)) {
            m.hit("a stepped variable, " + op.ToString("x")); m.w16(s.p + 0x3a, marks | 1); m.put(T(0xdd8c), s.id); m.put(T(0xde14), s.id); s.bb |= 4; if (Counters.variable(x) && x.sym.size <= x.size && m.has(T(0xdda4), x.sym.id) && (y.no || y.cls == 1 && x.cls == 1 || y.kind == 7)) m.put(T(0xdda4), s.id);
        } else { m.hit("a value that stays, " + op.ToString("x")); m.w16(s.p + 0x3a, marks & ~4L | 2 | (register(x) || !y.no && register(y) ? 4L : 0)); m.put(T(0xdd94), s.id); }
        if (Counters.variable(x)) V.reads(x.sym, s); if (!y.no && Counters.variable(y)) V.reads(y.sym, s); if (V.stale) V.union(); return r;
    }
    /// <summary>LoptForceSrcType 1015da70</summary>
    Tu forced(long op, Tu x, long type) { if (op == CONVERT || x.no || Leaves.compatible(m, x.type, type)) return x; x = m.copy(x); if (x.kind == 7) x.val = Expr.fix(type, x.val); x.type = type; return x; }

    /// <summary>LoptInsertIVUpdates 1015e410: every variable of the chain gets its start value at the end of the block in front of the loop, and behind every step of the counter it comes from a step of its own</summary>
    public void insert(long line) {
        for (long p = T(0xddd0); p != END; p = m.u32(p + 0x34)) {
            at(line); var s = m.sy(p); long e = entry(s), t = m.u32(e + 8), op = LoptGenExpression.translate(m.u32(e + 4)); var a = m.tu(m.u32(e + 0xc)); bool first = Counters.counter(a) || op is CONVERT or SUB; Tu b = first ? a : a.next, o = first ? a.next : a, end = m.tu(T(0xde54));
            Tu S(long type) => V.leaf(s, type); var q = LoptGenExpression.of(m, b, end, t, false); q = op == CONVERT ? m.tmp(CONVERT, t, end, q) : m.tmp(op, t, end, q, LoptGenExpression.of(m, o, end, t, false)); m.ins(COPY, t, S(t), end, m.copy(q.dst)); if (b.kind != 2) continue;
            for (long c = m.u32(b.sym.p + 0x5c); c != 0; c = m.u32(c)) {
                var d = m.tu(m.u32(c + 4)); t = t & ~0x1f000L | d.type & 0x1f000; var P = d; var n = d.next; if (d.op is ADD or SUB && n.op == COPY && d.dst.cmp(n.src) == 0 && n.dst.cmp(d.src) == 0) P = n; at(P.line); Tu x = none, q1 = none, q2 = none; long k = 0;
                void sum(long from, bool minus) { var f = m.tu(m.u32(from + 0xc)); bool lead = Counters.counter(f) || minus; q1 = lead ? f : f.next; q2 = lead ? f.next : f; }
                if (d.op == COPY) {
                    x = d.src; long f = Counters.variable(x) ? entry(x.sym) : 0;
                    if (f != 0) { k = m.u32(f + 4); if (k is 0x539 or 0x53a) k = LoptGenExpression.translate(k); if (k is ADD or SUB) sum(f, k == SUB); else if (k is not (CONVERT or 0x53b or 0x53c)) throw new Exception($"LoptInsertIVUpdates: assertion, a step made by {k:x}"); else k = 0; }
                    else if (Ssa.once(x)) { var y = x.sym.def; k = y.op; q1 = forced(op, y.src, t); q2 = forced(op, y.src.next, t); } else x = forced(op, x, t);
                } else if (d.op is ADD or SUB) { long f = entry(d.dst.sym); k = m.u32(f + 4); sum(f, false); } else throw new Exception($"LoptInsertIVUpdates: assertion, a counter set by {d.op:x}");
                Tu z; if (k == 0) { z = m.ins(COPY, t, S(t), none, make(op, x, t, o)); z.after(P); V.assign(z, true); if (V.stale) V.union(); }
                else {
                    q1 = make(op, q1, t, o); if (op == MUL) q2 = make(MUL, q2, t, o); else if (op == CONVERT) { if (q2.cls == 2) m.recast(q2, 0x1000 | q2.size); q2 = make(CONVERT, q2, t, o); }
                    var y = m.tmp(k, t, none, q1, q2); y.after(P); z = m.ins(COPY, t, S(t), none, m.copy(y.dst)); z.after(y);
                }
                push(s, 0x5c, z);
            }
        }
    }

    // ---------------------------------------------------------------- what nobody needs any more
    /// <summary>LoptAddDeleteList 10160be0; cells: +0 next, +4 the instruction</summary>
    bool doom(Tu x) { for (long c = T(0xddc8); c != 0; c = m.u32(c)) if (m.u32(c + 4) == x.p) return false; long n = m.alloc(8); m.w32(n, T(0xddc8)); m.w32(n + 4, x.p); m.w32(m.tls + 0xddc8, n); return true; }
    /// <summary>LoptHasMoreUses 101a8560</summary>
    bool wanted(Tu d, Tu x) => Counters.variable(d) && Counters.parts(d.sym).Any(y => Counters.overlap(y, d.sym) && (m.has(T(0xde20), y.id) || LoptCalcDefUse.cells(m, m.u32(y.p + 0x60)).Any(u => u != x)));
    /// <summary>LoptDeleteExpression 1015ec80: an instruction goes, and with it the one in front of it that was only calculated for it</summary>
    public void delete(Tu x) {
        if (x.op == COPY || !doom(x)) return; var p = x.prev; var d = p.kind == 0xc ? p.dst : none;
        foreach (var o in x.srcs()) { if (Counters.counter(o)) take(o.sym, 0x60, x); if (!d.no && o.cmp(d) == 0 && !wanted(d, x)) delete(p); }
    }
    /// <summary>LoptPurgeDeleteList 1015ed10</summary>
    public void purge() {
        while (T(0xddc8) is var c && c != 0) {
            m.w32(m.tls + 0xddc8, m.u32(c)); var x = m.tu(m.u32(c + 4)); foreach (var o in x.srcs()) if (Counters.counter(o)) take(o.sym, 0x60, x);
            foreach (var o in x.dsts()) { if (Ssa.once(o) && x.next.instr && x.next.dst is { no: false } n && Counters.variable(n) && n.sym == o.sym) o.sym.def = x.next; if (Counters.counter(o)) take(o.sym, 0x5c, x); } x.remove();
        }
    }
    void empty() { foreach (long f in new[] { 0xddc0L, 0xddc4, 0xddc8, 0xddcc }) m.w32(m.tls + f, 0); m.w32(m.tls + 0xddd0, END); m.w32(m.tls + 0xddd4, END); }
    /// <summary>LoptIsIrregularIV 1015e160: a counter that is stepped and also set to something else</summary>
    bool irregular(Sy v) { bool yes = false, no = false; foreach (var x in LoptCalcDefUse.cells(m, m.u32(v.p + 0x5c))) if (x.op is ADD or SUB || x.op == COPY && x.prev is var p && p.op is ADD or SUB && p.dst.cmp(x.src) == 0 && x.dst.cmp(p.src) == 0) yes = true; else if (x.op == COPY) no = true; return yes && no; }
    static bool hoistable(Tu x) => x.op == CONVERT && whole(x.type) && whole(x.src.type) && Counters.free(x.src) && Counters.variable(x.dst) && x.m.u32(x.dst.sym.p + 0x1c) != 0;                  // LoptIsHoistableConvertCandidate 10193a60
    /// <summary>LoptMarkHoistableConverts 101935a0: which conversions of an unsigned index to 8 bytes may be calculated in front of the loop (+0xd bit 4)? Those done on every way through the loop, and those that are only bigger by something that cannot be negative</summary>
    void widen(Lp l) {
        if (!m.members(T(0xdda4)).Any()) return; var body = GoptUpdateDataFlow.body(l).ToList(); var all = body.SelectMany(b => b.list()).Where(hoistable).ToList(); var W = new SortedDictionary<long, Sy>(); foreach (var x in all) W[x.dst.sym.id] = x.dst.sym; if (W.Count == 0) return;
        var S = new Dictionary<long, HashSet<long>> { [l.pad.p] = [] }; foreach (var b in body) if (S.TryAdd(b.p, [])) foreach (var a in b.from()) S.TryAdd(a.from.p, W.Keys.ToHashSet()); Tu value(Sy v) => m.tu(m.u32(entry(v) + 0xc)); Tu from = m.tu(T(0xddec)), to = m.tu(T(0xddf0));
        foreach (var w in W.Values) { for (var x = from.next; x != to;) { var n = x.next; x.cut(); x = n; } var o = value(w); LoptGenExpression.of(m, o, to, o.type, false); var made = new List<Tu>(); for (var x = from.next; x != to; x = x.next) made.Add(x); if (made.Count > 0 && made.All(x => x.op is COPY or MUL)) S[l.pad.p].Add(w.id); }
        foreach (var b in body) { HashSet<long>? s = null; foreach (var a in b.from()) if (s is null) s = [.. S[a.from.p]]; else s.IntersectWith(S[a.from.p]); s ??= []; foreach (var x in b.list().Where(hoistable)) s.Add(x.dst.sym.id); S[b.p] = s; }
        var always = S[l.tail.p]; var also = new HashSet<long>(); var calc = new LoptCalc(m, l);
        void empty(Tu behind) { for (var x = behind.next; x != to;) { var n = x.next; x.cut(); x = n; } }
        foreach (long u in always.Order()) {
            empty(from); var o = value(W[u]); var less = LoptGenExpression.of(m, o, to, o.type, false); var last = to.prev;
            foreach (var (k, v) in W) {
                if (k == u || always.Contains(k) || also.Contains(k)) continue; var i = value(v); if (!Leaves.compatible(m, less.type, i.type)) continue; calc.binary(LoptGenExpression.of(m, i, to, i.type, false), less, SUB);
                if (calc.list().All(x => x.op is COPY or ADD or MUL && x.srcs().All(q => q.kind == 7 ? q.val >= 0 : Counters.variable(q) && q.cls == 2))) also.Add(k); empty(last);                    // LoptScratchPartialClear 10193ae0
            }
        }
        calc.clear(); empty(from);
        foreach (var x in all) if (always.Contains(x.dst.sym.id) || also.Contains(x.dst.sym.id)) { m.hit("a conversion may leave the loop"); x.bd |= 4; }
    }
    /// <summary>LoptUpdateLoopAltered 1015c0a0</summary>
    void altered(Lp l) { if (l.sink.no) return; var by = m.symbols().Where(s => s.cls != 0x10).ToDictionary(s => s.id); foreach (long n in m.members(T(0xdd98)).ToList()) if (m.has(m.u32(l.sink.p + 0x2c), n)) foreach (long k in m.members(m.u32(by[n].p + 0x48)).ToList()) m.put(T(0xde14), k); }
    /// <summary>LoptStrengthReduce 1015e900: round after round until nothing is left that could be stepped instead of calculated, at most 32 times</summary>
    public void all(Lp l, bool changed) {
        HashSet<long> made = [], old = []; m.w32(m.tls + 0xde54, l.pad.end.p); var top = l.before.first.next; while (!top.no && !top.instr) top = top.next; long line = top.no ? 0 : top.line;
        if (changed) { LoptOptimizeBlocks.at(l, 0); LoptDeadStores.at(l, 0); altered(l); LoptFindInductionVariables.at(l); LoptCalcDefUse.at(l); LoptCheckEquivClassVars.at(l); }
        widen(l);
        for (int round = 0; round < 32; round++) {
            empty(); LoptFindCandidates.at(l, 1); if (T(0xddc0) == 0) break;
            while (T(0xddc0) is var c && c != 0) {
                m.w32(m.tls + 0xddc0, m.u32(c)); var x = m.tu(m.u32(c + 4)); var iv = x.src; if (x.op == CONVERT && !(iv.sym.size <= iv.size && m.has(T(0xdda4), iv.sym.id))) continue; at(x.line); if (irregular(iv.sym)) m.put(T(0xdd90), iv.sym.id);
                var s = make(x.op, iv, x.type, iv.next); if (old.Contains(s.sym.id)) continue; made.Add(s.sym.id); var z = m.ins(COPY, x.type, m.copy(x.dst), none, s); z.after(x); new Sweep(m).rehash(z, false, false, false, false); if (Counters.counter(s)) push(s.sym, 0x60, z);
                if (Counters.variable(x.dst) && m.has(T(0xde1c), x.dst.sym.id) && !m.has(T(0xdda8), x.dst.sym.id)) { m.put(T(0xdda8), x.dst.sym.id); m.put(T(0xddb0), m.sy(m.u32(z.p + 0x2c)).id); } delete(x);
            }
            old.UnionWith(made); made.Clear(); insert(line); purge(); new Avail(m).all(!l.pad.no ? l.pad : l.head, LoptOptimizeBlocks.last(l)); LoptOptimizeBlocks.at(l, 0); LoptDeadStores.at(l, 0); LoptCalcDefUse.at(l);
            var C = m.members(T(0xdd8c)).ToHashSet(); foreach (var v in m.symbols()) if (v.cls != 0x10 && C.Contains(v.id) && m.u32(v.p + 0x5c) == 0) { m.take(T(0xdd8c), v.id); m.w32(v.p + 0x60, 0); } LoptFindInductionVariables.at(l); LoptCalcDefUse.at(l);
        }
        foreach (var x in GoptUpdateDataFlow.body(l).SelectMany(b => b.list())) if (x.op == CONVERT) x.bd &= ~4L; empty();                                       // LoptClearHoistableConverts 10194e20
    }
}

/// <summary>LoptStrengthReduce 1015e900 alone</summary>
public static class LoptStrengthReduce {
    public static void run(Mem m) => new Reduce(m).all(new Lp(m, m.arg[0]), (m.arg[2] & 0xff) != 0);
    public static IEnumerable<string> check(Mem a, Mem b) { foreach (string s in LoptInsertIVUpdates.check(a, b)) yield return s; foreach (string s in Counters.sets(a, b, 0xdd90, 0xdda8, 0xddb0)) yield return s; foreach (string s in GdfCalcLoopAvail.check(a, b)) yield return s; }
}

/// <summary>LoptInsertIVUpdates 1015e410 alone</summary>
public static class LoptInsertIVUpdates {
    public static void run(Mem m) => new Reduce(m).insert(m.arg[1] & 0xffff);
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s; foreach (string s in Counters.sets(a, b, 0xdd8c, 0xdd94, 0xdda4, 0xde14)) yield return s; foreach (string s in LoptCalcDefUse.check(a, b)) yield return s;
        string chain(Mem m) { var L = new List<long>(); for (long p = m.T(0xddd0); p != 0xffffffff && L.Count < 500; p = m.u32(p + 0x34)) L.Add(m.sy(p).id); return string.Join(" ", L); } if (chain(a) != chain(b)) yield return $"chain: model {chain(a)}, real {chain(b)}";
        var B = b.symbols().Where(s => s.cls != 0x10).ToDictionary(s => s.id); foreach (var s in a.symbols()) if (s.cls != 0x10 && B.TryGetValue(s.id, out var r) && ((a.u16(s.p + 0x3a) ^ b.u16(r.p + 0x3a)) & 0xff) != 0) yield return $"marks of {s.id}: model {a.u16(s.p + 0x3a):x}, real {b.u16(r.p + 0x3a):x}";
        foreach (string s in free(a, b)) yield return s;
    }
    /// <summary>the next new symbol number, and which symbols are free for the next one asked for</summary>
    public static IEnumerable<string> free(Mem a, Mem b) {
        if (a.u32(a.T(0x11534)) != b.u32(b.T(0x11534))) yield return $"next symbol number: model {a.u32(a.T(0x11534))}, real {b.u32(b.T(0x11534))}"; HashSet<long> gone(Mem m) => m.symbols().Where(s => s.cls == 0x10).Select(s => s.id).ToHashSet(); var p = gone(a); var q = gone(b);
        if (!p.SetEquals(q)) yield return $"freed symbols: only model {string.Join(" ", p.Except(q).Order().Take(12))}; only real {string.Join(" ", q.Except(p).Order().Take(12))}";
    }
}
