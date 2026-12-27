using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>The addresses of a loop as subscripts, and which of them can meet (DataDependence::DD_*): base[a * i + b][..] for every load and store, a table of them on the outermost DO, and one edge for every two that may touch the same place</summary>
public sealed partial class Vectorize {
    /// <summary>one summand of a subscript or of a loop's bound: factor * times * counter + variable + constant</summary>
    sealed class Co { public Tu? iv, sym, add, factor, times; public int symSign, ivSign; public bool empty => iv is null && sym is null && add is null && factor is null && times is null && symSign == 0 && ivSign == 0; }
    /// <summary>one dimension; the first record of a reference is no dimension but names the array</summary>
    sealed class Dim { public List<Co> co = []; public Tu? array, result; public bool member, pointer; public long offset, extent, number; }
    sealed class Ref { public required Tu @base, at; public required Do d; public int depth, dims; public List<Edge> into = [], from = []; }
    /// <summary>all references of a loop nest to one array (and member)</summary>
    sealed class Row { public required Tu @base; public bool member, written; public long offset; public List<Ref> refs = []; public HashSet<Do> reads = [], writes = []; }
    /// <summary>kind: 1 written then read, 2 written twice, 3 read then written, 5 in the same round; level: the loop that carries it</summary>
    sealed class Edge { public required Ref a, b; public int level, kind; public uint vector; }
    readonly Dictionary<long, List<Dim>> dims = []; readonly HashSet<long> alone = []; int references, edges;
    const long NEG = 0x516;

    bool counter(Tu o) => o.kind is 1 or 2 && !Ssa.once(o) && !Ssa.link(o).no && counters.Contains(Ssa.link(o).p);
    Do loopOf(Tu o) => all.First(d => d.i.p == Ssa.link(o).p);
    static bool marked(Tu o, long mark) => o.kind == 7 && (o.cc & 0x1f) == mark;
    static bool plain(Tu o) => o.cls is >= 1 and <= 4;
    static bool sameSym(Tu a, Tu b) => a.sym.@base.p == b.sym.@base.p;
    static void spoil(Do? d) { for (; d is not null; d = d.outer) d.bad = true; }
    void forget(Tu r) { dims.Remove(r.p); m.w32(r.p + 0x14, 0); }

    // ---------------------------------------------------------------- bounds
    /// <summary>DD_TrapezoidalAnalysisHelper 10164820: a start or limit as sum of counters of outer loops, a variable and a constant; null: not understood. Every variable met on the way takes a number, because the compiler makes a sum on trial</summary>
    List<Co>? form(Tu v) {
        long fe = v.kind == 2 ? m.u32(v.sym.p + 4) : 0; bool user = fe != 0 && m.u32(fe + 4) == 0, temporary = v.kind == 2 && v.sym.cls == 3 && v.sym.def.no;
        if (!user && !temporary) return counter(v) ? [new Co { iv = v }] : v.kind == 7 ? [new Co { add = v }] : v.kind == 2 ? [new Co { sym = v, symSign = 1 }] : null;
        var d = Ssa.link(v); if (d.no || Ssa.link(d).no) return null; var L = new List<Co>(); var rest = new Co { symSign = 1 }; Tu? first = null; long op = 0; int count = 0;
        if (!sum(Ssa.link(d), false)) return user ? [new Co { sym = v, symSign = 1 }] : null;
        if (rest.sym is not null) { if (count == 1) { rest.sym = first; if (op == SUB) rest.symSign = -1; } }
        L = sort(L); if (L.Count == 0) return [rest]; for (int k = 0; k + 1 < L.Count; k++) if (L[k].iv!.sym.@base.p == L[k + 1].iv!.sym.@base.p) return null; L[0].add = rest.add; L[0].sym = rest.sym; L[0].symSign = rest.symSign; return L;

        bool sum(Tu p, bool minus) {                                                                                                 // DD_TrapezoidalAnalysisBuildCoefficients 10165ce0
            while (p.op == COPY) { var l = Ssa.link(p.src); if (l.no || Ssa.link(l).no) return false; p = Ssa.link(l); }
            if (p.op == MUL) { var c = new Co { ivSign = minus ? -1 : 0 }; L.Insert(0, c); return product(p, c) && c.iv is not null; } if (p.op is not (NEG or ADD or SUB)) return false; int place = 0;
            foreach (var o in p.srcs()) {
                place++; if (p.op == SUB && place == 2 || p.op == NEG && place == 1) minus = !minus;
                if (Ssa.once(o)) { if (!sum(o.sym.def, minus)) return false; }
                else if (counter(o)) L.Insert(0, new Co { iv = o, ivSign = minus ? -1 : 0 });
                else if (o.kind == 7) { long old = rest.add is null ? 0 : rest.add.val; rest.add = m.num(rest.add is null ? o.type : rest.add.type, unchecked(minus ? old - o.val : old + o.val)); }
                else { m.hit("a number for a variable in a limit"); if (count++ == 0) { first = o; op = minus ? SUB : ADD; } rest.sym = m.reg(o.type, m.temp(o.type)); }
            }
            return true;
        }
        bool product(Tu p, Co c) {                                                                                                   // ..Multiplicand 10167980
            if (p.op is not (MUL or NEG)) return false; if (p.op == NEG) c.ivSign = c.ivSign == -1 ? 0 : -1;
            foreach (var o in p.srcs()) { if (Ssa.once(o)) { if (!product(o.sym.def, c)) return false; } else if (counter(o) && c.iv is null) c.iv = o; else if (o.kind == 7 && c.factor is null) c.factor = o; else if (!counter(o) && o.kind == 2 && c.times is null) c.times = o; else return false; } return true;
        }
    }
    /// <summary>DD_SortCoefficientList 100ed040: the outermost loop's counter first</summary>
    List<Co> sort(List<Co> L) { var R = new List<Co>(); var S = L.ToList(); int level(Co c) => c.iv is null ? 0 : loopOf(c.iv).level; while (S.Count > 0) { var best = S[0]; foreach (var c in S) if (level(c) > level(best)) best = c; S.Remove(best); R.Insert(0, best); } return R; }
    /// <summary>DD_LoopNotCanonical 101a4570</summary>
    static bool canonical(Do d) => d.low is not null && d.high is not null && d.step.kind == 7 && d.step.val == 1;

    // ---------------------------------------------------------------- references
    /// <summary>DD_ParseIndir 1015f790</summary>
    void indirect(Tu r, Do? d, Dictionary<long, int> order) {
        Tu leaf = r.op == LOAD ? r.src : r.dst; if (!Ssa.once(leaf.@base)) return; mark(leaf.@base.sym.def, r.p); hoist(d, r.p, leaf.@base.sym.def); Tu? b = null;
        if (Ssa.once(leaf.@base)) { var D = leaf.@base.sym.def; Tu top = D; int place(Tu t) => order.GetValueOrDefault(t.p, int.MaxValue); first(D); void first(Tu t) { if (place(t) < place(top)) top = t; foreach (var o in t.srcs()) if (Ssa.once(o)) first(o.sym.def); } b = equations(top, D, r); }
        if (b is not null) { enter(b, r, d); return; } forget(r); if (!invariant(r, d)) spoil(d);                                    // DD_AddUnParsableLoopReference 101606a0
    }
    /// <summary>DD_CreateEquations 1015f940: which forms of an address are understood; the array, or null</summary>
    Tu? equations(Tu top, Tu D, Tu r) {
        if (D.op != ADD) return null; Tu? array = null; Tu owner = none, skip = none; bool member = false; long offset = 0; int found = 0; if (!search(D) || found != 1) return null;
        var T = new List<Tu>(); for (var x = top; ; x = x.next) { T.Add(x); if (x == D) break; } bool sizes = T.Any(x => x.instr && x.srcs().Any(o => marked(o, 0x1f))); var S = new List<Dim> { new Dim { number = 1 } }; Co? c = null; int number = 1; bool made = false; bool one = r.size == 1;
        Dim push(long n) { var s = new Dim { number = n }; S.Insert(0, s); return s; } Co add(Dim s) { var k = new Co(); s.co.Insert(0, k); return k; }
        foreach (var t in T) {
            if (t == owner || t == skip) continue; var s = S[0]; if (t.op == ADD && marked(t.src.next, 0x1e)) continue; if (m.u32(t.p + 0x14) != r.p) return null;
            if (t.op is MUL or ADD or SUB) {
                Tu a = t.src, b = a.next; Tu? other = null, size = null; bool fits(Tu o) => sizes ? marked(o, 0x1f) : o.kind == 7; if (fits(a)) { size = a; other = b; } else if (fits(b)) { size = b; other = a; } else if (!sizes && pseudo(a)) { size = a; other = b; } else if (!sizes && pseudo(b)) { size = b; other = a; }
                if (size is not null) {
                    if (size.kind == 7) { s.number = unchecked((int)size.val); s.extent = size.val; }
                    else {
                        Tu u = t.next, p = t; if (u.op == CONVERT && Ssa.once(u.src) && u.src.sym.def == t && Ssa.once(u.dst)) { p = u; u = u.next; }
                        if (u.op == MUL) { bool of(Tu o) => Ssa.once(o) && o.sym.def == p; Tu? partner = of(u.src) ? u.src.next : of(u.src.next) ? u.src : null; if (partner is { kind: 7 } && S.Count > 1) { m.hit("a dimension with a variable size"); s.number = S[1].number + 1; skip = u; } }
                    }
                    if (counter(other!)) { c = add(s); c.iv = other; } else if (other!.kind is 7 or 8) { if (!plain(other)) return null; c = add(s); c.add = other; } else if (!Ssa.once(other)) { if (other.kind != 2) return null; c = add(s); c.sym = other; c.symSign = t.op == SUB && other == b ? -1 : 1; }
                    s.result = t.dst; push(0); number++; made = true; continue;
                }
                if (counter(a) && counter(b)) { if (t.op != MUL) { add(s); c = add(s); } } else if (alone.Contains(t.p) || s.co.Count == 0 || (counter(a) || counter(b)) && t.op != MUL) c = add(s); // DD_GetCoefficientNodeDoubleIV 101a0fb0, DD_GetCoefficientNode 101a1150
                if (c is null) { if (a.kind is not (2 or 7) || b.kind is not (2 or 7)) return null; c = add(s); }
                if (!terms(t, c, s)) return null;
            }
            else if (t.op == COPY) { if (Ssa.once(t.src)) continue; if (!counter(t.src) || !one) return null; m.hit("bytes: the counter is the subscript"); c = add(s); c.iv = t.src; s.result = t.dst; push(0); number++; made = true; }
            else if (t.op == CONVERT) {
                var o = t.src; if ((t.type & 0x1f000) != (o.type & 0x1f000) || !plain(o)) return null; if (Ssa.once(o)) continue; if (!counter(o) && o.kind != 2) return null; var u = t.user(out _); if (u.no) return null;
                if (u.op == MUL && (marked(u.src, 0x1f) || marked(u.src.next, 0x1f) || pseudo(u.src) || pseudo(u.src.next))) { c = add(s); if (counter(o)) c.iv = o; else { c.sym = o; c.symSign = 1; } continue; }
                if (!counter(o) || !one) return null; c = add(s); c.iv = o; s.result = t.dst; push(0); number++; made = true;
            }
            else return null;
        }
        if (!made || S[0].co.Count > 0 && !S[0].co[0].empty) return null; S[0].co.Clear(); S[0].array = m.copy(array!); S[0].member = member; S[0].offset = offset; if (!order(S)) return null; dims[r.p] = S; m.w32(r.p + 0x14, r.p); return array;

        bool search(Tu t) {                                                                                                          // DD_CreateEquations_ParseArrayBase 10160530
            if (t.op == MUL && t.srcs().Any(o => marked(o, 0x1f) || pseudo(o)) || t.op == COPY && r.size == 1) return true; if (t.op != ADD) return false; bool inner = t.srcs().Any(Ssa.once);
            foreach (var o in t.srcs()) { if (o.kind is 2 or 3 && inner) { array = o; owner = t; found++; } else if (Ssa.once(o)) { if (!search(o.sym.def)) return false; } else if (marked(o, 0x1e) && inner) { member = true; offset += o.val; } else return false; } return true;
        }
        bool terms(Tu t, Co k, Dim s) {
            foreach (var o in t.srcs()) {
                bool second = t.op == SUB && o == t.src.next;
                if (o.kind == 7) { if (marked(o, 0x1f)) continue; if (t.op == MUL) { if (k.factor is not null) return false; k.factor = o; } else { if (k.add is not null) return false; k.add = second ? m.num(o.type, unchecked(-o.val)) : o; } } // DD_CollectConstant 101aa9b0
                else if (counter(o)) { var q = k; if (k.iv is not null) { int n = s.co.IndexOf(k); if (n < 0 || n + 1 >= s.co.Count || !(counter(t.src) && counter(t.src.next))) return false; q = s.co[n + 1]; } q.iv = o; if (second) q.ivSign = -1; }
                else if (o.kind is 3 or 4) return false; else if (Ssa.once(o)) { if (second) return false; } else if (o.kind != 2) return false;
                else if (t.op != MUL) { if (k.sym is not null) return false; k.sym = o; k.symSign = second ? -1 : 1; } else { if (k.times is not null) return false; k.times = o; }
            }
            return true;
        }
    }
    /// <summary>DD_IsAPseudoDimension 101a9030: a value that is the same in all rounds of all loops</summary>
    bool pseudo(Tu o) {
        if (marked(o, 0x1f) || counter(o)) return false; if (o.kind == 7) return true; if (o.kind is not (1 or 2 or 5 or 6)) return false; var l = Ssa.link(o); if (l.no || (m.u32(l.p + 0x14) & ~3L) == 0) return false; var s = Ssa.link(l); return s.kind == 0x17 || owner.GetValueOrDefault(s.p) is null;
    }
    /// <summary>DD_SimplifyAndClassifyEquations 100ecf30: the dimension with the largest elements first, each with the outermost counter first</summary>
    bool order(List<Dim> S) {
        if (S.Skip(1).Any(s => s.co.Count == 0)) return false; var L = S.ToList(); var R = new List<Dim>(); while (L.Count > 0) { var best = L[0]; foreach (var s in L) if (s.number > best.number) best = s; L.Remove(best); R.Insert(0, best); } if (R[0].array is null || R[0].number != 0) return false;
        foreach (var s in R) { s.co = sort(s.co); for (int k = 0; k + 1 < s.co.Count; k++) if (s.co[k].iv is { } a && s.co[k + 1].iv is { } b && sameSym(a, b)) return false; s.co.RemoveAll(c => c.empty); }
        if (R.Skip(1).Any(s => s.co.Count == 0) || R.Count > 8) return false; var tail = R.Skip(1).Reverse().ToList(); for (int k = 0; k < tail.Count; k++) tail[k].number = k + 1; S.Clear(); S.Add(R[0]); S.AddRange(tail); R[0].number = tail.Count + 1; return true;
    }
    /// <summary>DD_AddReferenceToLoopNest 10160880: into the table of the outermost loop, a row for every array and member</summary>
    void enter(Tu? b, Tu r, Do? d) {
        references++; if (d is null) return; if (d.bad) { forget(r); return; } if (b is null || dims[r.p].Any(s => s.co.Any(c => c.iv is not null && !canonical(loopOf(c.iv))))) { spoil(d); forget(r); return; }
        var o = d; int depth = 1; for (; o.outer is not null; o = o.outer) depth++; if (o.rows.Count >= 126) return; var head = dims[r.p][0]; var one = new Ref { @base = b, at = r, d = d, depth = depth, dims = (int)head.number - 1 };
        var row = o.rows.FirstOrDefault(w => w.@base.sym.id == b.sym.id && (!head.member || head.offset == w.offset)); if (row is null) { row = new Row { @base = m.copy(b), member = head.member, offset = head.offset }; o.rows.Add(row); } row.refs.Insert(0, one);
        if (r.op == COPY) row.written = true; if (d.inner.Count == 0) (r.op == COPY ? row.writes : row.reads).Add(d);
    }
    /// <summary>DD_ConvertPointersToArrays 101646d0, DD_PossiblyConvertPointerToArray 101a0ff0, DD_ConvertPointerToArray 101a10f0: `*p++` counts as p[i] when p moves on by just the size of what is read or written</summary>
    void pointers(Do d) {
        foreach (var r in body(d).ToList()) {
            if (!(r.op == LOAD && r.src.kind == 6 || r.op == COPY && r.dst.kind == 6)) continue; var leaf = r.op == LOAD ? r.src : r.dst; var b = leaf.@base; if (b.kind is not (1 or 2) || Ssa.once(b)) continue; var l = Ssa.link(b); if (l.no || Ssa.link(l).no) continue;
            var phi = d.l.head.list().FirstOrDefault(x => x.op == PHI && x.dst == l && m.u32(x.p + 0x14) != 0 && stride(x) == r.size); if (phi is null) continue;
            m.hit("a moving pointer counts as array"); dims[r.p] = [new Dim { number = 2, array = m.copy(b), pointer = true }, new Dim { number = 1, co = [new Co { iv = counterLeaf(d) }] }]; m.w32(r.p + 0x14, r.p); enter(b, r, d);
        }
        long? stride(Tu phi) { foreach (var o in phi.srcs()) { var l = Ssa.link(o); if (l.no) continue; var x = Ssa.link(l); if (!x.no && x.op == COPY && Ssa.once(x.src) && x.src.sym.def is { op: ADD } a && a.srcs().FirstOrDefault(k => k.kind == 7) is { } k) return k.val; } return null; } // DD_StrictSecondaryStrideFromPhi 101a1090
    }
    /// <summary>a reading of the loop's counter</summary>
    Tu counterLeaf(Do d) { var o = m.copy(d.i); m.w32(o.p + 0x14, 0); m.w32(o.p + 0x18, d.i.p); return o; }

    // ---------------------------------------------------------------- edges
    /// <summary>DD_BuildLoopCarriedGraph 100ec990, DD_TestReferences 100ec9f0: false when there are too many; then nothing at all is vectorized</summary>
    bool graph() {
        edges = 1; foreach (var o in all.Where(d => d.outer is null)) {
            int blind = 0; foreach (var w in o.rows) foreach (var a in w.refs) {
                if (a.d.bad || a.at.op != COPY) continue; bool past = false;
                foreach (var b in w.refs) {
                    if (b.d.bad) continue; if (b == a) { self(b); past = true; continue; } if (edges > 10 * references || edges > 0x800) { m.hit("too many edges"); return false; }
                    if (a.dims != b.dims || a.dims > a.depth || b.dims > b.depth) { if (common(a, b, out _, out int n)) vectors(a, b, [(uint)(n & 7) << 28]); else { spoil(a.d); spoil(b.d); } if (++blind > 100) { m.hit("too many blind pairs"); return false; } } // DD_AddAllEdges 100eddf0
                    else if (past && b.at.op == COPY || b.at.op == LOAD) pair(a, b);
                }
            }
        }
        return true;
    }
    /// <summary>DD_CreateSelfReferenceOutput 100ed5d0: a store whose address does not depend on all the loops around it</summary>
    void self(Ref r) { if (r.dims == 0) r.dims = dims[r.at.p].Count(s => s.array is null); for (int n = 1; n <= r.depth - r.dims; n++) edge(1, (uint)(r.depth & 7) << 28 | 1u << 2 * n, n, r, r); }
    /// <summary>DD_DetermineCommonLoops 100ed270: loops[level]</summary>
    static bool common(Ref a, Ref b, out Do?[] loops, out int count) {
        loops = new Do?[8]; count = 0; var L = new HashSet<Do>(); for (var d = a.d; d is not null; d = d.outer) L.Add(d); Do? r = b.d; while (r is not null && !L.Contains(r)) r = r.outer; for (; r is not null; r = r.outer) { if (r.level >= 8) return false; loops[r.level] = r; count++; } return count < 8;
    }
    /// <summary>DD_TestAndAddEdges 100ecb90, DD_TestSeparableDependence 100eccc0. That two dimensions hang together (DD_PartitionSubscripts 100ed150) never comes out: the bits it asks for are set by nobody</summary>
    void pair(Ref a, Ref b) {
        if (!common(a, b, out var loops, out int depth)) { spoil(a.d); spoil(b.d); return; } var V = new List<uint> { (uint)(depth & 7) << 28 }; int place = 0;
        foreach (var (x, y) in dims[a.at.p].Zip(dims[b.at.p])) {
            if (x.co.Count == 0 && x.array is not null) continue; place++; var L = x.co.Where(c => c.iv is not null).Select(c => loopOf(c.iv!).level).ToList(); foreach (var c in y.co) if (c.iv is not null && loopOf(c.iv) is var q && !L.Contains(q.level)) L.Add(q.level); if (L.Any(n => n > depth)) continue;
            if (L.Count == 0) { Co p = x.co[0], q = y.co[0]; if (p.sym is null && q.sym is null && p.times is null && q.times is null && p.ivSign == 0 && q.ivSign == 0 && p.add!.val != q.add!.val) { m.hit("two places that never meet"); return; } continue; }   // DD_Test_ZIV 100ed580
            var W = new List<uint> { (uint)(depth & 7) << 28 };
            if (single(x, y, out int f, out int g, out int c1, out int c2, out bool symbols)) {
                if (depth < place) continue; if (symbols) { if (place != 1) continue; } else if (f == g || f <= 1 && g <= 1) { if (!distance(L[0], loops, f, c1, g, c2, W)) { m.hit("the distance is too large"); return; } } else { if (!several(L, W, a, x, b, y, depth, loops)) return; }
            }
            else if (!several(L, W, a, x, b, y, depth, loops)) return;
            V = (from w in W from v in V select merge(v, w, L)).ToList();
        }
        vectors(a, b, V);
    }
    /// <summary>DD_MergeDirectionVectors 100ed870</summary>
    static uint merge(uint a, uint b, List<int> L) { foreach (int n in L) { a = a & ~(3u << 2 * n) | b & 3u << 2 * n; if ((a >> 28 & 7) < n) a = a & 0xfffffff | (uint)(n & 7) << 28; } return a; }
    /// <summary>DD_IsSIV 100ed650: one counter, the same on both sides</summary>
    bool single(Dim x, Dim y, out int f, out int g, out int c1, out int c2, out bool symbols) {
        f = g = c1 = c2 = 0; symbols = false; if (x.co.Count != 1 || y.co.Count != 1) return false; Co p = x.co[0], q = y.co[0]; if (p.iv is not null && q.iv is not null && Ssa.link(p.iv) != Ssa.link(q.iv)) return false;
        static (int, int) of(Co c) { int k = c.iv is null ? 0 : 1; if (c.factor is not null) k = unchecked((int)Expr.fix(c.factor.type, c.factor.val)); if (c.ivSign == -1) k = -k; return (k, c.add is null ? 0 : unchecked((int)Expr.fix(c.add.type, c.add.val))); }
        (f, c1) = of(p); (g, c2) = of(q); symbols = p.sym is not null || q.sym is not null || p.times is not null || q.times is not null; return f == 0 || g == 0 || f == g || f == -g;
    }
    /// <summary>DD_Test_SIV 100ed970: how many rounds lie between two accesses to one place; 1 before, 2 behind, 3 the same round</summary>
    bool distance(int level, Do?[] loops, int f, int c1, int g, int c2, List<uint> W) {
        unchecked {
            var d = loops[level]!; int lo = int.MinValue, hi = int.MaxValue, s = 2 * level; if (d.limit.kind is 7 or 8) hi = (int)Expr.fix(d.limit.type, d.limit.val); if (d.start.kind is 7 or 8) lo = (int)Expr.fix(d.start.type, d.start.val); uint rest = W[0] & ~(3u << s);
            if (f == g) { int n = (c1 - c2) / f; if (Math.Abs(n) > hi - lo && lo != int.MinValue && hi != int.MaxValue) return false; W[0] = rest | (n > 0 ? 1u : n < 0 ? 2u : 3u) << s; return true; }
            if (f == 0 || g == 0) { int n = f == 0 ? (c1 - c2) / g : (c2 - c1) / f; if (n < lo || n > hi) return false; W.Clear(); W.AddRange([rest | 3u << s, rest | 1u << s, rest | 2u << s]); return true; }
            int half = (c2 - c1) / (f * 2); if (half < lo || half > hi || (c2 - c1) % f != 0) return false; W[0] = rest | 3u << s; if (half != hi && half != lo) { W.Add(rest | 1u << s); W.Add(rest | 2u << s); } return true;
        }
    }
    /// <summary>DD_CreateReferencePairEdges2 100ed350</summary>
    void vectors(Ref a, Ref b, List<uint> V) {
        foreach (uint w in V) {
            uint v = w; int depth = (int)(v >> 28 & 7), n = 1; bool open = true;
            for (; n <= depth && open; n++) {
                uint way = v >> 2 * n & 3, bits = 3u << 2 * n; if (way == 3) continue; if (way == 0) { uint less = v & ~bits | 1u << 2 * n; edge(1, less, n, a, b); edge(1, less, n, b, a); v |= bits; continue; }
                if (way == 1) edge(1, v, n, a, b); else { v = turned(v); edge(2, v, n, b, a); } open = false;
            }
            if (open) edge(3, v, 0, a, b);
        }
        static uint turned(uint v) { uint r = v & 0x70000000; for (int n = 0; n < 14; n++) { uint w = v >> 2 * n & 3; r |= (w == 1 ? 2u : w == 2 ? 1u : w) << 2 * n; } return r; } // DD_ReverseDirectionVector 100eeef0
    }
    /// <summary>DD_CreateReferencePairEdge 100ed470</summary>
    void edge(int way, uint v, int level, Ref a, Ref b) { edges++; var e = new Edge { a = a, b = b, level = level, vector = v, kind = way > 2 ? 5 : a.at.op == COPY ? b.at.op == COPY ? 2 : 1 : 3 }; a.from.Insert(0, e); b.into.Insert(0, e); }
    /// <summary>DD_Test_MIV 100e9050: several counters in one subscript. False: the two places never meet</summary>
    bool several(List<int> L, List<uint> W, Ref a, Dim x, Ref b, Dim y, int depth, Do?[] loops) {
        m.hit("several counters in one subscript"); static long fixed_(Tu o) => Expr.fix(o.type, o.val);
        List<Banerjee.Term> terms(Dim s) => s.co.Select(c => new Banerjee.Term(c.iv is null ? 0 : loopOf(c.iv).level, c.factor is null ? null : fixed_(c.factor), c.ivSign != 0, c.add is null ? null : fixed_(c.add), c.sym is not null || c.times is not null)).ToList();
        // DD_ExtractLoopBoundCoeff_ForRef 100eae70, DD_ExtractLoopBound 100eaec0
        int bound(int n, int i, bool upper, bool second) {
            var d = n <= depth ? loops[n]! : (second ? b : a).d; if (n > depth) for (Do? o = d; o is not null; o = o.outer) if (o.level == n) { d = o; break; } var C = (upper ? d.high : d.low)!;
            if (i > 0) { var c = C.FirstOrDefault(c => c.iv is not null && loopOf(c.iv).level == i); return c is null ? 0 : c.factor is null ? 1 : unchecked((int)fixed_(c.factor)); }
            var h = C[0]; if (h.add is null) return h.sym is null ? 0 : upper ? int.MaxValue : int.MinValue; if (h.sym is not null) return upper ? int.MaxValue : int.MinValue; int v = unchecked((int)fixed_(h.add)); return !upper || d.cc == 5 ? v : d.cc == 3 ? unchecked(v - 1) : int.MinValue;
        }
        W.Clear(); W.AddRange(new Banerjee(terms(x), terms(y), depth, bound).vectors(L)); m.hit(W.Count == 0 ? "several counters: never the same place" : "several counters: the same place"); return W.Count > 0;
    }
}
