namespace model;

/// <summary>setjmp in the alias pass (05.4.9). Only in functions with the setjmp mark (+0xe4 bit 0x800): a call that can jump back reads what is still wanted behind the setjmp,
/// and the setjmp itself writes every local and parameter that was touched before it or is wanted behind it</summary>
public sealed partial class Interference {
    sealed class Return { public required Tu x; public HashSet<long> live = []; public long cell, number; }
    readonly List<Return> jumpsBack = []; readonly List<(long cell, long number)> mayJump = [];
    static bool setjmp(Tu x) => x.kind == 0x12 && x.m.u16(x.p + 0x48) is 0xdb or 0x11e or 0x14c;
    void exposes(Sy v) { if (m.u32(v.@base.p + 0x10) != 0) m.exposed(v); else v.b9 |= 2; }

    /// <summary>EnumerateLocalSyms 101ac4a0, SetjmpGenAndKill 101a5d60, GetSetjmpLiveness 101ab500, GetFuncSetjmpInterf 101a59b0, between ComputeAddressTaken and the numbers of the two common sets</summary>
    void returns() {
        // EnumerateLocalSyms: numbers for locals and parameters only
        var taken = new HashSet<long>(); var rest = new HashSet<long>(); var syms = new List<Sy?> { null };
        foreach (var v in live.ToList()) {
            if (v.cls is not (4 or 5)) { m.w32(v.p + 0x3c, 0); continue; }
            long n = syms.Count; bool known_ = (v.b9 & 2) != 0; if (known_) taken.Add(n); if (v.cls == 5) { if (!known_) v.ba |= 4; if (!known_) rest.Add(n); } known(v, n); syms.Add(v);
        }
        long limit = syms.Count; IEnumerable<Sy> parts(Sy v) { for (long q = v.@base.p; q != 0; q = m.u32(q + 0x10)) yield return m.sy(q); }
        List<long> inner(Sy v) => parts(v).Where(q => v.off <= q.off && q.off + q.size <= v.off + v.size).Select(nr).ToList();

        // SetjmpGenAndKill: what a block touches, wants from above and writes; every call has a number of its own behind the variables
        var B = m.blocks().ToList(); var seen = new Dictionary<long, HashSet<long>>(); var need = new Dictionary<long, HashSet<long>>(); var kill = new Dictionary<long, HashSet<long>>(); var after = new Dictionary<long, long>(); long call = limit;
        foreach (var b in B) {
            HashSet<long> S = [], N = [], K = []; seen[b.p] = S; need[b.p] = N; kill[b.p] = K; bool has = false; void all() { S.UnionWith(taken); N.UnionWith(taken.Where(k => !K.Contains(k))); }
            foreach (var x in b.list().Where(x => x.instr)) {
                foreach (var o in x.srcs()) if (o.kind == 2 && nr(o.sym) is var k && k != 0) { S.Add(k); if (!K.Contains(k)) N.Add(k); } else if (o.kind == 6) all();
                foreach (var o in x.dsts()) if (o.kind == 2 && nr(o.sym) is var k && k != 0) { foreach (var q in parts(o.sym)) rest.Remove(nr(q)); foreach (long q in inner(o.sym)) { K.Add(q); S.Remove(q); } S.Add(k); }
                if (x.kind == 0xe) { N.Add(call++); all(); } else if (x.kind == 0x12) { has |= setjmp(x); all(); }
            }
            if (has) after[b.p] = call;
        }

        // GrgPropagateSetsForwards 1016afe0 and GrgPropagateSetsBackwards 1016a8c0
        var into = B.ToDictionary(b => b.p, _ => new HashSet<long>()); var outof = B.ToDictionary(b => b.p, _ => new HashSet<long>()); var above = B.ToDictionary(b => b.p, b => need[b.p].ToHashSet()); var F = seen;
        for (bool again = true; again;) { again = false; foreach (var b in B) { foreach (var w in b.from()) into[b.p].UnionWith(F[w.from.p]); foreach (long k in into[b.p]) if (!kill[b.p].Contains(k)) again |= F[b.p].Add(k); } }
        for (bool again = true; again;) { again = false; foreach (var b in Enumerable.Reverse(B)) { foreach (var w in b.to()) outof[b.p].UnionWith(above[w.to.p]); foreach (long k in outof[b.p]) if (!kill[b.p].Contains(k)) again |= above[b.p].Add(k); } }

        // GetSetjmpLiveness: what is wanted behind each setjmp, and which calls can be reached from it
        foreach (var b in B.Where(b => after.ContainsKey(b.p))) {
            var L = outof[b.p]; long next_ = after[b.p];
            foreach (var x in b.list().Where(x => x.instr).Reverse()) {
                foreach (var o in x.dsts()) if (o.kind == 2 && nr(o.sym) != 0) foreach (long q in inner(o.sym)) L.Remove(q);
                foreach (var o in x.srcs()) if (o.kind == 2) { if (nr(o.sym) is var k && k != 0) L.Add(k); } else if (o.kind == 6) L.UnionWith(taken);
                if (x.kind == 0xe) { L.Add(--next_); L.UnionWith(taken); }
                else if (x.kind == 0x12) {
                    if (setjmp(x)) {
                        m.hit("setjmp: what is wanted behind it"); var r = new Return { x = x, live = L.ToHashSet(), cell = m.alloc(4) };
                        foreach (long i in L.Where(i => i < limit)) { var v = syms[(int)i]!; foreach (var q in parts(v)) if (q == v || v.off < q.off + q.size && q.off < v.off + v.size) r.live.Add(nr(q)); }
                        jumpsBack.Insert(0, r);
                    }
                    L.UnionWith(taken);
                }
            }
        }

        // GetFuncSetjmpInterf: the operands
        call = limit;
        foreach (var b in B) {
            var W = into[b.p];
            foreach (var x in b.list().Where(x => x.instr).ToList()) {
                foreach (var o in x.srcs()) if (o.kind == 2) { if (nr(o.sym) is var k && k != 0) W.Add(k); } else if (o.kind == 6) W.UnionWith(taken);
                foreach (var o in x.dsts()) if (o.kind == 2 && nr(o.sym) is var k && k != 0) { foreach (long q in inner(o.sym)) W.Remove(q); W.Add(k); }
                if (x.kind == 0xe) {
                    W.UnionWith(taken); var U = new SortedSet<long>(jumpsBack.Where(j => j.live.Contains(call)).SelectMany(j => j.live).Where(k => W.Contains(k) && !rest.Contains(k))); call++; if (U.Count == 0) continue;
                    m.hit("setjmp: a call that may jump back"); long n = next(0xec48), cell = m.alloc(4); touches(x, false, n); foreach (long i in U) { var v = syms[(int)i]!.@base; exposes(v); member(cell, v); } mayJump.Insert(0, (cell, n));
                }
                else if (x.kind == 0x12) {
                    W.UnionWith(taken); if (!setjmp(x)) continue; var r = jumpsBack.First(j => j.x == x); var U = new SortedSet<long>(r.live.Concat(W)); if (U.Count == 0) continue;
                    m.hit("setjmp: writes what is touched or wanted"); r.number = next(0xec48); touches(x, true, r.number);
                    foreach (long i in U.TakeWhile(i => i < limit)) { var v = syms[(int)i]!.@base; member(r.cell, v); if (!rest.Contains(nr(v))) exposes(v); else m.hit("setjmp: a parameter that is never written"); }
                }
            }
        }
    }

    /// <summary>AddSetjmpPointsAtSets 101aeb40, behind ComputePointsAtSets</summary>
    void returned() {
        long A = T(0xec30), B = T(0xec34);
        foreach (var r in jumpsBack) {
            long s = dense(); bits(r.number, s); foreach (var v in cells(m.u32(r.cell))) { add(s, nr(v), 0); if ((v.b9 & 2) == 0) { m.hit("setjmp: the address of a parameter"); exposes(v); } }
            if (m.u32(A + 0x3c) != 0) or(s, m.u32(A + 0x3c)); else add(s, 0, 0); or(s, m.u32(B + 0x3c)); member(r.cell, m.sy(A)); if (inside(B) != 0) member(r.cell, m.sy(B)); list(r.number, m.u32(r.cell));
        }
        foreach (var (cell, n) in mayJump) { list(n, m.u32(cell)); long s = dense(); bits(n, s); foreach (var v in cells(m.u32(cell))) add(s, nr(v), 0); }
    }
}
