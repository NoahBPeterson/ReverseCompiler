using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Exception marks in the alias pass (ch05 05.4.6, 05.7.20, 05.8.3 step 6): what a destructor, a handler or a `finally` reads and writes becomes a set of its own, a record of list T+ecf4:
/// +4 written, +8 read, +0xc more numbers, +0x10 number for what is written, +0x14 for what is read, +0x18 set symbol of the scope, +0x1c bit 0 hidden globals</summary>
public sealed partial class Interference {
    bool calls_ => (m.u32(m.func + 0xe4) & 0x20) != 0;                      // exceptions come from calls only (/EHsc)
    long at_(params long[] way) { long p = way[0]; foreach (long o in way.Skip(1)) p = m.u32(p + o); return p; }
    /// <summary>EhFuncletTuples 10099750 for the state object R</summary>
    Tu body(long R) => m.tu(at_(R, 0x34, 8, 0, 0x1c));
    /// <summary>the instructions of a mark's destructor in its place</summary>
    IEnumerable<Tu> flat(Tu x) { if (x.op != 0x579) { yield return x; yield break; } for (var t = body(at_(x.p + 0x3c, 0, 4)); !t.no; t = t.next) if (t.instr) yield return t; }
    static Sy of_(Tu o, bool reads) => o.kind == 2 || reads && o.kind == 3 ? o.sym : o.kind == 6 || reads && o.kind == 5 ? o.m.sy(o.m.u32(o.p + 0x2c)) : o.m.sy(0);
    static bool ends(Tu x, Tu end) { if (end.no || end.kind != 0x1a || x.kind != 0x1a) return false; for (var t = x.m.tu(x.m.u32(x.p + 0x34)); !t.no; t = t.next) if (t.p == end.p) return true; return false; }

    /// <summary>ProcessEhAliasing 1018acd0: from `x` to `end` variables count as address taken</summary>
    void guarded(Tu x, Tu end, bool addresses, bool scoped) {
        var S = new List<long>(); bool hidden(Sy v) { long f = fe(v.@base); if (f != 0) foreach (long l0 in S) for (long l = l0; l != 0; l = m.u32(l)) if (m.u32(l + 4) == f) return true; return false; }
        bool open(Sy v) => !v.no && v.cls != 3 && !(scoped && hidden(v)) && m.u32(v.@base.p + 4) is var f && f != 0 && m.u8(f + 0x34) != 4;
        for (; x.p != end.p && !ends(x, end); x = x.next) {
            if (scoped && m.u32(x.p + 0x28) is var l && l != 0) { if (x.op == OPEN) S.Add(l); else if (x.op == CLOSE && S.Count > 0) S.RemoveAt(S.Count - 1); }
            if (!x.instr) continue;
            if (addresses) foreach (var s in x.srcs()) if (s.kind is 3 or 5 && of_(s, true) is var v && open(v)) { m.hit("exceptions: a destructor reads through an address"); take(v); if (!calls_) { m.put(T(0xec18), v.@base.id); for (var p = v.@base; !p.no; p = p.part) p.ba |= 1; } }
            foreach (var d in x.dsts()) if (of_(d, false) is var v && open(v)) { m.hit("exceptions: a variable written in a guarded stretch"); take(v); }
        }
    }
    /// <summary>the three cases of ComputeAddressTaken 1010be80</summary>
    void guards(Tu x) {
        if (x.op == 0x579) guarded(body(at_(x.p + 0x3c, 0, 4)), none, true, false);
        else if (x.op == 0x56d) { long r = m.u32(x.p + 0x3c); guarded(x, m.tu(m.u32(m.u32(r + 4) == 2 ? m.u32(r + 0x30) + 0x37 : m.u32(r + 0x1c) + 0x37)), false, true); }
        else if (!calls_ && at_(x.p + 0x3c, 0, 0x10, 0x20) is var c && c != 0) guarded(x, m.tu(at_(c, 0x10, 0x37)), false, false);
    }

    long record_() => m.alloc(0x20); void push_(long r) { m.w32(r + 0x18, scope[^1].sym); m.w32(r, T(0xecf4)); set(0xecf4, r); }
    void joins_(long at, long from) { foreach (var v in cells(from).ToList()) member(at, v); }
    /// <summary>BuildTupleListPointsAtSets 101919b0, 102a5969</summary>
    void collects(Tu x, Tu end, Bits? at, bool writes, bool reads, long r) {
        for (; x.p != end.p && !ends(x, end); x = x.next) {
            if (!x.instr) continue;
            if (reads) foreach (var s in x.srcs().ToList()) if (of_(s, true) is { no: false } v && v.cls != 3) { member(r + 8, v.@base); if (at is not null) { var o = m.make(2, m.reads(v), s.type); o.sym = v; outwards(o, at); } }
            if (!writes) continue; if (x.kind == 0xe) called(x, r);
            foreach (var d in x.dsts()) { if (d.kind == 6 && d.aset != 0) { if (m.u32(r + 0xc) == 0) m.w32(r + 0xc, m.emptySet(0)); m.put(m.u32(r + 0xc), d.aset); } if (of_(d, false) is { no: false } v && v.cls != 3) member(r + 4, v.@base); }
        }
    }
    /// <summary>AdjustAsmInfoForCall 101c9f90: a call in a guarded stretch. Of a callee that is known only the hidden variables of the file count that it writes</summary>
    void called(Tu x, long r) {
        long f = x.callee(); if (m.glob(0x103e5f30) == 0 || T(0xdd00) != 0 || f == 0 || m.u8(f + 0x34) != 4 || (m.u32(f + 0x3b) & 0x8000) == 0 || !bit(f, 0x39, 4)) { m.w32(r + 0x1c, m.u32(r + 0x1c) | 1); return; }
        long tree = part(f, 8); m.hit(tree == 0 ? "exceptions: a known callee that writes no hidden variable" : "exceptions: a known callee that writes hidden variables"); if (tree == 0) return;
        for (long n = m.u32(T(0xec34) + 0x38); n != 0; n = m.u32(n)) if (m.sy(m.u32(n + 4)) is var v && within(tree, m.u32(v.p + 4))) member(r + 4, v);
    }
    void guard_(long r) { if (T(0x1168c) != 0) member(r + 8, m.sy(T(0x1168c)).@base); }
    /// <summary>ItfProcessFunclet 10191810: every call that runs while an object lives reads what its destructor reads</summary>
    void destructor(Tu x, Bits at) {
        long R = at_(x.p + 0x3c, 0, 4); if (m.u32(R + 0x3c) == 0) {
            m.hit("exceptions: the calls read what a destructor reads"); long s = record_(); collects(body(R), none, at, false, true, s);
            for (long o = m.u32(R + 8); o != 0; o = m.u32(o + 8)) {
                if (m.u32(o + 0x3c) == 0 && m.u8(o + 0x10) == 4) { m.hit("exceptions: an outer state is looked at first"); long t = record_(); collects(body(o), none, at, false, true, t); guard_(t); m.w32(o + 0x3c, m.u32(t + 8)); m.w32(o + 0x40, T(0xec48)); m.w32(t + 0x14, next(0xec48)); push_(t); }
                if (m.u32(o + 0x3c) != 0) { joins_(s + 8, m.u32(o + 0x3c)); break; }
            }
            guard_(s); m.w32(R + 0x3c, m.u32(s + 8)); m.w32(R + 0x40, T(0xec48)); m.w32(s + 0x14, next(0xec48)); push_(s);
        }
        for (long q = m.u32(R + 0x38); q != 0; q = m.u32(q)) touches(m.tu(m.u32(q + 4)), false, m.u32(R + 0x40));
    }
    /// <summary>SetAsynchronousEhPas 101ccf10</summary>
    void asynchronous(Tu x, Bits at, long R) {
        long pas = scope[^1].pas; touches(x, false, pas); touches(x, true, pas); if (R == 0 || m.u32(R + 0x34) == 0) return;
        m.hit("exceptions: a state change is a barrier"); long s = record_(); collects(body(R), none, at, false, true, s); guard_(s); touches(x, false, T(0xec48)); m.w32(s + 0x14, next(0xec48)); push_(s);
    }
    /// <summary>intrinsic b94, a jump out of `__try`: the `__finally` blocks between here and the target run</summary>
    void unwinds(Tu x, long pas) {
        var e = x.prev; while (!e.no && e.op != 0x56d) e = e.prev; long I = m.u32(e.p + 0x3c), label = m.u32(x.src.sym.def.src.p + 0x24), level = m.i32(label + 0x3b);
        while (I != 0 && m.i32(I + 0xc) > level) {
            if (m.u32(I + 4) == 2) {
                m.hit("exceptions: a jump out of __try runs __finally"); long s = record_(); collects(m.tu(at_(I, 0x1c, 0x37)), m.tu(at_(I, 0x30, 0x37)), null, true, true, s); touches(x, false, T(0xec48)); m.w32(s + 0x14, next(0xec48));
                var g = m.make(0x14, 0x576, m.glob(0x103e7a9c)); g.bd |= 1; g.line = x.line; g.after(m.tu(m.u32(label + 0x37))); g.appendDst(leafOf(T(0xec48))); m.w32(s + 0x10, next(0xec48)); push_(s); touches(g, true, pas); touches(x, false, pas);
            }
            long outer = m.u32(I + 0x14); if (outer == T(0xdd48)) break; for (I = T(0xdbf4); I != 0 && m.u32(I + 0xc) != outer;) I = m.u32(I); if (I == 0) throw new NotImplementedException("alias sets: a __try without its outer one");
        }
    }
    long inside_;                                                          // the last 0x579 with a state of kind 4, for a return with /EHa
    /// <summary>the branch of ComputeReachesAndAliases 101ca080 for instructions of kind 0x14. Answer: the instruction with which the walk goes on; `plain`: it is treated like any other as well</summary>
    Tu exceptions(Tu x, Bits at, Bl b, out bool plain, out int gone) {
        gone = 0; long pas = scope[^1].pas, D = m.u32(x.p + 0x3c), s = 0; plain = false; bool native = (m.u32(m.func + 0xe8) & 2) == 0;
        void written(Tu y, long r) { y.appendDst(leafOf(T(0xec48))); m.w32(r + 0x10, next(0xec48)); push_(r); }
        switch (x.op) {
            case 0x56f or 0x571 or 0x573 or 0x586: {
                m.hit("exceptions: a handler of __try"); if (x.op == 0x56f && m.u32(D + 0x4c) is var f && f != 0) { long r = record_(); member(r + 4, variable(f)); written(x, r); }
                s = record_(); collects(m.tu(native ? m.u32(D + 0x38) : at_(D, 0x10, 0x28)), x, null, true, false, s); written(x, s); break;
            }
            case 0x570 or 0x587: {
                m.hit("exceptions: the end of a handler of __try"); Tu y; if (native) { y = m.tu(at_(D, 0x1c, 0x37, 4)); while (!y.no && !y.instr) y = y.next; } else y = m.tu(at_(D, 0x10, 0x40, 4, 0x37, 4));
                s = record_(); collects(y, x, null, true, true, s); y.appendDst(leafOf(T(0xec48))); m.put(T(0xecf0), T(0xec48)); m.w32(s + 0x14, next(0xec48)); if (x.op == 0x570 && (m.u8(D + 0x40) & 2) != 0) { x.append(leafOf(T(0xec48))); m.w32(s + 0x10, next(0xec48)); } push_(s); touches(x, false, pas); break;
            }
            case 0x579: {
                long R = m.u32(D + 4); if (m.u32(R + 0x34) != 0 && (calls_ || (m.u32(R + 0x10) & 0x1000) != 0)) destructor(x, at); if (!calls_ && (m.u32(D + 8) & 7) == 4) { asynchronous(x, at, R); inside_ = x.p; } break;
            }
            case 0x57a: {
                m.hit("exceptions: a state ends"); var g = m.make(0x14, 0x577, m.glob(0x103e7a9c)); g.bd |= 1; g.line = x.line; g.before(x); var y = x; while (y.op == 0x57a && y.dst.no) { var z = y.next; asynchronous(g, at, at_(y.p + 0x3c, 0, 4)); y.remove(); y = z; gone++; } if (y.dst.no) return g;
                if (T(0x1168c) != 0) { long k = memory(m.sy(T(0x1168c)), at, pas, b, out _); y.appendDst(leafOf(k)); } if (calls_) plain = true; else asynchronous(y, at, at_(y.p + 0x3c, 0, 4)); return y;
            }
            case 0x57d: {
                s = record_(); for (long c = at_(D, 0x10, 0x20); c != 0; c = m.u32(c)) if (m.u32(c + 0x14) is var f && f != 0) member(s + 4, placed(f).@base); if (m.u32(s + 4) != 0) { m.hit("exceptions: a try writes the objects of its handlers"); written(x, s); } break;
            }
            case 0x57e: {
                long f = at_(D, 0, 0x14); if (!calls_) { m.hit("exceptions: a handler sees what the try wrote"); var t = m.tu(at_(D, 0x10, 0x28)); s = record_(); collects(t, m.tu(at_(t.p + 0x3c, 0, 0x10, 0x20, 0x10, 0x37)), null, true, false, s); if (f != 0) member(s + 4, placed(f).@base); written(x, s); }
                else if (f != 0) { m.hit("exceptions: a handler writes its object"); x.appendDst(leafOf(number(f))); } break;
            }
            case 0x581: if (calls_) plain = true; else asynchronous(x, at, at_(D, 4)); break;
            default: plain = true; break;
        }
        if (s != 0 && m.u32(s + 0x10) != 0) m.put(T(0xecf0), m.u32(s + 0x10)); return x;
    }

    /// <summary>ComputePointsAtSets 1006fe90, step 6: the records become sets</summary>
    void records(long far, long A, long B) {
        for (long r = T(0xecf4); r != 0; r = m.u32(r)) {
            long S = m.u32(r + 0x18); void rest(long at, long s) { if (inside(S) != 0) { member(at, m.sy(S)); if (m.u32(S + 0x3c) is var w && w != 0) or(s, w); } member(at, m.sy(A)); member(at, m.sy(B)); if (m.u32(B + 0x3c) is var y && y != 0) or(s, y); or(s, m.u32(A + 0x3c) is var z && z != 0 ? z : bits(7)); }
            void each(Sy v, long s) { add(s, nr(v), 0); if (m.u32(v.p + 0x38) is var o && o != 0) for (var p = m.sy(o).@base; !p.no; p = p.part) add(s, nr(p), 0); }
            if (m.u32(r + 0x10) is var W && W != 0) {
                if ((m.u32(r + 0x1c) & 1) != 0) joins_(r + 4, list(T(0xec3c))); m.put(far, W); long s = dense(); bits(W, s); foreach (var v in cells(m.u32(r + 4)).ToList()) each(v, s);
                rest(r + 4, s); if (m.u32(r + 0xc) != 0) foreach (long k in m.members(m.u32(r + 0xc)).ToList()) { joins_(r + 4, list(k)); or(s, bits(k)); } list(W, m.u32(r + 4));
            }
            if (m.u32(r + 0x14) is var R && R != 0) {
                m.put(far, R); long s = dense(); bits(R, s); foreach (var v in cells(m.u32(r + 8)).ToList()) { if ((v.b9 & 2) == 0) { m.hit("exceptions: what a destructor reads counts as address taken"); take(v); m.put(T(0xec14), v.@base.id); } each(v, s); } rest(r + 8, s); list(R, m.u32(r + 8));
            }
        }
        set(0xecf4, 0);
    }
}
