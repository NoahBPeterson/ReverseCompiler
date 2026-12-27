using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoptFindCandidates 1010e7f0: the instructions one step of the loop optimizer looks at, on a stack at TLS+0xddc0 (cells: +0 next, +4 the instruction; the last one found is worked on first). mode 1: what becomes a stepped variable,
/// 2: tests against something that stays the same, 3: copies through a stepped address, 4: start values of counters that could be joined, 5: copies of a counter in front of the loop, 6: start values of made counters that could be part of an address</summary>
public static class LoptFindCandidates {
    const long COPY = 0x510, LOAD = 0x512, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e;
    public static void run(Mem m) => at(new Lp(m, m.arg[0]), m.arg[1]);
    static long mark(Tu x) => x.m.u8(x.p + 0x25); static void mark(Tu x, long k) => x.m.w8(x.p + 0x25, k); static bool whole(Tu x) => x.cls is >= 1 and <= 4;
    static IEnumerable<Tu> defs(Sy v) => LoptCalcDefUse.cells(v.m, v.m.u32(v.p + 0x5c)); static IEnumerable<Tu> uses(Sy v) => LoptCalcDefUse.cells(v.m, v.m.u32(v.p + 0x60)); static long entry(Sy v) => v.m.u32(v.p + 0x1c);
    /// <summary>is `x` the copy that ends the step `t = v + c; v = t`? The addition in front of it</summary>
    static Tu step(Tu x) { var p = x.prev; return x.op == COPY && p.op is ADD or SUB && p.dst.cmp(x.src) == 0 && x.dst.cmp(p.src) == 0 ? p : x.m.tu(0); }
    static List<Sy> counters(Mem m) { var C = m.members(m.T(0xdd8c)).ToHashSet(); return m.symbols().Where(s => s.cls != 0x10 && C.Contains(s.id)).OrderBy(s => s.id).ToList(); }
    public static void push(Mem m, Tu x) { long c = m.alloc(8); m.w32(c, m.T(0xddc0)); m.w32(c + 4, x.p); m.w32(m.tls + 0xddc0, c); }
    static void steps(Mem m) { foreach (var v in counters(m)) foreach (var x in defs(v)) if (mark(x) != 0xe && step(x) is { no: false } p) { mark(p, 4); mark(x, 4); } }
    public static void at(Lp l, long mode) {
        var m = l.m; if (!m.members(m.T(0xdd8c)).Any()) return;
        switch (mode) { case 1: reduce(l); break; case 2: tests(l); break; case 3: moves(l); break; case 4: join(l); break; case 5: inner(l); break; default: parts(l); break; }
    }
    static void reduce(Lp l) {
        var m = l.m; foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list()) if (mark(x) == 4) mark(x, 0); steps(m); bool has(long f, Sy v) => m.has(m.T(f), v.id);
        foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list()) {
            if (!x.instr || mark(x) is 1 or 2 or 0x12) continue; if ((x.bd & 0x40) != 0) break; if (!whole(x)) continue; var a = x.src; var o = a.no ? a : a.next; bool take = false;
            if (x.op == 0x514) {
                if (x.size != 8 || !Counters.safe(a) || a.sym.size > a.size || !has(0xdda4, a.sym)) continue;                                          // LoptCanWidenInductionVariable 1015d880
                if (x.type == 0x1008 && (a.cls == 2 && (x.bd & 4) == 0 || a.cls == 1 && (a.sym.type >> 12 & 0x1f) == 2)) { m.hit("candidates: not wide enough"); m.take(m.T(0xdda4), a.sym.id); continue; } take = true;
            } else if (x.op is ADD or SUB) {
                if (mark(x) == 4) continue; if (x.op == ADD && !Counters.safe(a) && Counters.safe(o) && Counters.stays(a)) { x.swap(); (a, o) = (x.src, x.src.next); } if (!Counters.safe(a) || !Counters.stays(o)) continue;
                if (x.op == SUB && x.cls == 2 && x.dst.kind is 1 or 2 && lengthened(x)) { var s = new LoptCalc(m, l).initial(a); if (s.kind != 7 || o.kind != 7 || unchecked((ulong)o.val > (ulong)s.val)) continue; }
                if (defs(a.sym).Any(y => mark(y) != 4) || !has(0xde18, a.sym) || !Leaves.compatible(m, a.sym.type, a.type)) continue; take = true;
            } else if (x.op == MUL) {
                if (!(Counters.safe(a) && Counters.stays(o))) { if (!Counters.stays(a) || !Counters.safe(o)) continue; x.swap(); (a, o) = (x.src, x.src.next); }
                if (badVariable(l, a) || a.cls == 2 && defs(a.sym).Any(y => y.size > a.size) || has(0xde1c, a.sym) || Counters.variable(x.dst) && has(0xde1c, x.dst.sym)) continue; take = true;
            }
            if (take) { x.bd |= 0x40; m.hit("candidates: " + x.op.ToString("x")); push(m, x); }
        }
    }
    /// <summary>LoptIsLengthened 101a9ce0</summary>
    static bool lengthened(Tu x) => x.m.has(x.m.T(0xdd8c), x.dst.sym.id) && uses(x.dst.sym).Any(y => y.op == 0x514 && y.size > x.size);
    /// <summary>LoptSymIsBadSRCandidateMul 1019cfc0: a counter that is never stepped, only set anew from a sum of something else</summary>
    static bool badVariable(Lp l, Tu iv) {
        var m = l.m; var v = iv.sym; var D = defs(v).ToList(); bool regular(Tu x) => x.op is ADD or SUB || x.op == COPY && x.prev is var p && p.op is ADD or SUB && p.dst.cmp(x.src) == 0 && (x.dst.cmp(p.src) == 0 || p.op == ADD && x.dst.cmp(p.src.next) == 0);
        if (D.Any(regular)) return false; return D.Where(x => x.op == COPY).Any(x => Counters.variable(x.src) && entry(x.src.sym) is var e && e != 0 && m.u32(e + 4) is ADD or SUB or 0x53a && !Counters.counter(m.tu(m.u32(e + 0xc))));
    }
    static void tests(Lp l) {
        var m = l.m; foreach (var b in GoptUpdateDataFlow.body(l)) { if (b.to().All(a => a.to.loop == l)) continue; foreach (var x in b.list()) if (x.op == 0x53d && whole(x) && (Counters.counter(x.src) && Counters.stays(x.src.next) || Counters.counter(x.src.next) && Counters.stays(x.src))) push(m, x); }
    }
    static void moves(Lp l) {
        var m = l.m; bool through(Tu o) => o.kind == 6 && Counters.counter(o.@base);
        foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list()) {
            if (x.op == COPY && through(x.dst) && !x.effect(true)) { var s = x.src; if (Counters.stays(s)) { push(m, x); continue; } var p = x.prev; if (p.op == LOAD && p.dst.cmp(s) == 0 && through(p.src) && !p.effect(true)) s = p.src; else if (!(x.cls is 6 or 7 && through(s))) continue; if (!x.dst.meets(s)) push(m, x); }
            else if (x.op == 0x553 && m.u16(x.p + 0x48) is var k && k is 0xad or 0xac && x.op == 0x553) {
                Tu arg(int n) => LoptBlockMoveInit.arg(x, n); if (!Counters.counter(arg(1)) || !(k == 0xad ? Counters.stays(arg(2)) : Counters.counter(arg(2))) || !Counters.stays(arg(3))) continue; if (k == 0xad || !LoptBlockMoveInit.set(x.srcs()).meets(LoptBlockMoveInit.set(x.dsts()))) push(m, x);
            }
        }
    }
    static void join(Lp l) {
        var m = l.m; var pad = l.pad; var front = pad.first.next; long into = m.u32(pad.p + 0x2c), behind = m.u32(pad.p + 0x30), known = m.u32(pad.p + 0x54);
        foreach (var v in counters(m)) {
            if (!m.has(into, v.id)) continue; Tu s = m.tu(0); long k = 0x10; for (long c = m.u32(v.p + 0x44); c != 0; c = m.u32(c)) { var A = m.sy(m.u32(c + 4)); if (!m.has(known, A.id)) continue; var o = m.tu(m.u32(entry(A) + 0xc)).next; if (!Ssa.once(o)) { s = m.copy(o); k = 9; } break; }
            Tu me(long type) { var o = m.make(2, m.reads(v), type); o.sym = v; return o; } if (s.no) { if (!m.has(behind, v.id)) continue; s = me(v.type); } m.hit(k == 9 ? "joining: a known start value" : "joining: an unknown start value"); var x = m.ins(COPY, s.type, me(s.type), front, s); mark(x, k);
        }
        steps(m); foreach (var x in pad.list()) if (x.op == COPY && mark(x) != 1 && Counters.counter(x.dst) && defs(x.dst.sym).Take(2).ToList() is { Count: 1 } D && D[0].op == COPY && mark(D[0]) == 4) push(m, x);
    }
    /// <summary>LoptGetSubsumeInfo 101ac100: the step of the counter `x` as the inner loop noted it (+0x30)</summary>
    public static Tu noted(Lp l, Tu x) => LoptCalcDefUse.cells(l.m, l.m.u32(l.p + 0x30)).FirstOrDefault(p => p.src.cmp(x) == 0) is { } p ? p : l.m.tu(0);
    static void inner(Lp l) {
        var m = l.m; var calc = new LoptCalc(m, l); var tail = m.tu(m.u32(l.p + 0x2c));
        foreach (var x in l.pad.list()) {
            if (x.op != COPY || !Counters.counter(x.src) || noted(l, x.dst).no || defs(x.src.sym).Take(2).ToList() is not { Count: 1 } D || mark(D[0]) != 4 || !calc.dominates(x, D[0])) continue;
            bool read = false; for (var y = x.next; !y.no && y != tail && !read; y = y.next) read = y.instr && y.srcs().Any(o => Counters.variable(o) && o.sym == x.src.sym); if (!read) push(m, x);
        }
    }
    static void parts(Lp l) {
        var m = l.m; foreach (var x in l.pad.list()) {
            if (x.op != COPY || !Counters.counter(x.dst) || (m.u8(x.dst.sym.p + 0x3a) & 1) == 0 || Counters.parts(x.dst.sym).Any(y => Counters.overlap(y, x.dst.sym) && m.has(m.T(0xde20), y.id)) || !uses(x.dst.sym).Any()) continue;
            long e = entry(x.dst.sym); if (e == 0) continue; long op = m.u32(e + 4); var k = m.tu(m.u32(e + 0xc)).next; if (op == 0x539 || op == 0x53a && k.kind == 7 || op == 0x53b && k.kind == 7 && k.val > 0 && (k.val & k.val - 1) == 0) push(m, x);
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        Dictionary<long, int> place(Mem m) { var d = new Dictionary<long, int>(); int i = 0; foreach (var x in m.list()) d[x.p] = i++; return d; } string row(Mem m) { var P = place(m); return string.Join(" ", LoptCalcDefUse.cells(m, m.T(0xddc0)).Select(x => P.TryGetValue(x.p, out int i) ? $"{i}:{x.op:x}" : "?")); }
        foreach (string s in Flow.compare(a, b)) yield return s; if (row(a) != row(b)) yield return $"candidates: model {row(a)}, real {row(b)}"; foreach (string s in Counters.sets(a, b, 0xdda4)) yield return s;
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr && (mark(x) != mark(y) || ((x.bd ^ y.bd) & 0x40) != 0)) yield return $"mark of {x.op:x}: model {mark(x)}/{x.bd & 0x40:x}, real {mark(y)}/{y.bd & 0x40:x}";
    }
}
