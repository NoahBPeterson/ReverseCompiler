using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>SsaSearchCmovs 1009bd50, 1009be20: which stores and loads stand alone behind a condition, so that a later pass could do them without the jump? The candidates are cells in a list at TLS+0x114bc:
/// +0 next, +4 the memory operand, +8 the block with the condition, +0xc number of the place (filled in by SsaOptRangeCheck), +0x10 1 = a load</summary>
public static class SsaSearchCmovs {
    public static void run(Mem m) {
        m.w32(m.tls + 0x114bc, 0);
        foreach (var b in m.blocks().ToList()) {
            var x = b.end.prev; if (!asks(x) || (x.bd & 8) != 0) continue; var w = b.to().Take(3).ToList(); if (w.Count != 2) continue;
            bool only(Bl from, Bl to) { var l = from.to().Take(2).ToList(); return l.Count == 1 && l[0].to == to; }
            Bl arm = w[0].to, join = w[1].to; if (!only(arm, join)) { (arm, join) = (join, arm); if (!only(arm, join)) continue; }
            if (b.next != arm || arm.next != join || x.src.no || x.label().no) continue;
            var c = arm.end.prev; if (!validate(arm, c)) continue; m.hit("cmov: an arm with one store or load"); cell(c.dst, 0); cell(c.src, 1);
            void cell(Tu o, long load) { if (o.kind != 6 || (o.fl & 0x2000) != 0) return; long p = m.alloc(0x14); m.w32(p, m.T(0x114bc)); m.w32(p + 4, o.p); m.w32(p + 8, b.p); m.w8(p + 0x10, load); m.w32(m.tls + 0x114bc, p); }
        }
    }
    /// <summary>a branch with a condition</summary>
    public static bool asks(Tu x) => x.kind == 0x11 && x.m.u32(x.p + 0x3c) != 0 || x.op == 0x54d;
    /// <summary>SsaValidateCmovBlock 1009bef0: the arm holds nothing but one copy from or to memory and what its address is calculated from, at most ten instructions</summary>
    public static bool validate(Bl arm, Tu c) {
        var m = c.m; if (c.op != 0x510 || c.dst.kind != 6 && c.src.kind != 6) return false;
        int n = 0; foreach (var x in arm.list()) if (x.instr) { m.w8(x.p + 0x24, 0); if (++n == 11) return false; }
        void needed(Tu x) { m.w8(x.p + 0x24, 1); foreach (var o in x.srcs()) if (Ssa.once(o) && (o.fl & 0x80) == 0) needed(o.sym.def); }             // SsaVisitExpressionTree 1019df60
        m.w8(c.p + 0x24, 1); foreach (var o in new[] { c.dst, c.src }) if (o.kind == 6) foreach (var r in new[] { o.@base, o.index }) if (Ssa.once(r)) needed(r.sym.def);
        return arm.list().All(x => !x.instr || x.kind == 0x16 || m.u8(x.p + 0x24) != 0);
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        string cells(Mem m) { var at = Ssa.places(m); var l = new List<string>(); for (long c = m.T(0x114bc); c != 0; c = m.u32(c)) l.Add($"{at.GetValueOrDefault(m.u32(c + 4), "?")}:{new Bl(m, m.u32(c + 8)).id}:{m.u8(c + 0x10)}"); return string.Join(" ", l); }
        foreach (string s in Flow.compare(a, b)) yield return s; if (cells(a) != cells(b)) yield return $"candidates: model {cells(a)}, real {cells(b)}";
    }
}

/// <summary>SsaOptimize 10065b40: one round of the optimizer that knows for every value where it was set. Every operand gets a link to the one that gives it its value (+0x18; +0x14 = number * 4 + what it is: 0 a use, 1 a value first
/// seen here, 2 a definition), joins get phis. With `memory` the places [i*size + x] take part too: a place whose value is known already is not read again, its value goes into one new variable of the compiler (SsaAliasedRewrite 10158960)</summary>
public sealed class Ssa(Mem m) {
    const long PHI = 0x529, RHO = 0x52a, COPY = 0x510, ENTER = 0x512, CONVERT = 0x514, ENTRY = 0x17;
    /// <summary>one value on the stack of a variable or place (SsaOptPushDefRename 1005dbf0)</summary>
    sealed class Rec { public required Bl b; public required Tu leaf; public bool live = true; public Rec? beside, below; }

    // ---------------------------------------------------------------- fields and questions
    public static Tu link(Tu o) => o.m.tu(o.m.u32(o.p + 0x18)); static void link(Tu o, Tu to) => o.m.w32(o.p + 0x18, to.p);
    static long what(Tu o) => o.m.u32(o.p + 0x14) & 3; static long num(Tu o) => o.m.u32(o.p + 0x14) >> 2; static void forget(Tu o) => o.m.w32(o.p + 0x14, 0);
    /// <summary>set by exactly one instruction</summary>
    public static bool once(Tu o) => !o.no && o.kind is 1 or 2 && !o.sym.def.no;
    /// <summary>a whole variable nobody has the address of</summary>
    static bool plain(Tu o) => o.kind == 1 || o.kind == 2 && o.sym.@base.part.no && o.sym.cls is >= 3 and <= 6 && !((o.sym.b9 & 2) != 0 && (o.sym.ba & 0x80) != 0);
    /// <summary>not the upper halves of the vector registers (RegAttrib bit 2)</summary>
    public static bool operand(Tu o) => o.kind is 2 or 5 or 6 || o.kind == 1 && !(o.phys is { no: false, cls: 1, id: >= 0x80 and <= 0x8f });
    /// <summary>does the instruction take part?</summary>
    public static bool takes(Tu x) {
        var m = x.m;
        if (!x.instr) return false; if (x.kind == 0x15) throw new NotImplementedException("SSA: inline assembler");
        if (x.op != 0x577 && (x.op is 0x547 or 0x54c or 0x54d or 0x54e || x.kind == 0x14 && x.op is not (0x56f or 0x571 or 0x573 or 0x574 or 0x583 or 0x58f))) return false;
        return !(m.T(0x114c8) != 0 && m.u8(x.p + 0x25) == 0x12);
    }
    /// <summary>SsaOptIsAliasedRenameCandidate 1005b4e0: a variable with parts, or a place [i*size + x]</summary>
    bool candidate(Tu o) {
        if (o.effect(true)) return false; if (o.kind == 2) return !o.sym.@base.part.no; if (o.kind != 6 || m.u8(m.tls + 0xf5b4) == 0) return false;
        var b = o.@base; if (!b.no && !o.index.no) return true; if (b.no) throw new NotImplementedException("SsaOptIsAliasedRenameCandidate: a place without a base");
        if (b.kind is not (1 or 2) || !plain(b)) return false; var d = link(b); if (d.no || what(d) != 2 || link(d).op != 0x52c) return false;
        var a = link(d).src; if (a.next.kind is 7 or 8 || !operand(a)) return false; d = link(a); return !d.no && what(d) == 2 && link(d).op == 0x52e;
    }

    // ---------------------------------------------------------------- equal places
    /// <summary>SsaCmpTupleTrees 1017be00</summary>
    bool same(Tu a, Tu b) {
        while (true) {
            if (a == b) return true; if (a.no || b.no || a.op != b.op || a.leaf != b.leaf) return false;
            if (a.leaf) {
                if (a.kind != b.kind) return false; if (once(a) && once(b)) { a = a.sym.def; b = b.sym.def; continue; } if (a.kind is not (5 or 6)) return sameLeaf(a, b);
                bool reg(Tu x, Tu y) => x.no == y.no && (x.no || same(x, y));
                return Leaves.compatible(m, a.type, b.type) && Expr.fields(m, a, b) && reg(a.@base, b.@base) && reg(a.index, b.index);
            }
            if (a.op is not (COPY or CONVERT or 0x52c or 0x52d or 0x52e)) return false;
            if (a.type != b.type && (Expr.signed(a.op) || !Leaves.compatible(m, a.type, b.type))) return false; if (a.op == CONVERT && a.src.size < a.size && a.src.type != b.src.type) return false;
            Tu s = a.dst, t = b.dst; for (; !s.no && !t.no; s = s.next, t = t.next) if (once(s) && once(t) ? s.kind != t.kind || !Leaves.compatible(m, s.type, t.type) : !sameLeaf(s, t)) return false; if (s.no != t.no) return false;
            for (s = a.src, t = b.src; !s.no && !t.no; s = s.next, t = t.next) if (!same(s, t)) return false; return s.no == t.no;
        }
    }
    /// <summary>SsaCmpOpLeafs 1017c150: two operands with the same value: their links or numbers say so</summary>
    static bool sameLeaf(Tu a, Tu b) {
        if (!operand(a) || !operand(b)) return a.cmp(b) == 0; Tu p = link(a), q = link(b); if (q == a || p == b) return true;
        bool alike(Tu x, Tu y) => x.kind == y.kind || x.kind == 7 || y.kind == 7;
        if (p.no || q.no) return num(a) != 0 && num(a) == num(b) && alike(a, b); return what(p) == what(q) && what(p) is 1 or 2 && num(p) == num(q) && alike(p, q);
    }

    // ---------------------------------------------------------------- numbers of variables and places
    long defs, vars, spots, consts; readonly List<long> table = [0];                   // TLS+0x114dc, +0x114a0, +0x1149c, +0x114a4; which variable or place a numbered operand is, +0x11488
    readonly Dictionary<(long, long), long> varOf = new(), partOf = new(); readonly List<(Tu leaf, long n)>[] rows = Enumerable.Range(0, 211).Select(_ => new List<(Tu, long)>()).ToArray(); readonly List<(Tu leaf, long n)> fixedOnes = [];
    /// <summary>SsaOptHshRegOrUnaliasedSym 101e5ce0</summary>
    long variable(Sy s) { if (parts) s = s.@base; if (!varOf.TryGetValue((s.id, s.cls), out long n)) varOf[(s.id, s.cls)] = n = ++vars; return n; }
    /// <summary>SsaOptHshLeaf 1005d820: the number of the variable, of the part of a variable, of the place or of the constant</summary>
    long number(Tu o) {
        if (plain(o)) return variable(o.kind == 2 || o.phys.no || o.phys.p == m.T(0xdf34) ? o.sym : o.phys);
        if (o.kind == 2) { if (!partOf.TryGetValue((o.sym.id, o.sym.cls), out long n)) partOf[(o.sym.id, o.sym.cls)] = n = ++spots; return n; }
        if (o.kind == 6) return place(o, true);
        foreach (var (e, n) in fixedOnes) if (e.kind == o.kind && same(o, e)) return n; fixedOnes.Add((o, ++consts)); return consts;
    }
    /// <summary>SsaOptHshIndir, SsaOptLookupIndir: places are looked for only among those with the same root</summary>
    long place(Tu o, bool enter) { var row = rows[bucket(o)]; for (int i = row.Count - 1; i >= 0; i--) if (same(o, row[i].leaf)) return row[i].n; if (!enter) return 0; row.Add((o, ++spots)); return spots; }
    /// <summary>SsaDetermineIndirBucket 1017c280, SsaOptBucketIndirBase 1017c2b0: what the address starts with, going down the first operands</summary>
    long bucket(Tu o) { var b = !o.@base.no ? o.@base : o.index; return (!b.no ? root(b) : !o.msym.no ? variable(o.msym) : Math.Abs(o.disp)) % 211; }
    long root(Tu o) {
        while (once(o) && o.sym.def.src is { no: false } a && a.kind is not (0xa or 0xb)) o = a;
        if (o.kind == 6) return bucket(o); if (!operand(o)) return number(o); var l = link(o); if (l.no) return what(o) == 0 ? number(o) : table[(int)num(o)];
        return table[(int)num(l.instr ? o : l)];
    }

    // ---------------------------------------------------------------- the stacks of known values
    Dictionary<long, List<Rec>> stacks = new(); readonly SortedSet<long> known = []; bool memory, joins, parts; Dictionary<long, List<Bl>> frontier = new(); Dictionary<long, SortedSet<long>> wanted = new(), wantedParts = new(); List<long>? mine;
    List<Rec> stack(long n) { if (!stacks.TryGetValue(n, out var l)) stacks[n] = l = []; return l; }
    Rec? top(long n) => stacks.TryGetValue(n, out var l) && l.Count > 0 ? l[^1] : null; Rec? now(long n) => top(n) is { live: true } r ? r : null;
    /// <summary>SsaOptPushDef 10158480: `o` gets a number of its own</summary>
    void define(Tu x, long c, Tu o, long n) { if (what(o) == 0) { table.Add(0); m.w32(o.p + 0x14, ++defs << 2 | c); if (c == 2) link(o, x); } table[(int)num(o)] = n; }
    /// <summary>SsaOptPushDefRename 1005dbf0: from here on `o` holds the value of the variable or place `n`</summary>
    void push(Tu x, long c, Tu o, long n, Bl b) { if (c == 1 && x.kind != ENTRY && !link(o).no && !(what(link(o)) == 2 && link(link(o)).op == PHI)) link(o, m.tu(0)); define(x, c, o, n); var r = new Rec { b = b, leaf = o }; if (parts && !memory) beside(r, top(n), o, x, n, b); stack(n).Add(r); known.Add(n); mine?.Add(n); }
    /// <summary>SsaOptKillReaching 100dc910: a call ends everything that is known, a write what it may touch</summary>
    void kill(Tu x) {
        if (x.kind == 0xe) { foreach (long n in known) if (now(n) is { } r) r.live = false; return; }
        foreach (var d in x.dsts()) if (d.kind is 6 or 0xb || d.kind == 2 && !plain(d)) foreach (long n in known) if (now(n) is { } r) { var o = r.leaf; if (o.kind == 7) o = stack(o.val).Last(q => q.leaf.kind != 7).leaf; if (d.meets(o)) r.live = false; }
    }
    static IEnumerable<Tu> parameters(Tu entry) { for (var o = entry.m.tu(entry.m.u32(entry.p + 0x2c)); !o.no; o = o.next) yield return o; }

    // ---------------------------------------------------------------- first walk: block by block
    /// <summary>SsaLoptRename 1005bb60 for variables or for memory</summary>
    void local() {
        foreach (var b in m.blocks()) {
            foreach (var x in b.list()) {
                if (x.kind == ENTRY) foreach (var o in parameters(x)) if (operand(o) && plain(o) != memory) push(x, 1, o, number(o), b);                                   // SsaLoptPushEntryTup 1005e540
                if (!takes(x)) continue; bool phi = x.op == PHI;
                if (memory) { if (!phi) { foreach (var o in x.srcs()) if (candidate(o)) read(x, o, b); if (x.kind is 0xc or 0xe) kill(x); } foreach (var o in x.dsts()) if (candidate(o)) { long n = number(o); link(o, x); push(x, 2, o, n, b); } }
                else if (!phi) variables(x, b);
            }
            // SsaOptEnd 10169a70, SsaInsertVirtualDominanceFrontier 10169cc0: nothing is known behind a block; where its values meet others a phi is wanted. Without joins nothing is forgotten, the values only leave the set, so that no write ends them
            if (parts && !memory) foreach (long n in known.ToList()) if (top(n) is { } r && what(r.leaf) != 1 && scalar(r.leaf) is var s && s.@base != s && !whole(s)) { m.hit("rho: at the end of a block"); rho(r.leaf, b.end, r, b); }      // SsaLoptTerminatePartials 1008eeb0
            if (joins) foreach (long n in known) if (top(n) is { } r) { if (r.b == b && !flags(r.leaf) && !once(r.leaf) && (memory || what(r.leaf) != 1)) want(b, n, memory && r.leaf.kind != 6 ? wantedParts : wanted); r.live = false; }
            known.Clear();
        }
        if (!memory && m.blocks().Any(b => b.from().Count() >= 500)) throw new NotImplementedException("SSA: a block with 500 ways in");
    }
    /// <summary>SsaLoptRenameInstrUnaliased</summary>
    void variables(Tu x, Bl b) { foreach (var o in x.srcs()) if (operand(o) && plain(o)) read(x, o, b); foreach (var o in x.dsts()) if (operand(o) && plain(o)) { long n = number(o); link(o, x); push(x, 2, o, n, b); } }
    void want(Bl b, long n, Dictionary<long, SortedSet<long>> where) { foreach (var f in frontier.GetValueOrDefault(b.p) ?? []) if (row(where, f).Add(n)) want(f, n, where); }
    static SortedSet<long> row(Dictionary<long, SortedSet<long>> where, Bl b) { if (!where.TryGetValue(b.p, out var s)) where[b.p] = s = []; return s; }
    /// <summary>SsaLoptRenameRval 1005d060</summary>
    void read(Tu x, Tu o, Bl b) {
        if (!link(o).no || what(o) != 0 || ignored(x, o)) return; if (o.kind == 6) foreach (var r in new[] { o.@base, o.index }) if (!r.no && candidate(r)) read(x, r, b);
        long n = number(o); if (now(n) is not { } v) { if (memory) push(x, 1, o, n, b); return; }
        if (memory && what(v.leaf) == 2 && link(v.leaf).op == PHI) push(x, 1, o, n, b); if (b.under(v.b)) { if ((parts && !memory ? reaching(v, o, x, b, n) : v) is { } r && b.under(r.b)) link(o, r.leaf); return; } if (what(o) != 1) push(x, 1, o, n, b);
    }

    // ---------------------------------------------------------------- a register and its parts (associate mode, TLS+0x114b8)
    // All parts of a register share one stack. A record keeps the parts that are valid beside it and the wider one it was written over
    /// <summary>SsaOptUnaliasedScalarSym 1008f580</summary>
    Sy scalar(Tu o) => o.kind == 2 || o.phys.no || o.phys.p == m.T(0xdf34) ? o.sym : o.phys;
    bool flags(Tu o) => o.kind == 1 && !o.phys.no && o.phys.cls == 1 && o.phys.@base.p == m.T(0x113f4) + 0x89e4;
    /// <summary>writing it sets the whole register</summary>
    static bool whole(Sy s) => s.cls == 1 && ((s.type >> 12 & 0x1f) is >= 1 and <= 4 && (s.type & 0xfff) > 3 || (s.type >> 12 & 0x1f) == 5 || (s.type >> 12 & 0x1f) is 0xc or 0xd or 0xe && (s.type & 0xfff) <= 0x10 && s.size == 0x80);
    static long end(Sy s) => Math.Min(s.off + s.size, s.@base.size);
    static bool covers(Sy a, Sy b) => a.off <= b.off && end(a) >= end(b) || a.id is > 0x10 and < 0x21 && a.@base == b;
    static bool touch(Sy a, Sy b) => a == b || a.off < b.off + b.size && b.off < a.off + a.size;
    /// <summary>SsaIgnoreSrcMd 1008f170: `or x, -1`, `xor x, x`, `sbb x, x`: the old value does not matter</summary>
    static bool ignored(Tu x, Tu o) {
        var a = x.src; if (a.no) return false; var b = a.next;
        if (x.op == 0x16d) return b is { no: false, kind: 7 } && o == a && (b.val == -1 || (x.type & 0xfff) == 4 && b.val == 0xffffffff || (x.type & 0xfff) == 2 && b.val == 0xffff);
        return x.op is 0x1ff or 0x21b or 0x2b5 or 0x2b6 or 0x2b7 or 0x3cc or 0x3e8 or 0x3e9 && a.kind == 1 && b is { no: false, kind: 1 } && number(a) == number(b) && (o == a || o == b);
        static long number(Tu r) => (r.phys.no ? r.sym : r.phys).id;
    }
    /// <summary>SsaOptMaintainAssociateSet 1005e060: what of the older values stays valid beside the new one, and which one lies below it. (Of two neighbours that both go, the second stays in the set: that is how the compiler does it.)</summary>
    void beside(Rec d, Rec? set, Tu o, Tu x, long n, Bl b) {
        var s = scalar(o); if (s.@base == s || whole(s) || s.@base.size <= s.size || set is null) return;
        Rec? last = null, first = set, cur = set;
        while (cur is not null) {
            var t = scalar(cur.leaf);
            if (covers(t, s)) { if (last is not null) last.beside = cur.beside; else first = cur.beside; d.below = covers(s, t) ? cur.below : cur; }
            else if (touch(s, t)) { m.hit("rho: in front of a part"); rho(o, x, first, b); d.below = top(n); first = null; break; }
            else for (var u = cur.below; u is not null; u = u.below) {
                var p = scalar(u.leaf); if (covers(p, s)) { d.below = u; break; }
                if (touch(s, p)) { m.hit("rho: in front of a part, below"); rho(o, x, first, b); d.below = top(n); first = null; cur = d; break; }
            }
            last = cur; cur = cur.beside;
        }
        d.beside = first;
    }
    /// <summary>SsaOptCheckAssociateDef 1005e290: the value a part reads; when only pieces of it are known, they are joined in front of the reader</summary>
    Rec? reaching(Rec v, Tu o, Tu x, Bl b, long n) {
        var s = scalar(o);
        for (var r = v; r is not null; r = r.beside) {
            var t = scalar(r.leaf); if (covers(t, s) || whole(t)) return r;
            if (!touch(t, s)) continue; if (x.op != RHO) { m.hit("rho: in front of a reader"); rho(o, x, v, b); return top(n); }
            if (r.below is { } u && covers(scalar(u.leaf), s)) return u;                        // the compiler walks on through the older parts, but looks at this first one every time
        }
        if (x.op == RHO) return null; m.hit("rho: nothing known of the part"); rho(o, x, v, v.b); return top(n);
    }
    /// <summary>SsaOptInsertRho 1008f3e0: whole register = rho(the parts beside each other, each with those below it, the whole register)</summary>
    void rho(Tu o, Tu at, Rec? from, Bl b) {
        var s = scalar(o).@base; Tu fresh(Tu q) { var c = m.copy(q); m.w32(c.p + 0x14, 0); m.w32(c.p + 0x18, 0); return c; }
        var d = m.reg(s.type, s); d.kind = o.kind; d.op = o.op; if (o.kind == 1 && !o.phys.no) d.phys = o.phys.@base; var src = new List<Tu>(); var met = new HashSet<long>();
        for (; from is not null; from = from.beside) { src.Add(fresh(from.leaf)); met.Add(scalar(from.leaf).id); for (var u = from.below; u is not null && met.Add(scalar(u.leaf).id); u = u.below) src.Add(fresh(u.leaf)); }
        if (!met.Contains(s.id)) src.Add(fresh(d)); var x = m.ins(RHO, s.type, d, at, [.. src]); x.line = 0; m.w32(x.p + 0x2c, b.p); variables(x, b);
    }

    // ---------------------------------------------------------------- second walk: along the ways
    readonly HashSet<long> seen = [];
    /// <summary>SsaGoptRename 1005ff00: both walks</summary>
    void rename(bool mem) {
        memory = mem; stacks = new(); known.Clear(); wanted = new(); wantedParts = new(); mine = null; local(); stacks = new(); known.Clear(); seen.Clear(); var first = m.blocks().First();
        foreach (var x in first.list()) if (x.kind == ENTRY) foreach (var o in parameters(x)) if (operand(o) && plain(o) != memory) { link(o, x); push(x, 1, o, table[(int)num(o)], first); }          // SsaGoptPushEntry 1005e650
        visit(first);
    }
    /// <summary>SsaGoptOptimize 1005bf80; SsaOptPop 10169490 takes back what the block made known</summary>
    void visit(Bl b) {
        seen.Add(b.p); var made = new List<long>(); mine = made; foreach (var x in b.list()) if (takes(x)) work(x, b);
        foreach (var w in b.to()) { bool fresh = !seen.Contains(w.to.p); mine = null; if (fresh) phis(w.to); if ((w.to.fl & 2) != 0) operands(w); if (fresh) visit(w.to); }
        for (int i = made.Count - 1; i >= 0; i--) { var l = stack(made[i]); l.RemoveAt(l.Count - 1); }
    }
    void work(Tu x, Bl b) {
        bool mineToo(Tu o) => o.kind != 2 || o.sym.def.no;
        if (x.op == PHI) { var d = x.dst; if (memory && plain(d)) return; link(d, x); push(x, 2, d, d.kind == 7 ? d.val : number(d), b); return; }
        if (!memory) {
            foreach (var o in x.srcs()) if (operand(o) && mineToo(o) && plain(o) && !ignored(x, o) && now(number(o)) is { } r && b.under(r.b)) { if ((parts ? reaching(r, o, x, b, number(o)) : r) is { } v && b.under(v.b)) link(o, v.leaf); forget(o); }
            foreach (var o in x.dsts()) if (operand(o) && mineToo(o) && plain(o)) push(x, 2, o, table[(int)num(o)], b); return;
        }
        foreach (var o in x.srcs()) if (mineToo(o) && candidate(o)) reach(x, o, b); kill(x); foreach (var o in x.dsts()) if (mineToo(o) && candidate(o)) push(x, 2, o, table[(int)num(o)], b);
    }
    /// <summary>SsaGoptRenameRval 1008f070: the value that reaches a place</summary>
    void reach(Tu x, Tu o, Bl b) {
        var l = link(o); if (!l.no && what(l) == 2) return; long n = table[(int)(l.no ? num(o) : num(l) != 0 ? num(l) : num(link(l)))];
        if (now(n) is not { } r || !b.under(r.b)) { if (!plain(o)) push(x, 1, o, n, b); return; }
        link(o, r.leaf); if (what(r.leaf) == 2 && link(r.leaf).op == PHI && !plain(o)) push(x, 1, o, n, b); else forget(o);
    }
    /// <summary>SsaGoptPageInPhis 100da750: at the first way into a join its phis are made. The phi of a place has constants for operands, the number of the place (SsaOptInstantiateHshNoPhi 10112580)</summary>
    void phis(Bl b) {
        int ways = b.from().Count(); if (ways < 2) return; Tu blank(Tu o) { var c = m.copy(o); m.w32(c.p + 0x14, 0); m.w32(c.p + 0x18, 0); return c; }
        void phi(long type, bool place, Func<Tu> leaf) {
            var at = b.first.next; while (at != b.end && at.kind == 0x1a) at = at.next; var x = m.ins(PHI, type, leaf(), at, Enumerable.Range(0, ways).Select(_ => leaf()).ToArray());
            m.w32(x.p + 0x2c, b.p); x.line = 0; if (place) x.bd |= 8; b.fl |= 2; if (x.dst.kind == 7) link(x.dst, x);
        }
        if (!memory) { foreach (long n in row(wanted, b)) if (top(n) is { } r) phi(r.leaf.type, false, () => blank(r.leaf)); return; }
        foreach (long n in known) if (now(n) is { } r) row(r.leaf.kind == 2 ? wantedParts : wanted, b).Add(n);
        foreach (long n in row(wanted, b)) if (now(n) is { } r && r.leaf.kind is 6 or 7) { var o = r.leaf; var from = link(o); phi(o.kind == 7 ? from.type : o.type, o.kind == 6 || (from.bd & 8) != 0, () => m.num(m.glob(0x103f3394), n)); }
        foreach (long n in row(wantedParts, b)) if (now(n) is { } r && r.leaf.kind is not (6 or 7)) phi(r.leaf.type, false, () => blank(r.leaf));
    }
    /// <summary>SsaGoptRenamePhis 1005d5c0: what comes in over this way</summary>
    void operands(Arc w) {
        int at = w.to.from().ToList().FindIndex(a => a.p == w.p);
        foreach (var x in w.to.list()) { if (x.kind == 0x1a) continue; if (x.op != PHI || memory && plain(x.dst)) break; if (now(x.dst.kind == 7 ? x.dst.val : number(x.dst)) is { } r) link(x.srcs().ElementAt(at), r.leaf); }
    }

    // ---------------------------------------------------------------- behind the walks
    /// <summary>SsaOptRangeCheck 1017b7f0: a place behind a condition that was written (for a load: or read) before in the same loop, on every way and without a call since, cannot fault (+0x3d bit 0)</summary>
    void ranges(long cells) {
        var B = m.blocks().ToList(); for (long c = cells; c != 0; c = m.u32(c)) m.w32(c + 0xc, place(m.tu(m.u32(c + 4)), true));
        HashSet<long> all(Bl b, bool set) => b.list().Where(x => x.instr).SelectMany(x => set ? x.dsts() : x.srcs()).Where(o => o.kind == 6).Select(o => place(o, false)).Where(n => n != 0).ToHashSet();
        var sets = B.ToDictionary(b => b.p, b => all(b, true)); var gets = B.ToDictionary(b => b.p, b => all(b, false));
        for (long c = cells; c != 0; c = m.u32(c)) {
            var o = m.tu(m.u32(c + 4)); var at = new Bl(m, m.u32(c + 8)); long n = m.u32(c + 0xc); bool load = m.u8(c + 0x10) != 0, safe = false;
            for (var b = at; !b.no && !safe && (b.fl & 0x10) == 0 && b.loop == at.loop; b = b.prev) safe = at.under(b) && (sets[b.p].Contains(n) || load && gets[b.p].Contains(n));
            if (safe) m.hit("cmov: the place cannot fault"); m.w8(o.p + 0x3d, m.u8(o.p + 0x3d) & ~1L | (safe ? 1L : 0));
        }
    }
    static bool useless(Tu phi) => phi.m.u8(phi.p + 0x24) != 0;
    IEnumerable<Tu> allPhis() => m.blocks().SelectMany(b => b.list().TakeWhile(x => x.kind == 0x1a || x.op == PHI).Where(x => x.op == PHI));
    /// <summary>SsaPartiallyAvailable 1008e6e0: a phi one of whose ways brings nothing is no value; what was to be taken from it has to be read again</summary>
    void available() {
        foreach (var x in allPhis()) if (x.srcs().Any(o => link(o).no)) m.w8(x.p + 0x24, 1);
        var been = new HashSet<long>(); webs(m.blocks().First());
        void webs(Bl b) {                                                                    // SsaMarkWebsOfUselessPhis 1008e770
            foreach (var x in b.list()) { if (x.kind == 0x1a) continue; if (x.op != PHI) break; if (!useless(x) && m.u8(x.p + 0x25) == 0) m.w8(x.p + (from(x, [new Bl(m, m.u32(x.p + 0x2c)).id]) ? 0x24 : 0x25), 1); }
            been.Add(b.p); foreach (var w in b.to()) if (!been.Contains(w.to.p)) webs(w.to);
        }
        bool from(Tu x, HashSet<long> met) => x.srcs().Any(o => { var l = link(o); return what(l) == 2 && link(l).op == PHI && web(link(l), met); });
        bool web(Tu x, HashSet<long> met) { if (useless(x)) return true; if (m.u8(x.p + 0x25) != 0 || !met.Add(new Bl(m, m.u32(x.p + 0x2c)).id) || !from(x, met)) return false; m.w8(x.p + 0x24, 1); return true; }          // SsaMarkWeb 1008e9e0
        void settle(Tu o, Tu phi) { if (useless(phi)) link(o, m.tu(0)); else forget(o); }                                          // SsaPotentialPRE 1008ee20
        foreach (var b in m.blocks().Reverse()) foreach (var x in b.list().Reverse()) {                                                 // SsaGoptPartial 1008eb30
            if (takes(x)) foreach (var o in x.srcs()) {
                if (!operand(o) && !(o.kind == 7 && x.op == PHI)) continue; var l = link(o);
                if (!l.no) { if (what(o) == 1) settle(o, link(l)); else { if (l.leaf && what(l) == 1 && !link(l).no && link(l).kind != ENTRY) settle(l, link(link(l))); if (what(link(o)) == 0) link(o, link(link(o))); } }
                l = link(o); if (!l.no && what(l) == 2 && link(l).op == PHI && useless(link(l))) link(o, m.tu(0));
            }
        }
        foreach (var x in allPhis().ToList()) if (useless(x)) x.remove(); else m.w8(x.p + 0x25, 0);                                    // SsaRemoveDeadPhis
    }
    /// <summary>SsaPostPass 1008e570: values first seen in an instruction link to it</summary>
    void post(bool mem) {
        available(); foreach (var x in m.list()) if (x.kind == ENTRY) { foreach (var o in parameters(x)) if (operand(o) && (mem || plain(o))) link(o, x); } else if (x.instr) foreach (var o in x.srcs()) if (operand(o) && what(o) == 1) link(o, x);
    }

    // ---------------------------------------------------------------- the place becomes a variable
    readonly Dictionary<long, Tu> homes = new();
    /// <summary>SsaAliasedRewrite 10158960: every read of a place whose value is known reads the variable of the place instead</summary>
    void rewrite() {
        foreach (var b in m.blocks()) for (var x = b.end.prev; x != b.first && x.op != PHI; x = x.prev)
            if (x.instr) for (var o = x.src; !o.no; o = o.next) if (o.kind == 6 && what(o) == 0 && !link(o).no && GrgIdentifyCandidates.register(m, o.type)) { m.hit("ssa: a place is not read again"); o = use(x, o, value(link(o))); }
    }
    /// <summary>SsaRewriteAliasedUse 1008d6f0</summary>
    Tu use(Tu x, Tu o, Tu v) { var c = m.copy(v); forget(c); link(c, v); if (x.op != PHI) m.recast(c, o.type); if (x.op == ENTER) x.op = COPY; return x.replace(o, c); }
    /// <summary>SsaRewriteAliasedDef 10158770, SsaDetermineRewrittenDef 10158800: the operand that sets the variable of the place where `p` gets its value: a phi, a load or a store</summary>
    Tu value(Tu p) {
        var x = link(p); long n = p.kind == 7 ? p.val : table[(int)num(p)], type = p.kind == 7 ? x.type : p.type; Tu v;
        if (homes.TryGetValue(n, out var home)) {
            bool is_(Tu o) => o.kind == 2 && o.sym == home.sym;
            if (x.op == PHI) { if (!x.dst.next.no) return x.dst; } else if (what(p) == 2) { if (x.op == COPY && is_(x.src)) return link(x.src); } else if (x.op is COPY or ENTER && is_(x.dst)) return x.dst;
            v = m.copy(home); v.type = type;
        } else homes[n] = v = m.variable(type);
        forget(v); link(v, m.tu(0)); long k = number(v);
        if (x.op == PHI) {                                                                                                  // SsaRewriteAliasedPhi 10158720
            m.hit("ssa: a phi gets a variable"); v = m.use(v); v.next = x.dst; x.dst = v; define(x, 2, v, k); foreach (var o in x.srcs().ToList()) use(x, o, value(link(o))); return v;
        }
        Tu copy() { var c = m.copy(v); forget(c); link(c, v); return c; }
        if (what(p) != 2) {                                                                                                  // SsaRewriteAliasedLoad 10158400: v = [m] in front
            m.hit("ssa: a load gets a variable"); long op = x.op == ENTER ? ENTER : COPY; x.replace(p, copy()); if (x.op == ENTER) x.op = COPY; var y = m.ins(op, type, v, x, p); link(p, y); define(y, 2, v, k); return y.dst;
        }
        if (forward(x, p, v, k)) return v; m.hit("ssa: a store gets a variable");                                             // SsaRewriteAliasedStore 101acf80: [m] = v behind
        define(x, 2, v, k); v = x.replaceDst(p, v); p.fl &= ~0x40L; var z = m.ins(COPY, p.type, p, m.tu(0), copy()); z.after(x); link(p, z); return v;
    }
    /// <summary>SsaRewriteAndStoreForward 101ad000: `if (c) [p] = b;` where [p] cannot fault: the arm only sets the variable, the store stands behind the join and is always done</summary>
    bool forward(Tu x, Tu p, Tu v, long k) {
        if ((m.u8(p.p + 0x3d) & 1) == 0) return false; var arm = m.blockOf(x); var ins = arm.from().Take(2).ToList(); var outs = arm.to().Take(2).ToList(); if (ins.Count != 1 || outs.Count != 1) return false;
        var a = x.src; if (x.op != COPY || !p.next.no || p.kind != 6 || !p.index.no || a.kind == 6 || a.next.no || !a.next.next.no || (a.next.fl & 0x80) == 0) return false;
        if (!SsaSearchCmovs.asks(ins[0].from.end.prev) || m.T(0x1073c) != 0 || !SsaSearchCmovs.validate(arm, x)) return false; m.hit("ssa: a store leaves its arm");
        x.drop(a); a.fl &= ~0x40L; var y = m.ins(COPY, v.type, v, m.tu(0), a); y.after(x); define(y, 2, v, k); x.cut();
        long n = table[(int)num(p)]; var s = outs[0].to; var phi = m.tu(0); var at = s.first.next; for (; at != s.end; at = at.next) if (at.op == PHI) { if (at.dsts().Take(2).Any(d => d.kind == 7 && d.val == n)) phi = at; } else if (at.instr) break;
        forget(p); link(p, m.tu(0)); if (phi.no) throw new NotImplementedException("SsaRewriteAndStoreForward: no phi of the place"); var f = phi.dst; if (f.kind == 7) f = value(f);
        var c = m.use(m.copy(f)); forget(c); link(c, f); c.next = x.src; x.src = c; x.before(at); if (once(p.@base)) m.moveTree(p.@base.sym.def, x); return true;
    }
    /// <summary>SsaOptimizeAliasedEnd 1016f160: memory is forgotten, its phis go</summary>
    void end() {
        foreach (var x in m.list().ToList()) {
            if (x.op == PHI) { if (!plain(x.dst)) { x.remove(); continue; } if (!x.dst.next.no) { x.dst.next = m.tu(0); continue; } }
            if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) if (operand(o) && !plain(o)) { forget(o); link(o, m.tu(0)); }
        }
    }

    /// <summary>in front of the vectorizer the links between places stay (second half of SsaOptimize): only what was first seen in an instruction is forgotten, with everything that links to it</summary>
    void keep() {
        var held = new List<Tu>(); foreach (var x in m.list().Reverse()) if (x.instr) foreach (var o in x.srcs()) { if (what(o) == 1) { held.Add(o); continue; } var l = link(o); if (!l.no && what(l) == 1 && !link(l).no && link(l).instr) link(o, m.tu(0)); }
        foreach (var o in held) { link(o, m.tu(0)); forget(o); } available();
    }

    // ---------------------------------------------------------------- the round
    public void round(bool mem, bool cleanup, long cells, bool vectorizer, bool associate = false) {
        parts = associate;
        FlowGraph.number(m); FlowGraph.dominators(m); ChainToHash.ssa(m); var B = m.blocks().ToList(); joins = B.Any(b => b.from().Skip(1).Any());                    // SsaOptInitialize 10084820
        foreach (var x in m.list()) { m.w32(x.p + 0x14, 0); foreach (var o in x.kind == ENTRY ? parameters(x) : x.instr ? x.srcs().Concat(x.dsts()) : []) { forget(o); link(o, m.tu(0)); } }
        frontiers(B); foreach (var b in B) b.fl &= ~2L;
        rename(false); if (mem) rename(true); if (cells != 0) ranges(cells);
        if (mem) { post(true); rewrite(); if (vectorizer) keep(); else end(); }
        if (cleanup) post(false); m.w32(m.tls + 0x114b8, associate ? 1 : 0); m.w32(m.tls + 0x114dc, defs); Uses.fill(m, defs);
    }
    /// <summary>SsaConstructIDF: the blocks where the reach of a block ends</summary>
    void frontiers(List<Bl> B) {
        foreach (var b in B) m.w32(b.p + 0x74, 0); frontier = new(); if (!joins) return; var depth = B.ToDictionary(b => b.p, b => B.Count(d => b.under(d)));
        var over = B.ToDictionary(b => b.p, b => B.Where(d => d != b && b.under(d)).OrderByDescending(d => depth[d.p]).FirstOrDefault()); foreach (var b in B) m.w32(b.p + 0x74, over[b.p]?.p ?? 0);
        foreach (var b in B) if (b.from().Skip(1).Any()) foreach (var a in b.from()) for (var r = a.from; r is not null && r != over[b.p]!; r = over[r.p]) { if (!frontier.TryGetValue(r.p, out var l)) frontier[r.p] = l = []; if (!l.Contains(b)) l.Add(b); if (r == B[0]) break; }
    }

    // ---------------------------------------------------------------- comparison
    static IEnumerable<Tu> leaves(Tu x) => x.kind == ENTRY ? parameters(x) : x.instr ? x.srcs().Concat(x.dsts()) : [];
    /// <summary>where every instruction and operand stands</summary>
    public static Dictionary<long, string> places(Mem m) { var d = new Dictionary<long, string>(); int i = 0; foreach (var x in m.list()) { d[x.p] = $"{i}"; int j = 0; foreach (var o in leaves(x)) d.TryAdd(o.p, $"{i}.{j++}"); i++; } return d; }
    /// <summary>is the mark "this place cannot fault" the same?</summary>
    public static IEnumerable<string> faults(Mem a, Mem b) { foreach (var (x, y) in a.list().Zip(b.list())) foreach (var (o, q) in leaves(x).Zip(leaves(y))) if (o.kind == 6 && q.kind == 6 && ((a.u8(o.p + 0x3d) ^ b.u8(q.p + 0x3d)) & 1) != 0) yield return $"cannot fault, {x.op:x}: real {b.u8(q.p + 0x3d) & 1}"; }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s; long over(Mem m, Bl c) => m.u32(c.p + 0x74) is var d && d == 0 ? -1 : new Bl(m, d).id;
        foreach (var (p, q) in a.blocks().Zip(b.blocks())) if (over(a, p) != over(b, q)) yield return $"block {p.id}: next dominator {over(a, p)}, real {over(b, q)}";
        if (b.T(0x114b8) != 0) foreach (string s in Uses.check(a, b)) yield return s; var A = places(a); var B = places(b); string to(Tu o, Dictionary<long, string> d) => link(o).no ? "-" : d.GetValueOrDefault(link(o).p, "?");
        foreach (var (x, y) in a.list().Zip(b.list())) foreach (var (o, q) in leaves(x).Zip(leaves(y))) {
            string at = $"{A.GetValueOrDefault(o.p)} ({x.op:x}, kind {o.kind})"; if (a.u32(o.p + 0x14) != b.u32(q.p + 0x14)) yield return $"number at {at}: model {num(o)}/{what(o)}, real {num(q)}/{what(q)}";
            if (to(o, A) != to(q, B)) yield return $"link at {at}: model {to(o, A)}, real {to(q, B)}"; if (o.kind == 6 && ((a.u8(o.p + 0x3d) ^ b.u8(q.p + 0x3d)) & 1) != 0) yield return $"cannot fault at {at}: real {b.u8(q.p + 0x3d) & 1}";
        }
    }
}

/// <summary>SsaOptimize as the compiler calls it: function, with memory, clean up, associate mode, candidates of SsaSearchCmovs, -, in front of the vectorizer</summary>
public static class SsaOptimize {
    public const long at = 0x10065b40;
    public static void run(Mem m) { new Ssa(m).round(m.arg[1] != 0, m.arg[2] != 0, m.arg[4] != 0 ? m.T(0x114bc) : 0, m.arg[6] != 0, m.arg[3] != 0); }
    public static IEnumerable<string> check(Mem a, Mem b) => Ssa.check(a, b).Concat(Uses.check(a, b));
}

/// <summary>SsaOptimizeEnd 10065d10, SsaColor 10178fe0: the phis go, the links too. Nothing is renamed</summary>
public static class SsaOptimizeEnd {
    public static void run(Mem m) {
        foreach (var x in m.list().ToList()) { if (x.op is 0x529 or 0x52a) { x.remove(); continue; } for (var o = x.kind == 0x17 ? m.tu(m.u32(x.p + 0x2c)) : m.tu(0); !o.no; o = o.next) m.w32(o.p + 0x18, 0); if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) m.w32(o.p + 0x18, 0); }
        foreach (var b in m.blocks()) b.fl &= ~2L;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
}
