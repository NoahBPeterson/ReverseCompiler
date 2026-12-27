using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>what the inliner needs to move values from one function into the other</summary>
public static class Moves {
    static long K(long t) => t >> 12 & 0x1f;
    public static bool widens(Mem m, long from, long to, long n) => Inl.whole(from) && Inl.whole(to) && (m.T(0xdcd8) != 0 && (from & 0xfff) > n || (from & 0xfff) < n);          // MdmPutShorteningConverts 1019a720
    /// <summary>MoveExpr 100b8d10: all that is calculated for `x` comes in front of it, the last operand first; the condition of a select at the very end. `lines`: added to the number of the line range</summary>
    public static Tu pull(Tu x, long lines = 0) {
        var first = x; void one(Tu a) { if (!Inl.made(a)) return; var d = a.sym.def; d.cut(); if (lines != 0) d.m.w16(d.p + 0x24, d.m.u16(d.p + 0x24) + lines); d.before(first); first = pull(d, lines); }
        void inner(Tu a) { if (a.leaf) one(a); else foreach (var b in a.srcs()) inner(b); }
        foreach (var a in x.op == 0x552 ? x.srcs().Skip(1).ToList() : x.srcs().ToList()) one(a); if (x.op == 0x552) inner(x.src); return first;
    }
    /// <summary>the operand of a memory access that `a` is the address or the index of (Tuple::FindMemRef 100995a0)</summary>
    public static Tu place(Tu x, Tu a, out bool store) { bool holds(Tu o) => o.kind == 6 && (o.@base == a || o.index == a); var d = x.dsts().FirstOrDefault(holds); store = d is not null; return d ?? x.srcs().First(holds); }
    public static Tu read(Mem m, Sy v, long type) { var d = m.make(2, m.reads(v), type); d.sym = v; return d; }
    /// <summary>a leaf with the value of `v` in another type (the end of RewriteFormal 100b9ac0 and of SubstituteReturnExpr 10191b50)</summary>
    public static Tu recast(Mem m, Tu v, long type, long off = 0) {
        if (v.type == type) return m.copy(v);
        if (v.kind is 1 or 2) { var s = m.part(v.sym, off, type, type & 0xfff); if (v.kind == 1) { var r = m.reg(type, s); m.w32(r.p + 0x28, s.@base.p); return r; } var d = m.make(2, v.op, type); d.sym = s; return d; }
        if (v.kind == 7) return m.num(type, v.val); if (v.kind == 8) throw new NotImplementedException("a real constant in another type"); var c = m.copy(v); c.type = type; return c;
    }
    /// <summary>RdrAddCvts 10149ae0 for a list: instructions in front of `at` that give the value the type T; the answer holds it</summary>
    public static Tu convert(Mem m, Tu a, long T, Tu at) {
        long W = m.glob(0x103ea4bc), n = T & 0xfff; Tu made(Tu v, long t) => m.copy(m.tmp(0x514, t, at, m.copy(v)).dst); bool real = K(T) == 5;
        if (a.kind == 7 && Inl.whole(T)) return m.num(T, a.val); if (a.kind is 7 or 8) throw new NotImplementedException("RdrAddCvts of a constant"); if (a.isvolatile) throw new NotImplementedException("RdrAddCvts of a volatile value");
        if (T == a.type) return a; Tu cast(Tu v) => recast(m, v, T); if (K(T) is 6 or 7 || a.cls is 6 or 7) return cast(a);
        if (real) { if (a.cls == 5) return a.size == n ? cast(a) : made(a, T); if (a.size < 4) a = made(a, W); return made(a, T); }
        if (a.cls == 5) return made(a, T);
        if (Inl.made(a) && a.kind == 1 && a.sym.def is { op: 0x514 } d) {          // of two conversions one remains
            var f = d.src;
            if (a.size >= n && f.size >= n && Inl.whole(f.type) && f.size <= 8) { m.hit("value: of two conversions one remains"); d.cut(); a = m.copy(f); a.fl &= ~0x40L; m.free(d.dst.sym.@base); }
            else if (f.size <= a.size && !(a.cls == 2 && f.cls == 1) && f.cls != 5) { m.hit("value: a conversion gets another type"); m.free(a.sym.@base); var s = m.temp(T); var r = m.reg(T, s); m.w32(r.p + 0x28, s.p); d.replaceDst(d.dst, r); d.type = T; m.defines(s, d); return m.copy(r); }
        }
        if (T == a.type) return a; if (n == a.size || n < a.size && a.size <= 8 && m.T(0xdcd8) == 0) return cast(a); if (n > 8 && a.size < 8) a = made(a, W); return made(a, T);
    }
    /// <summary>iltype 1013b120: the kind of a front-end type</summary>
    public static long kind(long T) => K(T) switch { <= 6 => K(T), 7 => 0xe, 8 => 7, 0xc => (T & 0xfff) == 0x20 ? 0x14 : 0x13, 0xd => (T & 0xfff) == 0x20 ? 0x15 : 0x12, 0xe => (T & 0xfff) == 0x20 ? 0x16 : 0x11, 0xf => 0xd, _ => throw new NotImplementedException("iltype") };
    /// <summary>newname 100a5c30, newnametabwithname 10122d40: the front-end record of a nameless local variable, with its first place on the stack</summary>
    public static long name(Mem m, long kind, long size, long flags = 0, long must = 0) {
        long n = m.alloc(0x80), log = must != 0 ? must - 1 : (long)Math.Log2(Math.Clamp(size, 1, 8)), k = m.key(); m.w8(n + 0x34, 1); m.w8(n + 0x35, 0x26); m.w32(n + 0x1c, size); m.w32(n + 0x20, flags | 0x2000); m.w32(n + 0x3b, 4 << 5 | kind); m.w8(n + 0x3f, 2); m.w8(n + 0x40, log << 4); m.w8(n + 0x42, must != 0 ? 0x20 : 0); m.w32(n + 0x28, k);
        m.w32(n + 0x18, StkStackAlloc.place(m, size, 1L << (int)log));
        long tab = m.T(0xf704); if (tab != 0) { long b = tab + (k & 0x3ff) * 4; m.w32(n, m.u32(b)); m.w32(b, n); }
        return n;
    }
    /// <summary>FESYMMAP::GetEntry: the symbol of the function that stands for a front-end record</summary>
    public static void stands(Mem m, long fe, Sy? v) { long at = m.tls + 0x858 + (m.u32(fe + 0x28) & 0x3ff) * 4, e = m.u32(at); while (e != 0 && m.u32(e + 4) != fe) e = m.u32(e); if (e == 0) { e = m.alloc(0x14); m.w32(e, m.u32(at)); m.w32(e + 4, fe); m.w32(at, e); } m.w32(e + 8, v is null ? 0 : v.p); }
    public static Tu pragma(Mem m, long op, long data, long mark = 0) { var x = m.make(0x16, op, 0); m.w32(x.p + 0x28, data); if (mark != 0) m.w16(x.p + 0x24, mark); return x; }
    /// <summary>InstrKillsOrRefs, KilledOrRefdBetween: is the variable read or written between two places? `to` nothing = to the end of the list</summary>
    public static bool touched(Tu v, Tu from, Tu? to) {
        for (var x = from.next; to is null ? !x.no : x != to; x = x.next) if (x.instr && (x.kind is 0xe or 0x12 && Inl.escapes(v.sym) || x.dsts().Concat(x.srcs()).Any(o => o.kind == 2 ? o.sym.@base == v.sym.@base && (o.sym == v.sym || o.sym.off < v.sym.off + v.sym.size && v.sym.off < o.sym.off + o.sym.size) : o.kind == 6 && Inl.escapes(v.sym)))) return true;
        return false;
    }
    /// <summary>SduTreeHasSideEffect: does anything in the tree more than calculate a temporary?</summary>
    public static bool effects(Tu x) => x.dsts().Any(d => d.kind != 1 || d.sym.cls != 3) || x.srcs().Any(a => Inl.made(a) && effects(a.sym.def)) || x.effect(true);
}

/// <summary>RewriteFormals 100b99e0, RewriteFormal 100b9ac0 (04.23): what stands for a parameter goes in at its readings, and what is calculated for it comes directly in front of the instruction that reads it</summary>
public static class RewriteFormals {
    public static long over(Mem m) => m.arg[0];
    public static void run(Mem m) => go(m.tu(m.arg[0]));
    public static void go(Tu head) {
        var m = head.m;
        for (var x = head; !x.no; x = x.next) {
            if (!x.instr) continue; if (x.op == 0x555) throw new NotImplementedException("RewriteFormals: inline assembler"); if (x.op == 0x579) { var own = Inl.funclet(x); go(own); for (var y = own; !y.no; y = y.next) y.line = 0; } if (x.op == 0x58d) go(m.tu(m.u32(x.p + 0x3c)));
            foreach (var a in x.srcs().ToList()) if (a.kind is 2 or 3 && ArgMap.of(m, a.sym) is { } c && !c.stands.no) one(x, a, c.stands, false);
            foreach (var a in x.dsts().ToList()) if (a.kind is 2 or 3 && ArgMap.of(m, a.sym) is { } c && !c.stands.no) one(x, a, c.stands, true);
        }
    }
    static void one(Tu x, Tu a, Tu v, bool dst) {
        var m = x.m; void put(Tu n) { if (dst && (a.fl & 0x80) == 0) x.replaceDst(a, n); else x.replace(a, n); }
        if ((a.fl & 0x80) != 0 && v.kind is 3 or 4 && (a.fl & 0x80) != 0) { var r = Moves.place(x, a, out bool store); var d = Moves.read(m, m.part(v.sym, 0, r.type, r.size), r.type); if (store) x.replaceDst(r, d); else x.replace(r, d); m.hit("rewrite: a place reached through the address becomes the variable"); return; }
        if ((a.fl & 0x80) != 0 && v.kind == 7) { long was = m.line; m.line = x.line; var y = m.tmp(0x510, a.type, x, m.num(a.type, v.val)); put(m.copy(y.dst)); m.line = was; m.hit("rewrite: a constant as an address"); return; }
        if (a.kind == 3) { var s = m.part(v.sym, a.sym.off, a.sym.type, a.sym.size); m.exposed(s); v = m.make(3, m.addresses(s), m.T(0xdca0)); v.sym = s; m.hit("rewrite: the address of the variable that is handed over"); }
        m.hit(v.type == a.type ? "rewrite: the value itself" : "rewrite: the value in another type"); var n = Moves.recast(m, v, a.type, a.sym.off); m.w32(n.p + 0x18, 0); put(n);
        var t = Inl.made(v) ? v.sym.def : v.kind == 6 && Inl.made(v.src) ? v.src.sym.def : m.tu(0); if (t.no) return; t.cut(); t.before(x); Moves.pull(t); m.hit("rewrite: a calculation comes along");
    }
}

/// <summary>ActualsToFormals 10060930 (04.24): the parameters nothing stands for become variables that are set in front of the body, the last one first; the others leave the call. The answer: the place behind which the body goes</summary>
public static class ActualsToFormals {
    public static long over(Mem m) => Inl.start(m.tu(m.arg[0])).p;
    public static IEnumerable<string> check(Mem a, Mem b) { if (a.answer != b.answer && b.answer < 0xe0000000 && a.answer < 0xe0000000) yield return $"answer: model {a.answer:x}, real {b.answer:x}"; }
    public static void run(Mem m) => m.answer = go(m.tu(m.arg[0]), new ArgMap(m, m.arg[1]), m.tu(m.arg[2]), m.tu(m.arg[3])).p;
    public static Tu go(Tu call, ArgMap map, Tu start, Tu end) {
        var m = call.m; var at = start; long scope = 0; void leaves(Tu x) { var s = x.dst.sym; call.drop(call.srcs().First(o => o.kind is 1 or 2 && o.sym == s)); m.free(s); }
        foreach (var c in map.cells().ToList()) {
            var p = c.formal; m.w32(p.@base.p + 0x1c, 0); var x = c.from; var v = c.stands; { var w = v.no ? x : v; if (w.kind == 3 && m.u32(w.sym.p + 4) != 0 && m.u32(w.sym.@base.p + 4) is var f && (m.u8(f + 0x3f) & 0x80) != 0) m.w8(f + 0x3f, m.u8(f + 0x3f) & 0x7f); }
            if (v.no) {
                bool wide = Moves.widens(m, x.type, p.type, p.size); if (!wide) p = m.part(p, 0, x.type, x.size); var b = p.@base; m.w32(c.p + 8, b.p); long old = m.u32(b.p + 4);
                long fe = Moves.name(m, m.u16(old + 0x3b) & 0x1f, p.size, m.u32(old + 0x20) & 0x44000000); { long e = m.alloc(8); m.w32(e, scope); m.w32(e + 4, fe); scope = e; }
                Moves.stands(m, fe, b); Moves.stands(m, old, null); m.w32(b.p + 4, fe); m.w8(fe + 0x40, m.u8(fe + 0x40) & 0xf | b.align - 1 << 4); m.w8(fe + 0x42, m.u8(fe + 0x42) & 0xdf | (b.bb & 0x10) << 1); for (var s = b; !s.no; s = s.part) s.cls = 4;
                x.cut(); x.after(start); if (at == start) at = x; Moves.pull(x); bool whole = x.op == 0x50d; leaves(x); var d = Moves.read(m, p, wide ? p.type : x.type);
                if (wide) { x.op = 0x514; x.type = p.type; m.hit("body: a parameter becomes a variable, converted"); } else { x.op = whole ? 0x510 : 0x525; m.hit("body: a parameter becomes a variable"); if (!whole && Inl.made(x.src) && x.src.sym.def is { kind: 0x12 } q && m.u16(q.p + 0x48) == 0x21b) throw new NotImplementedException("ActualsToFormals 102a385d"); }
                x.replaceDst(x.dst, d); continue;
            }
            if (v.prev.no) {          // the parameter is not read at all
                var o = v.kind == 6 ? v.src : v;
                if (Inl.made(o)) { var d = o.sym.def; if (Moves.effects(d) && at != d) { m.hit("body: a value nobody reads, with an effect"); d.cut(); d.after(at); d.front(); at = m.useless(d); } else { m.hit("body: a value nobody reads"); m.useless(d); } }
            }
            else if (v.kind == 2 && v.sym is { cls: 3 } s && s.def.no) { m.hit("body: a temporary set in several places becomes a variable"); Promoted.variable(m, s, false); }          // 10060ab9, only when the parameter is read
            if (at == x) at = at.prev; leaves(x); x.remove(); m.free(p.@base);
        }
        if (at.next is { op: 0x57a } n && n.dst.no) at = n; if (scope == 0) return at;
        var open = Moves.pragma(m, 0x598, scope, 1); open.after(start); if (at == start) at = open; while (end.op != 0x593) end = end.prev; Moves.pragma(m, 0x599, scope, 1).before(end); return at;
    }
}

/// <summary>UseCallDst 10197c30 (04.18, 9b): the variable the result is copied to anyway takes it directly</summary>
public static class UseCallDst {
    public static long over(Mem m) => Inl.start(m.tu(m.arg[0])).p;
    public static IEnumerable<string> check(Mem a, Mem b) { if (a.answer != b.answer) yield return $"answer: model {a.answer:x}, real {b.answer:x}"; }
    public static void run(Mem m) { var at = m.tu(m.u32(m.arg[1])); m.answer = go(m.tu(m.arg[0]), ref at, m.tu(m.arg[2])).p; m.w32(m.arg[1], at.p); }
    public static Sy go(Tu call, ref Tu at, Tu entry) {
        var m = call.m; if (!Inl.made(call.dst)) return m.sy(0); var use = call.user(out var by); if ((by.fl & 0x80) != 0 || use.op != 0x510) return m.sy(0); var to = use.dst; if (to.kind != 2 || ((call.dst.type ^ use.type) & 0x1ffff) != 0) return m.sy(0); var v = to.sym;
        if (Inl.escapes(v) && Moves.touched(to, entry, null) || Moves.touched(to, at, call) || Moves.touched(to, call, use)) { m.hit("result: its variable is in use"); return m.sy(0); }
        if (v.cls == 3 && v.@base.part.no) {
            m.hit("result: straight into a temporary that lives longer"); Tu z; if (to.cls == 5) { z = m.make(8, 0x4f9, to.type); for (long i = 0; i < 12; i += 4) m.w32(z.p + 0x24 + i, m.u32(m.at(0x10304d6c) + i)); } else z = Moves.read(m, new Interference(m).variable(Moves.name(m, Moves.kind(to.type), to.size)), to.type);
            at = m.ins(0x510, to.type, m.copy(to), at.next, z);
        } else m.hit("result: straight into its variable");
        m.free(by.sym); call.dst = m.tu(0); use.remove(); return v;
    }
}

/// <summary>CleanupInlinee 100a38c0 (04.25): the returns set the result, marks nobody needs behind this go</summary>
public static class CleanupInlinee {
    static long head(Mem m, long f) => m.u32(m.u32(m.u32(f + 8)) + 0x1c); public static long over(Mem m) => head(m, m.arg[0]);
    public static void run(Mem m) => go(m, m.arg[0], m.arg[1], m.sy(m.arg[2]), m.tu(m.arg[3]));
    public static void go(Mem m, long f, long caller, Sy result, Tu call) {
        if (m.T(0xdcf4) == 0) throw new NotImplementedException("CleanupInlinee without optimization"); long module(long g) => m.u32(m.u32(m.u32(g) + 8) + 0x394); bool lines = (module(caller) & module(f) & 0x1000) == 0; long depth = 0; Tu next;
        for (var x = m.tu(head(m, f)); !x.no; x = next) {
            next = x.next; if (lines) x.line = call.line;
            if (x.op == 0x5a3) depth++; else if (x.op == 0x5a4) depth--; if (depth == 0) { if (x.op == 0x545) m.w8(x.p + 0x43, m.u8(x.p + 0x43) | 1); else if (x.op == 0x579) for (var y = Inl.funclet(x); !y.no; y = y.next) if (y.op == 0x545) m.w8(y.p + 0x43, m.u8(y.p + 0x43) | 1); }
            if (x.op == 0x528) {
                if (result.no) { foreach (var a in x.srcs().ToList()) if (Inl.made(a)) { m.hit("return: its value is not wanted"); m.useless(a.sym.def); } }
                else {
                    var v = x.src; bool obj = x.cls is 6 or 7, small = (x.size & x.size - 1) == 0 && x.size is > 0 and <= 8; Tu y;
                    if (Inl.made(v)) { if (obj && !small) throw new NotImplementedException("CleanupInlinee 102a3b49"); m.hit("return: a calculated value sets the result where it is calculated"); y = m.ins(0x510, x.type, Moves.read(m, result, x.type), v.sym.def.next, m.copy(v)); }
                    else if (Leaves.compatible(m, x.type, result.type)) { m.hit("return: sets the result"); y = m.ins(0x510, x.type, Moves.read(m, result, x.type), x, m.copy(v)); }
                    else { m.hit("return: sets the result, converted"); var w = Moves.convert(m, v, result.type, x); y = m.ins(0x510, result.type, Moves.read(m, result, result.type), x, w); }
                    y.line = x.line;
                }
                x.remove();
            } else if (x.op == 0x555) throw new NotImplementedException("CleanupInlinee: inline assembler");
            else if (x.kind == 0x16 && x.op is not (0x598 or 0x599 or 0x5a0 or >= 0x5b0 and <= 0x5b5 or 0x5b8 or 0x5b9)) x.remove();
            else if (x.op == 0x54e && (m.T(0x1073c) != 2 || m.T(0x10770) == 0)) {
                Tu callerExit = m.tu(m.u32(m.u32(m.u32(caller + 8) + 4) + 0x20));
                Tu lbl = callerExit.prev;
                while (!lbl.no) {
                    if (lbl.instr || lbl.kind == 0x1a) break;
                    if (lbl.kind == 0x19) { lbl = m.tu(0); break; }
                    lbl = lbl.prev;
                }
                if (lbl.no || lbl.kind != 0x1a) {
                    long sym = CxxEhCanon.NewLabelSym(m);
                    lbl = CxxEhCanon.MakeLabel(m, sym);
                    lbl.before(callerExit.prev);
                }
                x.lead(lbl);
            }
        }
    }
}
/// <summary>PropagateFlags 100ba640, FPMPropagateFlags 100b9dc0: what is known about the function that was expanded holds for the one it stands in now</summary>
public static class PropagateFlags {
    public static IEnumerable<string> check(Mem a, Mem b) { foreach (long o in new long[] { 0x20, 0x68, 0xe4, 0xe8 }) if (a.u32(a.arg[0] + o) != b.u32(a.arg[0] + o)) yield return $"+{o:x}: model {a.u32(a.arg[0] + o):x}, real {b.u32(a.arg[0] + o):x}"; }
    public static void run(Mem m) => go(m, m.arg[0], m.arg[1]);
    public static void go(Mem m, long to, long from) {
        long g = m.u32(from + 0xe4), h = m.u32(from + 0xe8), G = m.u32(to + 0xe4) | g & 0x12099ca; if ((g & 0x20) == 0) G &= ~0x20L; m.w32(to + 0xe4, G); m.w32(to + 0xe8, m.u32(to + 0xe8) | h & 0x2028038);
        if ((g & 0x80) != 0) m.w32(to + 0x20, m.u32(to + 0x20) | m.u32(from + 0x20) & 0x11084); if (m.u32(to + 0x68) == 0) m.w32(to + 0x68, m.u32(from + 0x68)); long a = m.u32(to) + 0x20; if ((g & 2) != 0 && (m.u32(a) & 0x10000000) != 0 && (m.u32(m.u32(from) + 0x20) & 0x10000000) == 0) m.w32(a, m.u32(a) & 0xefffffff);
    }
}

/// <summary>InlineInlinee 100ba7b0 (04.18): a call is replaced by the body of the function. `data`: both functions as they stand behind PrepareInlinee</summary>
public static class InlineInlinee {
    public static long over(Mem m) => Inl.start(m.tu(m.arg[4])).p;
    public static void run(Mem m) => go(m, m.arg[0], m.arg[1], m.tu(m.arg[2]), m.tu(m.arg[3]), m.tu(m.arg[4]));
    public static void go(Mem m, long f, long caller, Tu entry, Tu at, Tu call) {
        if (m.T(0x123f4) != 0) throw new NotImplementedException("InlineInlinee: managed code"); m.line = call.line; if (call.line != 0) m.w32(m.tls + 0xdcb0, call.line + m.u32(caller + 0x48));
        mergeSymTab(m, m.u32(caller + 0x18), m.u32(f + 0x18));
        var warn = arguments(call); m.arg[0] = f; m.arg[1] = entry.p; m.arg[2] = call.p; BuildArgMap.run(m); var map = new ArgMap(m, m.answer); long returns = ExamineInlinee.go(entry, map, out var ret);
        long G = m.u32(f + 8); var head = m.tu(m.u32(m.u32(G) + 0x1c)); if (map.cells().Any(c => !c.stands.no)) RewriteFormals.go(head);
        at = ActualsToFormals.go(call, map, at, m.tu(m.u32(m.u32(G + 4) + 0x20))); m.w32(entry.p + 0x2c, 0); var v = m.tu(0); var result = m.sy(0);
        if (!call.dst.no) {
            if (call.dst.kind is 1 or 2 && call.dst.sym is { cls: 3 } t && (t.bb & 4) != 0) t.bb &= ~4L;
            if (returns == 1 && (m.u32(f + 0xe4) & 0x40) == 0 && moves(ret, at, call)) { m.hit("result: the returned expression itself"); v = ret.src; if (Inl.made(v)) { ret.src = m.tu(0); v.fl &= ~0x40L; } else v = m.copy(v); }
            else { result = UseCallDst.go(call, ref at, entry); if (result.no) { m.hit("result: a new variable"); result = fresh(m, call); } }
        }
        CleanupInlinee.go(m, f, caller, result, call); PropagateFlags.go(m, caller, f);
        if (!call.dst.no) {
            var d = call.dst; if (!result.no) v = Moves.read(m, result, result.type);
            if (Inl.made(d) && stays(call, v)) { var owner = instead(call, v); follow(entry, owner); } else { var y = assign(m, call, d, v); if (result.no) follow(entry, y); }
        }
        long who = m.u32(f); var open = Moves.pragma(m, 0x5a3, who); open.after(at); if (warn is not null) warn.before(open); var close = Moves.pragma(m, 0x5a4, who); close.after(open);
        for (var x = entry.next; !x.no && x.kind != 0x18; ) { var n = x.next; x.cut(); x.before(close); x = n; } call.remove();
    }
    /// <summary>CreateOpInlineArg 100baf10: an instruction for the warnings about variables that are not set; an argument that is nothing (0x57a) leaves the call</summary>
    static Tu? arguments(Tu call) {
        var m = call.m; Tu? w = null; long n = 1, I = m.glob(0x103e7a80);
        foreach (var a in call.srcs().Skip(1).ToList()) {
            var d = a.sym.def; bool named = false; if (d.op == 0x57a) { call.drop(a); d.dst = m.tu(0); }
            else foreach (var o in d.srcs()) {
                if (o.kind is not (1 or 2 or 3) || o.sym.@base is var b && (m.u32(b.p + 4) == 0 || m.u32(m.u32(b.p + 4) + 4) == 0 || b.cls != 4)) continue;
                if (w is null) { w = m.make(0xc, 0x52b, m.glob(0x103e7a84)); w.bd |= 1; w.line = m.line; m.w32(w.p + 0x3c, 0xffffffff); for (long i = 1; i < n; i++) w.append(m.num(I, 0)); } w.append(m.copy(d.src)); named = true;
            }
            if (!named && w is not null) w.append(m.num(I, 0)); n++;
        }
        return w;
    }
    /// <summary>CanMoveReturnExpr 100bb7e0: nothing between the body and the place where the result is used changes what the returned expression reads</summary>
    static bool moves(Tu ret, Tu at, Tu call) {
        var v = ret.src; if (v.kind is 3 or 4 or 7 or 8) return true; Tu? root = null; if (!call.dst.no && Inl.root(call) is var r && r != call) root = r;
        if (v.kind == 2 && !Inl.made(v) || v.kind == 2) return !Inl.between(v, at, call) && (root is null || !Inl.between(v, call, root)); if (!Inl.made(v)) return false;
        var d = v.sym.def; return !Inl.treeBetween(d, d, ret.m.tu(0)) && !Inl.treeBetween(d, at, call) && (root is null || !Inl.treeBetween(d, call, root));
    }
    /// <summary>a nameless variable of the function's type for the result</summary>
    static Sy fresh(Mem m, Tu call) {
        var t = call.src; long fe = t.kind == 4 ? m.u32(t.p + 0x24) : m.u32(t.sym.@base.p + 4), kind = m.u16(fe + 0x3b) & 0x1f, size = m.u32(fe + 0x44), must = 0;
        if (kind == 5 && (m.u32(fe + 0x20) & 0x1c) == 8 || kind == 6 && !(size is > 0 and <= 8 && (size & size - 1) == 0)) { kind = 3; size = call.dst.size; } else if (kind == 7) { kind = Moves.kind(call.dst.type); size = call.dst.size; }
        else if (kind is 0x11 or 0x12 or 0x13) { size = 16; must = 5; } else if (kind is 0x14 or 0x15 or 0x16) { size = 32; must = 6; } else if (kind == 0xd) throw new NotImplementedException("InlineInlinee: result of kind d");
        return new Interference(m).variable(Moves.name(m, kind, size, 0, must));
    }
    /// <summary>CanAvoidTempCopy 10193b00: may the value stand where the call's result is read?</summary>
    static bool stays(Tu call, Tu v) {
        var use = call.user(out var by); if (v.kind is 3 or 4) return by.size == v.size; if (v.kind is 7 or 8) return (by.fl & 0x80) == 0;
        return v.kind == 2 ? !Inl.between(v, call, use) : Inl.made(v) && !Inl.treeBetween(v.sym.def, call, use);
    }
    /// <summary>SubstituteReturnExpr 10191b50</summary>
    static Tu instead(Tu call, Tu v) {
        var m = call.m; var use = call.user(out var by);
        if (v.kind == 3 && (by.fl & 0x80) != 0) { var r = Moves.place(use, by, out bool store); var d = Moves.read(m, m.part(v.sym, 0, r.type, r.size), r.type); d.fl |= r.fl & 0x100; if (store) use.replaceDst(r, d); else use.replace(r, d); m.hit("result: a place reached through it becomes the variable"); return use; }
        m.hit("result: stands where the call was read"); use.replace(by, v.kind is 3 or 4 || v.kind is 7 or 8 && ((v.type ^ by.type) & 0x1ffff) == 0 ? m.copy(v) : Moves.recast(m, v, by.type));
        if (Inl.made(v)) { var d = v.sym.def; long lines = m.u16(use.p + 0x24); d.cut(); m.w16(d.p + 0x24, m.u16(d.p + 0x24) + lines); d.before(use); Moves.pull(d, lines); } return use;
    }
    static Tu assign(Mem m, Tu call, Tu d, Tu v) {
        call.dst = m.tu(0); d.fl &= ~0x40L; m.hit("result: copied behind the call"); if (Moves.widens(m, v.type, d.type, d.size)) v = Moves.convert(m, v, d.type, call); else if (d.type != v.type) m.recast(d, v.type); Tu y;
        if (Inl.made(v) && Inl.made(d)) { y = v.sym.def; if (((y.dst.type ^ d.type) & 0x1ffff) != 0) { var r = m.reg(y.dst.type, m.part(d.sym, 0, y.dst.type, y.dst.size)); m.w32(r.p + 0x28, d.sym.p); d = r; } y.replaceDst(y.dst, d); y.cut(); y.after(call); }
        else y = m.ins(0x510, d.type, d, call.next, m.copy(v));
        y.line = call.line; m.w16(y.p + 0x24, m.u16(call.p + 0x24)); if (Inl.made(d)) m.defines(d.sym, y); if (Inl.made(v)) Moves.pull(y, m.u16(y.p + 0x24)); return y;
    }
    /// <summary>MoveBlkends 100bb7c0: the scopes of the body end behind the statement its value moved to</summary>
    static void follow(Tu entry, Tu owner) { var root = Inl.root(owner); Tu n; for (var x = entry; x.op != 0x593; x = n) { n = x.next; if (x.op == 0x599) { x.cut(); x.after(root); root = x; } } }
    /// <summary>MergeSymTab 100ba1a0: re-key every non-parameter FE symbol of the inlinee with newkey() and move it into the caller's symtab</summary>
    static void mergeSymTab(Mem m, long toTab, long fromTab) {
        if (toTab == 0 || fromTab == 0) return;
        long feMap = m.tls + 0x858, mod = m.T(0x850);
        for (int i = 0; i < 1024; i++) {
            long bkt = fromTab + i * 4, sym = m.u32(bkt), keepTail = 0;
            if (sym == 0) continue;
            while (sym != 0) {
                long next = m.u32(sym);
                if (m.u8(sym + 0x34) == 1 && ((m.u8(sym + 0x3f) >> 1) & 7) == 3) {
                    if (keepTail == 0) m.w32(bkt, sym); else m.w32(keepTail, sym);
                    keepTail = sym;
                } else {
                    long nk = m.key(), ok = m.u32(sym + 0x28);
                    if (ok != nk) {
                        if (ok != 0 && nk != 0 && sym != m.tls + 0x5924) {
                            long ob = ok & 0x3ff, nb = nk & 0x3ff;
                            if (ob != nb) {
                                long prev = 0, cur = m.u32(feMap + ob * 4);
                                while (cur != 0) {
                                    if (m.u32(cur + 4) == sym) {
                                        if (prev == 0) m.w32(feMap + ob * 4, m.u32(cur)); else m.w32(prev, m.u32(cur));
                                        m.w32(cur, m.u32(feMap + nb * 4));
                                        m.w32(feMap + nb * 4, cur);
                                        break;
                                    }
                                    prev = cur; cur = m.u32(cur);
                                }
                            }
                            if ((m.u32(sym + 0x20) & 0x480) != 0 && m.u32(sym + 0x37) != 0) m.w32(m.u32(sym + 0x37) + 0x10, nk);
                            m.w8(sym + 0x36, m.u8(sym + 0x36) & 0xef);
                        }
                        m.w32(sym + 0x28, nk);
                    }
                    if (m.u8(sym + 0x34) == 1 && (m.u8(sym + 0x3f) & 0xe) == 2) m.w8(sym + 0x63, (m.u8(sym + 0x63) + 1) & 0xff);
                    if ((m.u32(sym + 0x20) & 0x2000000) == 0) m.w32(sym + 8, mod);
                    long dstBkt = toTab + (nk & 0x3ff) * 4;
                    m.w32(sym, m.u32(dstBkt));
                    m.w32(dstBkt, sym);
                    if (m.u8(sym + 0x34) == 1 && (m.u8(sym + 0x36) & 0x20) == 0) m.w8(sym + 0x3f, m.u8(sym + 0x3f) & 0xfe);
                }
                sym = next;
            }
            if (keepTail == 0) m.w32(bkt, 0); else m.w32(keepTail, 0);
        }
    }
}
