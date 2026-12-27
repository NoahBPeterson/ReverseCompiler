using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Peeps 100805c0 backwards: restore the pre-Peeps forms that Peeps.compare removed (AND+CMP before TEST, and CMP after cmpxchg/flag-setting defs that left a move with 0 uses) so running Peeps forward reproduces the exact same list.</summary>
public static class PeepsBack {
    public const long at = 0x100805c0;
    public const string until = "Peeps:leave";
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) { Peeps.run(m); back(m); Peeps.run(m); }

    const long MOV = 0x13b, CMP = 0x32, AND = 0xa, TEST = 0x2a4;
    static bool named(Tu o) => !o.no && o.kind is 1 or 2;
    static bool free(Tu o) => named(o) && o.sym.cls == 3 && o.sym.def.no;
    static bool empty(Tu o) => !o.no && o.kind == 1 && o.phys.no;
    static bool flag(Tu o) => !o.no && o.kind == 1 && !o.phys.no && o.phys.cls == 1 && o.phys.@base.id == 0x161;
    static Tu? sets(Tu x) => x.dsts().FirstOrDefault(flag);
    static Tu? asked(Tu x) => x.srcs().FirstOrDefault(flag);
    static Tu? reader(Tu x) {
        for (var y = x.next; !y.no; y = y.next) {
            if (y.kind == 0x1a || y.op is 0x10a or 0x10b) return null;
            if (y.instr && asked(y) is not null) return y;
            if (y.instr && sets(y) is not null) return null;
        }
        return null;
    }

    public static void back(Mem m) {
        // Count defs and uses of free temporaries
        var defs = new Dictionary<long, int>();
        var uses = new Dictionary<long, int>();
        var defAt = new Dictionary<long, Tu>();
        foreach (var x in m.list()) {
            if (!x.instr) continue;
            foreach (var o in x.srcs()) if (free(o)) uses[o.sym.@base.p] = uses.GetValueOrDefault(o.sym.@base.p) + 1;
            foreach (var d in x.dsts()) if (free(d)) { long bp = d.sym.@base.p; defs[bp] = defs.GetValueOrDefault(bp) + 1; defAt[bp] = x; }
        }

        long flagType = m.glob(0x103e7364);
        var flPhys = m.sy(m.T(0x113f4) + 100 * 0x161);

        for (var x = m.first.next; !x.no && x != m.last; x = x.next) {
            if (!x.instr) continue;

            // Case 0: MOV t <- s (defs=1, uses=1, empty(t), empty(s)) created by Peeps.stores (PpLocalCSE) from MOV t <- [ea] after MOV [ea] <- s.
            if (x.op is MOV or 0x154 or 0x159 && !x.dst.no && empty(x.dst) && free(x.dst) && empty(x.src) &&
                defs.GetValueOrDefault(x.dst.sym.@base.p) == 1 && uses.GetValueOrDefault(x.dst.sym.@base.p) == 1) {
                Tu store = m.tu(0);
                for (var p = x.prev; !p.no && p.kind != 0x1a; p = p.prev) {
                    if (!p.instr) continue;
                    if (p.op is MOV or 0x154 or 0x159 && !p.dst.no && p.dst.kind == 6 && (p.dst.fl & 0x100) == 0 && p.dst.type == x.src.type && !p.src.no && p.src.cmp(x.src) == 0) {
                        bool ok = true;
                        for (var y = p.next; y != x; y = y.next) {
                            if (!y.instr) continue;
                            if (y.dsts().Any(d => d.kind is 1 or 0xa && new[] { p.dst.@base, p.dst.index }.Any(r => !r.no && d.meets(r)) || d.kind is not 0xa && d.meets(p.dst) || d.meets(x.src))) { ok = false; break; }
                        }
                        if (ok) { store = p; break; }
                    }
                    if (p.dsts().Any(d => d.meets(x.src))) break;
                }
                if (!store.no) {
                    x.replace(x.src, m.copy(store.dst));
                    continue;
                }
            }

            // Case 1: MOV t <- s (defs=1, uses=1) followed by TEST t, #mask (created by Peeps.compare from AND + CMP #0).
            if (x.op == TEST && !x.src.no && !x.src.next.no && x.src.next.kind == 7 && empty(x.src) && free(x.src)) {
                long bp = x.src.sym.@base.p;
                if (defs.GetValueOrDefault(bp) == 1 && uses.GetValueOrDefault(bp) == 1 &&
                    defAt.TryGetValue(bp, out var mv) && mv.op == MOV && !mv.dst.no && empty(mv.dst) && empty(mv.src) &&
                    sets(x) is { } f && reader(x) is { } U) {
                    var origSym = f.sym;
                    var origType = f.type;
                    // Convert TEST t, #mask -> AND t, #mask with t as first dst and a fresh flag dst
                    x.op = AND;
                    var td = m.copy(x.src); td.fl &= ~0xc0L;
                    td.next = x.dst; x.dst = td;
                    f.sym = m.temp(flagType);
                    f.type = flagType;
                    // Insert CMP t, #0 right after AND carrying the original flag symbol
                    var cmp = m.make(0xc, CMP, x.src.type);
                    cmp.bd = x.bd; cmp.line = x.line;
                    var cf = m.reg(origType, origSym); cf.phys = flPhys;
                    cmp.dst = cf;
                    var cs = m.copy(x.src); cs.fl &= ~0xc0L;
                    cmp.src = cs;
                    cs.next = m.num(x.src.type, 0);
                    cmp.after(x);
                    if (m.T(0xdd28) != 0) origSym.def = cmp;
                    x = cmp;
                    continue;
                }
            }

            // Case 2: Dead MOV t <- s (uses=0) left behind when Peeps.compare removed CMP t, want (after cmpxchg or flag-setting def).
            if (x.op == MOV && !x.dst.no && empty(x.dst) && free(x.dst) && uses.GetValueOrDefault(x.dst.sym.@base.p) == 0) {
                Tu I = m.tu(0);
                for (var p = x.prev; !p.no && p.kind is not (0x1a or 0x19 or 0xe); p = p.prev) {
                    if (!p.instr) continue;
                    if (sets(p) is not null) { I = p; break; }
                }
                if (I.no || sets(I) is not { } f || reader(x) is not { } U) continue;
                Tu rhs = m.tu(0);
                if (I.op is 0x121 or 0x4ea or 0x4ed) {
                    // cmpxchg: find the MOV that loaded the expected value (3rd source of cmpxchg)
                    var want = !I.src.no && !I.src.next.no ? I.src.next.next : m.tu(0);
                    if (!named(want)) continue;
                    Tu F = m.tu(0);
                    for (var p = I.prev; !p.no; p = p.prev) {
                        if (p.instr && p.dsts().Any(d => named(d) && d.sym.@base == want.sym.@base)) { F = p; break; }
                    }
                    if (F.no || F.op != MOV || F.src.no) continue;
                    rhs = m.copy(F.src); rhs.fl &= ~0xc0L;
                } else {
                    rhs = m.num(x.dst.type, 0);
                }
                var origSym = f.sym;
                var origType = f.type;
                f.sym = m.temp(flagType);
                f.type = flagType;
                var cmp = m.make(0xc, CMP, x.dst.type);
                cmp.bd = x.bd; cmp.line = x.line;
                var cf = m.reg(origType, origSym); cf.phys = flPhys;
                cmp.dst = cf;
                var cs = m.copy(x.dst); cs.fl &= ~0xc0L;
                cmp.src = cs;
                cs.next = rhs;
                cmp.after(x);
                if (m.T(0xdd28) != 0) origSym.def = cmp;
                x = cmp;
            }
        }
    }
}

/// <summary>dop2_PostLowerPreRegAllocGlobalOpts 10081d70 backwards (Peeps + flow graph + loop recog + acyclic scope entry kills).</summary>
public static class PostLowerBack {
    public const long at = 0x10081d70;
    public const string until = "dop2_PostLowerPreRegAllocGlobalOpts:leave";
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => dop2_PostLowerPreRegAllocGlobalOpts.check(a, b);
    public static void run(Mem m) { dop2_PostLowerPreRegAllocGlobalOpts.run(m); PeepsBack.back(m); dop2_PostLowerPreRegAllocGlobalOpts.run(m); }
}
