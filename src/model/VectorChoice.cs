using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Is a loop worth taking apart for vectors? (VECT_LoopIsGoodCandidate, VECT_VectorizeMemoryAccess, DataDependence::DD_RuntimeChecks)</summary>
public sealed partial class Vectorize {
    bool no(string why) { m.hit("no vector: " + why); return false; }
    /// <summary>VECT_LoopIsGoodCandidate 10163320; `kept`: loads that do not change in the loop</summary>
    bool candidate(Do d, long T, HashSet<long> kept) {
        long size = T & 0xfff, cls = T >> 12 & 0x1f, switches = m.u32(m.T(0x850) + 0x398); if (d.novector) return no("the source says so (56)"); if (!d.guard) return no("no guard (4d)"); if ((switches & 0x8000) == 0) return no("switched off (58)");
        if (cls is >= 0xc and <= 0xe && size <= 16) return no("already vectors (50)"); if (cls is 6 or 7) return no("structures (52)"); if (d.step.kind != 7 || d.step.val != 1) return no("step (4c)"); if ((switches & 0x40) != 0 && size > 4) return no("Atom (5b)");
        if (d.start.kind == 7 && d.limit.kind == 7) {
            long a = Expr.fix(d.i.type, d.start.val), b = Expr.fix(d.i.type, d.limit.val); int n = unchecked((int)b - (int)a) + (d.cc is 5 or 6 ? 1 : 0); if (b < a || n <= 0) return no("no rounds (4e)");
            if (n < 12) { long lanes = size == 0 ? 0 : 16 / size; if (lanes <= 0 || n % lanes != 0) return no("few rounds (4e)"); d.exact = true; }
        }
        int mem = 0, mul = 0; bool fill = false;
        foreach (var x in body(d)) {
            if (!x.instr) continue; if (x.kind == 0xe) return no("a call (42)"); if (x.kind == 0x12 && !vectorIntrinsic(m.u16(x.p + 0x48))) return no("an intrinsic (3b)");
            if (!memory(x)) { if (m.u32(x.p + 0x14) == 0 && (x.cls == 5 && x.op is MUL or DIV || plain(x) && x.op == MUL)) mul++; continue; }
            mem++; if (x.op == LOAD && x.dst.kind is 1 or 2 && !x.dst.sym.def.no && kept.Contains(x.dst.sym.p)) continue;
            if (!dims.TryGetValue(x.p, out var S)) return no("an address that is not understood (45)"); if (d.bad) return no("the dependences are not known (44)"); if (!access(x, S, d, out _)) return no("an access that does not go from one to the next (48)");
            if (x.op == COPY && x.src.kind == 7 && !S[0].member && !killed(d, S[0].array!)) fill = true;
        }
        if (mem == 0 && mul == 0) return no("nothing to do (49)"); if (fill && mem == 1 && mul == 0) return no("a memset (4b)"); return true;
    }
    /// <summary>VECT_KilledInLoop</summary>
    bool killed(Do d, Tu o) => body(d).Any(x => x.instr && x.dsts().Any(k => k.meets(o)));
    static bool isCounter(Tu? o, Do d) => o is not null && o.sym.id == d.i.sym.id;
    /// <summary>VECT_VectorizeMemoryAccess 10175100: does the last subscript, and only that, count with the loop, one element after the other? `up`: upwards</summary>
    static bool access(Tu x, List<Dim> S, Do d, out bool up) {
        up = false; if (S.Take(S.Count - 1).Any(s => s.co.Any(c => isCounter(c.iv, d)))) return false; if (S[0].pointer) { up = true; return true; }
        if (!S[0].member) {
            var t = S[^1].result!.sym.def; long by = 0; Tu a = t.src, b = a.next; if (t.op is COPY or CONVERT) { if (x.size == 1) by = 1; }
            else if (t.op == MUL) { if (marked(a, 0x1f)) by = a.val; else if (marked(b, 0x1f)) by = b.val; else if (a.kind == 7 && b.kind != 7) by = a.val; else if (a.kind != 7 && b.kind == 7) by = b.val; } if ((uint)by != x.size) return false;
        }
        bool found = false; foreach (var c in S[^1].co) if (isCounter(c.iv, d)) { found = true; if (c.factor is not null || c.times is not null) return false; if (c.ivSign == 0) up = true; } return found;
    }
    /// <summary>what a pointer adds to counter * size: a variable, and the smallest and largest constant</summary>
    sealed class Reach { public Tu? sym; public int sign, up, down; }
    /// <summary>DataDependence::DD_RuntimeChecks 10167aa0: which arrays must be shown to lie apart before the loop starts; false: that cannot be done</summary>
    bool plan(Do d) {
        var o = d; while (o.outer is not null) o = o.outer; bool here(Row w) => w.reads.Contains(d) || w.writes.Contains(d); var R = o.rows.Where(here).ToList(); if (R.Count == 0) return true;
        if (!R.Any(w => w.written) || !R.Any(w => w.@base.kind == 2) || R.Select(w => w.@base.sym.id).Distinct().Count() <= 1) return true;
        foreach (var w in R) {
            foreach (var r in w.refs) {
                if (r.d != d) continue; if (r.dims > 1) return no("a check with several dimensions (5d)"); var S = dims[r.at.p]; if (S[0].member) return no("a check of members (5e)"); if (!reach(S[1], d, out int off, out var sym, out int sign)) return false;
                if (!d.reach.TryGetValue(w, out var h)) { if (sym is not null && !steady(sym, d)) return no("a check with a variable that changes (5f)"); d.reach[w] = new Reach { sym = sym, sign = sign, up = off, down = unchecked(-off) }; }
                else { if ((h.sym is null) != (sym is null)) return no("a check with and without a variable (64)"); if (sym is not null && (h.sym!.sym.id != sym.sym.id || h.sign != sign)) return no("a check with two variables (63)"); h.up = Math.Max(h.up, off); h.down = Math.Max(h.down, unchecked(-off)); }
            }
            if (w.written) foreach (var v in R) { if (v == w || o.rows.IndexOf(v) < o.rows.IndexOf(w) && v.written || w.@base.kind != 2 && v.@base.kind != 2) continue; d.pairs.Add((w, v)); if (d.pairs.Count > 0x55) return no("too many checks (65)"); }
        }
        return true;
    }
    /// <summary>DD_RuntimeChecksParseSubscript 10167e80: counter + at most one variable + constants</summary>
    bool reach(Dim s, Do d, out int off, out Tu? sym, out int sign) {
        off = sign = 0; sym = null; static bool clean(Co c) => c.factor is null && c.times is null; var a = s.co[0]; var b = s.co.Count > 1 ? s.co[1] : null; if (!clean(a)) return no("a check with a factor (66)"); if (b is not null && (!clean(b) || s.co.Count > 2)) return no("a check with a factor (67)");
        off = unchecked((int)(a.add?.val ?? 0) + (int)(b?.add?.val ?? 0)); sym = a.sym; sign = a.symSign; if (b is not null) { if (sym is not null && b.sym is not null) return no("a check with two variables (60)"); sym = b.sym; sign = b.symSign; } bool found = false;
        foreach (var c in s.co) { if (c.iv is null) continue; if (isCounter(c.iv, d)) { if (c.ivSign != 0) return no("a check that counts down (68)"); if (found) return no("a check with the counter twice (6a)"); found = true; } else { if (sym is not null) return no("a check with two variables (61)"); sym = c.iv; sign = c.ivSign; } } return true;
    }
    /// <summary>VECT_ScalarIsInvariantUserVar 10174dc0</summary>
    bool steady(Tu o, Do d) { if (counter(o) && loopOf(o) == d || o.kind != 2 || o.sym.cls == 3) return false; var l = Ssa.link(o); if (l.no) return false; var s = Ssa.link(l); return s.kind == 0x17 || owner.GetValueOrDefault(s.p) != d; }
}
