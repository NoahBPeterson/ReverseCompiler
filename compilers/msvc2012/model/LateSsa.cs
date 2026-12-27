using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>LmdBegin 10079f00: for the late optimizer the entry sets, and every return reads, the registers that are alive there; an unaliased variable gets a value at the entry</summary>
public static class LmdBegin {
    const long MARK = 0x577;
    public static void run(Mem m) {
        var seen = new HashSet<long>(); var entry = m.tu(0);
        foreach (var x in m.list().ToList()) {
            if (x.kind == 0xf) { leave(m, x); continue; } if (x.kind == 0x17) { enter(m, x); entry = x; } if (!x.instr) continue;
            foreach (var L in new[] { x.srcs().ToList(), x.dsts().ToList() }) foreach (var o in L) {
                if (o.kind != 2) continue; var s = o.sym; m.w8(s.p + 0xa, m.u8(s.p + 0xa) | 0x80); var b = s.@base;
                if (!b.part.no || s.cls is < 3 or > 6 || (s.b9 & 2) != 0 || !seen.Add(b.id)) continue;
                m.hit("late: a variable at the entry"); var v = m.reg(b.type, b); v.kind = 2; v.op = 0x4fc; mark(m, b.type, true, [v]).after(entry); break;       // the compiler goes on with the operand it has just made: the rest of this list is never looked at
            }
        }
    }
    static Sy register(Mem m, long i) => m.sy(m.T(0x113f4) + 100 * i);
    static long attributes(Mem m, long i) => m.u32(m.at(0x10001a40 + 4 * i));
    static bool used(Sy r) => (r.b9 & 0x10) != 0;
    static Tu mark(Mem m, long type, bool sets, IEnumerable<Tu> operands) {
        var x = m.make(0x14, MARK, type); m.w8(x.p + 0xd, 1); foreach (var o in operands) if (sets) x.appendDst(o); else x.append(o); return x;
    }
    static Tu of(Mem m, Sy r) => Phys.leaf(m, r, r.type);
    /// <summary>LmdBeginHandleEntry 100bfa00</summary>
    static void enter(Mem m, Tu x) {
        void set(IEnumerable<Sy> R) { var L = R.ToList(); if (L.Count > 0) mark(m, L[0].type, true, L.Select(r => of(m, r))).after(x); }
        IEnumerable<Sy> from(long a, long b) { for (long i = a; i <= b; i++) if (used(register(m, i).@base)) yield return register(m, i); }
        set([register(m, 5)]); set(from(1, 0x10)); set(from(0x70, 0x7f)); set([register(m, 0x161)]);
    }
    /// <summary>LmdInsertExitLiveOut 10079cd0</summary>
    static void leave(Mem m, Tu x) {
        void get(IEnumerable<Sy> R) { var L = R.ToList(); if (L.Count > 0) mark(m, L[0].type, false, L.Select(r => of(m, r))).after(x); }
        IEnumerable<Sy> kept(long a, long b, Func<long, Sy> which) { for (long i = a; i <= b; i++) if ((attributes(m, i) & 3) == 1 && which(i) is var r && used(r)) yield return r; }
        if (m.T(0x116b4) != 0) get([register(m, m.T(0x116b4))]); get([register(m, 5)]);
        get(kept(1, 0x10, i => register(m, i).@base)); get(kept(0x140, 0x14f, i => Pick.whole(register(m, i))));
    }
}

/// <summary>LmdEnd 1021ee50: the marks go; a branch whose outcome an assertion of its flags settles becomes a jump or falls away</summary>
public static class LmdEnd {
    public static void run(Mem m) {
        bool seen = false; Tu next; var end = m.blocks().Last().end;
        for (var x = m.first.next; x != end; x = next) {
            next = x.next;
            if (x.op is 0x53f or 0x540) {
                if (x.dsts().FirstOrDefault(d => d.kind == 1 && d.phys is { no: false } r && r.@base.p == m.T(0x113f4) + 0x89e4) is { } f && !f.sym.def.no && reader(x, f.sym) is { no: false } u && !killed(x.next, u, f) && u.kind == 0x11) {
                    if (u == next) next = next.next; long c = u.cc & 0x1f; m.hit("late: an assertion settles a branch");
                    if (x.op == 0x540 ? c is 2 or 3 or 4 : c is 1 or 5 or 6 or 0xc) m.jump(u.label(), u).op = 0x103;
                    u.unhook(); u.remove();
                }
                x.remove();
            }
            else if (x.op == 0x576 || x.op == 0x577 && !(seen && x.srcs().Concat(x.dsts()).Any(o => o.kind == 0xb))) x.remove();
            else if (x.instr) seen = true;
        }
    }
    static Tu reader(Tu x, Sy s) {
        for (x = x.next; !x.no; x = x.next) if (x.instr) { if (x.srcs().Any(o => o.kind is 1 or 2 && x.m.overlaps(o.sym, s))) return x; } else if (x.kind < 0xc) break;
        return x.m.tu(0);
    }
    static bool killed(Tu first, Tu last, Tu o) { for (var x = first; x != last.next; x = x.next) if (x.instr && x.dsts().Any(d => d.kind == 1 ? x.m.overlaps(d.sym, o.sym) : d.meets(o))) return true; return false; }
}
