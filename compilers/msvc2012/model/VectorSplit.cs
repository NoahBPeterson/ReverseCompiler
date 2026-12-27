using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>A loop is taken apart: one part for whole vectors, a copy of the loop behind it for the rest (VECT_SimpleCodeGenWorker 101652c0 from its step 9 on). When no part can be written with vectors, the copy is the loop again
/// and what was calculated for the split in front of it stays</summary>
public sealed partial class Vectorize {
    /// <summary>VectorOpcodeTable 100028c8, the rows for 128 and 64 bits: number of the intrinsic, result and source as size * 8 + 1 real, 2 signed, 4 anything else, the instruction set they need (1 when it is not named)</summary>
    static readonly Dictionary<long, (int code, int to, int from, int isa, int bits)[]> FORMS = forms(
        "52c 2b8:e:e 2b9:16:16 2ba:26:26 2bc:46:46 1b7:21:21 25b:41:41;52d 2ce:e:e 2cf:16:16 2d0:26:26 2d2:46:46 1b9:21:21 267:41:41;52e 771:26:26:2 1bb:21:21 263:41:41;534 1bd:21:21 25d:41:41;516 bf4:e:e bf5:16:16 bf6:26:26 bf7:46:46 bf8:21:21 bf9:41:41;515 bfc:7f:7f;531 2d8:7f:7f;533 2da:7f:7f;532 2d9:7f:7f;537 2e5:22:22 2ea:24:24;530 2df:26:26 2e1:46:7e;512 2a8:21:21:1:64 30b:26:26:1:64 30a:7e:7e 205:21:21 2a7:41:41;513 2b1:21:21:1:64 31c:26:26:1:64 31b:7e:7e 20a:21:21 2b4:41:41;56b 313:e:e 312:16:16 311:26:26 547:46:46 1fd:21:21 2ac:41:41;56c 30f:e:e 30e:16:16 30d:26:26 546:46:46 1fe:21:21 2ad:41:41;514 29c:22:21 298:22:41 29a:21:22 292:41:22 291:41:21 290:21:41;559 1bf:21:21 265:41:41;55a 1c3:21:21;55c bb8:21:21 bc7:41:41;55d bb9:21:21 bc8:41:41;55e bba:21:21 bc9:41:41;55f bbb:21:21 bca:41:41;560 bbc:21:21 bcb:41:41;561 bbd:21:21 bcc:41:41;562 bbe:21:21 bcd:41:41;563 bbf:21:21 bce:41:41;564 bc0:21:21 bcf:41:41;565 bc1:21:21 bd0:41:41;566 bc2:21:21 bd1:41:41;567 bc3:21:21 bd2:41:41;568 bc4:21:21 bd3:41:41;569 bc5:21:21 bd4:41:41;55b 1c1:21:21;558 76a:a:a:2 2c5:c:c 2c4:12:12 76c:14:14:2 76e:22:22:2 770:24:24:2 1c7:21:21 25f:41:41;557 769:a:a:2 2c7:c:c 2c6:12:12 76b:14:14:2 76d:22:22:2 76f:24:24:2 1c5:21:21 261:41:41;56a 675:e:e:2 676:16:16:2 677:26:26:2 bfe:46:46:0 bff:21:21 c00:41:41;535 bc6:21:21 bd5:41:41");
    static Dictionary<long, (int, int, int, int, int)[]> forms(string rows) { static int hex(string s) => Convert.ToInt32(s, 16); return rows.Split(';').Select(r => r.Split(' ')).ToDictionary(r => (long)hex(r[0]), r => r.Skip(1).Select(c => c.Split(':')).Select(c => (hex(c[0]), hex(c[1]), hex(c[2]), c.Length > 3 ? hex(c[3]) : 1, c.Length > 4 ? 64 : 128)).ToArray()); }
    /// <summary>VectorOpcodeTable::MatchType 10174d80, lookup 10174d00</summary>
    internal static long find(long op, long to, long from, long width, ref int isa) {
        static int bits(long t) => (int)((t & 0xfff) << 3) | (int)(t >> 12 & 0x1f) switch { 5 => 1, 1 => 2, _ => 4 }; int a = bits(to), b = bits(from);
        if (FORMS.TryGetValue(op, out var L)) foreach (var (n, t, f, i, w) in L) if ((a & t) == a && (b & f) == b && w == width && i != 0) { isa = Math.Max(isa, i); return n; } return 0;
    }
    static bool form(long op, long to, long from, ref int isa, long width = 128) => find(op, to, from, width, ref isa) != 0;
    /// <summary>VectorOpcodeTable::GetOpcode 10177650</summary>
    static long opcode(long n) => n switch {
        >= 0xd and <= 0x11 or 0x32f => 0x56a, 0x5c or 0x5d or 0xe6 => 0x559, 0x17 or 0x18 => 0x535, 0x60 or 0x61 => 0x568, 0x64 or 0x65 => 0x566, 0x68 or 0x69 => 0x567, 0x6a or 0x6b => 0x55c, 0x6e or 0x6f => 0x55d, 0x72 or 0x73 => 0x55e, 0x7e or 0x7f => 0x55f, 0x80 or 0x81 => 0x560,
        0x82 or 0x83 => 0x561, 0x84 or 0x85 => 0x562, 0x86 or 0x87 => 0x563, 0x88 or 0x89 => 0x564, 0x8a or 0x8b => 0x565, 0xae or 0x150 => 0x569, _ => 0
    };
    static bool linked(Tu o) => o.kind is 1 or 2 && !o.sym.def.no; static bool constant(Tu o) => o.kind is 7 or 8; static long number(Tu? d) => d is null || d.no ? 0 : d.m.u32(d.p + 0x14) >> 2;
    Dictionary<long, Ref>? references1; Ref? reference(Tu x) { references1 ??= all.SelectMany(d => d.rows).SelectMany(w => w.refs).GroupBy(r => r.at.p).ToDictionary(g => g.Key, g => g.First()); return references1.GetValueOrDefault(x.p); }

    /// <summary>VECT_SimpleCodeGenWorker 101652c0, the second half: the rest, the parts, and for every part vectors or the plain code</summary>
    void split(Do d, long lanes, long T, HashSet<long> kept) {
        List<List<Tu>> parted(Do l) => body(l).GroupBy(x => part[x.p]).Select(g => g.ToList()).ToList();
        m.hit("a loop is taken apart"); var S = parted(d); var upper = m.copy(d.limit); var n = strip(d, lanes); foreach (var s in S) extreme(s, d);
        var parts = distribute(d, S); int isa = 0; bool any = false; var L = new List<Do> { d };
        for (int k = parts.Count - 1; k > 0; k--) L.Insert(1, divide(d, parts[k][0][0])); foreach (var l in L.Skip(1)) shorten(l, upper, n);
        foreach (var l in L) { var P = parted(l); var U = promote(l, P, ref isa); if (commit(l, P, U, kept, T, ref isa)) { any = true; l.vector = T; write(l, U); finish(l); } else plain(l, n); }
        if (any) {
            if (L.Count > 1) m.hit(L.All(l => l.vectors) ? "all parts with vectors" : "one of several parts with vectors"); var past = n.at.prev; able(d, isa, past); separate(d, past);
            all.InsertRange(all.IndexOf(d) + 1, [.. L.Skip(1), n]); if (d.outer is { } u) u.inner.InsertRange(u.inner.IndexOf(d) + 1, [.. L.Skip(1), n]); return;
        }
        // nothing came of it: the rest is the whole loop, the parts in front of it go
        n.start = m.copy(d.start); for (var x = d.at; x != L[^1].l.sink.end;) { var w = x.next; if (x.kind == 0x11) x.unhook(); x.remove(); x = w; } all[all.IndexOf(d)] = n; if (d.outer is { } o) o.inner[o.inner.IndexOf(d)] = n;
    }
    /// <summary>LOOP_DistributeLoop 101a9de0, Vectorize_ShallowCopyDoLoop 101aa110: what stands in the body from here on becomes a loop of its own behind this one, with the same counter and limits</summary>
    Do divide(Do d, Tu from) {
        Tu end = d.l.sink.end, stop = d.l.tail.end; var at = m.make(DO, 0x556, d.at.type); at.before(end); like(at, d.at);
        Tu mark(Tu before, Tu as_) { var x = m.make(0x19, 0x591, 0); x.before(before); like(x, as_); return x; }
        var pad = mark(end, d.at); var moved = new List<Tu>(); for (var x = from; x != stop; x = x.next) moved.Add(x); var head = from.kind == 0x19 ? from : mark(from, from); if (head != from) moved.Insert(0, head);
        foreach (var x in moved) { x.cut(); x.before(end); } var sink = mark(end, d.l.sink.first);
        var l = new Lp(m, m.alloc(0x60)); Bl? last = null; foreach (var x in new[] { pad }.Concat(moved).Append(sink)) if (x.kind == 0x19) { var B = new Bl(m, m.alloc(0xe0)); m.w32(x.p + 0x28, B.p); m.w32(B.p + 0x1c, x.p); if (last is not null) m.w32(last.p + 0x20, x.p); last = B; if (x == pad) l.pad = B; else if (x == sink) l.sink = B; else { if (x == head) l.head = B; l.tail = B; } }
        m.w32(last!.p + 0x20, end.p); m.w32(d.l.sink.p + 0x20, at.p); Bl tail = d.l.head; for (var x = d.l.head.first; x != d.l.sink.first; x = x.next) if (x.kind == 0x19) tail = new Bl(m, m.u32(x.p + 0x28)); m.w32(tail.p + 0x20, d.l.sink.first.p); d.l.tail = tail;
        var n = new Do { l = l, at = at, guard = d.guard, outer = d.outer, made = true, apart = true, start = m.copy(d.start), limit = m.copy(d.limit), original = m.copy(d.original!), step = m.copy(d.step), lanes = m.copy(d.lanes!), i = m.copy(d.i), now = m.copy(d.now), from = d.from, until = d.until, before = d.before, stepped = d.stepped, tested = d.tested,
            cc = d.cc, bit5 = d.bit5, type = d.type, wide = d.wide, lineStep = d.lineStep, lineGuard = d.lineGuard, lineEnd = d.lineEnd, level = d.level, less = d.less, count = d.count, width = d.width, entry = d.entry, enters = d.enters, leaves = d.leaves, rows = d.rows };
        d.apart = true; foreach (var x in moved.Concat([at, pad, sink])) piece[x.p] = n; foreach (var x in moved) if (owner.GetValueOrDefault(x.p) == d) owner[x.p] = n; return n;
    }
    /// <summary>VECT_SimplifyLoopBodyIf 101afdf0: `for (i = a; i &lt;= n; i++) if (i &lt; n) ..` runs over all rounds of the vectors but the last one instead</summary>
    void shorten(Do l, Tu upper, Do rest) {
        var end = l.l.tail.end; var x = l.l.head.first; while (x != end && !x.instr) x = x.next; if (x == end) return; while (x.next != end && x.next.kind != 0x19 && part[x.next.p] == part[x.p]) x = x.next;
        if (x.kind != 0x11 || FgDoEarlyLateFlowOptsOnce.always(x) || (x.bd & 8) != 0 || l.cc != 5) return; var test = x.src.next.sym.def; Tu a = test.src, b = a.next, i, other; long cc = x.cc & 0x1f;
        if (counter(a)) { (i, other) = (a, b); if (cc != 6) return; } else if (counter(b)) { (i, other) = (b, a); if (cc != 5) return; } else return;
        if (l.i.sym.@base.id != i.sym.@base.id || other.cmp(l.original!) != 0) return; var label = x.label(); if (m.blockOf(label).from().Count() > 2) return; for (var y = label.next; y != end; y = y.next) if (y.instr || y.kind == 0x1a) return; if (upper.kind != 2 || upper.sym.cls == 3) return;
        m.hit("a condition on the last round goes"); var at = l.less!.next; var to = l.less.dst; Tu typed(Tu o, long t) { var c = m.copy(o); if ((c.type & 0x1ffff) != (t & 0x1ffff)) m.recast(c, t); return c; }
        l.less = m.ins(SUB, to.type, m.copy(to), at, m.copy(to), m.copy(l.step)); long U = 0x2000 | l.type & 0xfff; Tu count = typed(l.count!, U), width = typed(l.width!, U); var sum = m.tmp(MUL, U, at, width, m.num(U, 2)); check(U, 3, count, sum.dst, rest.at.prev, at, l);
        var j = at.prev; j.src.next.fl |= 0x4000; foreach (var y in new[] { j.prev, j }) { y.line = l.lineGuard.line; m.w32(y.p + 0x1c, m.u32(l.lineGuard.p + 0x1c)); } foreach (var y in new[] { l.less, sum }) like(y, l.at); x.unhook(); x.remove(); test.cut();
        var iv = l.i; var tmp = m.variable(iv.type); foreach (var y in raw(l).Where(y => y.instr).ToList()) foreach (var (o, target) in y.srcs().Select(o => (o, false)).Concat(y.dsts().Select(o => (o, true))).ToList()) if (o.cmp(iv) == 0) { long t = o.type; var c = typed(tmp, t); if (target) y.replaceDst(o, c); else y.replace(o, c); }
        // The subscripts still point at the old operands. Those were freed one by one, and each time the next copy of the new counter took the freed place, so the subscripts name the new counter
        foreach (var y in raw(l)) if (dims.TryGetValue(y.p, out var D)) foreach (var c in D.SelectMany(z => z.co)) if (c.iv is not null && c.iv.sym.id == iv.sym.id) c.iv = m.copy(tmp);
        l.i = m.copy(tmp); l.now = m.copy(tmp);
    }
    /// <summary>VECT_LowerToScalarCode 1016e2e0: a part without vectors is plain code again, with the step of the rest</summary>
    void plain(Do l, Do rest) {
        if (m.T(0x1073c) == 2) throw new NotImplementedException("the vectorizer with a profile"); static bool wide(long t) => (t >> 12 & 0x1f) is >= 0xc and <= 0xe && (t & 0xfff) <= 16;
        foreach (var x in raw(l).ToList()) { if (!x.instr) continue; foreach (var o in x.dsts().Concat(x.srcs())) if (wide(o.type)) { m.hit("a vector in a part without vectors"); m.recast(o, x.type); } if (x.op is 0x557 or 0x558) choice(x); } l.step = m.copy(rest.step);
    }
    /// <summary>VECT_ScalarCodeGenMinMax 1016e4d0: a minimum is a question again, or a jump around an assignment</summary>
    void choice(Tu x) {
        Tu a = x.src, b = a.next, to = x.dst; long T = x.type, cc = x.op == 0x558 ? 4 : 3; foreach (var o in new[] { a, b }) if (linked(o)) lasting(o); x.dropDst(to); x.drop(a); x.drop(b); foreach (var o in new[] { to, a, b }) o.fl &= ~0x40L;
        var s = m.temp(0x9000); var f = m.reg(0x9000, s); m.w32(f.p + 0x28, s.p); var test = m.ins(COMPARE, T, f, x, a, b); s.def = test; like(test, x); bool one = linked(to); Tu set;
        if (new Quest(m).able(test, a, T, b, cc, false)) { m.hit("a minimum is a question again"); set = m.ins(0x552, T, to, x, test.dst, a, b); set.kind = 0x10; m.w8(set.p + 0x3c, cc); }
        else {
            m.hit("a minimum is a jump again"); var v = m.variable(to.type); var label = m.label(new Bl(m, 0)); label.before(x); like(label, x); var j = jump(label, INVERSE[cc], test, label); j.src.next.fl &= ~0x4000L; like(j, x);
            like(m.ins(COPY, to.type, m.copy(v), test, b), x); like(m.ins(COPY, to.type, m.copy(v), label, a), x); set = m.ins(COPY, to.type, to, x, m.copy(v));
        }
        like(set, x); if (one) to.sym.def = set; x.remove();
        void lasting(Tu o) { var d = o.sym.def.dst; var u = o; o.sym.def = none; foreach (var w in new[] { d, u }) { w.kind = 2; w.op = 0x4fc; } }                                                              // ChangeSDSUtoSDMU 1016c6a0
    }

    // ---------------------------------------------------------------- the copy
    /// <summary>the pieces of a DO directly behind it: pad, body, sink</summary>
    static List<Tu> gather(Do d) {
        var L = new List<Tu>(); foreach (var (from, to) in new[] { (d.l.pad.first, d.l.pad.end), (d.l.head.first, d.l.tail.end), (d.l.sink.first, d.l.sink.end) }) for (var x = from; x != to; x = x.next) L.Add(x);
        var next = d.at.next; if (!L.All(x => { bool same = next == x; next = next.next; return same; })) { d.at.m.hit("the pieces of the loop stood apart"); foreach (var x in L) x.cut(); var w = d.at; foreach (var x in L) { x.after(w); w = x; } } return L;
    }
    /// <summary>LOOP_StripMine 101a6a10</summary>
    Do strip(Do d, long lanes) {
        var pieces = gather(d); Tu end = pieces[^1].next, limit = m.copy(d.limit), stride = m.copy(d.step); long T = limit.type; m.w32(m.tls + 0x114e4, 0);
        int a = pieces.IndexOf(d.l.head.first), b = pieces.IndexOf(d.l.sink.first); var body = Copied.list(m, pieces[a..b]); var pad = Copied.list(m, pieces[..a]); var sink = Copied.list(m, pieces[b..]);                                               // Vectorize_ShallowCopyDoLoop 101aa110
        var l = new Lp(m, m.alloc(0x60)); var made = pad.Concat(body).Concat(sink).ToList(); var at = m.make(DO, 0x556, d.at.type); at.before(end); foreach (var x in made) x.before(end); for (int i = 0; i < made.Count; i++) like(made[i], pieces[i]);
        Bl? last = null; foreach (var x in made) if (x.kind == 0x19) { var B = new Bl(m, m.alloc(0xe0)); m.w32(x.p + 0x28, B.p); m.w32(B.p + 0x1c, x.p); if (last is not null) m.w32(last.p + 0x20, x.p); last = B; if (x == pad[0]) l.pad = B; if (x == body[0]) l.head = B; if (made.IndexOf(x) < a + body.Count) l.tail = B; if (x == sink[0]) l.sink = B; }
        m.w32(last!.p + 0x20, end.p); like(at, d.at); owner[at.p] = owner.GetValueOrDefault(d.at.p); d.target ??= m.copy(d.i);
        var n = new Do { l = l, at = at, guard = d.guard, outer = d.outer, made = true, start = m.copy(d.target), limit = limit, step = m.copy(d.step), i = m.copy(d.i), now = m.copy(d.target), from = d.i, until = limit, before = none, stepped = none, tested = none, cc = d.cc, bit5 = d.bit5, type = d.type, wide = d.wide,
            lineStep = d.lineStep, lineGuard = d.lineGuard, lineEnd = d.lineEnd, level = d.level }; foreach (var x in made) piece[x.p] = n;

        // the number of rounds (VNF_GenerateTripCount 101a6f10), how many of them a vector takes, and what is left
        Tu make(long op, Tu where, Tu u, Tu v) { var x = m.tmp(op, T, where, u, v); x.line = m.line; like(x, d.at); return m.copy(x.dst); }
        Tu begin = m.copy(d.start); if ((begin.type & 0x1ffff) != (T & 0x1ffff)) { m.hit("a start and an end of different types"); m.recast(begin, T); } bool minus = d.step.val < 0; Tu by = m.num(T, d.step.val), count = make(ADD, d.at, make(SUB, d.at, m.copy(limit), begin), m.copy(by));
        if (d.cc is not (5 or 6)) count = make(minus ? ADD : SUB, d.at, count, m.num(T, 1)); count = make(DIV, d.at, count, by); var whole = count.sym.def; whole.dst.sym.def = none; whole.dst.kind = 2; whole.dst.op = 0x4fc; count = m.copy(whole.dst);                                            // Tuple::ChangeToSym
        var width = m.variable(T); var set = m.ins(COPY, T, width, d.at, m.num(T, lanes)); d.lanes = set.src; d.original = m.copy(limit); d.count = m.copy(count); d.width = m.copy(width); set.line = m.line; like(set, d.at); var stop = d.l.pad.end; var rest = make(MUL, stop, make(0x535, stop, m.copy(count), m.copy(width)), stride);
        var to = m.variable(T); var less = m.ins(SUB, T, to, stop, m.copy(limit), rest); less.line = m.line; like(less, d.at); d.less = less; d.limit = m.copy(to); d.step = m.num(T, lanes);

        // two ways past the vectors: no round at all, or fewer than one vector
        var label = m.label(new Bl(m, 0)); label.before(at); like(label, at); m.w32(d.l.sink.p + 0x20, label.p); long U = 0x2000 | T & 0xfff;
        Tu test(long t, long cc, Tu u, Tu v) { var s = m.temp(0x9000); var o = m.reg(0x9000, s); m.w32(o.p + 0x28, s.p); var x = m.ins(COMPARE, t, o, d.at, u, v); s.def = x; var j = jump(label, cc, x, d.at); j.src.next.fl &= ~0x4000L; foreach (var y in new[] { x, j }) { y.line = d.lineGuard.line; m.w32(y.p + 0x1c, m.u32(d.lineGuard.p + 0x1c)); like(y, d.at); } return j; } Tu typed(Tu o, long t) { var c = m.copy(o); if ((c.type & 0x1ffff) != (t & 0x1ffff)) m.recast(c, t); return c; }
        test(d.type, INVERSE[d.cc], typed(d.start, d.wide), typed(limit, d.wide)); d.entry = test(U, 3, typed(count, U), typed(width, U)); d.entry.src.next.fl |= 0x4000; d.guard = false; d.made = true; return n;
    }

    // ---------------------------------------------------------------- parts
    readonly HashSet<Edge> settled = [];
    /// <summary>VECT_CreateMinMaxWorker 101a7350, VECT_TryCreateMinMaxStmt 101eae00: `a < b ? a : b`, as a question or still with a jump, is a minimum (0x557) or maximum (0x558). Only the last one of a statement is looked at</summary>
    void extreme(List<Tu> s, Do d) {
        foreach (var x in Enumerable.Reverse(s)) {
            if (!x.instr) continue; Tu test, by, a, b; long cc; MscBuildQuestion.Asked? q = null;
            if (x.kind == 0x11) { if (FgDoEarlyLateFlowOptsOnce.always(x)) continue; q = MscBuildQuestion.can(m, x); if (q is null) return; m.hit("a condition around an assignment"); (by, a, b, cc, test) = (q.by, q.a, q.b, INVERSE[x.cc & 0x1f], x.src.next.sym.def); }
            else if (x.op == 0x552) { by = x.user(); a = x.src.next; b = a.next; cc = m.u8(x.p + 0x3c); test = x.src.sym.def; } else continue;
            if (cc is < 3 or > 6) return; Tu u = test.src, v = u.next; (Tu o, Tu? at) place(Tu o) => linked(o) && o.sym.def.op == LOAD ? (o.sym.def.src, o.sym.def) : (o, null); var (p, P) = place(u); var (r, R) = place(v); Tu? to = b.kind == 6 && (q is null || q.twin.no) ? by : null; bool less = cc is 3 or 5;
            if (same(a, null, p, P) && same(b, to, r, R)) { } else if (same(a, null, r, R) && same(b, to, p, P)) less = !less; else { m.hit("no minimum"); return; }
            if (q is { twin.no: false } && q.twin.dst.kind == 2 && (m.u32(q.twin.dst.p + 0x14) & 3) != 0 && reads(q.twin.dst) != 1) return; m.hit("a minimum or maximum");
            // VECT_CreateMinMaxStmt 101ea2a0
            test.drop(u); test.drop(v); u.fl &= ~0x40L; v.fl &= ~0x40L; var n = m.tmp(less ? 0x557 : 0x558, test.type, test, u, v); like(n, test); by.cut(); by.after(n); by.replace(by.src, m.copy(n.dst)); if (by.dst.kind == 6 && linked(by.dst.@base)) m.moveTree(by.dst.@base.sym.def, by);
            if (q is { twin: { no: false } twin }) {
                if (twin.dst.kind == 6) { m.hit("a minimum with two stores"); if (reference(twin) is { } r1) { foreach (var e in r1.into.Concat(r1.from)) settled.Add(e); foreach (var w in all.SelectMany(z => z.rows)) if (w.refs.Remove(r1)) break; } }
                else if (twin.dst.kind == 2 && (m.u32(twin.dst.p + 0x14) & 3) != 0) { m.hit("a minimum with two variables"); var phi = readers(by.dst).First(); var top = phi.dst; phi.dropDst(top); top.fl &= ~0x40L; by.replaceDst(by.dst, top); if (by.dst.kind == 1) by.dst.sym.def = by; phi.cut(); }
            }
            test.cut(); if (q is null) x.cut();
            else {
                m.hit("a minimum with a jump"); Bl of(Tu t) => m.blockOf(t); m.cut(of(x), of(x.label())); if (!q.gone.no) { var g = of(q.gone); m.cut(g, of(q.gone.label())); m.way(g, g.next); } MscBuildQuestion.clear(m, x, q.end, q.gone, q.stay);
            }
            int own = part[s[0].p]; s.Clear(); s.AddRange(body(d).Where(t => part[t.p] == own)); return;
        }
        IEnumerable<Tu> readers(Tu o) => m.list().Where(t => t.instr && t.srcs().Any(r => r.kind == 2 && Ssa.link(r) == o || r.kind is 5 or 6 && (!r.@base.no && Ssa.link(r.@base) == o || !r.index.no && Ssa.link(r.index) == o)));
        int reads(Tu o) => readers(o).Sum(t => !t.dst.no && m.u32(t.dst.p + 0x14) >> 2 != 0 && m.u8(t.p + 0x25) is 1 or 2 or 0x12 ? reads(t.dst) : 1);                       // SsaCountRealUses 101e4cc0
        bool same(Tu o, Tu? at, Tu w, Tu? there) => o.cmp(w) == 0 || o.kind == 6 && w.kind == 6 && at is not null && there is not null && dims.TryGetValue(at.p, out var A) && dims.TryGetValue(there.p, out var B) && alike(A, B);
    }
    /// <summary>VECT_SameArrayBaseAndSubscripts 101a9290. Despite its name only the arrays are compared, not the subscripts: `if (a[i+1] &gt; x) a[i] = x` counts as a minimum too</summary>
    static bool alike(List<Dim> A, List<Dim> B) { static Tu? of(Dim s) => s.co.Count == 0 && s.array is { kind: 2 or 3 } a ? a : null; bool one = of(A[0]) is { } a && of(B[0]) is { } b && a.sym.@base == b.sym.@base; if (one) A[0].array!.m.hit("a minimum of two places of one array"); return one; }
    /// <summary>VECT_DistributeInner 101ea8f0: a place that is read in a later round than it was written keeps the statements between from being vectors; what stands before and behind them becomes a loop of its own</summary>
    List<List<List<Tu>>> distribute(Do d, List<List<Tu>> S) {
        List<List<List<Tu>>> one = [S]; if (S.SelectMany(s => s).FirstOrDefault(x => x.instr) is { op: PHI }) return one; int at(Tu x) => S.FindIndex(s => part[s[0].p] == part[x.p]); int A = -1, B = -1;
        for (int k = 0; k < S.Count; k++) foreach (var x in S[k]) { if (!x.instr || !memory(x) || reference(x) is not { } r) continue; foreach (var e in r.from) { int to = at(e.b.at); if (settled.Contains(e) || e.level < d.level || to < 0 || to > k) continue; if (A < 0 || to < A) A = to; if (k > B) B = k; } }
        if (A < 0 || B < 0 || A == B || B >= S.Count - 1 || !S.Skip(B + 1).Any(s => s.Any(x => x.instr)) || !distributable(d, S[B + 1][0]) || !apart(d, S, B + 1, S.Count - 1)) return one;
        bool front = A > 0 && S.Take(A).Any(s => s.Any(x => x.instr)) && distributable(d, S[A][0]); if (front && (!apart(d, S, 0, A - 1) || !apart(d, S, A, B))) return one; m.hit("the loop becomes several");
        return front ? [S[..A], S[A..(B + 1)], S[(B + 1)..]] : [S[..(B + 1)], S[(B + 1)..]];
    }
    /// <summary>VECT_ScalarDependenceDistributable 101eabe0: do these statements read no variable another statement of the loop sets?</summary>
    bool apart(Do d, List<List<Tu>> S, int from, int to) {
        for (int k = from; k <= to; k++) foreach (var x in S[k]) {
            if (!x.instr || address(x)) continue;
            foreach (var o in x.srcs()) {
                if (linked(o) || constant(o) || o.kind is 3 or 4) continue; if (o.kind is not (1 or 2 or 5 or 6)) return false; if (o == d.i || counter(o) && loopOf(o) == d) continue; if (o.kind is 5 or 6 && dims.ContainsKey(x.p)) continue;
                if (o.kind is 5 or 6 || Ssa.link(o).no) { if (body(d).Any(i => i.instr && i.dsts().Any(q => q.meets(o)))) return false; continue; }
                var s = Ssa.link(Ssa.link(o)); if (s.no) return false; if (owner.GetValueOrDefault(s.p) != d) continue; int at = S.FindIndex(q => part[q[0].p] == part[s.p]); if (at < from || at > to) return false;
            }
        }
        return true;
    }
    /// <summary>VECT_ScalarPromote_BeforeCommit 101749d0: a vector variable for every variable that is read in the part and set outside of it. The answer: their definitions</summary>
    HashSet<long> promote(Do d, List<List<Tu>> P, ref int isa) {
        var known = new HashSet<long>(); plains = []; shifts = [];
        foreach (var s in P) foreach (var x in s) {
            if (!x.instr || x.op == PHI || address(x)) continue;
            foreach (var o in x.srcs()) {
                if (o.kind != 2 || linked(o) || counter(o)) continue; var l = Ssa.link(o); if (l.no || number(l) == 0 || Ssa.link(l).no || !form(0x56b, o.type, o.type, ref isa) || o.cls is 6 or 7 || l.cls is 6 or 7) continue;
                long n = o.sym.@base.id; if (!steady(o, d) && (d.enters.Contains(n) || d.leaves.Contains(n))) continue; var K = x.op is 0x530 or 0x537 && x.src.next == o ? shifts : plains; if (K.ContainsKey(number(l))) continue; K[number(l)] = (l, m.variable(vector(o.type))); known.Add(number(l)); m.hit("a vector for a variable");
            }
        }
        return known;
    }
    /// <summary>VECT_CgVectorizeType 10175000</summary>
    static long vector(long t) => t == 0x5004 ? 0xc010 : t == 0x5008 ? 0xd010 : 0xe010;

    // ---------------------------------------------------------------- can it be written with vectors?
    /// <summary>VECT_CommitToSimpleVectorCodeGen 101e8af0; the numbers are those of the compiler's messages</summary>
    bool commit(Do d, List<List<Tu>> S, HashSet<long> known, HashSet<long> kept, long T, ref int isa) {
        bool said(string why) { m.hit("no vector code: " + why); return false; } if (m.T(0xdd08) == 0) return said("compiled for size (1404)"); long L = 0; bool useful = false; long wider(long a, long b) => a == 0 || (b & 0xfff) > (a & 0xfff) ? b : a;
        foreach (var s in S) {
            long B = 0;
            foreach (var x in s) {
                if (!x.instr || x.op == PHI) continue; if (x.kind == 0xe) return said("a call (1200)"); if (x.kind == 0x11) return said("a condition (1100)"); if (x.op == COPY && m.u32(x.p + 0x14) == 0 && linked(x.dst)) return said("a copy to a temporary (1305)");
                if (x.op == CONVERT && !address(x) && !form(CONVERT, x.type, x.src.type, ref isa)) return said("a conversion (1101)"); if (x.srcs().Any(o => linked(o) && !o.sym.@base.part.no && ((o.sym.def.type ^ o.type) & 0xfff) != 0)) return said("a part of a value (1101)");
                if (memory(x)) {
                    if (x.op == LOAD && linked(x.dst) && kept.Contains(x.dst.sym.p)) continue; if (!dims.TryGetValue(x.p, out var D) || d.bad) return said("a place that is not known (1200)"); if (!access(x, D, d, out bool up)) return said("an access that jumps (1203)");
                    if ((!up || D[0].member) && !(x.cls is >= 1 and <= 4 && x.size is 4 or 8 || x.type is 0x5004 or 0x5008)) return said("an access with gaps (1202)"); var a = D[0].array!;
                    if (a.kind != 3 && !D[0].pointer) { var l = Ssa.link(a); bool scan = a.kind is not (1 or 2) || fixedly(a) || l.no || number(l) == 0; if (scan ? S.SelectMany(q => q).Any(i => i.instr && m.u32(i.p + 0x14) == 0 && i.dsts().Any(q => q.meets(a))) : Ssa.link(l) is var t && t.kind != 0x17 && owner.GetValueOrDefault(t.p) == d) return said("an array that changes (1201)"); }
                    if (crosses(x, d)) return said("a dependence (1200)"); B = wider(B, x.type); if (x.op == COPY && x.srcs().Any(o => o == d.i || counter(o) && loopOf(o) == d)) useful = true; continue;
                }
                if (m.u32(x.p + 0x14) != 0) continue; if (x.cls is not (>= 1 and <= 5)) return said("a type (1102)");
                switch (x.op) {
                    case 0x50d or 0x517: break; case COPY: B = wider(B, x.type); break; case COMPARE: return said("a comparison (1100)"); case CONVERT: B = wider(wider(B, x.type), x.src.type); useful = true; break;
                    case 0x530 or 0x537: var c = x.src.next; if (!form(x.op, x.type, x.type, ref isa) || !constant(c) && !(c.kind == 2 && known.Contains(number(Ssa.link(c))) && Ssa.link(Ssa.link(c)) is var by && (by.kind == 0x17 || owner.GetValueOrDefault(by.p) != d))) return said("a shift (1103)"); goto default;
                    default: if (!form(x.op == 0x553 ? opcode(m.u16(x.p + 0x48)) : x.op, x.type, x.type, ref isa)) return said("an operation without vectors (1102)"); B = wider(B, x.type); useful = true; break;
                }
            }
            if (B == 0) continue; if (L == 0) L = B; else if (((L ^ B) & 0xfff) != 0) return said("several widths (1304)");
        }
        if (!useful || L == 0) return said("nothing to calculate (1300)"); if ((L >> 12 & 0x1f) is 6 or 7 or >= 0xc and <= 0xe) return said("a type (1305)"); var sums = new HashSet<long>(); bool first = true;
        foreach (var x in S.SelectMany(s => s)) {
            if (!x.instr || address(x)) continue; if (x.op == PHI) { if (!first) continue; if (!reduction(x, d, known, out _, out _, out _)) return said("a value that goes round (1105)"); if (d.seconds > 0) return said("a sum and another counter (1303)"); sums.Add(x.dst.sym.id); continue; }
            if (memory(x) && !form(x.op == COPY ? 0x513 : LOAD, x.type, x.type, ref isa, (x.type & 0xfff) * 128 / (T & 0xfff))) return said("a width of memory (1105)"); first = false;
            foreach (var (o, target) in x.dsts().Select(o => (o, true)).Concat(x.srcs().Select(o => (o, false)))) {
                if ((o.fl & 0x80) != 0 || linked(o) || o.kind == 6 || constant(o) && form(0x56b, o.type, o.type, ref isa) || o.kind == 2 && sums.Contains(o.sym.id)) continue; if (!target && (o == d.i || counter(o) && loopOf(o) == d) && o.type is 0x1004 or 0x2004 or 0x1008 or 0x2008 && form(0x56b, o.type, o.type, ref isa)) continue;
                if (o.kind != 2 || !known.Contains(number(o == x.dst ? o : Ssa.link(o)))) return said("a variable (1104)");
            }
        }
        if ((m.u32(m.T(0x850) + 0x398) & 0x100000) != 0 && isa >= 2) return said("the instruction set (1401)"); return true;
    }
    bool fixedly(Tu o) { long r = o.kind == 1 ? m.u32(o.p + 0x28) : 0; return r != 0 && m.u8(r + 8) == 1; }
    /// <summary>VECT_CheckForEdge 101a3ef0, with the order: is the place read or written again by an earlier statement of a later round? An edge a minimum has settled (+0x2c) does not count</summary>
    bool crosses(Tu x, Do d) => reference(x) is { } r && r.from.Any(e => !settled.Contains(e) && e.level >= d.level && (part[e.b.at.p] < part[x.p] || part[e.b.at.p] == part[x.p] && x.op != LOAD));
    /// <summary>VECT_RecognizeReduction 10176f40, VECT_ClimbReductionTree 10177220: s = s + .. and nobody else in the loop reads s</summary>
    bool reduction(Tu x, Do d, HashSet<long> known, out Tu start, out Tu copy, out Tu sum) {
        start = copy = sum = none; if (x.dst.kind != 2 || x.cls == 5 && (m.u32(m.T(0xdccc) + 0x20) & 0x1000) != 0) return false; Tu inside = none; int n = 0; foreach (var o in x.srcs()) { if (Ssa.link(o).no) return false; var s = Ssa.link(Ssa.link(o)); if (s.op is not (COPY or PHI)) return false; if (owner.GetValueOrDefault(s.p) == d) inside = s; else start = s; if (++n > 2) return false; }
        if (inside.no || inside.op != COPY || !linked(inside.src) || inside.src.sym.def is not { op: ADD or SUB } a || a.cls is >= 1 and <= 4 && m.u32(a.p + 0x14) != 0) return false; if (!a.srcs().Any(o => o.kind == 2 && o.sym.id == x.dst.sym.id) || !a.srcs().Any(o => linked(o) || constant(o))) return false;
        copy = inside; sum = a; bool read(Tu def, Tu but) => body(d).Any(i => i.instr && i != but && i.srcs().Any(o => o.kind is 1 or 2 && Ssa.link(o) == def)); return !read(inside.dst, x) && !read(x.dst, a) && climb(a);
        bool climb(Tu t) { if (t.op == LOAD) return true; if (t.cls is >= 1 and <= 4 && m.u32(t.p + 0x14) != 0) return false; return t.srcs().All(o => o.kind == 2 ? number(Ssa.link(o)) is var k && k != 0 && known.Contains(k) || o.sym.id == x.dst.sym.id : linked(o) ? climb(o.sym.def) : constant(o)); }
    }
}
