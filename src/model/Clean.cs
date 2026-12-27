using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>MscClean 1013fa90: one walk in front of the scheduler that remembers, up to the next label, which registers and places hold the same value, and reads the cheapest of them</summary>
public class MscClean(Mem m) {
    /// <summary>registers that hold one value (the first is the one that is read) and the constants and places that hold it too, newest first</summary>
    class Group { public List<Sy> regs = []; public List<Tu> vals = []; public Sy head => regs[0]; public bool has(Sy r) => regs.Any(x => x == r); }
    const long ADD = 3, MOV = 0x13b, TEST = 0x2a4, XOR = 0x2b5, CMP = 0x32, OR = 0x16d, LEA = 0x114, MOVQ = 0x151, JCC = 0xff;
    readonly List<Group> G = []; readonly bool speed = m.T(0xdd08) != 0;

    public static void run(Mem m) => new MscClean(m).go();
    static bool reg(Tu o) => o is { no: false, kind: 1 } && !o.phys.no; static long full(Tu o) => o.phys.@base.id; static bool place(Tu o) => o.kind is 2 or 6;
    static bool over(Sy a, Sy b) => a.@base == b.@base && a.off < b.off + b.size && b.off < a.off + a.size;
    static bool same(Tu a, Tu b) => a.phys == b.phys; static bool always(Tu x) => FgDoEarlyLateFlowOptsOnce.always(x);
    static bool cond(Tu x) => x.kind == 0x11 && !always(x); static bool goes(Tu x) => x.kind == 0x11 && always(x) && !FgDoEarlyLateFlowOptsOnce.marked(x) && !x.label().no;
    Group? group(Sy r) => G.FirstOrDefault(g => g.has(r));
    void add(Sy r, Tu v) { if (group(r) is { } g) g.vals.Insert(0, v); else G.Insert(0, new() { regs = [r], vals = [v] }); }
    Tu leaf(Sy r, long type) { var o = m.reg(type, r); o.phys = r; return o; }

    /// <summary>MdmOptimizeVMInstr 10140f10, 102dd051: the answer of a VMX instruction is setz + setb + adc. When a jump asks only whether it is 0 (or not), it becomes a jump on both flags, and setb and adc stand only on the way where the answer is used</summary>
    void machine(Tu t) {
        var flags = m.sy(m.T(0x113f4) + 0x89e4); static bool move(Tu x) => x.op is 0x13b or 0x7e or 0x114; bool hits(Tu a, IEnumerable<Tu> L) => L.Any(o => a.dst.meets(o)); var a = t.next;
        for (; ; a = a.next) { if (!a.instr) return; if (Free.touches(a.srcs(), flags)) break; if (Free.touches(a.dsts(), flags)) return; }
        if (a.op != 0x27a) return; var b = a.next; for (; move(b); b = b.next) if (hits(a, b.dsts())) return; if (b.op != 0x278) return;
        var c = b.next; for (; move(c); c = c.next) if (hits(a, c.dsts()) || hits(b, c.dsts())) return; if (c.op != 2) return;
        var j = c.next; for (; move(j); j = j.next) if (hits(a, j.srcs()) || hits(b, j.srcs()) || hits(c, j.srcs())) return; if (!cond(j)) return; long cc = m.u8(j.p + 0xf) & 0x1f;
        void put(Tu x, Tu at) { x.cut(); x.after(at); }
        if (cc == 1) { m.hit("clean: a VMX instruction, the jump for success on both flags"); Peeps.change(j, 8); put(b, j); put(c, b); return; }
        if (cc is not (2 or 4)) return; var l = j.label(); if (l.no) return; Peeps.change(j, 9);
        bool lone = m.tu(m.u32(l.p + 0x30)).next.no; var up = l.prev; while (!up.no && up.kind != 0x1a && !up.instr) up = up.prev; bool falls = up.no || up.kind != 0xf && !(up.kind == 0x11 && always(up));
        if (lone && !falls) { m.hit("clean: a VMX instruction, the rest moves to where the jump leads"); var at = l; do at = at.next; while (at.kind == 0x1a); b.cut(); b.before(at); put(c, b); return; }
        m.hit("clean: a VMX instruction, the rest moves to the end of the function"); var end = m.blocks().Last().end; while (end.kind != 0x18) end = end.prev; var n = m.label(new Bl(m, 0)); n.before(end); put(b, n); put(c, b); Rgn.jump(m, l, c); j.lead(n);
    }

    void go() {
        bool prologue = m.list().Any(x => x.op == 0x595);
        for (Tu t = m.first, next; !t.no; t = next) {
            Load.line(m, t.line); next = t.next;
            if (!t.instr) { if (t.kind == 0x1a) G.Clear(); if (t.op == 0x595) prologue = false; continue; }
            if (t.op is 0x226 or 0x227 or (>= 0x22b and <= 0x230)) machine(t);
            if (t.op is 0x154 or 0x159 or 0x33e or 0x342 && reg(t.dst) && reg(t.src) && full(t.dst) == full(t.src)) { m.hit("clean: movss, movsd within a register"); t.remove(); continue; }
            if (zero(t)) { next = t.next; continue; }
            if (goes(t) && t.label() == t.next) { m.hit("clean: jump to the next tuple"); t.unhook(); t.remove(); continue; }
            if (cond(t) && t.op != 0x54d && flip(t)) { next = t.next; continue; }
            Sy a = default!, b = default!; Group? from = null; bool copy = false;
            if (LoFinalRunAtEnd.plain(t) && t.dst.kind == 1 && t.src.kind == 1) {
                a = t.src.phys; b = t.dst.phys; from = group(a); if (from is not null && from == group(b)) { m.hit("clean: the register holds the value already"); t.remove(); continue; } copy = true;
            }
            var back = t.prev; if (G.Count > 0 && source(t)) { next = back.no ? m.first : back.next; continue; }
            if (forget(t, ref from) is { } go) { next = go; continue; }
            if (copy) { if (from is null) G.Insert(0, new() { regs = [a, b] }); else if (from.has(a)) from.regs.Insert(from.regs.FindIndex(x => x == a) + 1, b); continue; }
            learn(t, prologue);
        }
    }
    /// <summary>`jcc L1; jmp L2; L1:` becomes `jncc L2; L1:`</summary>
    bool flip(Tu t) {
        var j = t.next; if (j.no || !goes(j) || j.next.no || j.next.kind != 0x1a || t.label() != j.next) return false;
        m.hit("clean: jump around a jump"); FgDoEarlyLateFlowOptsOnce.turn(t); t.lead(j.label()); j.unhook(); j.remove(); return true;
    }
    /// <summary>MdmOptimizeRedundantMoveZero 10140f50: `xor r,r` on the way on which `test r,r` has found 0</summary>
    bool zero(Tu t) {
        var j = t.next; if (t.op != TEST || j.no || !cond(j) || j.label().no || (j.cc & 0x1f) is not (1 or 2) || !reg(t.src) || !reg(t.src.next) || !same(t.src, t.src.next) || t.src.size != 8) return false;
        bool equal = (j.cc & 0x1f) == 1; var at = equal ? j.label() : j; var x = at.next; if (x.no || x.op != XOR || !reg(x.src) || !reg(x.src.next) || !reg(x.dst)) return false;
        if (!same(x.src, x.src.next) || !same(x.src, x.dst) || full(x.src) != full(t.src)) return false;
        if (equal) {
            if (!single(at)) return false; var l = x.next; m.hit("clean: xor of 0 behind the label"); if (!l.no && l.kind == 0x1a) { j.lead(l); x.remove(); at.remove(); return true; }
        } else m.hit("clean: xor of 0 behind the jump");
        x.remove(); return true;
    }
    /// <summary>FgOnePathToLabel 100b4840</summary>
    bool single(Tu l) {
        long s = m.u32(l.p + 0x2c); if ((m.u16(s + 0x47) & 1) != 0 || m.u32(s + 0x3f) != 1) return false; var p = l.prev; while (!p.no && p.kind != 0x1a && !p.instr) p = p.prev;
        return !p.no && (p.kind == 0xf || p.kind == 0x11 && always(p) && p.label() != l);
    }
    static int cost(long n) => n is > 4 and < 0x11 or > 0x77 and < 0x80 or >= 0x98 and < 0xa0 ? 2 : 1;                         // PpSsaRegEncodingCost 101414a0
    bool vector(long type) => LoFinalRunAtEnd.vector(m, type);

    /// <summary>one source of t becomes a register that holds its value</summary>
    bool source(Tu t) {
        foreach (var x in t.srcs().ToList()) {
            if (reg(x)) {
                if (group(x.phys) is not { } g || g.head == x.phys) continue; var h = g.head; if (h.@base.id == 5 || cost(full(x)) < cost(h.@base.id) || !Clean.register(t, x)) continue;
                m.hit("clean: the older copy"); bool wide = t.op == MOV && t.size == 8 && x.phys.size == 64 && h.size == 128 && h.@base.id is >= 0x90 and <= 0xbf; t.replace(x, leaf(h, x.type));
                if (wide) { t.src.type = t.src.type & ~0xfefL | 0x10; t.op = MOVQ; } return true;
            }
            if (place(x)) {
                if (x.isvolatile || t.op == 0x13e) continue;
                foreach (var g in G) foreach (var v in g.vals) {
                    var h = g.head; if (!match(x, v) || !Clean.memory(t, x, h.@base.id) || x.size > v.size || x.size != v.size && !(x.cls is >= 1 and <= 4 && v.cls is >= 1 and <= 4)) continue;
                    if (x.cls == 5 != (v.cls == 5) || x.cls == 0xf != (v.cls == 0xf) || vector(x.type) != vector(v.type) || (h.type >> 12 & 0x1f) == 5 && x.size > 8) continue;
                    m.hit("clean: a register for the place"); t.replace(x, leaf(Write.part(h, x.size << 3, h.off >> 3 << 3), x.type)); repair(t); return true;
                }
            }
            if (x.kind == 3) foreach (var g in G) if (g.vals.Any(v => v.kind == 3 && v.sym == x.sym)) { m.hit("clean: a register for the address"); t.replace(x, leaf(g.head, x.type)); return true; }
            if (x.kind == 7 && G.FirstOrDefault(g => g.vals.Any(v => v.kind == 7 && v.val == x.val)) is { } k && Clean.constant(t, x) && x.size <= k.head.size >> 3) {
                m.hit("clean: a register for the constant"); t.replace(x, leaf(x.size == k.head.size >> 3 ? k.head : Write.part(k.head, x.size << 3, 0), x.type)); return true;
            }
        }
        return false;
    }
    static bool match(Tu a, Tu b) => a.kind == b.kind && (a.kind == 2 ? a.sym.@base == b.sym.@base && a.sym.off == b.sym.off
        : a.disp == b.disp && ((a.fl ^ b.fl) & 0xf) == 0 && a.msym == b.msym && equal(a.@base, b.@base) && equal(a.index, b.index));
    static bool equal(Tu a, Tu b) => a.no || b.no ? a.no && b.no : a.cmp(b) == 0;
    /// <summary>MdmFixOpcodeForMemToReg 1013e8c0</summary>
    void repair(Tu t) {
        if (t.op == CMP && reg(t.src) && t.src.next is { kind: 7, val: 0 } z) { m.hit("clean: test for cmp with 0"); t.op = TEST; t.replace(z, leaf(t.src.phys, t.src.type)); }
        if (t.op is MOV or 0x154 or 0x159 or 0x155 or 0x15a && reg(t.src) && reg(t.dst) && same(t.src, t.dst)) { m.hit("clean: load of what is there"); t.remove(); }
    }
    /// <summary>what t writes no longer holds its value. The answer: where to go on when t itself has gone</summary>
    Tu? forget(Tu t, ref Group? from) {
        long counted = t.op is >= 1 and < 0x4f5 ? m.u8(m.at(0x1000e058 + t.op)) : 100;
        foreach (var g in G.ToList()) {
            g.vals.RemoveAll(v => v.kind is not (7 or 3) && t.dsts().Any(d => d.kind == 1 ? v.kind == 6 && reg(d) && uses(v, full(d)) : d.meets(v)));
            foreach (var r in g.regs.ToList()) {
                int n = 0; foreach (var d in t.dsts().ToList()) {
                    if (n++ >= counted) break; if (!(reg(d) && over(d.phys, r) || d.kind == 0xa && m.has(m.u32(d.p + 0x24), r.@base.id))) continue;
                    if (n == 1 && useless(t, d, r, g)) {
                        var next = t.next; t.remove(); if (!next.no && goes(next) && !next.prev.no && cond(next.prev) && next.prev.op != 0x54d && next.prev is var p && flip(p)) next = p.next; return next;
                    }
                    g.regs.RemoveAll(x => x == r); break;
                }
            }
            if (g.regs.Count == 0) G.Remove(g); else if (g.vals.Count == 0 && g.regs.Count == 1) { G.Remove(g); if (from == g) from = null; }
        }
        return null;
    }
    static bool uses(Tu v, long n) => reg(v.@base) && full(v.@base) == n || reg(v.index) && full(v.index) == n;
    /// <summary>MdmRemoveOrModifyDef 101414d0: r is known to be 0. `xor` of it goes, `add` to it becomes `mov`</summary>
    bool useless(Tu t, Tu d, Sy r, Group g) {
        if (g.vals.FirstOrDefault(v => v.kind == 7) is not { val: 0 } || !reg(d)) return false;
        if (t.op == ADD && d.phys == r && !asked(t)) { m.hit("clean: mov for add to 0"); t.op = MOV; t.drop(t.src); return false; }
        if (t.op != XOR || !reg(t.src.next) || !same(t.src.next, d) || r.off > d.phys.off || d.phys.off + d.phys.size > r.off + r.size || d.next is { no: false, kind: 1 } f && f.sym.cls != 1) return false;
        m.hit("clean: xor of a register that is 0"); return true;
    }
    /// <summary>MdmCCUsed 101b1ab0</summary>
    bool asked(Tu t) { for (var x = t.next; !x.no; x = x.next) if (x.instr && x.op is >= 1 and < 0x4f5) { long d = m.glob(0x10009fd8 + 8 * x.op); if ((d & 4) != 0) return true; if ((d & 2) != 0) return false; if (x.op == 0x103) return true; } return false; }

    void learn(Tu t, bool prologue) {
        Tu s = t.src, d = t.dst; bool move = LoFinalRunAtEnd.plain(t);
        if (move && reg(d) && place(s)) { if (!s.isvolatile && !(s.kind == 6 && uses(s, full(d)))) G.Insert(0, new() { regs = [d.phys], vals = [s] }); return; }
        if (t.op == MOV && s.kind == 7 && reg(d) && t.size > 3 && s.val is >= int.MinValue and <= int.MaxValue && !soon(t, d.phys) && near(t, prologue)) return;
        if (known(t) is var (r, c) && !r.no) { add(r, c); return; }
        if (move && reg(s) && !d.no && place(d) && !d.isvolatile) add(s.phys, d);
    }
    /// <summary>compiled for speed: one of the next four instructions reads the register</summary>
    bool soon(Tu t, Sy r) { if (!speed) return false; int n = 0; for (var x = t.next; !x.no && n < 4; x = x.next) if (x.instr) { if (x.kind is 0xe or 0x11) return false; if (Free.touches(x.srcs(), r)) return true; n++; } return false; }
    /// <summary>MdmCanShortenLoadImmedWithReg 10141850, MdmShortenLoadImmedWithReg 10141920: the constant from a register with a near one</summary>
    bool near(Tu t, bool prologue) {
        Tu c = t.src, d = t.dst; var r = d.phys; if (prologue && over(r, m.sy(m.T(0x113f4) + 100))) return false; (int gain, long diff, Sy? h) best = (-1, 0, null);
        foreach (var g in G) foreach (var v in g.vals.Where(v => v.kind == 7)) {
            long diff = unchecked(c.val - v.val); var h = g.head; if (diff is < -128 or > 127 || !(d.size <= h.size >> 3 || d.size == 8 && h.size == 32 && c.val >= 0)) continue;
            int gain = (diff == 0 ? 4 : 2) - (h.@base.id is >= 9 and <= 16 || r.@base.id is >= 9 and <= 16 ? 1 : 0); if (gain >= best.gain) best = (gain, diff, h);
        }
        if (best.h is { } q) {
            t.drop(c);
            if (best.diff == 0) { m.hit("clean: mov from a register with the constant"); t.append(leaf(q.size == t.size << 3 ? q : Write.part(q, t.size << 3, 0), t.type)); }
            else { m.hit("clean: lea from a near constant"); long P = m.glob(0x103fa808); t.op = LEA; t.append(m.ea(5, 0x4fe, P, null, leaf(q.size == 64 ? q : Write.part(q, 64, 0), P), m.tu(0), best.diff, 1)); }
            if (c.val >= 0 && t.size == 8) { long I = m.glob(0x103fa80c); m.retype(d, 0, I); if (t.op == MOV) m.retype(t.src, 0, I); t.type = I; }
        }
        add(r, c); return true;
    }
    /// <summary>MdmGetLoadedImmed 101410b0: a register that holds a constant behind t</summary>
    (Sy, Tu) known(Tu t) {
        Tu s = t.src, d = t.dst, u = s.no ? s : s.next; bool unequal = t.next is { no: false, op: JCC } j && (j.cc & 0x1f) == 2; var none = (m.sy(0), t);
        Tu nil() => m.num(m.glob(0x103fa654), 0); bool twice = reg(s) && reg(u) && same(s, u);
        switch (t.op) {
            case MOV: return !reg(d) || s.kind is not (7 or 3) ? none : (t.size == 4 && s.kind == 7 && s.val is >= 0 and <= int.MaxValue ? d.phys.@base : d.phys, s);
            case CMP: return reg(s) && u.kind == 7 && unequal ? (s.phys, u) : none;
            case OR when reg(d) && u.kind == 7 && (u.val == -1 || t.size == 4 && u.val == 0xffffffff || t.size == 2 && u.val == 0xffff): return (t.size == 4 && u.val >= 0 ? d.phys.@base : d.phys, u);
            case TEST: return twice && unequal ? (s.phys, nil()) : none;
            case XOR when twice: return (t.size == 4 ? d.phys.@base : d.phys, nil());
            case ADD or 0xf7 or 0x75 or 0xa or OR or 0x29e or XOR: return reg(s) && unequal ? (s.phys, nil()) : none;
        }
        return none;
    }
}

/// <summary>Which operand may become a register</summary>
static class Clean {
    static HashSet<long> set(string s) { var L = new HashSet<long>(); foreach (var w in s.Split(' ')) { var p = w.Split('-'); for (long a = Convert.ToInt64(p[0], 16), b = Convert.ToInt64(p[^1], 16); a <= b; a++) L.Add(a); } return L; }
    static readonly HashSet<long> KEEP = set("f3 f4 f8-fa 101 102 11f-123 125-128 13a 141 153 158 163 168 4f 1d-1f 19-1b 16 17 76 56 59 70 71 7e 80 81 170 171 1d4 1d5 1fe 204-20f 212 21c 220 221 223-225 29c 2af-2b3 2c4-2cc 46f 470 4e9-4ee"),
        COUNT = set("200 203 215 216 21a 288-28b"), MEMORY = set("2c2 2c3 14c-150 10d 10e 1e e7-ea 118 11a 145 146 148 149 1d7-1dc 226-229 22f 230 249 287 28e 338-33b 3db 33f 343 4c5-4c9 4cf-4d2 4e8 4ef 2c5-2ca 2ea-2ec 317 31a-31d 32d-330 332-335"),
        VECTOR = set("69 64 6e 6f 2fd 302 307 308"), WHOLE = set("66 67 13e 247 1b2 1c8 250-252 254-256 2ff 300 310 328 375-377 379 381-384 415 416"),
        CONSTANT = set("2c0 212 170 1b2 1c8 1de-1eb 200 203 12c f4-f6 f8 fa 82 12-17 7f 215 216 21a 23d 241 242 245-248 24a 24d 250-252 254-256 26e-275 288-28d 2b8-2bb 2be");
    static bool tied(Tu t) => (t.m.glob(0x10009fd8 + 8 * t.op) & 0x40) != 0; static Tu at(Tu t, int n) => t.srcs().ElementAtOrDefault(n) ?? t.m.tu(0);
    /// <summary>MdmCanReplaceOperandWithReg: the register x by another one</summary>
    public static bool register(Tu t, Tu x) {
        var m = t.m; long op = t.op, r = x.phys.@base.id; if (op is 0x529 or 0x52a or 0x577 || t.kind == 0xe) return false;
        if (t.kind == 0xc && op < 0x4f5 && tied(t) && t.dst is { no: false, kind: 1, phys.no: false } d && d.phys.@base.id == r) return false;
        if (op is 2 or 3 or 0xa or 0x16d or 0x21b or 0x29e or 0x2a4 or 0x2b5 or 0x32) return r != 1 || at(t, 1).kind != 7 && m.T(0xdd08) != 0;
        if (COUNT.Contains(op)) return r != 2; if (op is 0x243 or 0x244 or 0x24c) return x != at(t, 2); if (KEEP.Contains(op)) return false; if (op == 0x4e1) return x != at(t, 1); if (op is 0x472 or 0x473) return x == t.src;
        if (op is < 1 or >= 0x4f5 || op == 0x13b && (t.src is { kind: 6, op: 0x504 } || t.dst is { kind: 6, op: 0x504 })) return false; return m.u8(m.at(0x10006908 + op * 11)) != 2;
    }
    /// <summary>MscCanReplaceMemWithReg 10074bf0: the place x by the register r</summary>
    public static bool memory(Tu t, Tu x, long r) {
        long op = t.op; if (op is < 1 or >= 0x4f5) return true; if (MEMORY.Contains(op)) return false; if (VECTOR.Contains(op)) { if (r is not (>= 0x70 and <= 0x7f or >= 0x90 and <= 0x15f)) return false; } else if (WHOLE.Contains(op) && r is < 1 or > 0x10) return false;
        if (!tied(t)) return true; if (op is >= 0x22 and < 0x32) return x != at(t, 2); return op is 0x126 or 0x2b2 or 0x2b3 ? x != at(t, 0) && x != at(t, 1) : x != t.src;
    }
    /// <summary>MdmCanReplaceImmedWithReg: the constant x by a register</summary>
    public static bool constant(Tu t, Tu x) => t.op is >= 1 and < 0x2c1 && (x.fl & 0x80) == 0 && !CONSTANT.Contains(t.op) && !(t.op is 3 or 0x29e && t.dst is { no: false, kind: 1, phys.no: false } d && d.phys.id is 5 or 6);
}
