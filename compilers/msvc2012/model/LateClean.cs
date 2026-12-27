using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>CleanSsa 1007c5b0 (19a.46-19a.54): which definition stands in which register at a place, and what falls because of it: loads of a value the register has already; constants and frame variables are read from a register</summary>
public class CleanSsa(Mem m) {
    public static void run(Mem m) { var C = new CleanSsa(m); foreach (var b in m.blocks()) C.collect(b); C.join(); foreach (var b in m.blocks()) C.work(b); }
    const long OPEN = -1;
    static readonly long[] ORDER = [1, 2, 3, 4, 7, 8, 6, 9, 0xa, 0xb, 0xc, 0xd, 0xe, 0xf, 0x10, 5, 0, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7a, 0x70, 0x7b, 0x7c, 0x7d, 0x7e, 0x7f];
    readonly Dictionary<long, long> own = [], up = [], at = []; readonly Dictionary<long, List<Tu>> data = []; readonly Dictionary<long, Tu> leaf = []; readonly Dictionary<long, long[]> made = [], start = [], end = []; long sets = 1;
    static long number(Tu d) => d.m.u32(d.p + 0x14) >> 2;
    static long def(Tu o) => number(Ssa.link(o));
    long set(long d) => own.GetValueOrDefault(d);
    long fresh(long d) { own[d] = sets; return sets++; }
    void give(long d, Tu x) => data[fresh(d)] = [x];

    /// <summary>CleanSsaMdUpdateSets 100675b0: definitions with the same value get the same number</summary>
    void value(Tu x) {
        var d = x.dst; if (d.no) return; bool known = Adds.usable(d); Tu s = x.src;
        switch (x.op) {
            case 0x13b or 0x154 or 0x159 or 0x33e or 0x342:
                bool linked = Adds.usable(s); if (linked && (s.kind == 1 ? s.phys.off != Ssa.link(s).phys.off : s.kind == 2 && s.sym.off != Ssa.link(s).sym.off)) return; bool move = Peep.move(x);
                if (move && d.kind == 1 && s.kind == 1) { if (known && linked) same(def(s), number(d)); return; }
                if (move && d.kind == 1 && s.kind == 2) { if (!known) return; if (!linked) give(number(d), s); else if (leaf.TryGetValue(def(s), out var v) && v.sym.off == s.sym.off) same(def(s), number(d)); return; }
                if (move && s.kind == 1 && d.kind == 2) { if (!linked) return; if (known) same(def(s), number(d)); else if (set(def(s)) is > 0 and var n) (data.TryGetValue(n, out var L) ? L : data[n] = []).Insert(0, d); else give(def(s), d); return; }
                if (s.kind == 7 && known) give(number(d), s); return;
            case 0x2b5: if (known && Peep.physical(s) && Peep.physical(s.next) && s.phys == s.next.phys) give(number(d), m.num(Phys.type(1, Tests.size(d)), 0)); return;
            case 0x53f: if (!known) return; if (s.kind == 7) below(def(s.next), number(d), s); else if (Adds.usable(s)) below(def(s), number(d), null); return;
            case 0x540: if (known) below(def(s.next), number(d), null); return;
        }
        void same(long a, long b) { long n = set(a); if (n == 0) n = fresh(a); own[b] = n; }
        void below(long a, long b, Tu? c) { long n = set(a); if (n == 0) n = fresh(a); long w = fresh(b); up[w] = n; if (c is not null) data[w] = [c]; }
    }
    static bool unknown(Tu x) => x.kind == 0x14 && x.op != 0x577 || x.op == 0x548;
    /// <summary>the registers behind the instruction</summary>
    void step(Tu x, long[] now) {
        if (unknown(x)) { Array.Fill(now, OPEN); return; }
        foreach (var o in x.dsts()) {
            if (Peep.physical(o)) { int i = Array.IndexOf(ORDER, o.phys.@base.id); if (i >= 0) now[i] = Adds.usable(o) ? number(o) : OPEN; }
            else if (o.kind == 0xa) foreach (long r in m.members(m.u32(o.p + 0x24))) { int i = Array.IndexOf(ORDER, new Sy(m, m.T(0x113f4) + 100 * r).@base.id); if (i >= 0) now[i] = OPEN; }
        }
    }
    static IEnumerable<Tu> inside(Bl b) { for (var x = b.first.next; x != b.end; x = x.next) if (x.instr) yield return x; }
    /// <summary>CleanSsaCollectLocalInfo 100671c0</summary>
    void collect(Bl b) { var now = made[b.id] = new long[ORDER.Length]; foreach (var x in inside(b)) { value(x); if (!unknown(x)) foreach (var o in x.dsts()) if (Adds.usable(o)) leaf[number(o)] = o; step(x, now); } }
    /// <summary>CleanSsaComputeGlobalInfo 1016a200: what every way in agrees on, 0 = no way has said anything yet</summary>
    void join() {
        foreach (var b in m.blocks()) { end[b.id] = [.. made[b.id]]; start[b.id] = new long[ORDER.Length]; }
        for (bool some = true; some;) {
            some = false; foreach (var b in m.blocks()) for (int i = 0; i < ORDER.Length; i++) {
                long v = 0; foreach (var w in b.from()) { long o = end[w.from.id][i]; if (v != o) { if (v == 0) v = o; else if (o != 0) v = OPEN; } }
                if (start[b.id][i] == v) continue; start[b.id][i] = v; some = true; if (made[b.id][i] == 0) end[b.id][i] = v;
            }
        }
    }

    // ---- proofs
    long root(long n) { while (up.TryGetValue(n, out long p)) n = p; return n; }
    Tu? constant(long n) { for (; n != 0; n = up.GetValueOrDefault(n)) if (data.TryGetValue(n, out var L) && L.FirstOrDefault(o => o.kind == 7) is { } c) return c; return null; }
    bool wide(Tu o, long n) => Tests.size(o) >= n;
    bool plain(Tu c) => Tests.cut(m, 0x2004, c.val) == c.val;
    /// <summary>CleanSsaProveDef1Eq2 1013f570: do the two definitions agree in their lowest `n` bytes?</summary>
    bool equal(long n, long a, long b) {
        long A = set(a), B = set(b); if (A == 0 || B == 0) return false; if (root(A) == root(B) && wide(leaf[a], n) && wide(leaf[b], n)) return true; if (constant(A) is not { } c || constant(B) is not { } e || c.val != e.val) return false;
        return wide(c, n) && wide(e, n) && wide(leaf[a], n) && wide(leaf[b], n) || n == 8 && wide(leaf[a], 4) && wide(leaf[b], 4) && wide(c, 4) && wide(e, 4) && plain(c) && plain(e);
    }
    /// <summary>CleanSsaProveDef1EqLeaf 1013f8b0: does the definition hold the constant, known by the value number `v`?</summary>
    bool holds(long v, long n, long d, Tu c) {
        if (v == 0 || set(d) == 0 || root(v) != root(set(d))) return false; var o = leaf[d]; if (Tests.cls(o) == 5 != (Tests.cls(c) == 5)) return false;
        for (; v != 0; v = up.GetValueOrDefault(v)) if (constant(v) is { } k && k.val == c.val) { if (wide(o, n) && wide(k, n)) return true; if (n == 8 && wide(k, 4) && wide(o, 4)) return plain(c); }
        return false;
    }

    // ---- changes
    static bool said(long d) => d is not (0 or OPEN);
    Tu read(long d) { var o = m.copy(leaf[d]); m.w32(o.p + 0x14, 0); m.w32(o.p + 0x18, leaf[d].p); return o; }
    static int place(Tu o) => Array.IndexOf(ORDER, o.phys.@base.id);
    /// <summary>CleanSsaMdIsRedundantLoad 1013f110: the target has the value already</summary>
    bool idle(Tu x, long[] now) {
        Tu d = x.dst, s = x.src; if (d.no || !Peep.physical(d)) return false; long n = Tests.size(d), old = place(d) is >= 0 and var i ? now[i] : 0; if (!said(old)) return false;
        if (x.op == 0x13b && s.kind == 1 || x.op is 0x154 or 0x159 or 0x33e or 0x342 && s.kind == 1 && Peep.move(x)) { long b = place(s) is >= 0 and var j ? now[j] : 0; if (!said(b) || !(x.op == 0x13b ? now[..15] : now[16..31]).Any(said) || !equal(n, b, old)) return false; }
        else if (x.op == 0x13b && s.kind == 7) { if (!now[..15].Any(r => said(r) && holds(set(r), n, old, s))) return false; }
        else if (x.op == 0x2b5 && Peep.physical(s) && Peep.physical(s.next) && s.phys == s.next.phys) { var zero = m.num(Phys.type(2, n), 0); if (!now[..15].Any(r => said(r) && holds(set(r), n, old, zero))) return false; }
        else return false;
        m.hit("late: a register has the value already"); var o = read(old); Uses.remove(x); x.op = 0x53f; o.next = x.src; x.src = o; Uses.add(x); return true;
    }
    /// <summary>CleanSsaMdSubstConst 1013f7e0</summary>
    bool number(Tu x, Tu c, long[] now) {
        foreach (long d in now) if (said(d) && holds(set(d), Tests.size(c), d, c) && Clean.constant(x, c) && !Peep.tail(x)) { m.hit("late: a constant is read from a register"); Peep.exchange(x, c, read(d)); return true; }
        return false;
    }
    /// <summary>CleanSsaMdSubstMem 1013e950, MdmFixMovOpcode 1013e8a0</summary>
    bool variable(Tu x, Tu v, long[] now) {
        if ((v.fl & 0x100) != 0 || !Clean.memory(x, v, 0) || !Adds.usable(v)) return false; var w = Peep.definition(v); long a = def(v); if (!leaf.TryGetValue(a, out var from) || from.sym.off != v.sym.off) return false;
        foreach (long d in now) {
            if (!said(d) || !equal(Tests.size(v), d, a)) continue; var r = leaf[d]; bool real = Tests.cls(v) == 5, other = Tests.cls(r) == 5;
            if (real != other || Peep.xmm(v) != Peep.xmm(r)) { if (x.op != 0x13b || Tests.cls(w) == 5 == real || Tests.size(w) < Tests.size(v) || Tests.size(w) is not (4 or 8) || Tests.size(v) is not (4 or 8)) return false; m.hit("late: a frame variable is read from a register of the other kind"); x.op = m.vex(0x13e); }
            m.hit("late: a frame variable is read from a register"); Peep.exchange(x, v, read(d)); return true;
        }
        return false;
    }
    /// <summary>CleanSsaOpt 1013ebb0</summary>
    void work(Bl b) { var now = start[b.id].ToArray(); foreach (var x in inside(b)) { if (x.op is not (0x529 or 0x52a or 0x53f or 0x540) && !idle(x, now)) foreach (var s in x.srcs()) if (s.kind == 7 ? number(x, s, now) : s.kind == 2 && variable(x, s, now)) break; step(x, now); } }
    public static IEnumerable<string> check(Mem a, Mem b) { foreach (string s in Flow.compare(a, b)) yield return s; foreach (string s in Uses.check(a, b)) yield return s; }
}
