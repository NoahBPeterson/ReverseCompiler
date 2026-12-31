using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>What becomes of a region that gets no register, or whose register is not worth it: its definition goes into the instructions that read it, or it works on a place in memory (ch16 16.37 to 16.47, 16.55)</summary>
public static class Without {
    static bool speed(Mem m) => m.T(0xdd08) != 0; static bool optimizing(Mem m) => m.T(0xdcf4) != 0; static List<Region> parts(Life L) => [.. NColBuildInfo.chain(L.m, L.p + 8).Select(c => new Region(L.m, c))]; static bool kept(Life L, long t) => L.m.u32(L.p + 0x24) is var s && s != 0 && L.m.has(s, t); static bool stored(Life L, long t) => L.m.has(L.m.u32(L.p + 0x20), t);
    /// <summary>NColFindAppearOnList 1009b0b0: the first operand of the value that has no register yet</summary>
    static Tu own(IEnumerable<Tu> L, Sy v) => L.First(o => o.kind == 1 && o.phys.no && o.sym.@base == v); static bool place(Tu o) => o.kind is 2 or 6; static bool whole(long type) => (type >> 12 & 0x1f) is 1 or 2 or 3 or 4;
    /// <summary>what a definition reads is read by instruction t from now on</summary>
    static void reads(Tu D, long t) { var m = D.m; foreach (var o in D.srcs().ToList()) if (o.kind == 1) Reader.insert(Life.of(o), t); else if (o.kind == 2) { long c = o.sym.@base.p + 0x40; m.w32(c, m.u32(c) + 1); } }

    /// <summary>NColFoldAwayRegion 1009aa20 (16.37): the definition goes into every instruction that uses the region</summary>
    public static void away(Region R, Life L, Tu D) {
        var m = L.m; var v = L.sym; R.fl |= 1; L.fl |= 1; foreach (long t in R.uses) { var x = Life.at(m, t); Fold.into(x, own(x.srcs(), v), D); L.forget(0x18, t); L.forget(0x1c, t); var S = D.srcs().ToList(); if (S.Find(o => o.kind == 2) is { } s) { long c = s.sym.@base.p + 0x40; m.w32(c, m.u32(c) + 1); } foreach (var o in S.Where(o => o.kind == 1)) Reader.insert(Life.of(o), t); } R.uses = [];
    }
    /// <summary>NColTryFoldUses 100ca3b0 (16.45): each use for itself gets the one definition that reaches it. True when nothing is left of the region</summary>
    public static bool each(Region R, Life L) {
        var m = L.m; var v = L.sym; long S = m.u32(L.p + 0x28); if (S == 0) { S = m.emptySet(8); m.w32(L.p + 0x28, S); foreach (long d in L.defs) if (Life.at(m, d) is var D && Fold.def(D) && !Again.open(m, d, whole(D.type)) && Fold.again(L, d)) m.put(S, d); } if (!m.members(S).Any()) return false;
        foreach (long u in R.uses) {
            if (kept(L, u)) continue; var f = Fetch.before(m, u); long d = Again.only(L, f, out _); if (d == 0 || !m.has(S, d)) continue; Tu D = Life.at(m, d), x = Life.at(m, u); if (Fold.cost(x, D, v, false) == Fold.NEVER || !Again.can(L, f, d) || !Life.find(x.dsts(), v).no) continue; m.hit("a use for itself takes in the definition");
            var U = R.uses; U.Remove(u); R.uses = U; Fold.into(x, own(x.srcs(), v), D); L.forget(0x1c, u); L.forget(0x18, u); if (R.first == u) { var E = R.defs; if (E.Count > 0) R.first = U.Count > 0 && U[0] < E[0] ? U[0] : E[0]; else if (U.Count > 0) R.first = U[0]; } reads(D, u);
        }
        return R.uses.Count == 0 && R.defs.Count == 0;
    }
    /// <summary>the operand becomes the home of the value; of a part, the part of the home</summary>
    internal static void home(Tu x, Tu o, Tu H, Sy v, bool target) { var m = x.m; var s = o.sym; var n = m.copy(H); n = target ? m.swapDst(x, o, n) : m.swapSrc(x, o, n); if (s == v) return; m.hit("a part of the home"); n.type = s.type; if (H.kind == 2) n.sym = m.part(H.sym, s.off, s.type, s.size); else n.disp += s.off; }
    /// <summary>Tuple::ChangeToSym 100ce350: a place of its own on the stack</summary>
    internal static void slot(Tu o) { var m = o.m; m.w32(o.p + 0x28, 0); m.w8(o.p + 0xc, 2); o.op = o.sym.cls is >= 3 and <= 6 ? 0x4fc : 0x4fd; }
    /// <summary>NColDoReplaceWithMem 101a5750 (16.46): every instruction works on the place in memory</summary>
    public static void memory(Region R, Sy v, Life L) {
        var m = L.m; var H = m.tu(m.u32(L.p + 0x30)); foreach (long t in R.defs) { var x = Life.at(m, t); var o = own(x.dsts(), v); if (H.no) slot(o); else home(x, o, H, v, true); L.fl |= 8; }
        foreach (long t in R.uses) { var x = Life.at(m, t); if (H.no) slot(own(x.srcs(), v)); else if (Grg.copy(x) && x.src.kind == 1 && place(x.dst) && x.dst.cmp(H) == 0) { m.hit("a store to the home goes"); Life.drop(m, t, false); } else home(x, own(x.srcs(), v), H, v, false); } R.fl |= 8;
    }
    /// <summary>NColDoLoadFold 101b3e30 (16.36) with NColCombineStoreRegion 10221590: the same with a known home. A load from there and a store to there go</summary>
    public static void load(Region R, Life L) {
        var m = L.m; var v = L.sym; var H = m.tu(m.u32(L.p + 0x30)); foreach (long d in R.defs) {
            var x = Life.at(m, d); if (Grg.copy(x) && x.dst.kind == 1 && place(x.src) && x.dst.next.no && x.src.cmp(H) == 0) { Life.drop(m, d, false); L.fl |= 8; continue; } home(x, own(x.dsts(), v), H, v, true); long t = d + 1; var y = x.next; for (; y.op == 0x577; y = y.next) t++;
            if (Grg.copy(y) && y.src.kind == 1 && place(y.dst) && y.dst.cmp(H) == 0 && !R.on(t)) for (long at = L.p + 8, c = m.u32(at); c != 0; at = c, c = m.u32(c)) if (new Region(m, c) is var Q && Q.defs.Count == 0 && Q.uses is [var u] && u == t) { m.hit("the store to the home joins the region"); m.w32(at, m.u32(c)); var U = R.uses; int i = U.FindIndex(z => z > t); U.Insert(i < 0 ? U.Count : i, t); R.uses = U; break; } L.fl |= 8;
        }
        foreach (long t in R.uses) { var x = Life.at(m, t); if (Grg.copy(x) && x.src.kind == 1 && place(x.dst) && x.dst.cmp(H) == 0) Life.drop(m, t, false); else home(x, own(x.srcs(), v), H, v, false); } R.fl |= 8;
    }
    /// <summary>NColIsFoldableSingleton 100cabf0 (16.39): is the register not worth it, because the region has hardly more than the load and the store?</summary>
    public static bool single(Region R, Life L) {
        var m = L.m; var w = R.life[0]; var v = L.sym; var H = m.tu(m.u32(L.p + 0x30)); if (!R.home(L)) return w[0] == w[1] && R.memory(v, m.u32(L.p + 0x24), H); var D = R.defs; var U = R.uses; if (D.Count > 1) return false;
        if ((L.fl & 0x80) != 0 && D.Count == 1 && U.Count == 1) { var x = Life.at(m, D[0]); if ((!Grg.copy(x) || x.dst.kind != 1 || !place(x.src) || !x.dst.next.no) && x != Life.at(m, U[0])) { m.hit("the slot of a parameter: the store stays"); return false; } }
        if (U.Count < 2 || w[0] == w[1]) return true; return U.Count == 2 && Life.at(m, U[1]) is var y && Grg.copy(y) && y.src.kind == 1 && place(y.dst) && y.dst.cmp(H) == 0;
    }
    /// <summary>NColUpdateRegisterUsage 10069e00 (16.109): the registers are taken, apart from those that are not worth it</summary>
    public static void settle(Life L) {
        var m = L.m; foreach (var R in parts(L)) {
            var r = R.register; if (r.no) continue; var W = R.life; long a = W[0][0], b = W[0][1]; if (optimizing(m) && (R.fl & 0x22) == 0 && (W.Count == 1 || R.defs.Count == 0 && W.All(w => w[0] == w[1])) && Life.block(m, a) == Life.block(m, b) && Life.at(m, a).instr && single(R, L) && (R.uses.Count > 0 || stored(L, R.defs[0]))) { m.hit("a register that is not worth it"); memory(R, L.sym, L); R.register = m.sy(0); L.fl |= 4; } else Free.use(r, R, L, false);
        }
    }
    /// <summary>NColCalcFixupCodeForLifetime 10069ad0 (16.41): a load, or the same calculation again? What is loaded has to be stored</summary>
    public static void fix(Life L) {
        var m = L.m; m.w32(L.p + 0x20, m.emptySet(8)); var P = parts(L); if ((L.fl & 0x20) != 0 || P.All(R => R.loads.Count == 0)) return; var D = L.defs; if (optimizing(m) && (L.fl & 8) == 0 && D.Count > 0) {
            long type = m.u32(L.sym.p) >> 12 & 0x1f; bool all = type is 1 or 2 or 3 or 4 or 6 or 7, some = false, others = false, mixed = false; void mark(Fetch f, long d) { m.w32(f.p + 0x1c, f.fl | 4); m.w32(f.p + 0x18, d); some = true; }
            if (D is [var one]) { if (Fold.again(L, one) && !Again.borrows(L, one)) { foreach (var R in P) foreach (var f in R.loads) if ((R.fl & 8) == 0 && Again.can(L, f, one)) mark(f, one); else others = true; mixed = Again.open(m, one, all); } }
            else foreach (var R in P) foreach (var f in R.loads) { if ((R.fl & 8) != 0) { others = true; continue; } Again.only(L, f, out var G); if (G.Count == 0 || !Fold.again(L, G[0]) || Again.borrows(L, G[0])) { others = true; continue; } bool good = true; foreach (long e in G) { if (!Again.can(L, f, e)) { good = false; break; } mixed |= Again.open(m, e, all); } if (good) mark(f, G[0]); else others = true; }
            if (some && others && mixed) { m.hit("no load is a calculation, because not all can be"); foreach (var R in P) foreach (var f in R.loads) m.w32(f.p + 0x1c, f.fl & ~4L); }
        }
        bool need = false; foreach (var R in P) foreach (var f in R.loads) {
                if ((f.fl & 4) == 0) { need = true; continue; } R.fl |= 2; L.fl |= 2; long d = m.u32(f.p + 0x18); Reader.components(L, f, d); var c = new Expr(m).clone(Life.at(m, d)); m.w32(f.p + 8, c.p); foreach (var o in c.srcs()) if (o.kind == 1 && !o.phys.no) m.w32(o.p + 0x28, 0); if (c.dst.kind == 2) Steal.register(c.dst);
            }
        if (need) Steal.stores(L);
    }
    /// <summary>NColHandleFolds 10199090 (16.38): the definitions of folded regions. One that is stored nevertheless gets a region of its own, the others read nothing any more</summary>
    public static void folds(Life L) {
        var m = L.m; long was = 0; for (long c = m.u32(L.p + 8); c != 0; c = m.u32(c)) {
            var R = new Region(m, c); var D = R.defs; long stay = c; if (D.Count > 0 && (R.fl & 1) != 0) {
                Region? N = null; List<long[]> W = []; foreach (long d in D) {
                    if (!stored(L, d)) { foreach (var o in Life.at(m, d).srcs().Where(o => o.kind == 1).ToList()) Life.of(o).unuse(d); continue; }
                    if (N is null) { if (R.uses.Count == 0) { R.fl = 0; stay = was; N = R; m.w32(was == 0 ? L.p + 8 : was, m.u32(c)); } else N = Region.fresh(m); N.first = 0xffffffff; N.last = 0; } W.Add([d, d]); N.first = Math.Min(N.first, d); N.last = Math.Max(N.last, d);
                }
                if (N is not null) { m.hit("a stored definition of a folded region"); N.life = W; if (N.p != R.p) { N.defs = D; R.defs = []; } Process.region(L, N, 0, 0, m.tu(0), false); N.next = m.u32(L.p + 8); L.fl |= 0x100; m.w32(L.p + 8, N.p); }
            }
            was = stay;
        }
    }
    /// <summary>NColFoldRecalcs 100ca6f0 (16.42): a calculation that is repeated in front of the region goes into its users when that is no more work</summary>
    public static void again(Life L) {
        var m = L.m; var v = L.sym; foreach (var R in parts(L)) {
            if (R.register.no) continue; var E = R.defs; var F = R.loads; long d; Tu D; if (E.Count == 0) { if ((R.fl & 2) == 0 || (F[0].fl & 4) == 0) continue; d = m.u32(F[0].p + 0x18); if (F.Any(f => (f.fl & 4) == 0 || m.u32(f.p + 0x18) != d)) continue; D = m.tu(m.u32(F[0].p + 8)); if (!Fold.def(D)) continue; }
            else { d = E[0]; if (E.Count > 1 || F.Count > 0 || stored(L, d)) continue; D = Life.at(m, d); if (!Fold.def(D) || !Fold.again(L, d)) continue; } var U = R.uses; if (!U.All(u => !kept(L, u) && Fold.cost(Life.at(m, u), D, v, false) != Fold.NEVER && Again.can(L, Fetch.before(m, u), d))) continue;
            long w(long t) => speed(m) ? 1L << (int)(m.u32(m.T(0xf674) + t * 4) & 0x1f) : 1; if ((E.Count == 0 ? F.Sum(f => w(f.at)) : w(d)) < U.Sum(w)) continue; m.hit("a repeated calculation goes into its users"); foreach (var f in F) if ((f.fl & 0xb) == 0) Reader.dummies(Life.at(m, f.at), D, f.at); away(R, L, D); m.w32(R.p + 0x20, 0); R.register = m.sy(0);
        }
    }
}

/// <summary>One lifetime gets its registers (ch16 16.31, 16.35)</summary>
public static class Process {
    static bool speed(Mem m) => m.T(0xdd08) != 0; static bool optimizing(Mem m) => m.T(0xdcf4) != 0; static long twice(Mem m, long t) => m.u32(m.T(0xf674) + t * 4) * 2 & 0x1f;
    /// <summary>NColSplitRegion 10222880: the part from t on is a region of its own, the next one</summary>
    static Region split(Region R, long t) {
        var m = R.m; m.hit("no register can do it all: the region is cut in two"); var N = Region.fresh(m); List<long[]> A = [], B = []; foreach (var w in R.life) if (w[1] < t) A.Add(w); else if (w[0] < t) { A.Add([w[0], t - 1]); B.Add([t, w[1]]); } else B.Add(w); R.life = A; N.life = B;
        N.defs = [.. R.defs.Where(d => d >= t)]; N.uses = [.. R.uses.Where(u => u >= t)]; R.defs = [.. R.defs.Where(d => d < t)]; R.uses = [.. R.uses.Where(u => u < t)]; R.bounds(); N.bounds(); N.next = R.next; R.next = N.p; return N;
    }
    /// <summary>NColSelectPhysregToMakeAvail 10222580: the register that is needed last; `to` = until where it is taken</summary>
    static Sy select(Sy v, long a, long b, long S, out long to) {
        var m = v.m; var end = Life.at(m, b).next; to = a; long t = a; Sy reg(long n) => m.sy(m.T(0x113f4) + n * 100); int left = m.members(S).Count(); for (var x = Life.at(m, a); x != end; x = x.next, t++) {
            if (!x.instr) { if (x.kind == 0x19) break; continue; } bool here = false; foreach (var o in x.srcs().Concat(x.dsts())) {
                IEnumerable<Sy> P = []; if (o.kind == 1) { var r = o.phys; if (r.no) { if (o.sym.@base == v) { here = true; continue; } r = Again.register(Life.of(o), t); } if (!r.no) P = Free.parts(r); } else if (o.kind == 0xa) P = m.members(m.u32(o.p + 0x24)).ToList().SelectMany(n => { var L = new List<Sy>(); for (var s = reg(n).@base; !s.no; s = s.part) L.Add(s); return L; });
                foreach (var s in P) if (m.has(S, s.id)) { m.take(S, s.id); if (--left == 0) return s; }
            }
            if (here) to = t; if (x.kind is 0x11 or 0x13) break;
        }
        long I = m.T(0xf688), used = I == 0 ? 0 : m.u32(I + to * 4); return reg(used == 0 ? m.members(S).First() : m.members(S).FirstOrDefault(n => !m.has(used, n), m.members(S).First()));
    }
    /// <summary>NColMakePhysregAvail 10222350: a register is taken from whoever has it, for one short stretch; it is stored in front and loaded behind (list at T+0xf660)</summary>
    static Sy force(Sy v, Region R, long S) {
        var m = v.m; m.hit("a register is taken by force"); long a = R.first, b = Math.Min(R.last, R.life[0][1]); var r = select(v, a, b, S, out long t); long c = m.alloc(0x10); bool vector = r.cls == 5 || (r.type >> 12 & 0x1f) is 0xc or 0xd or 0xe && (r.type & 0xfff) <= 0x10;
        m.w32(c + 0xc, t); m.w32(c + 8, a); m.w32(c + 4, vector ? r.p : r.@base.p); m.w32(c, m.T(0xf660)); m.w32(m.tls + 0xf660, c); if (Life.at(m, t).kind is 0x11 or 0x13) m.w32(m.tls + 0xf694, 1); Piece.write(m, 0xf668, [new Piece(a, t, false, a, t, 1)]); return r;
    }
    /// <summary>NColLastAppearInBlock 101b0950</summary>
    static long last(Region R, long b) => R.defs.Concat(R.uses).Where(t => Life.block(R.m, t) == b).DefaultIfEmpty(0).Max();
    /// <summary>NColMdSpecialRegBenefit 10222b80: `op al, constant` is a byte shorter</summary>
    static int al(Tu x, Sy v) => x.src is var o && !o.no && o.kind == 1 && o.sym.@base == v && x.op is 3 or 0xa or 0x32 or 0x16d or 0x29e or 0x2a4 or 0x2b5 && !Fold.other(x, x.src).no ? 1 : 0;

    /// <summary>NColProcessCandidateRegion 10068680 (16.35): a register for one region, or whatever costs less. The answer is the region that comes next</summary>
    public static long region(Life L, Region R, long next, long costs, Tu D, bool reg) {
        var m = L.m; var v = L.sym; long at = m.alloc(4), bad = m.alloc(4), S = Pick.usable(R, v, at, bad); while (!m.members(S).Any()) { next = split(R, m.u32(bad)).p; S = Pick.usable(R, v, at, bad); } var head = m.sy(m.u32(at));
        if (next == 0 && m.u32(L.p + 8) == 0) for (long c = m.T(0xf6dc); c != 0; c = m.u32(c)) { var q = m.sy(m.u32(c + 8)); if (!m.has(S, q.id) || Pick.wishes(head).Contains(q)) continue; m.hit("a lent register is wished for"); m.w32(q.p + 0x34, head.p); m.w32(q.p + 0x38, m.u32(m.u32(c + 4) + 8)); head = q; }
        long s = R.life[0][0], e = R.life[^1][1]; int gain = 0, n = 0, w = 0; bool all = false; if (costs != 0 && R.uses.Count > 0 && (L.fl & 8) == 0 && !Again.borrows(L, 0)) { if (speed(m)) w = (int)twice(m, L.defs[0]); n = Math.Max(1, R.defs.Count); gain = (int)Again.uses(m, costs, s, e, reg ? L : null, out all); }
        var r = Pick.choose(L, R, S, s, e, head, out bool full, out var P); if (NColor.look?.teach is { } teach) { var W0 = R.life; var q = teach(L, R, r, x => Free.first(x, s, e) is var c && c != 0 && Pick.covered(W0, c, L, x)); if (q != r) (r, full, P) = (q, true, []); } long count = P.Count; if (!full) Piece.write(m, 0xf668, P); R.gain = 0x7fffffff; if (all) {
            if (full && !speed(m)) { if (Pick.wishes(head).Contains(r) && Life.at(m, m.u32(r.p + 0x38)).op == 0x13b) gain += 2; if (r.id == 0x31) foreach (long u in R.uses) gain += al(Life.at(m, u), v); }
            int price = unchecked(((int)Fold.price(D) << w) * n); if (price >= gain) { Without.away(R, L, D); return next; } R.gain = gain - price;
        }
        bool forced = false; if (r.no) {
            if (all) { Without.away(R, L, D); return next; } if (optimizing(m) && (L.fl & 8) == 0 && Without.each(R, L)) return next; if (R.home(L)) { Steal.loads(L, R, m.sy(0), 0); Without.load(R, L); L.fl |= 4; return next; }
            if (R.memory(v, m.u32(L.p + 0x24), m.tu(m.u32(L.p + 0x30)))) { Steal.loads(L, R, m.sy(0), 0); Without.memory(R, v, L); L.fl |= 4; return next; }
            long a = R.first; r = Steal.improve(L, R, S, a, last(R, Life.block(m, a)), true, out count); if (r.no) r = Steal.improve(L, R, S, a, a, true, out count); if (r.no) { r = force(v, R, S); count = 1; forced = true; } var F = Piece.read(m, 0xf668, 1)[0]; full = R.life is [var z] && z[0] == F.from && z[1] == F.to;
        }
        if (full) { R.from = s; R.to = e; }
        else {
            if (!all && Split.poor(R, Piece.read(m, 0xf668, count), s, e) is var (a, b)) { var q = Steal.improve(L, R, S, a, b, false, out long k); if (!q.no) { r = q; count = k; } } next = Split.part(L, R, next, count); R.from = R.life[0][0]; R.to = R.life[^1][1];
        }
        bool simple = full && m.u32(L.p + 8) == 0 && next == 0; if (simple) { m.w32(R.p + 0x20, m.u32(L.p + 0x34)); L.fl |= 0x20; } else Steal.loads(L, R, r, next);
        if (optimizing(m) && !simple && all && (!D.srcs().Any(o => o.kind is 2 or 6) || !speed(m) || R.uses.Count == 1)) {
            int k = R.loads.Select(f => f.at).Concat(R.defs).Sum(t => speed(m) ? 1 << (int)twice(m, t) : 1), sum = R.life.Sum(z => (int)Again.uses(m, costs, z[0], z[1], null, out _)), price = (int)Fold.price(D) * k; if (sum <= price) { m.hit("with the loads the register is not worth it"); m.w32(R.p + 0x20, 0); Without.away(R, L, D); return next; } R.gain = sum - price;
        }
        if (forced) R.fl |= 0x20; R.register = r; return next;
    }
    /// <summary>NColProcessCandidate 10068300 (16.31)</summary>
    public static void run(Life L) {
        var m = L.m; var v = L.sym; var E = L.defs; var D = E.Count == 0 ? m.tu(0) : Life.at(m, E[0]); long costs = 0, kept = m.u32(L.p + 0x24); bool reg = false; if (optimizing(m) && !D.no) {
            if (E.Count > 1) L.fl |= 0x40; bool good = false; if (Fold.def(D) && Fold.again(L, 0)) { reg = D.srcs().Any(o => o.kind == 1); good = true; var U = L.uses; for (int i = U.Count - 1; i >= 0; i--) { long c = m.alloc(0xc), k = kept != 0 && m.has(kept, U[i]) ? Fold.NEVER : Fold.cost(Life.at(m, U[i]), D, v, false); if (k == Fold.NEVER) good = false; m.w32(c, costs); m.w32(c + 4, U[i]); m.w32(c + 8, k); costs = c; } }
            if (!good) NColCheckCanUseLoadedMemOpr.go(L);
        }
        m.w32(m.tls + 0xf6dc, optimizing(m) ? Free.copies(L) : 0); var R = Region.fresh(m); R.life = L.life; R.defs = L.defs; R.uses = L.uses; R.first = L.first; R.last = L.last;
        while (true) { long next = region(L, R, R.next, costs, D, reg); R.next = m.u32(L.p + 8); m.w32(L.p + 8, R.p); if (next == 0) break; R = new(m, next); }
        Without.fix(L); if ((L.fl & 1) != 0) Without.folds(L); if ((L.fl & 0x42) == 0x42) Without.again(L); Without.settle(L);
        long n = m.u32(L.p + 0x3c); if (n != 0) { long a = m.u32(n), b = m.u32(n + 4); if (a != 0) m.w32(a + 4, b); m.w32(b == 0 ? m.T(0xf6a0) + m.u32(L.partner + 0x20) * 4 : b, a); } Steal.back(m); L.fl |= 0x100;
    }
    public static IEnumerable<string> all(Mem a, Mem b) => Steal.all(a, b);
}
public static class NColProcessCandidateRegion {
    public static IEnumerable<string> check(Mem a, Mem b) { string T(Mem m) => m.answer == 0 ? "none" : new Region(m, m.answer).text(); string Q(Mem m) => new Region(m, a.arg[1]).text(); if (T(a) != T(b)) yield return $"next region: model {T(a)}, real {T(b)}"; if (Q(a) != Q(b)) yield return $"region: model {Q(a)}, real {Q(b)}"; foreach (string s in Steal.all(a, b)) yield return s; }
    public static void run(Mem m) => m.answer = Process.region(new(m, m.arg[0]), new(m, m.arg[1]), m.arg[2], m.arg[3], m.tu(m.arg[4]), m.arg[5] != 0);
}
public static class NColProcessCandidate { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Process.run(new(m, m.arg[0])); }
public static class NColTryFoldUses { public static IEnumerable<string> check(Mem a, Mem b) { if (a.answer != b.answer) yield return $"nothing left: model {a.answer}, real {b.answer}"; if (new Region(a, a.arg[0]).text() is var x && new Region(b, a.arg[0]).text() is var y && x != y) yield return $"region: model {x}, real {y}"; foreach (string s in Steal.all(a, b)) yield return s; } public static void run(Mem m) => m.answer = Without.each(new(m, m.arg[0]), new(m, m.arg[1])) ? 1 : 0; }
public static class NColFoldAwayRegion { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Without.away(new(m, m.arg[0]), new(m, m.arg[1]), m.tu(m.arg[2])); }
public static class NColDoReplaceWithMem { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Without.memory(new(m, m.arg[0]), m.sy(m.arg[1]), new(m, m.arg[2])); }
public static class NColDoLoadFold { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Without.load(new(m, m.arg[0]), new(m, m.arg[1])); }
public static class NColIsFoldableSingleton { public static long run(Mem m) => Without.single(new(m, m.arg[0]), new(m, m.arg[1])) ? 1 : 0; }
public static class NColUpdateRegisterUsage { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Without.settle(new(m, m.arg[0])); }
public static class NColCalcFixupCodeForLifetime { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Without.fix(new(m, m.arg[0])); }
public static class NColHandleFolds { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Without.folds(new(m, m.arg[0])); }
public static class NColFoldRecalcs { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Without.again(new(m, m.arg[0])); }
