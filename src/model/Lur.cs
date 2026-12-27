using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>what the vectorizer and the unroller ask about a loop (the Lur routines, 10087000-1008ab40, 101d2100): is it counted, by which variable, from where, how far, in which steps? Both work while every value knows where it was set
/// (class Ssa). `vector`: the vectorizer asks (TLS+0xf5ac..f5af = 1), which allows some things more</summary>
public sealed class Lur(Mem m, Lp l, bool vector) {
    const long COPY = 0x510, CONVERT = 0x514, PHI = 0x529, ADD = 0x52c, SUB = 0x52d, COMPARE = 0x53d;
    /// <summary>the plan (loop +0x40): the counter as its join sets it, start, the value that comes from outside, limit, step, the two instructions `t = i + step` and `i = t`, and the number of rounds when it is known (else 0)</summary>
    public Tu? iv, start, outer, limit, step, stepAt, copyAt, phi, test; public long count;
    readonly Tu none = m.tu(0);

    /// <summary>a whole variable whose address nobody has, or a temporary</summary>
    public static bool own(Tu o) => o.kind == 1 || o.kind == 2 && o.sym.@base.part.no && o.sym.cls is >= 3 and <= 6 && !((o.sym.b9 & 2) != 0 && (o.sym.ba & 0x80) != 0);
    static bool known(Tu o) => own(o) && !Ssa.link(o).no;
    /// <summary>the instruction that gives an operand its value</summary>
    public static Tu setter(Tu o) { var d = Ssa.link(o); return d.no ? d : Ssa.link(d); }
    /// <summary>LurStillInLoop 10089aa0: does it belong to this loop itself, not to one inside?</summary>
    public bool here(Tu x) => x.kind != 0x17 && m.blockOf(x).loop == l;
    public IEnumerable<Bl> blocks() { for (var b = l.head; b != l.tail.next; b = b.next) yield return b; }
    static bool signed32(long v) => v == unchecked((int)v);

    /// <summary>LurCanonicalBottomTestedWithAnalysis 100883a0: a condition at the end that compares by size, and all ways out lead to one place</summary>
    public bool canonical(Tu b, bool guarded) {
        if (!SsaSearchCmovs.asks(b)) return false; long cc = b.cc & 0x1f; if (!(cc is >= 3 and <= 6 || vector && cc == 2)) return false; if (guarded && (l.fl & 2) == 0) return false;
        var L = exits(); if (L.Count != 1) { var goals = L.SelectMany(x => x.to()).Select(w => w.to).Where(t => t.loop != l).Distinct().ToList(); if (goals.Count > 1) return false; } return true;
    }
    public List<Bl> exits() { var L = new List<Bl>(); for (long c = m.u32(l.p + 0x24); c != 0; c = m.u32(c + 4)) L.Add(new(m, m.u32(c))); return L; }
    /// <summary>LurDeriveTestFromSsa 10087300: the comparison behind a condition</summary>
    public Tu compare(Tu b) { var c = b.src.next; if (c.no || !known(c)) return none; var d = setter(c); return !d.no && d.op == COMPARE ? d : none; }

    /// <summary>LurGatherCycle 10089ad0: what a value goes through inside the loop, the newest first; an instruction met again ends the walk there and stands in the list again</summary>
    List<Tu> cycle(Tu d) {
        var L = new List<Tu>(); var seen = new HashSet<long>(); void push(Tu x) { L.Insert(0, x); if (vector ? !seen.Add(x.p) : m.u8(x.p + 0x24) != 0) return; if (!vector) m.w8(x.p + 0x24, 1); foreach (var s in x.srcs()) if (known(s) && setter(s) is { no: false } q && here(q)) push(q); } push(d); return L;
    }
    /// <summary>LurTmpRestrictToSi32 100cd530: a variable against something of 4 or 8 bytes</summary>
    bool wide(Tu c) { bool v(Tu o) => (own(o) || o.kind == 2) && !Ssa.link(o).no; bool t(Tu o) => o.type is 0x1004 or 0x1008 or 0x2004 or 0x2008; Tu a = c.src, b = a.next; return v(a) && t(b) || v(b) && t(a); }
    /// <summary>LurAdmissibleConstIvInc 10089d70: a variable and a positive constant</summary>
    static bool admissible(Tu x) { bool v(Tu o) => (own(o) || o.kind == 2) && !Ssa.link(o).no; Tu a = x.src, b = a.next; return v(b) && a.kind == 7 && a.val >= 1 || v(a) && b.kind == 7 && b.val >= 1; }
    /// <summary>LurDemandDrivenConstProp 1008a3a0: through copies and conversions to a wider type back to a constant</summary>
    Tu constant(Tu t) {
        long T = t.type; for (; ; ) {
            if (t.kind == 7) return t.type == T ? t : m.num(T, t.val); if (!own(t)) return none; var d = Ssa.link(t); if (d.no || (m.u32(d.p + 0x14) & 3) != 2) return none; var x = Ssa.link(d);
            if (x.op == COPY) t = x.src; else if (x.op == CONVERT) { t = x.src; if (t.cls is not (>= 1 and <= 4) || t.size >= d.size) return none; } else return none;
        }
    }
    /// <summary>LurDeriveInitial 101d2100: the value the counter has in front of the loop</summary>
    (Tu start, Tu outer, bool known) initial(Tu phi) {
        if (m.blockOf(phi) != l.head) return (none, none, false); Tu e = none; foreach (var o in phi.srcs()) { var d = Ssa.link(o); if (d.no || Ssa.link(d).no) return (none, none, false); if (!here(Ssa.link(d))) { if (!e.no) return (none, none, false); e = d; } } if (e.no) return (none, none, false);
        var x = Ssa.link(e);
        if (x.op == CONVERT && x.size == 8 && x.src.size == 4) { var s = x.src; if (known(s) && (m.u32(Ssa.link(s).p + 0x14) & 3) != 1 && setter(s) is { op: COPY } c && c.src.kind == 7) return (m.num(x.type, c.src.val), none, true); return (e, none, false); }
        if (x.op != COPY) return (e, e, false); var v = x.src; if (v.kind == 7) return (v, e, true); if (v.kind is 2 or 3 && !Ssa.once(v)) { var k = constant(v); return k.no ? (x.dst, e, false) : (k, e, true); }
        if (Ssa.once(v)) { if (!vector) GoptRebuildHashTable.plain(m, v.sym.def); return (v, e, false); } return (none, e, false);
    }
    /// <summary>LurTupIsRegionConstWithAnalysis 1008a220: does it keep its value in the loop?</summary>
    public bool stays(Tu t) {
        if (t.kind is 7 or 8) return true; if (known(t) && setter(t) is { no: false } d && !here(d)) return true; if (t.kind is not (1 or 2) || !t.sym.def.no || !vector && (t.sym.b9 & 2) != 0) return false;
        return !blocks().Any(b => b.list().Any(x => x.instr && x.dsts().Any(o => o.meets(t))));
    }
    /// <summary>LurLinearTestWithAnalysis 10088d90: 0 = the loop is counted and the plan stands; else the compiler's number of the reason</summary>
    public int linear(Tu c) {
        test = c; Tu a = c.src, b = a.next; if (a.kind == 7 && !signed32(a.val)) return 0xd; if (b.kind == 7 && !signed32(b.val)) return 0xe; Tu v = none, other = none; if (known(b)) (v, other) = (b, a); if (known(a)) (v, other) = (a, b); if (v.no) return 0x1c;
        var d = setter(v); if (!here(d)) return 2; if (!wide(c)) return 0xf; var L = cycle(d); Tu convert = none, last = none, first = none, from = none; copyAt = stepAt = phi = none; int phis = 0; bool sure = false; long value = 0;
        for (int i = 0; i < L.Count; i++) {
            var x = L[i]; if (vector && x.op == CONVERT && i == L.Count - 1) { convert = x; continue; } last = x; if (x.kind == 0x1f) return 0x1f; if (x.op is not (PHI or ADD or SUB or COPY)) return 0x1f;
            if (x.op == COPY) { if (!copyAt.no && copyAt != x) return 0x20; copyAt = x; } else if (x.op == PHI) { (first, from, sure) = initial(x); if (sure) value = first.val; phi = x; if (++phis > 2) return 0x21; }
            else { if (!stepAt.no) return 0x22; if (!admissible(x)) return 0x23; stepAt = x; }
        }
        if (phis == 0) return 3; if (first.no) return 4; if (stepAt.no) return 0x13; if (!last.no && last != L[0]) return 0x14; if (!behind(phi, stepAt, c, convert)) return 5;
        if (!convert.no) { var s = convert.src; if (!(s.kind == 2 && phi.dst.kind == 2 && s.sym.@base == phi.dst.sym.@base && (copyAt.dst.type & 0x1ffff) == (s.type & 0x1ffff)) || !(Ssa.once(convert.dst) && convert.user() == c)) return 0x24; }
        var k = stepAt.src.kind == 7 ? stepAt.src : stepAt.src.next; if (stepAt.op == SUB && stepAt.src.next.kind != 7) return 0x15; long by = stepAt.op == ADD ? k.val : unchecked(-k.val); if (by == 0 || !signed32(by)) return 0x15;
        if (stepAt.op == SUB) k = vector ? negated(k) : m.num(k.type, by); var e = other.kind == 7 ? other : constant(other); bool fixedLimit = !e.no; if (e.no) e = other; if (!fixedLimit && !stays(e)) return 0x1e;
        long cc = c.next.cc & 0x1f; bool ne = vector && cc == 2, lt = by > 0 && (cc == 3 || ne), le = by > 0 && cc == 5, gt = by < 0 && (cc == 4 || ne), ge = by < 0 && cc == 6; if (!(lt || le || gt || ge)) return 7;
        count = 0; if (sure && fixedLimit) { long n = e.val - value; if (by > 0 && n > 0) count = le ? (n + by) / by : (n + by - 1) / by; else if (by < 0 && n < 0) count = ge ? (n + by) / by : (n + by + 1) / by; }
        iv = m.copy(phi.dst); start = m.copy(first); outer = from; limit = m.copy(e); step = m.copy(k); return 0;
    }
    Tu negated(Tu k) { long v = unchecked(-k.val); k = m.copy(k); k.val = v; return k; }
    /// <summary>LurClassifySecondaryLinearCycle 10088b90: another variable of the loop that goes up or down by a constant in every round</summary>
    public (Tu step, Tu at)? second(Tu phi) {
        var L = cycle(phi); int phis = 0; Tu first = none, at = none; foreach (var x in L) {
            if (x.kind == 0x1f || x.op is not (PHI or ADD or SUB or COPY)) return null; if (x.op == COPY && x.dst.cmp(phi.dst) != 0) return null; if (x.op == PHI) { first = initial(x).start; if (++phis > 2) return null; }
            if (x.op is ADD or SUB) { if (!wide(x) || !at.no || !admissible(x)) return null; at = x; }
        }
        if (phis == 0 || first.no || at.no || L[^1] != L[0]) return null; var k = at.src.kind == 7 ? at.src : at.src.next; if (k.kind != 7 || at.op == SUB && at.src.next.kind != 7) return null; if (k.val == 0 || !signed32(at.op == SUB ? unchecked(-k.val) : k.val) || !Leaves.compatible(m, phi.dst.type, at.type)) return null; if (at.op == SUB) k = m.num(k.type, unchecked(-k.val)); return (k, at);
    }
    /// <summary>LurPostIncremented 10089e70: the step stands in the last block and nothing between it and the comparison reads the counter</summary>
    bool behind(Tu phi, Tu step, Tu c, Tu convert) {
        if (m.blockOf(step) != l.tail) return false; for (var x = step.next; x != c && x != convert && x.kind != 0x19; x = x.next) if (x.instr && x.srcs().Any(s => s.kind == 2 && s.sym.@base == phi.dst.sym.@base)) return false; return true;
    }
    /// <summary>LurAdmissibleTuple 100881c0: may it stand in a loop that is changed as a whole?</summary>
    public static bool admits(Tu x) =>
        x.op == 0x553 && x.m.u16(x.p + 0x48) == 0x20b || !(x.kind is 0xe or 0x13 or 0xf or 0x17 || x.op is 0x555 or 0x51b || x.kind == 0x12 && x.m.u16(x.p + 0x48) is not (0xf or 0x10 or 0x11 or 0x5d or >= 0x9f and <= 0xa2 or 0xe6 or 0x20b or 0x32d or 0x32e or >= 0x5f5 and <= 0x5f8) || x.kind != 0x11 && x.instr && x.effect(true));

    // ---------------------------------------------------------------- sums
    /// <summary>LurReductionsPresent 10088a90: the loop's sums, the last one first; TLS+0xf058 counts them for the whole function, and more than 31 are too many</summary>
    public List<(Tu from, Tu copy, Tu add)> sums = [];
    public bool reductions() {
        sums = []; foreach (var x in l.head.list()) if (x.op == PHI && sum(x) is { } s) { sums.Insert(0, s); m.w32(m.tls + 0xf058, m.T(0xf058) + 1); if (m.T(0xf058) > 31) return false; } return sums.Count > 0;
    }
    /// <summary>LurDeriveReduction 10089790: `s = s + x` with an x calculated in the loop, and nobody else in the loop reads s. Never for real numbers</summary>
    (Tu, Tu, Tu)? sum(Tu phi) {
        if (phi.dst.cls == 5 || phi.srcs().Count() > 2) return null; Tu last = none, from = none; foreach (var o in phi.srcs()) { var d = Ssa.link(o); if (!d.no && !Ssa.link(d).no && here(Ssa.link(d))) last = Ssa.link(d); else from = d.no ? d : Ssa.link(d); }
        if (from.no || last.no || last.op is not (COPY or 0x517)) return null; var v = last.src; if (!known(v)) return null; var add = setter(v); if (add.no || add.op is not (ADD or SUB)) return null;
        if (!Ssa.once(add.dst) && m.list().Where(x => x.instr).SelectMany(x => x.srcs()).Count(o => o.kind is 1 or 2 && Ssa.link(o) == add.dst) != 1) return null;
        bool self = false, made = false; int i = 0; foreach (var o in add.srcs()) {
            if (Ssa.link(o) == phi.dst) { if (add.op == SUB && i > 0) return null; self = true; } else { if (Ssa.once(o) || known(o) && setter(o) is { no: false } q && here(q)) made = true; if (!(o.kind == 2 || o.kind == 1 && o.sym.cls == 3)) return null; } i++;
        }
        if (!self || !made) return null; var s = last.dst.sym; foreach (var b in blocks()) foreach (var x in b.list()) if (x.instr && x.op != PHI && x != add && x.srcs().Any(o => o.kind == 2 && o.sym.@base == s.@base && o.sym.off == s.off)) return null; return (from, last, add);
    }

    // ---------------------------------------------------------------- limits calculated in the loop
    /// <summary>LurInvariantTree 100871f0: a calculation the loop does not change</summary>
    public bool invariant(Tu d, bool plain = false) {
        if (!d.dst.next.no || d.effect(true)) return false;
        foreach (var o in d.srcs()) { if (o.kind is 2 or 5 or 6 && (o.fl & 0x2100) != 0 || plain && o.kind == 6) return false; if (Ssa.once(o)) { if (!invariant(o.sym.def, plain)) return false; } else if (o.kind is not (7 or 8) && !unchanged(o)) return false; } return true;
    }
    /// <summary>LurInvariantLeaf 100dcea0</summary>
    public bool unchanged(Tu o) => !blocks().Any(b => b.list().Any(x => x.instr && x.op != PHI && x.dsts().Any(d => d.meets(o))));
}
