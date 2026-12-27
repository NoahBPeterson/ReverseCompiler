using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>what the unroller does to every loop before it asks whether unrolling pays (with /O1 too): a counter of 4 bytes that is used in addresses gets a second variable of 8 bytes that is stepped along with it, its twin, and the conversion in
/// every round goes. The same way a shift `1 << i` becomes a bit that is rotated along (actions 1 to 4: a bit of 1, 2, 4, 8 bytes).
/// The twins stand in two tables of 64 chains (TLS+0xf0dc by the number of the value, TLS+0xf1dc by the variable), and in the set TLS+0xf2dc when their start stands in front of a loop</summary>
public sealed class Twins(Mem m, Lp l) {
    const long COPY = 0x510, CONVERT = 0x514, NEG = 0x516, PHI = 0x529, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, COMPARE = 0x53d, ARGUMENT = 0x50d, INTRINSIC = 0x553;
    readonly Tu none = m.tu(0);
    public long wide => m.glob(0x103e7fc4);
    static long number(Tu o) => o.m.u32(o.p + 0x14) >> 2; static Tu link(Tu o) => Ssa.link(o);
    static void tie(Tu o, Tu to) { o.m.w32(o.p + 0x14, o.m.u32(o.p + 0x14) & ~3L); o.m.w32(o.p + 0x18, to.p); }
    void define(Tu d, Tu x) { long n = m.T(0x114dc) + 1; m.w32(m.tls + 0x114dc, n); m.w32(d.p + 0x14, n << 2 | 2); m.w32(d.p + 0x18, x.p); }
    static bool leaf(Tu o) => o.kind is 2 or 5 or 6 || o.kind == 1 && !(o.phys is { no: false, cls: 1 } r && r.id is >= 0x80 and <= 0x8f);
    static bool constant(Tu o) => o.kind is 7 or 8;
    static bool whole(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4;
    Bl home(Tu x) => new(m, m.u32(x.p + 0x2c)); static void put(Tu x, Bl b) => x.m.w32(x.p + 0x2c, b.p);
    /// <summary>the block in front of the loop's landing block</summary>
    public Bl front => new List<Arc>(l.pad.from())[0].from;
    /// <summary>LurIsInstrInLoop 1004abf0: in this loop or in one inside it</summary>
    public bool inside(Tu x) { if (x.kind == 0x17) return false; for (var q = home(x).loop; !q.no; q = q.parent) if (q == l) return true; return false; }
    /// <summary>an operand's definition, when the compiler looks for one: the instruction</summary>
    static Tu setter(Tu o) { if (o.no || !leaf(o)) return o.m.tu(0); var d = link(o); return d.no ? d : link(d); }

    // ---------------------------------------------------------------- the tables
    static bool equal(Sy a, Sy b) => a == b || a.cls is not (1 or 3 or 0xd) && b.cls is not (1 or 3 or 0xd) && a.size == b.size && a.@base == b.@base && a.off == b.off && Leaves.compatible(a.m, a.type, b.type);
    /// <summary>LurFindInIvHash 1004ad50. A start that stands in front of another loop has to be seen from here: else it moves up to a block that goes in front of both</summary>
    public Tu find(Tu old, Bl at, bool seen, long action) {
        long n = number(old); for (long c = m.u32(m.tls + 0xf0dc + (n & 63) * 4); c != 0; c = m.u32(c + 0x10)) if (m.u32(c + 4) == n && m.u32(c + 8) == action) {
            var twin = m.tu(m.u32(c)); var D = link(twin); if (!seen || D.no) return twin; var b = home(D); if (!m.has(m.T(0xf2dc), number(D.dst)) || at.under(b)) return twin;
            do b = new(m, m.u32(b.p + 0x74)); while (!at.under(b)); if (!at.under(m.blockOf(link(old)))) { m.hit("a twin that cannot be seen from here"); return none; } m.hit("the start of a twin moves up"); move(D, place(b).next, b); return twin;
        }
        return none;
    }
    /// <summary>LurSduMoveTreeBefore 101aa3a0</summary>
    void move(Tu x, Tu at, Bl b) { x.cut(); x.before(at); put(x, b); foreach (var o in x.srcs().ToList()) if (Ssa.once(o)) move(o.sym.def, x, b); }
    /// <summary>LurAddToIvHash 1008f280, LurFindInIvRenameHash 1008f5d0: all values of one variable share one new variable, a temporary gets one of its own. `held`: marked as used, so that the next one to take it gets a copy</summary>
    public Tu add(Tu old, bool held, long type, long action) {
        Tu twin; if (Ssa.once(old)) { var t = m.temp(type); twin = m.reg(type, t); m.w32(twin.p + 0x28, t.p); }
        else {
            var s = old.sym; long at = m.tls + 0xf1dc + (s.@base.p >> 3 & 63) * 4; Sy? v = null; for (long c = m.u32(at); c != 0 && v is null; c = m.u32(c + 8)) if (m.u32(c + 0xc) == action && equal(s, new Sy(m, m.u32(c)))) v = new(m, m.u32(c + 4));
            if (v is null) { v = m.temp(type); Promoted.variable(m, v, true); long c = m.alloc(0x10); m.w32(c, s.p); m.w32(c + 4, v.p); m.w32(c + 8, m.u32(at)); m.w32(c + 0xc, action); m.w32(at, c); }
            twin = m.make(2, 0x4fc, type); twin.sym = v;
        }
        define(twin, none); if (held) twin.fl |= 0x40; long n = number(old), f = m.tls + 0xf0dc + (n & 63) * 4, e = m.alloc(0x14); m.w32(e, twin.p); m.w32(e + 4, n); m.w32(e + 8, action); m.w32(e + 0xc, old.sym.p); m.w32(e + 0x10, m.u32(f)); m.w32(f, e); return twin;
    }
    /// <summary>LurSetIvHashVisited 1004b0f0</summary>
    public void mark(bool on) { for (long i = 0; i < 64; i++) for (long c = m.u32(m.tls + 0xf0dc + i * 4); c != 0; c = m.u32(c + 0x10)) { long s = m.u32(c + 0xc); m.w8(s + 0xa, m.u8(s + 0xa) & ~2L | (on ? 2L : 0)); } }
    /// <summary>LurFindIvWidenInsertionPoint 1019bb80: new instructions go behind this one, in front of the block's jump and its comparison</summary>
    public static Tu place(Bl b) { var x = b.end.prev; while (x.op == 0x52a) x = x.prev; if (x.kind is 0x11 or 0x13) x = x.prev; if (x.instr && x.op == COMPARE) x = x.prev; return x; }

    // ---------------------------------------------------------------- the twin of a counter
    /// <summary>LurIsIvInstr 1004ac50: copies, joins, sums (and a negation or a product with a constant when only the width changes)</summary>
    public static bool steps(Tu x, long action) {
        if (x.op is COPY or PHI) return true; if (action == 0) return x.op is NEG or ADD or SUB || x.op == MUL && constant(x.src.next); if (x.op is not (ADD or SUB)) return false;
        Tu a = x.src, b = a.next; return leaf(a) && b.kind == 7 && fits(b.val, x.size * 8);
    }
    static bool fits(long c, long bits) => -bits < c && c < bits;
    static long bits(long action) => action switch { 1 => 8, 2 => 16, 3 => 32, _ => 64 };
    /// <summary>LurGetRotateOpcode 1019bbc0</summary>
    static long rotate(long size, bool left) => size switch { 1 => left ? 0x5f7 : 0x5f5, 2 => left ? 0x5f8 : 0x5f6, 4 => left ? 0x9f : 0xa0, _ => left ? 0x32d : 0x32e };
    /// <summary>LurTryStrengthReduceVar 1004a8c0: a twin for what x sets and for all the values it comes from, at most 16; nothing when one of them is not a counter</summary>
    public Tu twin(Tu x, long type, long action) {
        var H = l.pad.no ? null : front; if (H is null) return none; var there = find(x.dst, H, true, action); if (!there.no) return there; var L = new List<Tu> { x.dst };
        for (int i = 0; i < L.Count; i++) { var D = link(L[i]); if (!inside(D)) continue; if (!steps(D, action)) return none; foreach (var o in D.srcs()) if (!source(D, o, L, action)) return none; }
        L = [x.dst]; var made = new List<Tu>();
        for (int i = 0; i < L.Count; i++) {
            var old = L[i]; var D = link(old); var T = find(old, H, true, action); if (T.no) T = add(old, true, type, action); if (!link(T).no) continue; m.line = D.line; Tu y;
            if (inside(D)) {
                y = fresh(D, type, action); if (!Ssa.once(old)) { y.after(D); if (y.op != PHI) made.Add(y); } put(y, home(D)); foreach (var o in D.srcs()) append(y, o, type, L, H, action);
                T.fl &= ~0x40L; y.appendDst(T); if (Ssa.once(old)) T.sym.def = y;
            } else y = start(T, old, H, type, action); m.w32(T.p + 0x18, y.p);
        }
        foreach (var y in made) trees(y); return find(x.dst, H, true, action);
    }
    /// <summary>LurIsIvSrc 1004ab70</summary>
    static bool source(Tu x, Tu o, List<Tu> L, long action) {
        if (constant(o)) return action == 0 || x.op != COPY || o.val >= 0 && o.val < bits(action); if (!leaf(o)) return false; var d = link(o); if (d.no) return false; if (L.Any(q => q == d)) return true; if (L.Count == 16) { x.m.hit("more than 16 values behind a counter"); return false; } L.Add(d); return true;
    }
    /// <summary>LurStrengthReductionNewInstr 1004b920</summary>
    Tu fresh(Tu x, long type, long action) {
        bool turn = action != 0 && x.op is not (PHI or COPY); var y = m.make(turn ? 0x12 : 0xc, turn ? INTRINSIC : x.op, type); y.bd = 1; y.line = m.line; if (turn) m.w16(y.p + 0x48, rotate(type & 0xfff, x.op == ADD ^ x.src.next.val < 0)); return y;
    }
    /// <summary>LurStrengthReduceAppendSrc 1004ae50</summary>
    void append(Tu y, Tu o, long type, List<Tu> L, Bl H, long action) {
        var T = none; if (!constant(o)) { var d = link(o); T = find(d, H, true, action); if (T.no) T = add(d, true, type, action); if (link(T).no && !L.Any(q => q == d)) L.Add(d); }
        if (action != 0 && y.op is not (PHI or COPY)) {
            long I = m.glob(0x103e7fc0); var a = constant(o) ? single(ARGUMENT, I, m.num(I, Math.Abs(o.val))) : single(ARGUMENT, type, T); if (!constant(o)) tie(a.src, T); put(a, home(y)); define(a.dst, a); tie(y.append(a.dst), a.dst); return;
        }
        if (action != 0 && constant(o)) { y.append(m.num(type, 1L << (int)o.val)); return; } if (constant(o)) { y.append(m.num(type, o.cls == 1 ? unchecked((int)o.val) : o.val)); return; } tie(y.append(T), T);
    }
    /// <summary>MakeTmpUnary without a place: an instruction that belongs to nobody yet, with a new temporary</summary>
    Tu single(long op, long type, Tu src) { var t = m.temp(type); var r = m.reg(type, t); m.w32(r.p + 0x28, t.p); var x = m.ins(op, type, r, none, src); t.def = x; return x; }
    /// <summary>LurStrengthReduceInitialValue 1019b930: the start in front of the loop. In the rotated form the compiler ties two operands wrongly (the constant 1 and the count to their own results): kept as it is</summary>
    Tu start(Tu T, Tu old, Bl H, long type, long action) {
        T.fl &= ~0x40L; var at = place(H); m.put(m.T(0xf2dc), number(T)); Tu x;
        if (action == 0) {
            var from = old; if (old.cls is 6 or 7) { m.hit("a counter that is an aggregate"); long whole = 0x1000 | old.size; var s = m.part(old.sym, 0, whole, old.size); from = m.make(2, m.reads(s), whole); from.sym = s; }
            x = m.ins(CONVERT, type, T, at.next, from); tie(x.src, old);
        } else {
            long I = m.glob(0x103e7fc0); var one = single(ARGUMENT, type, m.num(type, 1)); one.after(at); put(one, H); define(one.dst, one); var v = old;
            if (!Leaves.compatible(m, I, old.type)) { var c = single(CONVERT, I, old); c.before(one); put(c, H); tie(c.src, old); define(c.dst, c); v = c.dst; }
            var n = single(ARGUMENT, I, v); n.after(one); tie(n.src, v); define(n.dst, n); x = m.make(0x12, INTRINSIC, type); x.bd = 1; m.w16(x.p + 0x48, rotate(type & 0xfff, true)); x.line = m.line; x.append(one.dst); x.append(n.dst); x.appendDst(T); x.after(n); tie(one.src, one.dst); tie(n.src, n.dst);
        }
        put(x, H); return x;
    }
    /// <summary>LurInsertTree 1019c600, LurInsertTreeForSrc 1019c620: what is calculated for x goes in front of it</summary>
    public static void trees(Tu x) { foreach (var o in x.srcs().ToList()) tree(x, o); }
    public static void tree(Tu x, Tu o) { if (Ssa.once(o)) { var d = o.sym.def; d.cut(); d.before(x); trees(d); } }
    /// <summary>SduRemoveTree 1008d2d0</summary>
    public static void drop(Tu x) { foreach (var o in x.srcs().ToList()) if (Ssa.once(o)) drop(o.sym.def); x.cut(); }

    // ---------------------------------------------------------------- conversions
    /// <summary>LurHoistAddr 1004a010: down an address expression. `index`: a number without a sign may be converted too, because it is added to an address</summary>
    public void address(Tu x, bool index) {
        if (x.no || !inside(x)) return; static bool pointer(Tu o) => o.kind is 3 or 4 || o.kind is 1 or 2 && (o.sym.bb & 0x20) != 0; bool a = index, b = index;
        switch (x.op) { case COPY or NEG: break; case CONVERT: if (x.src.cls == 1 || index) convert(x); return; case ADD: if (pointer(x.src.next)) a = true; if (pointer(x.src)) b = true; break; case SUB: if (pointer(x.src)) b = true; break; case MUL: a = b = true; break; default: return; }
        address(setter(x.src), a); if (!x.src.next.no) address(setter(x.src.next), b);
    }
    /// <summary>LurTryHoistConvert 1004a320: the conversion of a counter to 8 bytes becomes its twin</summary>
    public void convert(Tu x) {
        var o = x.src; if (!leaf(o) || link(o).no || !whole(o.type) || !whole(x.dst.type) || x.size != 8 || o.size != 4 || overflows(o)) return; var D = link(link(o)); if (!steps(D, 0)) return; var T = twin(D, wide, 0); if (T.no) return;
        if (Ssa.once(x.dst)) { var y = x.user(out var by); var n = y.replace(by, T); tie(n, T); drop(x); tree(y, n); m.hit("a conversion becomes the twin"); }
        else { x.op = COPY; if (Ssa.once(o)) drop(o.sym.def); var n = x.replace(o, T); tie(n, T); tree(x, n); m.hit("a conversion becomes a copy of the twin"); }
    }
    Lur? plan; bool asked;
    /// <summary>LurIVMayOverflow 1004a470, 101a3c80: could a counter without a sign run over its 4 bytes? Only the loop's own counter with steps of 1 can be shown not to</summary>
    bool overflows(Tu o) {
        if (o.cls == 1) return false; var j = l.tail.end; while (j.kind != 0x11) j = j.prev; long c = m.u32(j.p + 0x3c); if (c == 0 || m.u32(c + 4) != 0) return true;
        if (plan is null) { asked = true; var P = new Lur(m, l, false); if (P.linear(m.tu(m.u32(c + 0x10))) == 0) plan = P; } if (plan is null || o.cmp(plan.iv!) != 0 && o.cmp(plan.stepAt!.dst) != 0) return true;
        long cc = j.cc & 0x1f, by = plan.step!.val; if (plan.step.kind != 7 || plan.step.size != 4) return true; by = unchecked((int)by); if (by is not (1 or -1)) return true; bool up = by == 1;
        bool s = plan.start is { no: false, kind: 7 }, e = plan.limit is { no: false, kind: 7 }; long S = s ? plan.start!.val & 0xffffffff : 0, E = e ? plan.limit!.val & 0xffffffff : 0, most = 0xffffffff; long less = up ? 3 : 4, upto = up ? 5 : 6;
        if ((l.fl & 2) != 0) { if (cc == less) return false; if (s && S == (up ? 0 : most) && (cc == upto || cc == 2)) return false; return !(e && E == (up ? most : 0) && (cc == 2 || cc == upto)); }
        return !(s && e && (up ? E > S : S > E) && (cc == upto || cc == less || cc == 2));
    }

    // ---------------------------------------------------------------- comparisons
    /// <summary>LurIsWideningComparison 1004a240: 4 bytes with a sign, and at least one side is a counter that nothing else reads</summary>
    bool widens(Tu c) {
        if (c.cls != 1 || c.size != 4) return false; int n = 0; foreach (var o in c.srcs()) {
            if (o.kind == 7) continue; if (!leaf(o)) return false; var d = link(o); if (d.no || (o.sym.type >> 12 & 0x1f) != 1) return false; if ((m.u32(d.p + 0x14) & 3) == 1) continue; if (find(d, l.pad, false, 0).no && inside(link(d))) return false; if ((o.sym.ba & 2) != 0) n++;
        } return n != 0;
    }
    /// <summary>LurTryWidenComparison 1004a170: a loop's own comparison only together with the one that stands in front of the loop, so also for a loop inside (LurIsZeroTripTestOfAnInnerLoop 101aa610)</summary>
    void widen(Tu c) {
        if (!widens(c)) return; static Tu last(Bl b) { var x = b.end.prev; while (x.instr && x.op == 0x52a) x = x.prev; return x; } var j = none;
        if ((l.fl & 2) != 0 && home(c) == l.tail) j = last(front); bool found = !j.no && SsaSearchCmovs.asks(j);
        if (!found) foreach (var k in l.child.no ? [] : l.child.row()) if ((k.fl & 2) != 0) { var b = k.pad.from().First().from; if (b == home(c) && last(b).prev == c) { j = last(k.tail); found = SsaSearchCmovs.asks(j); break; } }
        if (found) { if (!widens(j.prev)) return; widened(j.prev); } widened(c); m.hit(found ? "two comparisons get 8 bytes" : "one comparison gets 8 bytes");
    }
    /// <summary>LurWidenComparison 1019b800</summary>
    void widened(Tu c) {
        c.type = wide; var H = (l.fl & 2) != 0 ? front : l.pad;
        for (var o = c.src; !o.no; o = o.next) {
            m.line = c.line; if (o.kind != 7) { var d = link(o); var T = find(d, H, true, 0); if (T.no) { T = add(d, false, wide, 0); var x = m.ins(CONVERT, wide, T, place(H).next, d); put(x, l.pad); tie(x.src, d); m.w32(T.p + 0x18, x.p); m.put(m.T(0xf2dc), number(T)); } o = c.replace(o, T); tie(o, T); } o.type = wide;
        }
    }

    /// <summary>LurHoistConverts 10049d40</summary>
    public void hoist() {
        if ((l.fl & 1) != 0) return; IEnumerable<Bl> blocks() { for (var b = l.head; b != l.tail.next; b = b.next) yield return b; }
        foreach (var b in blocks()) for (var x = b.first.next; x != b.end;) {
            var next = x.next; if (x.instr) {
                if (x.op == COPY && x.dst.kind == 6) address(setter(x.dst.@base), false); if (x.op is COPY or 0x512 && x.src.kind == 6) address(setter(x.src.@base), false);
                if (x.op == CONVERT && (l.fl & 2) != 0 && home(x) == l.tail && x.cls == 1 && x.src.cls == 1 && x.size == 8 && x.src.size == 4 && Ssa.once(x.dst) && x.user(out var by) is { op: COMPARE } c) {
                    var o = c.src == by ? c.src.next : c.src; if (Ssa.once(o) && new Lur(m, l, false).invariant(o.sym.def, true) && !link(x.src).no && !find(link(x.src), l.pad, false, 0).no) { next = x.next; limit(x, c); }
                }
            } x = next;
        }
        mark(true); foreach (var b in blocks()) foreach (var x in b.list()) if (x.instr && x.op is not (PHI or ADD or SUB or COMPARE)) foreach (var o in x.srcs()) if (o.kind == 2) m.w8(o.sym.p + 0xa, m.u8(o.sym.p + 0xa) & ~2L);
        foreach (var b in blocks()) { var j = b.end.prev; while (j.instr && j.op == 0x52a) j = j.prev; if (j.kind == 0x11 && j.prev.op == COMPARE) widen(j.prev); }
        mark(false); foreach (var b in blocks()) foreach (var x in b.list()) m.w8(x.p + 0x24, 0); m.w32(l.p + 0x40, 0);
    }
    /// <summary>LurHoistOpconvertForOpcmp 101d26d0: `i &lt; size` with a limit of 8 bytes: the conversion in front of the loop first, then the one in the loop</summary>
    void limit(Tu x, Tu c) {
        if (!l.child.no || (l.fl & 2) == 0 || home(c) != l.tail || Ssa.once(x.src)) return; var j = front.end.prev; while (j.instr && j.op == 0x52a) j = j.prev; if (!SsaSearchCmovs.asks(j)) return;
        var found = none; foreach (var o in j.prev.srcs()) if (Ssa.once(o) && o.sym.def is { op: CONVERT } d && d.src.cmp(x.src) == 0) { if (!found.no) return; found = d; } if (found.no) return; convert(found); convert(x); m.hit("the limit has 8 bytes");
    }

    // ---------------------------------------------------------------- shifts
    /// <summary>LurReplaceShiftsByRotates 10086940, LurTryReplaceShiftByRotate 1019c280: `1 &lt;&lt; i` becomes a bit that is rotated along, also with `i &amp; 31` or `i % 32` of a counter</summary>
    public void rotates() { for (var b = l.head; b != l.tail.next; b = b.next) if (b.loop == l) for (var x = b.first.next; x != b.end;) { var next = x.next; if (x.instr && x.op == 0x530) shift(x); x = next; } }
    void shift(Tu x) {
        Tu one = x.src, i = one.next; if (one.kind != 7 || one.val != 1 || !leaf(i) || link(i).no) return; long z = x.size; var T = none; var D = link(link(i)); if (z is 4 or 8 && steps(D, z == 4 ? 3 : 4)) T = twin(D, 0x2000 | z, z == 4 ? 3 : 4);
        if (T.no) {
            while (D.op == COPY) { if (D.size != i.size) return; var o = D.src; if (!leaf(o) || link(o).no) return; D = link(link(o)); }
            if (D.op is not (0x531 or 0x535) || D.op == 0x535 && D.cls == 1) return; var c = D.src.next; if (c.kind != 7) return; long n = D.op == 0x531 ? c.val + 1 : c.val; if (n is not (8 or 16 or 32 or 64)) return; long w = n / 8; if (w > z) return;
            var y = D.src; if (!leaf(y) || link(y).no) return; var Y = link(link(y)); long act = w switch { 1 => 1, 2 => 2, 4 => 3, _ => 4 }; if (!steps(Y, act)) return; T = twin(Y, 0x2000 | w, act);
        }
        if (T.no) return; m.hit("a shift becomes a rotated bit"); if ((T.type & 0x1ffff) != (x.type & 0x1ffff)) { var c = single(CONVERT, x.type, T); put(c, home(x)); tie(c.src, T); define(c.dst, c); T = c.dst; }
        if (Ssa.once(x.dst)) { var y = x.user(out var by); long was = by.type; var n = y.replace(by, T); if (!Leaves.compatible(m, was, n.type)) n.type = was; tie(n, T); drop(x); tree(y, n); }
        else { x.drop(one); x.op = COPY; if (Ssa.once(i)) drop(i.sym.def); var n = x.replace(i, T); if (!Leaves.compatible(m, x.type, n.type)) { n.type = x.type; x.op = CONVERT; } tie(n, T); tree(x, n); }
    }

    /// <summary>LurPreprocessFor 1008a140, LurChangeToTempVar 101adfd0: a limit that is calculated anew in every round and does not change gets a variable, set once in front of the comparison that guards the loop</summary>
    public void once(Bl last) {
        var j = last.end.prev; if (!SsaSearchCmovs.asks(j) || m.u32(j.p + 0x3c) == 0) return; var c = m.tu(m.u32(m.u32(j.p + 0x3c) + 0x10)); var g = front.end.prev; if (!SsaSearchCmovs.asks(g)) return; var G = g.prev;
        foreach (var o in c.srcs().ToList()) {
            if (!Ssa.once(o) || !new Lur(m, l, false).invariant(o.sym.def)) continue; var same = G.srcs().FirstOrDefault(q => Ssa.once(q) && new Expr(m).same(q.sym.def, o.sym.def)); if (same is null) continue;
            var v = m.variable(same.type); Promoted.variable(m, v.sym, true); m.ins(COPY, same.type, v, G, same); G.replace(same, v); drop(o.sym.def); c.replace(o, v); m.hit("a limit gets a variable");
        }
    }
}

public static class LurHoistConverts { public const long at = 0x10049d40; public static void run(Mem m) => new Twins(m, new(m, m.arg[0])).hoist(); public static IEnumerable<string> check(Mem a, Mem b) => Ssa.check(a, b).Concat(a.T(0x114dc) == b.T(0x114dc) ? [] : [$"values: model {a.T(0x114dc)}, real {b.T(0x114dc)}"]); }
public static class LurPreprocessFor { public const long at = 0x1008a140; public static void run(Mem m) => new Twins(m, new(m, m.arg[0])).once(new(m, m.arg[1])); public static IEnumerable<string> check(Mem a, Mem b) => Ssa.check(a, b); }
