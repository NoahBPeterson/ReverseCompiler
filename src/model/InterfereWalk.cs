using System.Numerics;
using System.Runtime.CompilerServices;
namespace model;

/// <summary>Second part of ItfBuildInterference 10052840: which definitions reach a place, and the number of every memory operand (ch05.md 05.6, 05.7)</summary>
public sealed partial class Interference {
    /// <summary>a set of definitions</summary>
    internal sealed class Bits(int n) : IEquatable<Bits> {
        readonly ulong[] w = new ulong[n / 64 + 1]; readonly int n = n;
        public bool this[long i] => (w[i >> 6] >> (int)(i & 63) & 1) != 0; public void add(long i) => w[i >> 6] |= 1UL << (int)(i & 63);
        public Bits or(Bits o) { for (int i = 0; i < w.Length; i++) w[i] |= o.w[i]; return this; } public Bits less(Bits o) { for (int i = 0; i < w.Length; i++) w[i] &= ~o.w[i]; return this; } public Bits and(Bits o) { for (int i = 0; i < w.Length; i++) w[i] &= o.w[i]; return this; }
        public Bits copy() { var c = new Bits(n); w.CopyTo(c.w, 0); return c; } public void clear() => Array.Clear(w); public int count => w.Sum(BitOperations.PopCount);
        public bool Equals(Bits? o) => o is not null && w.AsSpan().SequenceEqual(o.w); public override bool Equals(object? o) => Equals(o as Bits); public override int GetHashCode() => (int)w[0];
        public IEnumerable<int> all() { for (int i = 0; i < w.Length; i++) for (ulong v = w[i]; v != 0; v &= v - 1) yield return i * 64 + BitOperations.TrailingZeroCount(v); }
    }
    /// <summary>one definition: the variables its value may point at (the newest first), the definitions it was copied from, its instruction, whether the value goes outside</summary>
    internal sealed class Def { public Sy sym = null!; public readonly List<Sy> points = []; public Bits? copied; public Tu? at; public bool outside; }
    /// <summary>a number that stands for "memory at p" as long as p has these definitions; `pointers`: only those of pointer variables count</summary>
    internal sealed record Rec(long number, Bits defs, Bl? block, bool pointers);
    sealed class Reach { public Bits gen = null!, kill = null!, into = null!, outof = null!, into1 = null!, outof1 = null!; }

    internal Def[] defs = []; internal long total, worst; int side; readonly Dictionary<long, Bits> made = []; readonly Dictionary<long, Reach> reach = [];
    /// <summary>the numbers of a variable's states, the newest first; accesses through loaded pointers (chain ec58, the newest first) and through several variables (ec5c)</summary>
    internal readonly Dictionary<long, List<Rec>> states = []; internal readonly List<(long number, Rec rec)> loaded = []; internal readonly List<Rec> several = []; readonly Dictionary<long, List<Rec>> indexes = [];
    readonly List<(long sym, long pas)> scope = []; readonly List<(long from, long to)> split = [];
    long info(Sy v) => m.u32(v.p + 0x38); static bool tracked(Sy v) => (v.b9 & 8) != 0; Bits none_ => new((int)total);
    IEnumerable<Sy> pieces(Sy v) { for (var p = v.@base; !p.no; p = p.part) yield return p; }
    static bool within(Sy p, Sy v) => v.off <= p.off && v.off + v.size >= p.off + p.size; static bool overlap(Sy p, Sy v) => p == v || v.off < p.off + p.size && p.off < v.off + v.size;
    Bits definitions(Sy v) => made.TryGetValue(v.p, out var s) ? s : made[v.p] = none_;
    static bool tied(Tu o) => leaf(o) && !o.sym.def.no; static long number(Tu o) => o.m.u32(o.p + 0x18);

    // ---------------------------------------------------------------- the objects behind restrict pointers (05.4.8)
    /// <summary>GetDerefSym 101a25f0, NewDerefSym 101a2650, CreateRestrictUserVarDef 101a2570: at the entry `p = address of what p points at`</summary>
    void objects() {
        if (T(0xebe8) == 0) return; var after = entry.next;
        foreach (var v in chained(0xebe8).ToList()) {
            if (info(v) == 0) continue; long piece(long off) { long o = block(0xe); known(m.sy(o), next(0xec50)); m.w32(o + 0x38, m.alloc(0x14)); m.w32(o + 0x28, off); m.w32(o + 4, v.p); return o; }
            long f = piece(0xffffffff), g = piece(0); m.w32(f + 0xc, f); m.w32(g + 0xc, f); m.w32(f + 0x10, g); m.w32(info(v) + 0xc, f);
            var a = m.make(3, 0x4fd, T(0xdca0)); a.sym = m.sy(f); var d = m.make(2, 0x4fd, v.type); d.sym = v; var x = m.ins(COPY, v.type, d, after.next, a); m.w8(x.p + 0x25, 1); long n = m.alloc(8); m.w32(n, T(0xec80)); m.w32(n + 4, x.p); set(0xec80, n);
        }
    }

    // ---------------------------------------------------------------- 05.6
    /// <summary>EnumerateDefinitions 10052430: the first free number</summary>
    long enumerate(long d) {
        foreach (var x in code) foreach (var o in x.dsts()) { if (o.kind == 2 && tracked(o.sym)) { m.w32(o.p + 0x18, d); m.put(m.u32(info(o.sym)), d); if ((o.sym.bb & 0x20) != 0) m.put(T(0xec8c), d); d++; } else m.w32(o.p + 0x18, 0); }
        return d;
    }
    /// <summary>ComputeReachingDefs 100561f0. A write to a piece leaves the definitions of what only overlaps it</summary>
    void reaching() {
        defs = new Def[total]; for (int i = 0; i < total; i++) defs[i] = new(); foreach (var v in live) if (tracked(v)) { var s = definitions(v); foreach (long d in m.members(m.u32(info(v)))) s.add(d); }
        var B = m.blocks().ToList(); bool top = true;
        foreach (var b in B) {
            var r = reach[b.p] = new() { gen = none_, kill = none_ }; if (top) for (long i = 1; i < first; i++) r.gen.add(i); top = false;
            foreach (var x in b.list()) if (x.instr) foreach (var o in x.dsts()) if (number(o) is var d && d != 0) { foreach (var p in pieces(o.sym)) if (within(p, o.sym)) { r.gen.less(definitions(p)); r.kill.or(definitions(p)); } r.gen.add(d); defs[d].at = x; defs[d].sym = o.sym; }
        }
        var W = FlowGraph.finished(m); W.Reverse(); for (int i = 0; i < W.Count; i++) m.w32(W[i].p + 0xb8, i); foreach (var b in B) { var r = reach[b.p]; r.into = none_; r.outof = r.gen.copy(); }
        bool round(bool all) { bool more = false; foreach (var b in W) { var i = none_; foreach (var a in b.from()) if (all || a.from.id < b.id) i.or(reach[a.from.p].outof); var r = reach[b.p]; if (!i.Equals(r.into)) { r.into = i; r.outof = i.copy().less(r.kill).or(r.gen); more = true; } } return more; }
        round(false); foreach (var b in B) { var r = reach[b.p]; r.into1 = r.into.copy(); r.outof1 = r.outof.copy(); } while (round(true)) { }
        int n = 1; foreach (var v in live) if (tracked(v) && n < total) defs[n++].sym = v;
    }

    // ---------------------------------------------------------------- 05.7: which number stands for a place
    static void joins(List<Sy> L, Sy v) { if (v.cls is not (0xa or 0xb) && !L.Contains(v)) L.Insert(0, v); }
    /// <summary>SymReachingDefs 100d0950</summary>
    Bits arriving(Sy v, Bits at) { var s = none_; foreach (var p in pieces(v)) if (overlap(p, v)) s.or(definitions(p).copy().and(at)); return s; }
    /// <summary>ItfGetDummyDefNo 1010e650</summary>
    long entered(Sy v) { long d = m.u32(info(v) + 4); if (restricted(v)) { var L = m.members(m.u32(info(v))).Take(2).ToList(); if (L.Count == 2) d = L[1]; } return d; }
    /// <summary>ItfMarkParamDeref 100d36e0: a parameter is written or read through</summary>
    void through(Sy v) { if (m.glob(0x103e5f30) == 0 || T(0xdd00) != 0 || v.cls != 5 || !tracked(v) || !v.@base.part.no || !pointer(fe(v))) return; long d = entered(v); if ((side & 1) != 0) m.put(T(0xec94), d); if ((side & 2) != 0) m.put(T(0xec98), d); }
    /// <summary>what an intrinsic does (two words for each number, filled when the compiler starts)</summary>
    long does(Tu x, int word = 0) => m.u32(m.at(word == 0 ? 0x102e7678 : 0x102e767c) + 24 * m.u16(x.p + 0x48)); long which(Tu x) => m.u16(x.p + 0x48);
    /// <summary>ItfCheckForMBarg</summary>
    Sy? copied(Tu x) { var s = x.srcs().Skip(2).FirstOrDefault(none); return tied(s) && s.sym.def is { op: 0x524 } d && d.src.kind == 2 && d.src.sym.cls != 3 ? d.src.sym.@base : null; }
    /// <summary>GetSymsAliased 100d1bc0: how many addresses of variables stand in the expression, and the last one</summary>
    int addresses(Sy v, ref Sy one, bool direct) {
        Tu d; while (true) { d = v.def; if (d.kind == 0xe || d.op == COMPARE) return 0; if (d.kind != 0x12) break; if ((does(d) & 0x10000) != 0) v = d.src.sym; else if ((does(d) & 0x20000) != 0) v = d.src.next.sym; else { if (which(d) == 0xdf && copied(d) is { } a) { one = a; return 1; } return 0; } }
        if (d.op is not (ARGUMENT or CONVERT or ADD) && !(d.op == SUB && zero(d.src.next))) direct = false; int n = 0;
        foreach (var s in d.srcs()) {
            if ((s.fl & 0x80) != 0) continue;
            if (s.kind == 3) { if (!direct && (s.sym.b9 & 2) != 0) n += 2; else { one = s.sym.@base; n++; } } else if (s.kind == 5) { if (tied(s.@base)) n += addresses(s.@base.sym, ref one, direct); } else if (tied(s)) n += addresses(s.sym, ref one, direct); else if (s.kind == 2) through(s.sym);
        }
        return n;
    }
    /// <summary>GetUserVarsAux 100d1a70: how many variables stand in it (-1: something unknown), their definitions that arrive here, how many are pointers</summary>
    int variables(Sy v, Bits at, ref Sy one, ref Bits? all, ref int pointers) {
        var d = v.def; if (d.op == COMPARE) return 0; if (d.kind is 0xe or 0x12) return -1; int n = 0;
        foreach (var s in d.srcs()) {
            if (s.kind == 6) n = -1; if (!leaf(s) || (s.fl & 0x80) != 0) continue;
            if (tied(s)) { int k = variables(s.sym, at, ref one, ref all, ref pointers); if (k == -1) n = -1; else if (n != -1) n += k; }
            else if (tracked(s.sym)) { var a = arriving(s.sym, at); if (all is null) all = a; else all.or(a); if (n != -1) n++; one = s.sym; if ((s.sym.bb & 0x20) != 0) pointers++; } else n = -1;
        }
        return n;
    }
    /// <summary>ItfSameValue 100d3790: the same definitions, and what changed on the way without a loop is the same too</summary>
    bool same(Rec r, Bl? b, Bits d, bool many) {
        if (r.block is not { } a || b is null || !r.defs.Equals(d)) return false; if (a == b || !many) return true;
        var (x, y) = (d.copy(), d.copy()); if (a.id < b.id) { x.and(reach[a.p].outof1); y.and(reach[b.p].into1); } else { x.and(reach[a.p].into1); y.and(reach[b.p].outof1); } return x.Equals(y);
    }
    List<Rec> of(Sy v) => states.TryGetValue(v.p, out var L) ? L : states[v.p] = [];
    /// <summary>ComputeArrayIndexValue 10180d60: the index of an access to a known variable gets a number for each state of its variables</summary>
    void index(Sy v, long pas, Bits at, Bl? b) {
        Sy one = v; Bits? all = null; int p = 0; long n; if (variables(v, at, ref one, ref all, ref p) <= 0) n = 0;
        else { if (!indexes.TryGetValue(pas, out var L)) indexes[pas] = L = []; bool many = all!.count > 1; int i = L.FindIndex(r => same(r, b, all, many)); if (i >= 0) n = L[i].number; else if (L.Count + 1 < 255) { n = L.Count + 1; L.Insert(0, new(n, all, b, false)); } else n = 0; } m.w8(v.def.p + 0x24, n);
    }
    /// <summary>GetCopy 10196810: a definition that only copies a variable</summary>
    (Sy, Bits)? copy(int d) => defs[d] is { copied: { } c, at: { op: COPY } x } && x.src.kind == 2 && tracked(x.src.sym) ? (x.src.sym, c) : null;
    /// <summary>GetDerefIndex 100d3340: the number of "memory at p" in this state of p; p = null: several variables</summary>
    long state(Sy? v, Bits? d, Bits at, Bl? b, bool pointers, out bool neu) {
        neu = false; d ??= arriving(v!, at); var L = v is null ? several : of(v); int n = d.count, one = d.all().LastOrDefault(-1); if (n == 0) return 6; if (L.Find(r => same(r, b, d, n > 1)) is { } old) return old.number; long k;
        if (n > 1 || v is null || restricted(v) || copy(one) is not var (q, c)) { if (T(0xec48) < 0x17b8) { neu = true; k = next(0xec48); } else { set(0xebe0, 1); k = 1; } }
        else { if (c.count == 0) return 6; if (of(q).Find(r => same(r, b, c, c.count > 1)) is { } p) k = p.number; else { neu = true; k = next(0xec48); of(q).Insert(0, new(k, c.copy(), b, pointers)); } }
        L.Insert(0, new(k, d, b, pointers)); m.put(T(0xecf8), k); return k;
    }
    /// <summary>IndirPasAux 100d3150: the number of the memory at `v`; `other` when nothing is known</summary>
    long memory(Sy v, Bits at, long other, Bl? b, out bool neu) {
        neu = false; Bits? all = null;
        if (!v.def.no) {
            Sy one = v; int n = addresses(v, ref one, true); if (n == 1) { long k = number(fe(one)); index(v, k, at, b); return k; } if (n != 0) { m.hit("walk: several addresses"); foreach (var s in v.def.srcs()) outwards(s, at); return other; }
            int p = 0; n = variables(v, at, ref one, ref all, ref p); if (n == 0) return other;
            if (n == -1) { if (all is null) return other; neu = true; long k = next(0xec48); loaded.Insert(0, (other, new(k, all, b, false))); return k; }
            if (n > 1) return state(null, all, at, b, p == 1, out neu); v = one;
        }
        through(v); return tracked(v) ? state(v, all, at, b, false, out neu) : other;
    }
    /// <summary>IndirPas 100d3830: +0x28 of the address says what is read there, a pointer (1) or a float (2); a number keeps that as long as all its accesses agree</summary>
    long access(Tu o, Bits at, long other, Bl b) {
        long how = o.aset; o.aset = 0; long k = memory(o.@base.sym, at, other, b, out bool neu); if (neu && how == 1) m.put(T(0xec08), k); if (neu && how == 2) m.put(T(0xec04), k);
        if (how != 1 && m.has(T(0xec08), k)) m.take(T(0xec08), k); if (how != 2 && m.has(T(0xec04), k)) m.take(T(0xec04), k); return k;
    }
    /// <summary>ProcessOprGoingGlobal 100d0ba0: this value goes somewhere outside</summary>
    void outwards(Tu o, Bits at) {
        if ((o.fl & 0x80) != 0) return; if (o.kind == 3) { if (o.op == 0x4fc) o.sym.@base.b9 |= 4; return; } if (o.kind == 5) o = o.@base; if (!leaf(o)) return;
        if (tied(o)) { var d = o.sym.def; if (d.kind == 0xe || d.op == COMPARE) return; if (d.kind == 0x12) { if ((does(d) & 0x10000) != 0) outwards(d.src, at); if ((does(d) & 0x20000) != 0) outwards(d.src.next, at); return; } foreach (var s in d.srcs()) outwards(s, at); return; }
        if (!tracked(o.sym)) return; foreach (int d in arriving(o.sym, at).all()) defs[d].outside = true; if (restricted(o.sym)) through(o.sym);
    }
    /// <summary>ProcessOprBeingTrackedAux 100d07a0: what the value may point at; true: unknown. `exact`: only added and converted so far</summary>
    bool points(Tu o, Bits at, Def D, bool exact, ref bool only) {
        while (true) {
            if ((o.fl & 0x80) != 0) return false; if (o.kind == 5) o = o.@base; if (o.kind == 3) { joins(D.points, o.sym.@base); if (!exact) only = false; return false; } if (o.kind == 6) return true; if (!leaf(o)) return false;
            if (!tied(o)) { if (!tracked(o.sym)) return true; (D.copied ??= none_).or(arriving(o.sym, at)); return false; }
            var d = o.sym.def; if (d.op == COMPARE) return false; if (d.kind == 0xe) return true;
            if (d.kind == 0x12) { if ((does(d) & 0x10000) != 0) o = d.src; else if ((does(d) & 0x20000) != 0) o = d.src.next; else { if (which(d) == 0xdf && copied(d) is { } a) { joins(D.points, a); return false; } return true; } exact = false; continue; }
            if (d.op is not (ADD or CONVERT)) exact = false; bool r = false; foreach (var s in d.srcs()) r |= points(s, at, D, exact, ref only); return r;
        }
    }
    void unknown(Def D) { joins(D.points, m.sy(T(0xec30))); joins(D.points, m.sy(scope[^1].sym)); }
    /// <summary>SetWorstPasForTrackingDef 10190800; ItfSimulateAssignEffect 10190740 (target := `o`)</summary>
    void anything(Tu x) { foreach (var d in x.dsts()) if (number(d) != 0) unknown(defs[number(d)]); }
    void assign(Tu x, Tu o, Bits at) {
        foreach (var d in x.dsts()) if (number(d) is var n && n != 0) { bool only = true, u = points(o, at, defs[n], true, ref only); if (only && defs[n].points.FirstOrDefault() is { } p && p.cls != 0xc) { defs[n].copied?.clear(); } if ((d.sym.ba & 0x10) != 0) outwards(o, at); if (u) unknown(defs[n]); } else outwards(o, at);
    }

    // ---------------------------------------------------------------- set operands
    Tu leafOf(long n) { var y = m.make(0xb, 0x50c, m.glob(0x103f3874)); m.w32(y.p + 0x24, n); foreach (long f in new[] { 0xec00L, 0xebf8 }) if (T(f) != 0) m.put(T(f), n); return y; }
    /// <summary>AppendSrcSymSet 100d1650, AppendDstSymSet 100d17d0: not twice, at the very end</summary>
    Tu touches(Tu x, bool write, long n) { var L = write ? x.dsts() : x.srcs(); var last = none; foreach (var o in L) { if (o.kind == 0xb && m.u32(o.p + 0x24) == n) return o; last = o; } var y = leafOf(n); y.fl |= 0x40; if (!last.no) last.next = y; else if (write) x.dst = y; else x.src = y; return y; }
    void both(Tu x, long n) { touches(x, true, n); touches(x, false, n); }
    /// <summary>ItfSrcPtrInterf 101a0750: the memory an operand points at</summary>
    long behind(Tu o, Bits at, long other, Bl? b) => o.kind == 3 ? number(fe(o.sym.@base)) : leaf(o) ? memory(o.sym, at, other, b, out _) : other;
    static bool argument(Tu o) => tied(o) && o.sym.def.op is ARGUMENT or 0x524 && leaf(o);

    // ---------------------------------------------------------------- calls (05.7.14 to 05.7.17)
    /// <summary>SsrTreePopulateBvSyms, SsrTreeFindSymInTree 101a40e0</summary>
    bool within(long tree, long f) { if (tree == 0) return false; if (m.u32(tree + 4) is var s && s != 0 && m.has(s, m.u32(f + 0x28))) return true; for (long t = m.u32(tree); t != 0; t = m.u32(t)) if (within(m.u32(t + 4), f)) return true; return false; }
    /// <summary>ItfAppendPasFromSsrTree 101a3780: the variables of a set symbol that stand in the tree</summary>
    bool listed(long tree, long s, Tu x, bool write) { bool any = false; for (long n = m.u32(s + 0x38); n != 0; n = m.u32(n)) if (fe(m.sy(m.u32(n + 4))) is var f && within(tree, f)) { any = true; touches(x, write, number(f)); } return any; }
    /// <summary>WpaTupIsNoAliasCall (without link time code generation)</summary>
    static bool harmlessCall(Tu x) => x.kind == 0xe && x.callee() is var f && f != 0 && x.m.u8(f + 0x34) == 4 && (x.m.u32(f + 0x20) & 0x8000000) != 0;
    long part(long f, long at) => known(f) ? m.u32(sum(f) + at) : 0;
    /// <summary>a struct handed over by value: the compiler's own copy</summary>
    bool byValue(Tu o) => tied(o) && o.sym.def is { op: ARGUMENT } d && d.src.kind == 3 && fe(d.src.sym.@base) is var f && f != 0 && (m.u8(f + 0x43) & 1) != 0;
    /// <summary>MscNumFormalParameters 100be3e0 with MscHasStructParam 100be590: the parameters in the declaration, and one more for the place of a returned structure</summary>
    long formals(long f) {
        long n = m.u16(f + 0x62), kind = m.u32(f + 0x3b) & 0x1f, size = m.u32(f + 0x44); bool hidden = kind is 5 or 10 ? (m.u32(f + 0x20) & 0x1c) == 8 : (kind == 6 || kind == 7 && size != 0) && size is not (1 or 2 or 4 or 8) && T(0x123f4) == 0; return n + (hidden ? 1 : 0);
    }
    void call(Tu x, Bits at, long pas, Bl? b) {
        if (x.kind != 0xe) throw new NotImplementedException("alias sets: an intrinsic like a call"); long f = x.callee(); var args = x.srcs().Where(argument).ToList(); if ((m.u8(x.p + 0x41) & 8) != 0) throw new NotImplementedException("alias sets: a managed object");
        bool compiled = f != 0 && (m.u32(f + 0x3b) & 0x8000) != 0, sure = m.glob(0x103e5f30) != 0 && T(0xdd00) == 0 && f != 0 && f != T(0xdd24) && m.u8(f + 0x34) == 4 && (compiled ? (m.u8(f + 0x5c) & 2) != 0 && m.u32(f + 0x58) != 0 && (m.u8(own(f) + 0xc) & 2) != 0 : m.u32(f + 0x58) != 0 && !harmlessCall(x)) && part(f, 0x20) != 0;
        long fixed_ = !sure || (m.u32(f + 0x20) & 0x40) == 0 ? long.MaxValue : compiled ? formals(f) - 1 : 0; bool extra(long k) => k >= fixed_;                          // a known callee with variable arguments: only the named ones are judged by position
        // of the arguments behind them only the LAST pointer counts as read and written through: the compiler copies the callee's set anew for each one and so loses the others
        int last = -1; if (fixed_ != long.MaxValue) { m.hit("call: known, variable arguments"); for (int k = 0; k < args.Count; k++) if (extra(k) && (args[k].sym.bb & 0x20) != 0) last = k; } bool through(long at_, int k) => m.has(part(f, at_), k) || k == last && part(f, at_) != 0;
        if (f == 0 && x.src.kind == 2 && (x.src.sym.bb & 0x20) != 0 || x.src.op is 0x4fc or 0x500) touches(x, false, behind(x.src, at, pas, b));
        if (!sure && harmlessCall(x)) { m.hit("call: noalias"); foreach (var s in x.srcs().ToList()) if (tied(s) && (s.sym.bb & 0x20) != 0) both(x, behind(s.sym.def.src, at, pas, b)); return; }
        long keeps = sure ? part(f, 0x14) : 0; int i = 0;
        if (keeps != 0) { foreach (var a in args) { if (extra(i) || !m.has(keeps, i) || !x.dst.no && m.has(part(f, 0x18), i)) outwards(a.sym.def.src, at); i++; } } else foreach (var a in args) if (!byValue(a)) outwards(a.sym.def.src, at);
        foreach (bool write in new[] { false, true }) {
            side = write ? 1 : 2; bool all = !(sure && bit(f, 0x39, write ? 1 : 2)); i = 0; m.hit(sure ? all ? "call: known, reaches unknown memory" : "call: known" : "call: unknown");
            if (all) { touches(x, write, pas); foreach (var a in args) { if (byValue(a) || (sure ? through(write ? 0x1c : 0x20, i) : (a.sym.bb & 0x20) != 0)) touches(x, write, behind(a.sym.def.src, at, pas, b)); i++; } }
            else { long tree = part(f, write ? 0 : 4); if (tree != 0 && !listed(tree, T(0xec30), x, write)) touches(x, write, number(m.glob(0x103e7a94))); foreach (var a in args) { if (through(write ? 0x1c : 0x20, i)) touches(x, write, behind(a.sym.def.src, at, pas, b)); i++; } }
            long hidden = T(0xec34), H = m.u32(hidden + 0x38), safe = sure ? part(f, write ? 8 : 0xc) : 0;
            if (!sure || !bit(f, 0x39, write ? 4 : 8)) { if (H != 0) touches(x, write, T(0xec3c)); }
            else if (safe != 0) { bool every = true; for (long n = H; n != 0 && every; n = m.u32(n)) every = within(safe, fe(m.sy(m.u32(n + 4)))); if (every && H != 0) { m.hit("call: all hidden globals"); touches(x, write, T(0xec3c)); } else if (!listed(safe, hidden, x, write)) touches(x, write, number(m.glob(0x103e7a98))); }
        }
        side = 3; pointees(x, f, compiled, at, pas, b);
    }
    /// <summary>ItfAddRestrictUserVarDerefSideEffect 100cf330: a call may touch what a restrict pointer from outside points at</summary>
    void pointees(Tu x, long f, bool compiled, Bits at, long pas, Bl? b) {
        if (T(0xebe8) == 0) return; bool reads = true, writes = true; long tree = 0;
        if (m.glob(0x103e5f30) != 0 && T(0xdd00) == 0 && f != 0 && f != T(0xdd24) && m.u8(f + 0x34) == 4 && compiled) { if (bit(f, 0x39, 2)) tree = part(f, 4); writes = !bit(f, 0x39, 0x80); reads = !bit(f, 0x3a, 1); } else if (harmlessCall(x)) return;
        foreach (var v in chained(0xebe8).ToList()) { if (v.cls == 4 || !writes && !reads || v.cls is not (5 or 6) && m.glob(0x103fa1b0) != 1 && tree != 0 && !within(tree, fe(v))) continue; long k = memory(v, at, pas, b, out _); if (reads) touches(x, false, k); if (writes) touches(x, true, k); }
    }

    // ---------------------------------------------------------------- one number for all sets of a side (05.7.18)
    bool merged(Tu x) => x.kind == 0xe && T(0xece0) != 0 || x.kind == 0x12 && ((does(x) & 0x200000) != 0 || (does(x, 1) & 2) != 0);
    /// <summary>ItfMergeLeafPasIndices 100b7e50, ItfGenAggregatePasIndex 100b8b10</summary>
    void merge(Tu x) {
        foreach (bool write in new[] { true, false }) {
            if (!write && x.kind == 0x12 && which(x) is 0x7a6 or 0x7a7 && x.kind == 0x12) continue; var L = (write ? x.dsts() : x.srcs()).Where(o => o.kind == 0xb).ToList(); if (L.Count < 2 || L.Any(o => (o.fl & 0x100) != 0)) continue;
            long total = L.Sum(o => m.u32(o.p + 0x24)), k = 0; var S = L.Select(o => m.u32(o.p + 0x24)).Distinct().Order().ToList(); foreach (var o in L) if (write) x.dropDst(o); else x.drop(o);
            for (long a = T(0xecd8); a != 0 && k == 0; a = m.u32(a)) if (m.u32(a + 0xc) == total && m.members(m.u32(a + 8)).SequenceEqual(S)) k = m.u32(a + 4);
            if (k == 0) { if (next(0xece4) + 1 == 0x100) set(0xece0, 0); long a = m.alloc(0x14), s = m.emptySet(0); foreach (long n in S) m.put(s, n); k = next(0xec48); m.w32(a, T(0xecd8)); m.w32(a + 4, k); m.w32(a + 8, s); m.w32(a + 0xc, total); set(0xecd8, a); m.put(T(0xecdc), k); } touches(x, write, k);
        }
    }

    // ---------------------------------------------------------------- the walk (05.7.1)
    Sy placed(long f) => m.sy(m.u32(own(f) + 8));
    void opens(Tu x, ref long pas) {
        if (Environment.GetEnvironmentVariable("PV_SCOPE") == "1") { string t = ""; for (long l = m.u32(x.p + 0x28); l != 0; l = m.u32(l)) { var v = placed(m.u32(l + 4)); t += v.no ? " (no symbol)" : $" v{v.id}:{v.size}:{v.b9:x}"; } Console.WriteLine($"scope at line {x.line}, next set {pas}:{t}"); }
        long L = 0; for (long l = m.u32(x.p + 0x28); l != 0; l = m.u32(l)) if (placed(m.u32(l + 4)) is { no: false } v && (v.b9 & 2) != 0) { long c = m.alloc(8); m.w32(c, L); m.w32(c + 4, v.p); L = c; } if (L == 0) return;
        long s = block(0xc); m.w32(s + 0x34, T(0xec44)); set(0xec44, s); for (long o = m.u32(scope[^1].sym + 0x38); o != 0; o = m.u32(o)) { long c = m.alloc(8); m.w32(c, L); m.w32(c + 4, m.u32(o + 4)); L = c; } m.w32(s + 0x38, L);
        scope.Add((s, pas)); m.put(T(0xec08), pas + 1); m.put(T(0xec04), pas + 2); pas += 3;
    }
    void closes(Tu x) { if (Environment.GetEnvironmentVariable("PV_SCOPE") == "1") Console.WriteLine($"scope end behind {Expr.show(x.prev, true)}"); for (long l = m.u32(x.p + 0x28); l != 0; l = m.u32(l)) if (placed(m.u32(l + 4)) is { no: false } v && (v.b9 & 2) != 0) { scope.RemoveAt(scope.Count - 1); return; } }
    /// <summary>ComputeReachesAndAliases 101ca080: the first worst number that was not used</summary>
    long walk() {
        scope.Add((T(0xec44), 7)); m.put(T(0xec08), 8); m.put(T(0xec04), 9); long pas = 10; if ((m.u32(m.func + 0xe4) & 0xa00000) != 0 && T(0xdb10) != 0 && T(0x1168c) != 0) throw new NotImplementedException("alias sets: a stack guard in a function with exceptions"); side = 3;
        foreach (var b in m.blocks().ToList()) {
            var at = reach[b.p].into.copy();
            var code_ = b.list().ToList(); for (int step = 0; step < code_.Count; step++) { var x = code_[step];
                if (!x.instr) { if (x.kind == 0x16 && x.op == OPEN) opens(x, ref pas); else if (x.kind == 0x16 && x.op == CLOSE) closes(x); continue; } m.line = x.line;
                if (x.op == COPY && leaf(x.dst) && record(x.dst.sym) is var r && r != 0 && !(data(r) && (m.u8(r + 0x3f) >> 1 & 7) == 1 && m.u32(r) == 0) && (m.u8(r + 0x36) & 8) != 0) throw new NotImplementedException("alias sets: a name for the debugger");
                if (x.op == 0x528 && !x.src.no && m.glob(0x103e5f30) != 0 && T(0xdd00) == 0) { if (x.src.kind == 2 && tracked(x.src.sym)) foreach (int d in arriving(x.src.sym, at).all()) m.put(T(0xec88), d); else if (tied(x.src)) { Sy one = x.src.sym; int p = 0; Bits? all = none_; variables(one, at, ref one, ref all, ref p); foreach (int d in all!.all()) m.put(T(0xec88), d); } }
                foreach (bool write in new[] { true, false }) {
                    side = write ? 1 : 2; for (var o = write ? x.dst : x.src; !o.no; o = o.next) {
                        if (o.kind is 5 or 6) {
                            if (o.@base.no) o.aset = scope[^1].pas; else o.aset = access(o, at, scope[^1].pas + (o.aset is 1 or 2 ? o.aset : 0), b);
                            if ((o.fl & 0x200) != 0) { if (o.aset < T(0xec68)) { m.hit("walk: nothing touches it"); if (T(0xec6c) == 0) set(0xec6c, next(0xec48)); o.aset = T(0xec6c); } else if (o.aset >= T(0xec2c)) { m.hit("walk: a second number"); int i = split.FindIndex(z => z.from == o.aset); if (i < 0) { split.Insert(0, (o.aset, next(0xec48))); i = 0; } o.aset = split[i].to; } }
                        }
                        if (o.kind is 2 or 5 or 6 && (o.fl & 0x100) != 0) { if (write) touches(x, false, T(0xec40)).fl |= 0x100; touches(x, true, T(0xec40)).fl |= 0x100; }
                    }
                }
                side = 3; if (x.kind == 0x14) { x = exceptions(x, at, b, out bool plain, out int gone); if (gone > 0) { if (step + gone >= code_.Count) throw new NotImplementedException("alias sets: a block that ends with the end of a state"); step += gone - 1; if (x == code_[^1]) step = code_.Count; } if (plain) effects(x, at, b); } else effects(x, at, b); foreach (var o in x.dsts()) if (number(o) is var n && n != 0) { foreach (var p in pieces(o.sym)) if (within(p, o.sym)) at.less(definitions(p)); at.add(n); } if (merged(x)) merge(x);
            }
        }
        if (MscGlobalCtorOpt.allowed(m)) { m.hit("alias sets: what earlier initializers do"); call(m.tu(T(0xf5f0)), new Bits((int)total + 1), 7, null); }
        return pas;
    }
    void effects(Tu x, Bits at, Bl b) {
        long pas = scope[^1].pas; if (x.kind == 0xe) { call(x, at, pas, b); if (!brings(x)) anything(x); return; } if (x.kind == 0x12) { intrinsic(x, at, b); return; } if (x.op == 0x528 && !calls_ && T(0xdb34) != 0) { m.hit("exceptions: a return is a barrier"); asynchronous(x, at, at_(inside_ + 0x3c, 0, 4)); return; }
        foreach (var d in x.dsts().ToList()) {
            long n = number(d); if (!tied(d) && (n == 0 || d.kind == 2 && chained(0xebe4).Any(g => fe(g) == fe(d.sym)))) foreach (var s in x.srcs()) outwards(s, at); if (n == 0) continue; var D = defs[n]; bool u = false;
            if (x.op == COPY && x.src.kind == 7 && x.src.val != 0) u = true;
            else { if (x.op == COPY && d.kind == 2 && restricted(d.sym)) joins(D.points, m.sy(m.u32(info(d.sym) + 0xc)).@base); foreach (var s in x.srcs()) { bool only = true, r = points(s, at, D, true, ref only); if (only && D.points.FirstOrDefault() is { } p && p.cls != 0xc) D.copied?.clear(); else if (r) u = true; } }
            if ((d.sym.ba & 0x10) != 0) foreach (var s in x.srcs()) outwards(s, at); if (u) unknown(D);
        }
    }
    void intrinsic(Tu x, Bits at, Bl b) {
        long pas = scope[^1].pas, how = does(x), k = which(x); anything(x); Tu src(int i) => x.srcs().Skip(i).First();
        if ((does(x, 1) & 2) != 0) foreach (var v in live.ToList()) if (v.@base == v && fe(v) != 0 && (v.b9 & 2) == 0 && v.cls is 4 or 5 && v.@base == v && fe(v) != 0 && (v.b9 & 2) == 0) { var d = m.make(2, 0x4fc, v.type); d.sym = v; x.appendDst(d); touches(x, false, number(fe(v))); }
        if ((how & 0x10000) != 0) assign(x, x.src, at); if ((how & 0x20000) != 0) assign(x, x.src.next, at); bool any = (how & 0x1000) != 0; long address(int i) => tied(src(i)) ? behind(src(i).sym.def.src, at, pas, b) : pas;
        foreach (var (bit, i) in new[] { (0x100L, 0), (0x200, 1), (0x400, 2), (0x20000000, 3) }) if ((how & bit) != 0) { if (any) outwards(src(i), at); else x.append(leafOf(address(i))); } bool all = (how & 0x2000) != 0;
        foreach (var (bit, i) in new[] { (0x800L, 0), (0x4000, 1), (0x8000, 2), (0x40000000, 3) }) if ((how & bit) != 0) { if (all) outwards(src(i), at); else x.appendDst(leafOf(address(i))); }
        if (any) x.append(leafOf(pas)); if (all) x.appendDst(leafOf(pas)); if ((how & 0x200000) != 0 || (does(x, 1) & 2) != 0) { set(0xec74, 1); foreach (var v in chained(0xebe8).ToList()) if (v.cls != 4) both(x, memory(v, at, pas, b, out _)); }
        bool hidden = m.u32(T(0xec34) + 0x38) != 0; long H = T(0xec3c);
        switch (k) {
            case 0x15f or 0x162 or 0x20e or 0x218 or 0x5d0: if (hidden) x.append(leafOf(H)); break;
            case 0x15e or 0x164 or 0x165 or (>= 0x16a and <= 0x170) or 0x172 or 0x173 or 0x219 or 0x325 or 0x61b or 0x688: if (hidden) { var y = leafOf(H); x.appendDst(y); x.append(y); } break;
            case 0xdb or 0x324 or 0x5f9: if (hidden) x.appendDst(leafOf(H)); break;
            case 0xdd: foreach (var s in x.srcs().Skip(1).ToList()) if (tied(s)) outwards(s, at); break;
            case 0x7a8 or 0x7a9 or 0xb66 or (>= 0xb6a and <= 0xb79): x.appendDst(leafOf(1)); x.append(leafOf(1)); set(0xebe0, 1); break;
            case 0x791: x.appendDst(leafOf(5)); break;
            case 0x17f or 0x7eb or 0x7ec: { var d = m.use(leafOf(1)); d.next = x.dst; x.dst = d; var s = m.use(leafOf(1)); s.next = x.src; x.src = s; set(0xebe0, 1); break; }
            case 0xbb3 or 0xbb4: x.append(leafOf(T(0xec40))); x.appendDst(leafOf(T(0xec40))); break;
            case 0xbb2: foreach (var s in x.srcs().ToList()) if (tied(s) && (s.sym.bb & 0x20) != 0) both(x, behind(s.sym.def.src, at, pas, b)); break;
            case 0xb94: unwinds(x, pas); break;
            case 0xba0: { bool only = true; if (number(x.dst) is var n && n != 0 && tied(x.src) && points(x.src.sym.def.src, at, defs[n], true, ref only)) { m.hit("intrinsic: `this` moved"); unknown(defs[n]); } break; }
            case 0x5fd: throw new NotImplementedException($"alias sets: intrinsic {k:x}");
        }
    }

    /// <summary>from EnumerateDefinitions to the end of the walk</summary>
    public void second() {
        objects(); set(0xec2c, T(0xec48)); total = enumerate(first); reaching(); set(0xec64, total); foreach (long f in new[] { 0xec58L, 0xec5c, 0xec6c }) set(f, 0); if (m.glob(0x103e5f30) != 0 && T(0xdd00) == 0) { foreach (long f in new[] { 0xec88L, 0xec94, 0xec98 }) set(f, m.emptySet(0)); set(0xec90, 3); }
        foreach (long f in new[] { 0xebf8L, 0xebfc, 0xec00, 0xecf8, 0xecfc }) set(f, m.emptySet(0)); worst = walk(); set(0xec60, worst);
    }
    internal static readonly ConditionalWeakTable<Mem, Interference> kept = [];
}

/// <summary>both parts, up to ComputeDefAliasesClosure 10052240</summary>
public static class InterferenceWalk {
    public const long at = 0x10052840; public const string until = "ComputeDefAliasesClosure"; public const bool chain = true;
    public static void run(Mem m) { var i = new Interference(m); i.begin(); i.second(); Interference.kept.AddOrUpdate(m, i); }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (long f in new[] { 0xec48L, 0xec50, 0xec60, 0xec64, 0xec68, 0xec6c, 0xec2c, 0xec74, 0xebe0, 0xece0, 0xece4 }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}: model {a.T(f):x}, real {b.T(f):x}";
        static string set(Mem m, long s) => string.Join(" ", m.members(s)); foreach (long f in new[] { 0xec04L, 0xec08, 0xec8c, 0xec88, 0xec94, 0xec98, 0xecf8, 0xebf8, 0xec00 }) if (set(a, a.T(f)) is var x && set(b, b.T(f)) is var y && x != y) yield return $"set T+{f:x}: model {x}, real {y}";
        static string name(Sy v) => v.cls is 0xc or 0xe ? $"s{v.cls:x}" : $"{v.id}"; static string list(Mem m, long at) { var L = new List<string>(); for (long n = m.u32(at); n != 0; n = m.u32(n)) L.Add(name(m.sy(m.u32(n + 4)))); return string.Join(" ", L); }
        if (!Interference.kept.TryGetValue(a, out var I)) yield break; long t = b.T(0xec28);
        for (int d = 1; d < I.total; d++) {
            var D = I.defs[d]; long e = t + 0x18 * d; string p = string.Join(" ", D.points.Select(name)), q = list(b, e + 4); if (p != q) yield return $"definition {d} points at: model {p}, real {q}";
            string c = D.copied is { } z ? string.Join(" ", z.all()) : "", r = b.u32(e + 8) is var s && s != 0 ? set(b, s) : ""; if (c != r) yield return $"definition {d} copied from: model {c}, real {r}"; if (D.outside != (b.u32(e + 0x14) != 0)) yield return $"definition {d} outside: model {D.outside}";
        }
        foreach (var (p, q) in a.symbols().Zip(b.symbols())) if (q.cls != 0x10 && p.b9 != q.b9) yield return $"symbol {q.id}: flags model {p.b9:x}, real {q.b9:x}";
        static IEnumerable<string> states(Mem b, long v) { for (long r = b.u32(b.u32(v + 0x38) + 8); r != 0; r = b.u32(r)) yield return $"{b.u32(r + 4)}{(b.u32(r + 0x14) & 1) switch { 1 => "p", _ => "" }}:{set(b, b.u32(r + 8))}"; }
        static string mine(IEnumerable<Interference.Rec> L) => string.Join(" | ", L.Select(r => $"{r.number}{(r.pointers ? "p" : "")}:{string.Join(" ", r.defs.all())}"));
        foreach (var (p, q) in a.symbols().Zip(b.symbols())) if (q.cls != 0x10 && (q.b9 & 8) != 0) { string x = I.states.TryGetValue(p.p, out var L) ? mine(L) : "", y = string.Join(" | ", states(b, q.p)); if (x != y) yield return $"states of {q.id}: model {x}, real {y}"; }
        if (b.T(0xec5c) != 0 || I.several.Count > 0) { string x = mine(I.several), y = b.T(0xec5c) == 0 ? "" : string.Join(" | ", states(b, b.T(0xec5c))); if (x != y) yield return $"several: model {x}, real {y}"; }
    }
}
