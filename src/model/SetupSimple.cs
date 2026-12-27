using System;
namespace model;

/// <summary>StackPack::DetectCantPack 10185320 (03.11): mark address-compared locals/temps/params with +0xa bit 2.</summary>
public static class DetectCantPack {
    public const long at = 0x10185320;
    public static void run(Mem m) => mark(m, m.arg[2]); // __thiscall: ecx=this, [esp+4]=func

    internal static void mark(Mem m, long func) {
        long head = m.u32(m.u32(m.u32(func + 8)) + 0x1c);
        for (var x = m.tu(head); !x.no; x = x.next) {
            if (!x.instr || x.op != 0x53d) continue;
            foreach (var s in x.srcs()) {
                if (s.kind != 3) continue;
                var b = s.sym.@base;
                if (b.cls is 3 or 4 or 5) b.ba |= 4;
            }
        }
    }
}

/// <summary>WrnRemoveWarnPragmas 100a8b70 (03.138): remove interior 0x52b, 0x5a3, 0x5a4, 0x5a7, 0x5a8.</summary>
public static class WrnRemoveWarnPragmas {
    public const long at = 0x100a8b70;
    public static void run(Mem m) => remove(m, m.arg[0]);

    internal static void remove(Mem m, long func) {
        long firstP = m.u32(m.u32(m.u32(func + 8)) + 0x1c);
        long lastP = m.u32(m.u32(m.u32(func + 8) + 4) + 0x20);
        var end = m.tu(lastP);
        for (var x = m.tu(firstP).next; !x.no && x != end; ) {
            var next = x.next;
            if (x.op is 0x52b or 0x5a3 or 0x5a4 or 0x5a7 or 0x5a8) x.remove();
            x = next;
        }
    }
}

/// <summary>MscFixGotoLinenumber 10096bd0 (03.12): adjust goto line numbers that match the following instruction.</summary>
public static class MscFixGotoLinenumber {
    public const long at = 0x10096bd0;
    public static void run(Mem m) => fix(m, m.arg[0]);

    static bool isG(Tu x) {
        if (x.kind != 0x11 || x.m.u32(x.p + 0x3c) != 0) return false;
        long op = x.op;
        if (op == 0x54d) return false;
        return op < 0x5bc || op > 0x71c || op is 0x627 or 0x63f or 0x6ae or 0x6af;
    }

    /// <summary>FindPrevLineOffset 101a21f0: the line of the instruction in front; behind a label that of a mark in front of the label which has another line, else the own one</summary>
    static long findPrevLine(Tu x) {
        static Tu front(Tu t) { do t = t.prev; while (!t.no && !t.instr && t.kind != 0x1a); return t; }
        if (x.line == 0) return 0; var p = front(x); if (!p.no && p.op == 0x578) p = front(p); if (p.no) return x.line; if (p.kind != 0x1a) return p.line;
        p = p.prev; while (!p.no && !p.instr && (p.line == 0 || p.line == x.line)) p = p.prev; return p.no || p.instr ? x.line : p.line;
    }

    internal static void fix(Mem m, long func) {
        long mod = m.T(0x850);
        if ((m.u32(mod + 0x394) & 0x1001) == 0) return;
        long lastP = m.u32(m.u32(m.u32(func + 8) + 4) + 0x20);
        for (var x = m.tu(lastP); !x.no; x = x.prev) {
            if (!isG(x) || x.line == 0) continue;
            var nxt = x.next;
            while (!nxt.no && !nxt.instr) nxt = nxt.next;
            if (nxt.no || x.line != nxt.line) continue;
            if (isG(nxt)) continue;
            if (!x.next.no && x.next.kind == 0x1a) {
                var lbl = x.next;
                long tgtLbl = m.u32(m.u32(x.src.p + 0x24) + 0x37);
                var tgtNext = tgtLbl != 0 ? m.tu(m.u32(tgtLbl + 4)) : m.tu(0);
                if (!tgtNext.no && !lbl.next.no) {
                    long u1 = tgtNext.line, u2 = lbl.next.line;
                    if (u1 == u2 && u1 != 0) {
                        bool keep = false;
                        for (long u = m.u32(lbl.p + 0x30); u != 0; u = m.u32(u + 4)) {
                            var owner = m.tu(m.u32(u + 0x10));
                            if (owner.kind == 0x11 && owner.line > u2) { keep = true; break; }
                        }
                        if (keep) continue;
                    }
                }
            }
            x.line = findPrevLine(x);
        }
    }
}
