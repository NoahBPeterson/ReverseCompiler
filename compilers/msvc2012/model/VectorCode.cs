using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>The part of a loop that was taken apart for vectors is written with them (VECT_InnerLoopCodeGen 10173f50 and what it calls), and the checks in front of it that lead past it</summary>
public sealed partial class Vectorize {
    const long ARG = 0x50d, CALL = 0x553, FLOAT = 0x5004; SortedDictionary<long, (Tu def, Tu value)> plains = [], shifts = [], loads = [];
    /// <summary>VectorOpcodeTable::match 10174970, 101749a0: the number of the intrinsic</summary>
    static long code(long op, long to, long from, long bits = 128) { int isa = 0; return find(op, to, from, bits, ref isa); }
    static bool wide(long t) => (t >> 12 & 0x1f) is >= 0xc and <= 0xe && (t & 0xfff) <= 16; static long vector(long t, long bytes) => vector(t) & ~0xfffL | bytes;
    /// <summary>VECT_CgUnvectorizeType 10176980</summary>
    static long single(long v) => (v >> 12 & 0x1f) switch { 0xd => 0x5008, 0xc => FLOAT, _ => 0x1004 }; Tu zero(long T) => (T >> 12 & 0x1f) == 5 ? new Expr(m).constantAt(T, 0x10304dc0) : m.num(T, 0);
    /// <summary>MakeIntrinsic, MakeTmpIntrinsic: without a destination it gets a temporary</summary>
    Tu calls(long n, long T, Tu? dst, Tu at, params Tu[] src) { if (n == 0) throw new NotImplementedException("a vector instruction that does not exist"); var x = dst is null ? m.tmp(CALL, T, at, src) : m.ins(CALL, T, dst, at, src); x.kind = 0x12; m.w16(x.p + 0x48, n); return x; }
    Tu arg(long T, Tu v, Tu at) => m.tmp(ARG, T, at, v).dst; Tu places(long set) { var y = m.make(0xb, 0x50c, m.glob(0x103f3874)); m.w32(y.p + 0x24, set); return y; }
    static IEnumerable<Tu> raw(Do d) { for (var x = d.l.head.first; x != d.l.tail.end; x = x.next) yield return x; } static List<Tu> steps(Do d) => raw(d).Where(x => x.instr).ToList(); void marked(Tu n, Tu x) { m.w32(n.p + 0x14, m.u32(x.p + 0x14)); like(n, x); if (dims.TryGetValue(x.p, out var D)) dims[n.p] = D; }
    static Tu taken(Tu x, Tu o) { x.drop(o); o.fl &= ~0x40L; return o; }

    /// <summary>VECT_InnerLoopCodeGen 10173f50</summary>
    void write(Do d, HashSet<long> known) {
        m.hit("a loop with vectors"); parens(d); foreach (var x in steps(d)) if (x.op == PHI && !address(x) && reduction(x, d, known, out var start, out var copy, out var add)) sum(d, x, start, copy, add);
        reciprocals(d); promoted(d); expand(d); foreach (var x in steps(d)) if (!address(x)) { m.line = x.line; generate(d, x); } m.w32(m.func + 0xe8, m.u32(m.func + 0xe8) | 0x10);
        long T = d.vector; foreach (var a in d.adds) { var c = a.src.kind == 7 ? a.src : a.src.next; a.replace(c, m.num(c.type, c.val * 16 / (T & 0xfff))); m.hit("another counter makes the step of a vector"); }                    // VECT_ModifySecondaryIVStrides 101eab50
        d.vectors = true;
    }
    /// <summary>VECT_CleanupOpParen 10175ab0: 0x517, a pair of brackets, goes</summary>
    void parens(Do d) {
        foreach (var x in Enumerable.Reverse(steps(d))) {
            if (x.op != 0x517 || address(x)) continue; m.hit("brackets in a loop with vectors");
            if (!linked(x.dst)) { var s = x.src.sym.def; var r = x.dst; x.dropDst(r); r.fl &= ~0x40L; x.cut(); s.replaceDst(s.dst, r); } else { var u = x.user(out var by); var o = taken(x, x.src); u.replace(by, o); x.cut(); }
        }
    }

    // ---------------------------------------------------------------- sums
    /// <summary>VECT_GenerateScalarReductionCode 10176b90: a vector of sums, which starts with the value of the variable and zeros, and is added up behind the loop</summary>
    void sum(Do d, Tu phi, Tu start, Tu copy, Tu add) {
        bool twice = simple(d, copy, add); m.hit(twice ? "a sum, two vectors in a round" : "a sum with vectors"); long T = start.type, V = vector(T); var all = m.variable(V); var set = calls(code(0x56c, T, T), V, all, d.at);
        set.append(arg(T, m.copy(start.dst), set)); var nil = zero(T); for (int i = 1; i < 16 / (T & 0xfff); i++) set.append(arg(T, m.copy(nil), set));
        var last = add.srcs().Last(o => o.kind == 2 && o.sym.id == start.dst.sym.id); add.replace(last, m.copy(all)); add.replaceDst(add.dst, m.copy(all)); Tu? other = twice ? second(d, copy, T, set, add) : null;
        var at = d.l.sink.end; if (other is not null) { m.hit("the two sums are added"); var a = arg(V, m.copy(all), at); var b = arg(V, m.copy(other), at); calls(code(ADD, copy.type, copy.type), V, m.copy(all), at, a, b); }                    // VECT_CgReductionVectorToScalar 10176d60
        var one = calls(0xc09, copy.type, null, at, arg(V, m.copy(all), at)); copy.replace(copy.src, one.dst); copy.cut(); copy.before(at); if (twice) { d.step = m.num(d.step.type, d.step.val * 2); d.lanes!.val *= 2; } phi.remove();
    }
    /// <summary>VECT_SimpleReduction 10176e50: the loop does nothing but add up what it loads</summary>
    bool simple(Do d, Tu copy, Tu add) {
        if (d.apart || copy.src.sym.def != add) return false; var L = steps(d); int at = L.IndexOf(copy); if (L.Skip(at + 1).Any(x => x.op != PHI)) return false; if (raw(d).TakeWhile(x => part[x.p] != part[copy.p]).Any(x => x.instr && x.op != PHI)) return false;                              // every part is a block of its own
        var b = add.src.next; return copy.dst.kind == 2 && add.src.kind == 2 && copy.dst.sym.@base.id == add.src.sym.@base.id && linked(b) && b.sym.def.op == LOAD && dims.TryGetValue(b.sym.def.p, out var D) && !D[0].member;
    }
    /// <summary>VECT_UnrollReduction 10177310, VECT_WidenConverts_FeedLd 10177450: a second sum for the next 16 bytes</summary>
    Tu? second(Do d, Tu copy, long T, Tu set, Tu add) {
        var load = add.src.next.sym.def; if (load.op != LOAD) return null; long V = set.type; var all = m.variable(V); var nil = zero(T); long E = (T >> 12 & 0x1f) == 5 ? V & ~0xfffL | T & 0xfff : T; nil.type = E; var at = set.next; calls(code(0x56b, T, T), V, all, at, arg(E, nil, at));
        var next = load.next; var b = load.src.@base; var (first, _, leaf) = LoptCalc.again(m, b.sym); for (var x = first; !x.no;) { var n = x.next; x.before(next); marked(x, load); x = n; } var by = m.tmp(ADD, leaf.type, next, m.copy(leaf), m.num(leaf.type, 16)); marked(by, load);
        var far = m.copy(by.dst); if (far.type != b.type) m.recast(far, b.type); var from = m.ea(6, 0x4fe, load.src.type, null, far, none, 0, 1); from.aset = load.src.aset; var more = m.tmp(LOAD, load.type, next, from); marked(more, load);
        var sum = new Expr(m).clone(add); sum.after(copy); like(sum, add); sum.replace(sum.src.next, m.copy(more.dst)); sum.replace(sum.src, m.copy(all)); sum.replaceDst(sum.dst, m.copy(all)); return all;
    }

    // ---------------------------------------------------------------- what is the same in all lanes
    /// <summary>VECT_IdentifyReciprocals 10175a20, only without /fp:precise and only for float: a / b is a * (1 / b), and 1 / sqrt(b) has an instruction of its own</summary>
    void reciprocals(Do d) {
        if ((m.u32(m.T(0xdccc) + 0x20) & 0x1000) != 0) return; static double real(Tu o) => BitConverter.Int64BitsToDouble(m64(o)); static long m64(Tu o) => o.m.i64(o.p + 0x24); void set(Tu x, Tu dst) { x.dst.sym.def = x; }
        foreach (var x in steps(d)) {
            if (address(x) || x.op != DIV || x.type != FLOAT) continue; var a = x.src; bool minus = a.kind == 8 && real(a) == -1;
            if (a.kind != 8 || real(a) != 1 && !minus) { m.hit("a division becomes a multiplication"); var b = taken(x, a.next); var q = m.tmp(0x55b, x.type, x, b); like(q, x); x.op = MUL; x.append(q.dst); continue; }
            var y = x; var c = a.next; if (linked(c) && c.sym.def is { kind: 0x12 } root && m.u16(root.p + 0x48) is 0x5c or 0xe6) { m.hit("1 / sqrt"); var r = x.dst; x.dropDst(r); r.fl &= ~0x40L; var hand = root.src.sym.def; var v = taken(hand, hand.src); y = m.ins(0x55a, x.type, r, none, v); y.after(x); like(y, x); y.dst.sym.def = y; hand.cut(); root.cut(); x.cut(); }
            else { m.hit("1 / b"); x.op = 0x55b; x.drop(a); }
            if (minus) { var r = y.dst; y.dropDst(r); r.fl &= ~0x40L; var s = m.temp(r.type); var o = m.reg(r.type, s); m.w32(o.p + 0x28, s.p); y.appendDst(o); s.def = y; var n = m.ins(0x516, y.type, r, none, m.copy(y.dst)); n.after(y); like(n, y); if (n.dst.kind == 1) n.dst.sym.def = n; }
        }
    }
    /// <summary>VECT_ScalarPromote_AfterCommit 10174670, .._ReplaceSrcCallback 10174e50: the variables read in the loop and set outside of it, each as a vector with the same value in all lanes; in the order of the numbers of their definitions</summary>
    void promoted(Do d) {
        foreach (var x in steps(d)) {
            if (address(x)) continue;
            foreach (var o in x.srcs().ToList()) {
                if (o.kind is not (1 or 2)) continue; var l = Ssa.link(o); if (!l.no && (plains.ContainsKey(number(l)) || shifts.ContainsKey(number(l)))) { x.replace(o, m.copy((x.op is 0x530 or 0x537 && x.src.next == o ? shifts : plains)[number(l)].value)); continue; }
                if (linked(o) && loads.TryGetValue(o.sym.id, out var L)) x.replace(o, m.copy(L.value));
            }
        }
        foreach (var (K, spread) in new[] { (plains, true), (shifts, false) }) foreach (var (def, value) in K.Values) { var by = Ssa.link(def); if (by.kind != 0x17 && owner.GetValueOrDefault(by.p) == d) { m.hit("a variable set in the loop is a vector"); by.replaceDst(def, m.copy(value)); } else define(d.at, def, value, spread); }
        foreach (var (def, value) in loads.Values) { m.hit("a load that does not change goes in front"); m.moveTree(def.sym.def, d.at); define(d.at, def, value, true); }
    }
    /// <summary>VECT_ScalarPromote_CreateDefIntrinsic 101769e0</summary>
    void define(Tu at, Tu from, Tu value, bool spread) {
        var o = m.copy(from); long t = (o.type >> 12 & 0x1f) is >= 1 and <= 4 ? o.type : vector(o.type, o.type & 0xfff), V = vector(o.type), n = spread ? code(0x56b, o.type, o.type) : 0x2f6; if (spread) o.type = t; calls(n, V, value, at, arg(t, o, at));
    }
    /// <summary>VECT_ScalarExpand 10175b90: constants and the counter; the counter in all lanes plus 0, 1, 2 ..</summary>
    void expand(Do d) {
        Tu? step = null;
        foreach (var x in steps(d)) {
            if (address(x)) continue;
            foreach (var o in x.srcs().ToList()) {
                if (!constant(o) && o != d.i && !(counter(o) && loopOf(o) == d)) continue; long T = o.type, V = vector(T), n = x.op is 0x530 or 0x537 && x.src.next == o ? 0x2f6 : code(0x56b, T, T); var value = calls(n, V, null, x, arg(T, m.copy(o), x)).dst;
                if (o.kind == 2) {
                    m.hit("the counter in a vector"); if (step is null) { step = m.variable(V); var set = calls(code(0x56c, T, T), V, step, d.at); for (int i = 0; i < 16 / (T & 0xfff); i++) { var c = m.use(arg(T, m.num(T, i), set)); c.next = set.src; set.src = c; } }
                    var a = arg(V, m.copy(step), x); var b = arg(V, value, x); value = calls(code(ADD, T, T), V, null, x, a, b).dst;
                }
                x.replace(o, m.copy(value));
            }
        }
    }

    // ---------------------------------------------------------------- one instruction after the other
    /// <summary>VECT_CgGetVectorSource 101755b0: the vector instruction stands directly in front of the one it is made for</summary>
    static Tu source(Tu o) => wide(o.type) ? o : o.sym.def.prev.dst;
    /// <summary>VECT_GenSIMDInstructions 10173ff0</summary>
    void generate(Do d, Tu x) {
        switch (x.op) {
            case ARG or PHI: break; case LOAD: load(d, x); break; case CONVERT: change(x); break; case CALL: if (vectorIntrinsic(m.u16(x.p + 0x48))) { m.hit("a function with vectors"); library(x); } break; default: operation(x); break;
            case COPY: if (x.dst.kind == 6) store(d, x); else if (linked(x.src)) { m.hit("a vector for a variable of the loop"); var by = wide(x.src.type) ? x.src.sym.def : x.src.sym.def.prev; var r = x.dst; x.dropDst(r); r.fl &= ~0x40L; by.replaceDst(by.dst, r); x.remove(); } else x.type = x.src.type; break;
        }
    }
    /// <summary>VECT_GenIntrinsicIntrinsic 10177560</summary>
    void library(Tu x) { long V = vector(x.type), k = opcode(m.u16(x.p + 0x48)); var n = calls(code(k, x.type, x.type), V, null, x); foreach (var o in x.srcs()) n.append(arg(V, m.copy(source(o.sym.def.src)), n)); }
    /// <summary>VECT_GenOpIntrinsic 10175390</summary>
    void operation(Tu x) {
        long n = code(x.op, x.type, x.type), V = vector(x.type); var A = x.srcs().Take(2).ToList().Select(o => arg(V, m.copy(source(o)), x)).ToList(); var next = x.next; bool gone = !x.dst.no && wide(x.dst.type); Tu y;
        if (gone) { var r = x.dst; x.dropDst(r); r.fl &= ~0x40L; y = calls(n, V, r, x); if (r.kind == 1) r.sym.def = y; x.cut(); } else y = calls(n, V, null, x);
        foreach (var a in A) y.append(a);
        if (n is 0x1c1 or 0x1c3) refine(y, gone ? next : x, n); if (!gone) m.w8(x.p + 0x24, 1);
    }
    /// <summary>VECT_CgMdGenErrorTerm 102548b0: one step of Newton behind the estimate, y = 2y - y * y * x or y = y * (y * y * x - 3) * -0.5</summary>
    void refine(Tu t, Tu at, long n) {
        long V = t.type; Tu X = m.variable(V), Y = m.variable(V); var hand = t.src.sym.def; var o = taken(hand, hand.src); m.ins(COPY, V, X, hand, o); hand.append(m.copy(X)); var r = t.dst; t.dropDst(r); r.fl &= ~0x40L; var c = m.ins(COPY, V, r, none, m.copy(Y)); c.after(t); t.appendDst(m.copy(Y)); if (r.kind == 1) r.sym.def = c;
        long mul = code(MUL, FLOAT, FLOAT), add = code(ADD, FLOAT, FLOAT), sub = code(SUB, FLOAT, FLOAT), all = code(0x56b, FLOAT, FLOAT); Tu both(long k, Tu a, Tu b, Tu? to = null) { var u = arg(V, m.copy(a), at); var v = arg(V, m.copy(b), at); return calls(k, V, to, at, u, v).dst; } Tu real(long va) => calls(all, V, null, at, arg(FLOAT, new Expr(m).constantAt(FLOAT, va), at)).dst;
        if (n == 0x1c1) { m.hit("a better 1 / x"); var two = both(add, Y, Y); var square = both(mul, Y, Y); var p = both(mul, square, X); both(sub, two, p, m.copy(Y)); }
        else { m.hit("a better 1 / sqrt(x)"); var p = both(mul, X, Y); var square = both(mul, p, Y); var three = real(0x10304d90); var less = both(sub, square, three); var scaled = both(mul, Y, less); var half = real(0x10304d78); both(mul, scaled, half, m.copy(Y)); }
    }
    /// <summary>VECT_GenConvertIntrinsic 101766e0: where the sizes differ only the lower half of a register is meant</summary>
    void change(Tu x) {
        var at = x; var o = source(x.src); long S = o.type, T; Tu r;
        if (wide(x.dst.type)) { r = x.dst; T = r.type; x.dropDst(r); r.fl &= ~0x40L; if (o == x.src) o = taken(x, o); at = x.next; x.cut(); } else { T = vector(x.type); var s = m.temp(T); r = m.reg(T, s); m.w32(r.p + 0x28, s.p); }
        long from = single(S), to = single(T), a = from & 0xfff, b = to & 0xfff; if (a < b) o = m.tmp(CONVERT, S & ~0xfffL | a * 16 / b, at, m.copy(o)).dst; var y = calls(code(CONVERT, to, from), T, r, at, arg(o.type, m.copy(o), at));
        if (a > b) { long N = T & ~0xfffL | b * 16 / a; y.type = N; y.dropDst(y.dst); var s = m.temp(N); var q = m.reg(N, s); m.w32(q.p + 0x28, s.p); y.appendDst(q); s.def = y; y = m.ins(CONVERT, T, m.copy(r), at, m.copy(q)); } if (r.kind == 1) r.sym.def = y;
    }
    long bits(Tu x) => (x.type & 0xfff) * 128 / (current!.vector & 0xfff); Do? current;                                                                                                                              // VECT_CgGetMemoryOperationWidth 101752d0
    /// <summary>the address of a place i rounds further on: the calculation once more, with the counter + i</summary>
    Tu further(Do d, Tu x, Tu b, int i) {
        var (first, _, leaf) = LoptCalc.again(m, b.sym); var L = new List<Tu>(); for (var t = first; !t.no;) { var n = t.next; t.before(x); L.Add(t); t = n; }
        foreach (var t in L) if (t.instr) foreach (var o in t.srcs().ToList()) if (o.kind == 2 && o.sym.id == d.i.sym.id) t.replace(o, m.tmp(ADD, o.type, t, m.copy(o), m.num(o.type, i)).dst); return leaf;
    }
    /// <summary>VECT_GenLoadIntrinsic 101743a0</summary>
    void load(Do d, Tu x) {
        current = d; long w = bits(x), V = vector(x.type, w / 8); Tu y; var D = dims[x.p]; if (!access(x, D, d, out bool up)) throw new NotImplementedException("a load that cannot be a vector"); var b = x.src.@base;
        if (up && !D[0].member) { y = calls(code(LOAD, x.type, x.type, w), V, null, x, arg(b.type, m.copy(b), x)); y.append(places(m.piece(x.src.aset, 0, w / 8))); }
        else { m.hit("a load with gaps"); int n = (int)(w / 8 / x.size); var A = new Tu[n]; for (int i = 1; i < n; i++) A[i] = further(d, x, b, i); A[0] = b.sym.def.dst; y = apart(x, A, D[^1].extent); }
        if (w < 128) y = m.tmp(CONVERT, V & ~0xfffL | 16, x, y.dst); m.w8(x.p + 0x24, 1); m.w8(x.user().p + 0x24, 1);
    }
    /// <summary>VECT_CgMdLoadNoncontiguous 101777d0 with its forms for two lanes 10254da0, 10254e90, 10178da0</summary>
    Tu apart(Tu x, Tu[] A, long far) {
        long T = x.type, V = vector(T, 16), n = A.Length; Tu read(int i, long off) => m.ea(6, 0x4fe, T, null, m.copy(A[i]), none, 0, 1) is var o && (o.aset = m.piece(x.src.aset, off, T & 0xfff)) >= 0 ? o : o; Tu value(int i, long off) => arg(T, m.tmp(LOAD, T, x, read(i, off)).dst, x);
        if (n == 2 && T == FLOAT) { m.hit("two floats with gaps"); Tu get(int i) => calls(0x201, V, null, x, arg(A[i].type, m.copy(A[i]), x)); var lo = get(0); var hi = get(1); var a = arg(V, lo.dst, x); var b = arg(V, hi.dst, x); return calls(0x1ec, V, null, x, a, b); }
        if (n == 2 && T is 0x1004 or 0x2004 && n == 2) { m.hit("two numbers with gaps"); var lo = calls(0x2f6, V, null, x, value(0, 0)); var hi = calls(0x2f6, V, null, x, value(1, far)); var a = arg(V, lo.dst, x); var b = arg(V, hi.dst, x); return calls(0x307, V, null, x, a, b); }
        if (n == 2 && T is 0x1008 or 0x2008 && n == 2) {
            m.hit("two long numbers with gaps"); var all = m.variable(V); calls(0x30b, V, all, x, arg(A[0].type, m.copy(A[0]), x)).append(places(m.piece(x.src.aset, 0, 8))); var lo = arg(V, m.copy(all), x); var y = calls(0x2a9, m.glob(0x103fa884), m.copy(all), x, lo, arg(A[1].type, m.copy(A[1]), x)); y.append(places(m.piece(x.src.aset, far, 8))); return y;
        }
        m.hit("a vector put together from loads"); var set = calls(code(0x56c, T, T), V, null, x); for (int i = 0; i < n; i++) { var o = m.use(arg(T, m.tmp(LOAD, T, set, read(i, far * i)).dst, set)); o.next = set.src; set.src = o; } return set;
    }
    /// <summary>VECT_GenStoreIntrinsic 10175670</summary>
    void store(Do d, Tu x) {
        current = d; long w = bits(x), V = vector(x.type, w / 8); var v = source(x.src); if (w < 128) v = m.tmp(CONVERT, V, x, m.copy(v)).dst; var D = dims[x.p]; if (!access(x, D, d, out bool up)) throw new NotImplementedException("a store that cannot be a vector"); var b = x.dst.@base;
        if (up && !D[0].member) { var a = arg(b.type, m.copy(b), x); var c = arg(v.type, m.copy(v), x); calls(code(0x513, x.type, x.type, w), V, places(m.piece(x.dst.aset, 0, w / 8)), x, a, c); }
        else {
            m.hit("a store with gaps"); var all = m.variable(v.type); m.ins(COPY, v.type, all, x, m.copy(v)); int n = (int)(w / 8 / x.size); var A = new Tu[n]; A[0] = x.dst; for (int i = 1; i < n; i++) { var far = further(d, x, b, i); A[i] = m.ea(6, 0x4fe, x.type, null, m.copy(far), none, 0, 1); A[i].aset = m.piece(x.dst.aset, D[^1].extent * i, x.size); } scatter(x, all, A);
        }
        x.cut();
    }
    /// <summary>VECT_CgMdStoreNoncontiguous and its forms: one lane after the other is moved to the front and stored</summary>
    void scatter(Tu x, Tu all, Tu[] A) {
        long V = all.type, I = m.glob(0x103fa87c), T = A[0].type; Tu hand() => arg(V, m.copy(all), x); void put(int i) => calls(0x756, FLOAT, m.copy(A[i]), x, hand());
        switch (V) {
            case 0xc008 or 0xc010: put(0); { var a = hand(); var b = hand(); calls(0x1ea, V, m.copy(all), x, a, b, arg(I, m.num(I, 0xe5), x)); } put(1); if (V == 0xc008) break; for (int i = 2; i < 4; i++) { var a = hand(); var b = hand(); calls(0x1eb, V, m.copy(all), x, a, b); put(i); } break;
            case 0xd010: { var set = places(m.piece(A[0].aset, 0, 16)); foreach (var (o, n) in new[] { (A[0], 0x2b7L), (A[1], 0x2b6L) }) { var a = arg(T, m.copy(o.@base), x); calls(n, V, m.copy(set), x, a, hand()); } break; }
            default: bool four = V == 0xe008 || (T & 0xfff) == 4; for (int i = 0; i < A.Length; i++) { if (i > 0) { var a = hand(); calls(0x2e6, V, m.copy(all), x, a, arg(I, m.num(I, four ? 4 : 8), x)); } m.ins(COPY, T, m.copy(A[i]), x, calls(four ? 0x2f7 : 0x75b, T, null, x, hand()).dst); } break;
        }
    }

    // ---------------------------------------------------------------- behind it
    /// <summary>VECT_SimpleCodeGenRemoveVectAbstractions 10163a80, VECT_DetermineUnrollCount 10163b40, VECT_LurCountTuples 101a8050: what is left of the old loop goes; a short loop of real numbers gets two vectors a round</summary>
    void finish(Do d) {
        foreach (var x in steps(d)) if (m.u8(x.p + 0x24) != 0) { if (!x.dst.no && linked(x.dst) && x.user() is { no: false } u) m.w8(u.p + 0x24, 1); x.dst.sym.def = none; x.remove(); }
        if ((d.vector >> 12 & 0x1f) is >= 1 and <= 4) return; int loads = 0, stores = 0; bool plain = true;
        foreach (var x in steps(d)) if (x.op == CALL && wide(x.type)) switch (m.u16(x.p + 0x48)) { case 0x205 or 0x2a7 or 0x2a8 or 0x30a or 0x30b or 0x804 or 0x806: loads++; break; case 0x20a or 0x2b1 or 0x2b4 or 0x31b or 0x31c or 0x805 or 0x807: stores++; plain &= !indexed(x); break; }
        if (plain || loads + stores < 5) d.more = 1;
        bool indexed(Tu x) { var a = x.src.sym.def.src; if (!linked(a) || a.sym.def.op != ADD) return false; var b = a.sym.def.src; var i = b.next; if (b.kind is not (2 or 3) || !linked(i) || i.sym.def.op != MUL) return false; i = i.sym.def.src; if (linked(i) && i.sym.def.op is CONVERT or COPY) i = i.sym.def.src; return i.kind == 2 && i.sym.@base == d.i.sym.@base; }
    }
    /// <summary>VNF_UnrollLoop 101644c0</summary>
    void unroll(Do d) {
        if (d.more == 0 || d.adds.Count > 0 || d.apart) return; m.hit("two vectors a round"); var body = raw(d).Where(x => x.kind != 0x19).ToList(); var end = d.l.tail.end; long by = d.step.val;
        for (int k = 1; k <= d.more; k++) foreach (var x in Copied.list(m, body)) { x.before(end); like(x, d.l.head.first); if (x.instr) foreach (var o in x.srcs().ToList()) if (o.kind == 2 && o.sym.@base == d.i.sym.@base) { var n = m.tmp(ADD, o.type, x, m.copy(o), m.num(o.type, by * k)); like(n, x); x.replace(o, n.dst); } }
        d.step = m.num(d.step.type, by * (d.more + 1)); d.lanes!.val *= d.more + 1;
    }
    /// <summary>VECT_IsaRuntimeChecks 101b1280: can this processor do it?</summary>
    void able(Do d, int isa, Tu rest) {
        long sw = m.T(0x850); int have = m.u8(sw + 0x364) != 0 ? 3 : m.u8(sw + 0x363) != 0 ? 2 : 1; if (have >= isa) return; m.hit("a check of the processor"); long fe = m.glob(0x103e7778), I = m.glob(0x103f38a0); var v = new Interference(m).variable(fe); for (long e = m.T(0x858 + (m.u32(fe + 0x28) & 0x3ff) * 4); e != 0; e = m.u32(e)) if (m.u32(e + 4) == fe) m.w32(e + 0xc, 1);
        var o = m.make(2, 0x4fc, v.type); o.sym = v; check(I, 3, o, m.num(I, isa), rest, d.entry!.next, d);
    }
    void check(long T, long cc, Tu a, Tu b, Tu to, Tu at, Do d) { var s = m.temp(0x9000); var o = m.reg(0x9000, s); m.w32(o.p + 0x28, s.p); var x = m.ins(COMPARE, T, o, at, a, b); s.def = x; like(x, d.at); var j = jump(to, cc, x, at); j.src.next.fl &= ~0x4000L; j.line = x.line; like(j, d.at); }
    /// <summary>DataDependence::DD_AppendRuntimeChecks 101681f0: the first and the last place of one array against those of the other</summary>
    void separate(Do d, Tu rest) {
        var at = d.l.pad.end.prev; while (at.op != 0x535) at = at.prev; long I = d.i.type;
        foreach (var (v, w) in d.pairs) {
            m.hit("a check that two arrays lie apart"); Tu low = m.copy(d.start), high = m.copy(d.original!); if (d.cc is not (5 or 6)) high = m.ins(SUB, high.type, m.variable(high.type), at, high, m.num(high.type, 1)).dst; Tu typed(Tu o, long t) { var c = m.copy(o); if ((c.type & 0x1ffff) != (t & 0x1ffff)) m.recast(c, t); return c; }
            long P = 0x2000 | v.@base.type & 0xfff; low = typed(low, I); high = typed(high, I); var bases = new[] { typed(v.@base, P), typed(w.@base, P) }; var symbols = new[] { d.reach[v].sym is { } s1 ? typed(s1, I) : null, d.reach[w].sym is { } s2 ? typed(s2, I) : null };
            Tu bound(Row r, bool first) {
                var R = d.reach[r]; int k = r == v ? 0 : 1; var to = m.variable(P); var t = m.tmp(first ? SUB : ADD, I, at, m.copy(first ? low : high), m.num(I, first ? R.down : R.up)); if (symbols[k] is { } s) t = m.tmp(R.sign < 0 ? SUB : ADD, I, at, t.dst, m.copy(s)); if ((I & 0x1ffff) != (P & 0x1ffff)) t = m.tmp(CONVERT, P, at, t.dst);
                t = m.tmp(MUL, P, at, m.num(P, r.refs[0].at.size), t.dst); m.ins(ADD, P, to, at, m.copy(bases[k]), t.dst); return to;
            }
            Tu a = bound(v, true), b = bound(v, false), c = bound(w, true), e = bound(w, false); var label = m.label(new Bl(m, 0)); check(P, 4, a, e, label, at, d); check(P, 6, b, c, rest, at, d); label.before(at); like(label, d.at);
        }
    }
}
