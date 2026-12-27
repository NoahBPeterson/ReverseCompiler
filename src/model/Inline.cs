using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>what stands for a parameter while a function is expanded (cells made by BuildArgMap): the argument's instruction, the parameter, and the expression that may be written wherever the parameter is read, or nothing: then the parameter becomes a variable</summary>
public sealed class ArgMap(Mem m, long first) {
    public readonly struct Cell(Mem m, long p) {
        public readonly long p = p; public Tu from => m.tu(m.u32(p + 4)); public Sy formal => m.sy(m.u32(p + 8)); public Tu stands { get => m.tu(m.u32(p + 0xc)); }
        public void set(Tu? a) { m.w32(p + 0xc, a is null ? 0 : a.p); }
    }
    public IEnumerable<Cell> cells() { for (long p = first; p != 0; p = m.u32(p)) yield return new(m, p); }
    /// <summary>the cell of a parameter of the function that is being expanded</summary>
    public static Cell? of(Mem m, Sy v) => v.cls == 5 && m.u32(v.@base.p + 0x1c) != 0 ? new(m, m.u32(v.@base.p + 0x34)) : null;
    public static IEnumerable<string> compare(Mem a, long p, Mem b, long q) {
        string leaf(Mem m, Tu x) => x.no ? "a variable" : Expr.show(x, true) + $" {{{x.fl:x}}} read {m.u32(x.p + 0x18)}"; var A = new ArgMap(a, p).cells().ToList(); var B = new ArgMap(b, q).cells().ToList(); if (A.Count != B.Count) { yield return $"map: model {A.Count}, real {B.Count} parameters"; yield break; }
        for (int i = 0; i < A.Count; i++) { if (A[i].from.p != B[i].from.p || A[i].formal.p != B[i].formal.p) yield return $"parameter {i}: another one"; string x = leaf(a, A[i].stands), y = leaf(b, B[i].stands); if (x != y) yield return $"parameter {i}: model {x}, real {y}"; }
    }
}

public static class Inl {
    public static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    /// <summary>can somebody else reach the variable: its address is taken, or it is no parameter, local or temporary</summary>
    public static bool escapes(Sy v) => (v.b9 & 2) != 0 || v.cls is not (>= 3 and <= 6);
    static bool acts(Tu x) => x.kind == 0x12 || x.kind == 0xe && x.acts();
    /// <summary>SduTreeRoot 10061010: the instruction a value is calculated for in the end; one with a second result is an end too</summary>
    public static Tu root(Tu x) { while (!x.dst.no && made(x.dst) && (x.dst.next is var n && n.no || n.kind is 0xa or 0xb || n.kind is >= 1 and <= 11 && (n.fl & 0x80) != 0)) x = x.user(); return x; }
    /// <summary>SduHasMballo 1005fd20: is a struct argument built in place (intrinsic 0xde without its 0xdf)?</summary>
    public static bool places(Tu x, int depth = 0) {
        long n = x.kind == 0x12 ? x.m.u16(x.p + 0x48) : 0; if (n == 0xdf) depth++; if (n == 0xde) { if (depth == 0) return true; depth--; }
        return x.srcs().Any(a => made(a) && places(a.sym.def, depth));
    }
    /// <summary>InstrKills 100bb710: may the instruction change what the leaf reads? A place in memory is never told apart from another one</summary>
    public static bool kills(Tu x, Tu leaf) {
        if (leaf.kind == 2) { var v = leaf.sym; bool open = escapes(v); return acts(x) && open || x.dsts().Any(d => d.kind == 2 ? d.sym.@base == v.@base && (d.sym == v || d.sym.off < v.off + v.size && v.off < d.sym.off + d.sym.size) : d.kind == 6 && open); }
        return acts(x) || x.dsts().Any(d => d.kind == 2 ? escapes(d.sym) : d.kind == 6);
    }
    /// <summary>RecursiveInstrKills 100bb0d0: the same for all that a calculated value reads; a call in it must not change its place among calls and stores</summary>
    public static bool killsTree(Tu x, Tu a) {
        var d = a.sym.def; if (d.kind is 0xe or 0x12 && (x.kind is 0xe or 0x12 || x.dsts().Any(o => o.kind == 2 ? escapes(o.sym) : o.kind == 6))) return true;
        return d.srcs().Any(o => made(o) ? killsTree(x, o) : o.kind is 2 or 6 && kills(x, o));
    }
    /// <summary>KilledBetween 100bb090: is the leaf changed between two places? The arguments of calls are not looked at</summary>
    public static bool between(Tu leaf, Tu from, Tu to) { for (var x = from.next; x != to; x = x.next) if (x.instr && x.op != 0x50d && kills(x, leaf)) return true; return false; }
    /// <summary>MovingTreeKilledBetween 100b9830</summary>
    public static bool treeBetween(Tu x, Tu from, Tu to) => x.kind is 0xe or 0x12 && callBetween(from, to) || x.srcs().Any(a => made(a) ? treeBetween(a.sym.def, from, to) : a.kind is 2 or 6 && between(a, from, to));
    /// <summary>CallKilledBetween 10198990: does anything between two places call, or touch what others can reach?</summary>
    static bool callBetween(Tu from, Tu to) {
        for (var x = from.next; x != to; x = x.next) if (x.instr && (x.kind is 0xe or 0x12 || x.kind == 0x14 && x.op == 0x58f && x.m.u32(x.m.u32(x.p + 0x28) + 4) == 0x10 || x.dsts().Concat(x.srcs()).Any(a => a.kind == 2 ? escapes(a.sym) : a.kind == 6))) return true;
        return false;
    }
    /// <summary>SduTreeQuerySideEffect 100b9d20, SduTreeQuerySideEffect2 100b9d40</summary>
    public static bool effects(Tu x) => x.effect(true) || below(x);
    public static bool below(Tu a) => a.kind is >= 1 and <= 11 ? made(a) ? effects(a.sym.def) : a.kind == 6 && !a.src.no && made(a.src) && effects(a.src.sym.def) : a.srcs().Any(below);
    /// <summary>ExpressionIsTooExpensive 100b98b0: is there a call in it?</summary>
    public static bool calls(Tu a) => a.sym.def.kind == 0xe || a.sym.def.srcs().Any(o => made(o) && calls(o));
    /// <summary>TupleType::IsInteger</summary>
    public static bool whole(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4;
    /// <summary>the list of its own that a mark 0x579 (a destructor) carries</summary>
    public static Tu funclet(Tu x) { var m = x.m; return m.tu(m.u32(m.u32(m.u32(m.u32(m.u32(m.u32(x.p + 0x3c) + 4) + 0x34) + 8)) + 0x1c)); }
    public static Tu start(Tu x) { while (!x.prev.no) x = x.prev; return x; }
}

/// <summary>GetCandidateInsertionPoint 100600f0 (04.14): the body of a function goes in front of the whole statement that holds the call</summary>
public static class GetCandidateInsertionPoint {
    public static long run(Mem m) {
        var x = m.tu(m.arg[0]); if (Inl.places(x)) throw new NotImplementedException("GetCandidateInsertionPoint: a struct argument built in place");
        m.w32(m.arg[2], m.u32(m.arg[1] + 0xe8) >> 17 & 1); return OpeqBitAssigns.above(Inl.root(x)).p;
    }
}

/// <summary>BuildArgMap 100b9e10 (04.20): which arguments may be written where the parameter is read, as far as the caller is concerned</summary>
public static class BuildArgMap {
    public static IEnumerable<string> check(Mem a, Mem b) => ArgMap.compare(a, a.answer, b, b.answer);
    public static void run(Mem m) {
        long f = m.arg[0], first = 0, last = 0; var entry = m.tu(m.arg[1]); var call = m.tu(m.arg[2]); var a = call.src.next;
        long cell(Tu from, Sy formal, Tu? stands) {
            long c = m.alloc(0x10); m.w32(c + 4, from.p); m.w32(c + 8, formal.p); if (stands is not null) { var k = m.copy(stands); m.w32(k.p + 0x18, 0); m.w32(c + 0xc, k.p); }
            m.w32(formal.@base.p + 0x34, c); m.w32(formal.@base.p + 0x1c, f); if (last != 0) m.w32(last, c); else first = c; return last = c;
        }
        if (m.u32(f + 4) != 0) { var d = a.sym.def; cell(d, new Lowering(m).user(m.u32(f + 4)), d.src); a = a.next; }          // the place of the result
        for (var p = m.tu(m.u32(entry.p + 0x2c)); !a.no && Inl.made(a) && a.sym.def.op is 0x50d or 0x524; a = a.next, p = p.next) { var d = a.sym.def; cell(d, p.sym, fits(m, a, p) ? value(m, f, d, call) : null); }
        m.answer = first;
    }
    /// <summary>the parameter is used in the argument's type, not in parts of another kind, and nobody takes its address</summary>
    static bool fits(Mem m, Tu a, Tu p) {
        var v = p.sym; bool real(Sy s) => (s.type >> 12 & 0x1f) == 5; if (!Leaves.compatible(m, a.type, p.type)) { m.hit("argument: another type"); return false; }
        for (var s = v.@base; !s.no; s = s.part) if ((s == v || s.off < v.off + v.size && v.off < s.off + s.size) && (real(s) != real(v) || s.size > v.size)) { m.hit("argument: read in parts of another kind"); return false; }
        if ((m.u8(v.p + 0x31) & 1) != 0 || (v.b9 & 2) != 0) { m.hit("argument: address of the parameter"); return false; } return true;
    }
    static Tu? value(Mem m, long f, Tu d, Tu call) {
        var v = d.src; bool asm = (m.u8(f + 0xe4) & 0x40) != 0, bad;
        if (Inl.made(v)) {
            var x = v.sym.def; long n = x.op == 0x553 ? m.u16(x.p + 0x48) : 0; if (n == 0xde) throw new NotImplementedException("BuildArgMap: a struct argument built in place");
            bad = n == 0x21b || asm || Inl.treeBetween(x, x, call); m.hit(bad ? "argument: a calculation that cannot wait" : "argument: a calculation");
        } else if (v.kind == 2) { bad = (v.fl & 0x100) != 0 || Inl.between(v, d, call); m.hit(bad ? "argument: a variable that changes before the call" : "argument: a variable"); }
        else if (v.kind == 6) {
            bad = asm || (v.fl & 0x100) != 0 || Inl.between(v, d, call); var b = v.src;
            if (!bad) bad = Inl.made(b) ? Inl.treeBetween(b.sym.def, b.sym.def, call) : b.kind == 2 && ((b.fl & 0x100) != 0 || Inl.between(b, d, call)); m.hit(bad ? "argument: a place in memory that changes before the call" : "argument: a place in memory");
        } else { bad = false; m.hit("argument: a constant or an address"); }
        return bad ? null : v;
    }
}

/// <summary>ExamineInlinee 100bb180 (04.22): which of them may stay when one looks at the function that is expanded. Everything is asked of the text from top to bottom, not along the ways through it</summary>
public static class ExamineInlinee {
    public static IEnumerable<string> check(Mem a, Mem b) { if (a.answer != b.answer) yield return $"answer: model {a.answer}, real {b.answer}"; if (a.u32(a.arg[2]) != b.u32(a.arg[2])) yield return "another first return"; foreach (var x in ArgMap.compare(a, a.arg[1], b, a.arg[1])) yield return x; }
    public static void run(Mem m) { m.answer = go(m.tu(m.arg[0]), new ArgMap(m, m.arg[1]), out var r); m.w32(m.arg[2], r.p); }
    public static long go(Tu entry, ArgMap map, out Tu ret) {
        var m = entry.m; long returns = 0, labels = 0, behind = 0; ret = m.tu(0);
        void drop(ArgMap.Cell c, string why) { c.set(null); m.hit("parameter: " + why); }
        for (var x = entry; !x.no; x = x.next) {
            if (!x.instr) { if (x.kind == 0x1a) { labels++; if (!ret.no) behind++; } continue; }
            if (x.op == 0x528) { returns++; if (ret.no) ret = x; } else if (x.op == 0x555) throw new NotImplementedException("ExamineInlinee: inline assembler"); else if (x.op == 0x579) go(Inl.funclet(x), map, out _); else if (x.op == 0x58d) go(m.tu(m.u32(x.p + 0x3c)), map, out _);
            foreach (var c in map.cells()) {
                var v = c.stands; if (v.no) continue;
                bool bad = v.kind switch { 1 => Inl.killsTree(x, v), 2 => Inl.kills(x, v), 6 => Inl.kills(x, v) || Inl.made(v.src) && Inl.killsTree(x, v.src), _ => false }; if (bad) { drop(c, "what it stands for changes"); continue; }
                if ((labels > 0 || !v.prev.no) && (v.effect(true) || Inl.below(v) || Inl.made(v) && Inl.calls(v))) drop(c, "a calculation with an effect cannot wait");
            }
            foreach (var d in x.dsts()) {
                if (d.kind == 2 && ArgMap.of(m, d.sym) is { } c && !c.stands.no) drop(c, "it is written");
                else if (d.kind == 6 && (d.fl & 0x100) != 0 && d.src.kind == 2 && ArgMap.of(m, d.src.sym) is { } e && !e.stands.no) drop(e, "a volatile store through it");
            }
            foreach (var a in x.srcs()) {
                if (a.kind == 2 && ArgMap.of(m, a.sym) is { } c) {
                    var v = c.stands; if (v.no) continue; bool inner = (a.fl & 0x80) != 0;
                    if (inner && v.kind == 4) { drop(c, "a function's address used as an address"); continue; } if ((a.fl & 0x100) != 0) { drop(c, "a volatile reading"); continue; }
                    if (v.kind is 7 or 8) { if (Inl.whole(a.type) != Inl.whole(v.type) || a.sym.off != 0) drop(c, "a constant of another kind or a part"); }
                    else if (v.kind is 3 or 4) { if (!Inl.whole(a.type) || a.size != 4) drop(c, "an address"); }
                    else if (v.kind != 2 && (!v.prev.no || a.sym.off != 0 || inner && v.kind == 6)) drop(c, "a second reading, a part, or memory used as an address");
                    if (!c.stands.no) m.w32(c.stands.p + 0x18, 1);
                } else if (a.kind == 6 && (a.fl & 0x100) != 0 && a.src.kind == 2) { if (ArgMap.of(m, a.src.sym) is { } e && !e.stands.no) drop(e, "a volatile reading through it"); }
                else if (a.kind == 3 && ArgMap.of(m, a.sym) is { } g && !g.stands.no && g.stands is var w && (w.kind is 1 or 2 && w.sym.cls == 3 || w.kind is 7 or 8 or 6)) drop(g, "its address is taken");
            }
        }
        return behind > 1 ? returns + 1 : returns;
    }
}

/// <summary>NumCanSubstituteActualAddresses 1017c9f0 (04.17): how many of the arguments that are addresses or constants can go in before the function's own calls are looked at. The argument of a parameter stands at its symbol, +0x34</summary>
public static class NumCanSubstituteActualAddresses {
    public static long run(Mem m) {
        long n = m.arg[1]; Tu of(Sy v) => v.cls == 5 ? m.tu(m.u32(v.@base.p + 0x34)) : m.tu(0); void drop(Sy v, string why) { m.w32(v.@base.p + 0x34, 0); n--; m.hit("address: " + why); }
        for (var x = m.tu(m.arg[0]).next; !x.no; x = x.next) {
            if (!x.instr) continue;
            foreach (var a in x.srcs()) {
                if (a.kind == 3 && !of(a.sym).no) drop(a.sym, "the parameter's own address is taken");
                if (a.kind is >= 1 and <= 6 && (a.fl & 0x100) != 0) { var v = a.kind == 2 ? a.sym : a.kind == 6 ? a.src.sym : m.sy(0); if (!v.no && !of(v).no) drop(v, "a volatile reading"); }
                else if ((a.fl & 0x80) != 0 && of(a.sym) is { no: false, kind: 4 }) drop(a.sym, "a function used as an address");
                if (a.kind == 2 && of(a.sym) is { no: false } w && w.type != a.type) drop(a.sym, "read in another type");
            }
            if (x.op != 0x53d) foreach (var d in x.dsts()) if (d.kind == 2 && !of(d.sym).no) drop(d.sym, "the parameter is written");
        }
        return n;
    }
}

/// <summary>SubstituteActualAddresses 1008ba80 (04.17): the arguments that are addresses or constants go in at every reading; what is read or written through the address of a variable becomes the variable itself</summary>
public static class SubstituteActualAddresses {
    public static long over(Mem m) => m.arg[0];
    public static void run(Mem m) => go(m.tu(m.arg[0]), m.arg[1]);
    static void go(Tu head, long depth) {
        var m = head.m;
        for (var x = head.next; !x.no; x = x.next) {
            if (!x.instr) continue; if (x.op is 0x579 or 0x58d) { go(x.op == 0x579 ? Inl.funclet(x) : m.tu(m.u32(x.p + 0x3c)), depth); continue; }
            foreach (var a in x.srcs().ToList()) {
                if (a.kind != 2 || a.sym.cls != 5) continue; var v = m.tu(m.u32(a.sym.@base.p + 0x34)); if (v.no) continue;
                if (v.kind == 3) { long b = v.sym.@base.p + 0x44; if (m.u32(b) == 0 || m.u32(b) > depth) m.w32(b, depth); }
                if ((a.fl & 0x80) == 0) { m.hit("address: goes in"); x.replace(a, m.copy(v)); continue; }
                if (v.kind is not (3 or 4)) { m.hit("address: a constant as an address"); var y = m.tmp(0x510, v.type, x, m.copy(v)); x.replace(a, m.copy(y.dst)); continue; }
                m.hit("address: a place reached through it becomes the variable"); bool inside(Tu o) => o.kind == 6 && (o.@base == a || o.index == a); var r = x.srcs().Concat(x.dsts()).First(inside); bool store = x.dsts().Any(o => o == r);
                long was = m.u32(v.sym.@base.p + 0x44); var s = m.part(v.sym, 0, r.type, r.size); m.w32(s.p + 0x44, was); m.w32(v.sym.@base.p + 0x44, was);
                var d = m.make(2, v.sym.cls is >= 3 and <= 6 ? 0x4fc : 0x4fd, r.type); m.w32(d.p + 0x24, s.p); d.fl |= r.fl & 0x100; if (store) x.replaceDst(r, d); else x.replace(r, d);
            }
        }
    }
}
