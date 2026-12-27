using System;
using System.Collections.Generic;
using System.Linq;
using E = model.FgDoEarlyLateFlowOptsOnce;

namespace model;

/// <summary>MdmEarlyExits 10252c60: a first test that leads straight to the epilogue is made in front of the prologue, its way out goes directly to the return</summary>
public static class MdmEarlyExits {
    const int RSP = 5, PROLOGUE_END = 0x595, EPILOGUE = 0x597;

    public static void run(Mem m) {
        if (m.u32(m.func + 0x74) != m.T(0x113f4) + 100 * RSP || m.T(0x1073c) == 1) return;
        long result = Pick.whole(m.sy(m.T(0x113f4) + 100 * m.T(0x116b4))).id; Tu first = m.first, x = first; int n = 0;
        for (; !x.no; x = x.next) { if (x.instr) n++; if (x.op == PROLOGUE_END) break; }
        if (n < 2 || x.no) return;
        n = 0; for (x = x.next; !x.no; x = x.next) {
            n++; if (x.kind == 0x11 && !E.always(x)) break;
            if (n > 8 || x.kind is 0xe or 0x14 or 0x16 or 0x1a || x.instr && !FlowGraph.on(x)) return;
            if (x.instr && x.dsts().Any(d => d.kind is 6 or 0xb || d.kind == 2 && d.sym.cls is 7 or 8 && d.kind == 2 || register(d) && Pick.whole(d.phys).id == result)) return;
        }
        if (x.no) return; var goal = x.label(); if (goal.no || goal.next.op != EPILOGUE) return;
        var test = x.prev; if (test.p != m.u32(x.src.next.sym.p + 0x18)) return; long flags = m.glob(0x103e7364);
        foreach (var d in test.dsts()) {
            if (d.type == flags) continue; if (!register(d) || (m.u32(m.at(0x10001a40 + 4 * d.phys.id)) & 1) != 0) return;
            for (var y = first.next; y != test; y = y.next) if (y.instr && (Free.touches(y.dsts(), d.phys) || Free.touches(y.srcs(), d.phys))) return;
        }
        foreach (var s in test.srcs()) {
            if (s.kind is 3 or 4 or 7 or 8) continue; if (!register(s)) return;
            for (var y = first; y != test; y = y.next) if (y.instr && Free.touches(y.dsts(), s.phys)) return;
        }
        m.hit("early exit in front of the prologue"); var place = first.next; while (!place.instr) place = place.next;
        FgCodeMotion.shift(place, test, x); var end = goal; while (end.kind != 0xf) end = end.next; E.move(x, m.label(end.prev, new(m, 0)));
    }
    static bool register(Tu o) => o.kind == 1 && o.phys is { no: false, cls: 1 };
}

/// <summary>MdmAvoidRetypeFaults 1018b290: a conversion or root of a part of an xmm register reads the whole register; in front of a conversion to float whose target was last touched as another part, the target is cleared</summary>
public static class MdmAvoidRetypeFaults {
    static bool packed(long op) => op is 0x5a or 0x5b or 0x5e or 0x62 or 0x201 or 0x218 or 0x294 or 0x295 or 0x2f3 or 0x2f4 or 0x2f7 or 0x2fb or 0x3cd or 0x3d3 or 0x3d7 or 0x3d8;

    public static void run(Mem m) {
        long full = m.glob(0x103fa818), half = m.glob(0x103fa820);
        for (var x = m.first; !x.no; x = x.next) {
            if (packed(x.op)) {
                var s = x.src; if (x.cls != 5 || s.kind != 1 || s.phys.id is not (>= 0x70 and <= 0x7f or >= 0x90 and <= 0x15f) || s.size >= 16) continue;
                m.hit("retype: the whole register is read"); x.replace(s, fixedreg(m, Pick.whole(s.phys), s.size == 8 ? half : full)); continue;
            }
            if (x.op != 0x67) continue; var d = x.dst; if (d.kind != 1 || d.cls != 5) continue;
            for (var y = x.prev; !y.no && y.kind is not (0x19 or 0x1a); y = y.prev) {
                if (!y.instr) continue; var o = y.srcs().Concat(y.dsts()).FirstOrDefault(o => o.kind == 1 && o.phys.@base == d.phys.@base); if (o is null) continue;
                if (o.phys.id != d.phys.id && o.type != full) {
                    m.hit("retype: the target is cleared"); var r = d.phys.@base; m.ins(0x2b7, full, fixedreg(m, r, full), x, fixedreg(m, r, full), fixedreg(m, r, full));
                }
                break;
            }
        }
    }
    static Tu fixedreg(Mem m, Sy r, long type) { var o = m.reg(type, r); o.phys = r; return o; }
}
