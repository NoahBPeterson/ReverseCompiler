using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>MdmOptimizeProlog 100487a0: `mov rax,rsp` (or r11) at the top of the function, when the operands of the prologue get shorter with that register as their base than with rsp</summary>
public static class MdmOptimizeProlog {
    const int RSP = 5, RAX = 1, R11 = 0xc;
    static bool push(Tu x) => x.op is 0x81 or 0x1fd or 0x1fe;
    static bool sub(Tu x) => x.op == 0x29e && x.dst.kind == 1 && stack(x.dst);
    static bool stack(Tu o) => o.phys is { no: false, cls: 1, id: RSP };

    public static void run(Mem m) {
        if (m.T(0xdcf4) == 0 || m.T(0x1073c) == 1) return;
        var (gain, list) = count(m, RAX); var (other, more) = count(m, R11); long reg = RAX; if (gain < other) { gain = other; list = more; reg = R11; }
        if (gain < (m.T(0xdd08) != 0 ? 4 : 1)) return; m.hit(reg == RAX ? "prologue: base rax" : "prologue: base r11");
        var r = m.sy(m.T(0x113f4) + 100 * reg); r.b9 |= 0x10; long type = m.glob(0x103fa808); Tu fixedreg(long n) { var r = m.sy(m.T(0x113f4) + 100 * n); var o = m.reg(type, r); o.phys = r; return o; }
        var at = list[0]; m.ins(0x13b, type, fixedreg(reg), at, fixedreg(RSP)).line = at.line;
        long moved = 0; foreach (var x in list) {
            if (sub(x)) { moved += x.srcs().ElementAt(1).val; continue; } if (push(x)) { moved += 8; continue; }
            foreach (bool source in new[] { true, false }) for (var o = source ? x.src : x.dst; !o.no;) {
                var next = o.next; if (saves(m, x, o, reg, moved, out long off) > 0) { swap(x, o, off, source); next = source ? x.src : x.dst; } o = next;
            }
        }
        /// MdmSavePrologBytes 100489b0
        void swap(Tu x, Tu o, long off, bool source) {
            Tu none = m.tu(0), n; if (o.kind is 5 or 6) { n = m.copy(o); var b = m.use(fixedreg(reg)); b.fl |= 0x80; n.@base = b; n.disp = off; }
            else if (x.op == 0x114) n = m.ea(5, 0x4fe, type, null, fixedreg(reg), none, off, 1);
            else { n = m.ea(6, 0x4fe, o.type, null, fixedreg(reg), none, off, 1); m.w32(n.p + 0x28, place(m, o.sym)); m.w8(n.p + 0x3c, Mem.alignment(o.type)); }
            if (source) m.swapSrc(x, o, n); else m.swapDst(x, o, n);
        }
    }
    /// <summary>MdmCountPrologSavings 100b2560: the bytes saved, and the instructions that take part, up to the first call, label in use or other use of the register</summary>
    static (long, List<Tu>) count(Mem m, long reg) {
        long gain = -3, moved = 0; var L = new List<Tu>(); bool frame = false; var r = m.sy(m.T(0x113f4) + 100 * reg);
        for (var x = m.first; !x.no; x = x.next) {
            if (x.kind == 0xe || x.kind == 0x1a && (m.u32(x.p + 0x30) != 0 || FgDoEarlyLateFlowOptsOnce.shared(x))) break;
            if (x.op == 0x595) { if ((m.u32(m.func + 0xe4) & 0x1000) != 0 && !frame) break; continue; }
            if (!x.instr || x.op == 0x577) continue; if (Free.touches(x.srcs(), r)) break;
            if (sub(x)) { var n = x.srcs().ElementAt(1); if (frame || n.kind != 7) return (0, L); moved += n.val; frame = true; L.Add(x); }
            else if (push(x)) { moved += 8; L.Add(x); }
            else if (!(x.op == 0x114 && x.dst.kind == 1 && x.dst.phys.p == m.u32(m.func + 0x7c)))
                foreach (var o in x.dsts().Concat(x.srcs())) { long n = saves(m, x, o, reg, moved, out _); if (n > 0) { gain += n; L.Add(x); break; } }
            if (L.Count == 0x80 || Free.touches(x.dsts(), r)) break;
        }
        return (gain, L);
    }
    /// <summary>MdmWillSavePrologBytes 100b27d0: one byte for the form without rsp, three more or less when the distance fits in a byte only now or only before; one less with r11 when the instruction had no prefix</summary>
    static long saves(Mem m, Tu x, Tu o, long reg, long moved, out long off) {
        off = 0; long f = m.func;
        if (o.kind is 5 or 6) { if (o.@base.no || o.@base.kind != 1 || !stack(o.@base)) return 0; off = o.disp; }
        else {
            if (o.op != 0x4fc || m.u32(f + 0x58) != 0 || m.u32(f + 0x74) != m.T(0x113f4) + 100 * RSP) return 0; long fe = o.sym.@base.def_fe(); if (fe == 0 || number(m, fe) == 0 || (o.sym.b9 & 2) == 0) return 0; off = o.sym.off + m.i32(fe + 0x18);
        }
        long n = 1; if (moved != 0) { if (off == 0) return 0; bool before = off is < -0x80 or > 0x7f; off -= moved; bool after = off is < -0x80 or > 0x7f; n = ((before && !after ? 1 : 0) - (after && !before ? 1 : 0)) * 3 + 1; }
        if (n <= 0 || reg < 9 || (x.type & 0xfff) == 8 && (x.type >> 12 & 0x1f) is >= 1 and <= 4) return n;
        return x.srcs().Concat(x.dsts()).Any(a => a.kind == 1 && a.phys is { no: false, cls: 1 } p && Pick.whole(p).id is > 8 and < 0x11 or > 0x97 and < 0xa0) ? n : n - 1;
    }
    static long def_fe(this Sy v) => v.m.u32(v.p + 4);
    /// <summary>SSGetPASIndex 100541b0</summary>
    internal static long number(Mem m, long fe) { for (long n = m.T(0x858 + (m.u32(fe + 0x28) & 0x3ff) * 4); n != 0; n = m.u32(n)) if (m.u32(n + 4) == fe) return m.u32(n + 0xc); return 0; }
    /// <summary>ItfNewSymPAS 10047180: a part of a variable has a number of its own</summary>
    static long place(Mem m, Sy v) {
        long n = number(m, v.@base.def_fe()); return m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0 || m.T(0xebc0) == 0 || m.u32(v.@base.p + 0x10) == 0 ? n : Alias.part(m, n, n, n, v.off, v.size);
    }
}
