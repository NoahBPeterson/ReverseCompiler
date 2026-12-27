using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>RgnMdInitializeUWHelper 10103370: with `try` in the function a hidden variable of 8 bytes is set to -2 behind the prologue; the run time keeps the state in it while a handler runs</summary>
public static class RgnMdInitializeUWHelper {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) {
        var mark = m.blocks().First().first; while (mark.op != 0x595) mark = mark.next; long T = m.glob(0x103fa848), f = Moves.name(m, 1, 8); m.w8(f + 0x42, m.u8(f + 0x42) | 0x80); m.w32(m.u32(m.func + 0x2c) + 0x34, f);
        var p = m.make(0x16, 0x596, 0); p.before(mark); var v = MdmInsertEntryExit.variable(m, f); var x = m.make(0xc, 0x13b, T); x.bd |= 1; x.line = m.line; x.append(m.num(T, -2)); x.appendDst(v); x.before(mark);
        v.fl |= 0x2000; v.sym.b9 |= 2; v.sym.ba |= 5; Promoted.set(m, v.sym);
    }
}

/// <summary>The regions of a function: the function itself, each `__try`/`try`, each handler. Record: +0 number, +4 kind, +8 first mark, +0xc last mark, +0x10 the one around it, +0x28 a second parent of a handler, +0x48 its FUNC</summary>
public static class RgnPropagateRegionsThruFlowGraph {
    static bool within(Mem m, long a, long b) { for (; a != 0; a = m.u32(a + 0x10)) if (a == b) return true; return false; }
    static long outside(Mem m, long r) => m.u32(m.u32(r + 4) is 2 or 3 or 7 ? r + 0x10 : m.u32(r + 0x10) + 0x10);
    /// <summary>10103950: which region each block belongs to (block +0x24 at its start, +0x28 by a mark in it, +0x2c at its end), then each instruction (+0x1c). The answer goes along the ways until nothing changes; where two meet, the region around both wins</summary>
    public static void run(Mem m) {
        long root = m.u32(m.func + 0x2c); var B = m.blocks().ToList();
        foreach (var b in B) {
            long own = 0, enter = 0, leave = 0;
            foreach (var x in b.list()) {
                long r = m.u32(x.p + 0x1c); switch (x.op) {
                    case 0x548 or 0x54a or 0x54f or 0x551: own = r; leave = outside(m, r); break;
                    case 0x549: own = r; leave = m.u32(r + 0x28); break;
                    case 0x54c or 0x54e: if (r != 0) own = r; leave = root; break;
                    case 0x54d or 0x581: if (r != 0) own = r; break;
                    case 0x56d or 0x57d: if (own == 0) own = r; enter = outside(m, r); break;
                    case 0x56f or 0x571 or 0x573 or 0x57e: if (own == 0) own = r; enter = m.u32(r + 0x10); break;
                    case 0x597: own = root; break;
                    case 0x5a6: own = m.u32(x.p + 0x28); enter = m.u32(own + 0x10); break;
                }
            }
            m.w32(b.p + 0x24, enter); m.w32(b.p + 0x28, own); m.w32(b.p + 0x2c, leave);
        }
        m.w32(B[0].p + 0x24, root); B.Reverse(); if (B.Any(b => m.u32(b.p + 0x28) != root && m.u32(b.p + 0x28) != 0)) m.hit("regions: more than one");
        for (bool changed = true; changed;) {
            changed = false; foreach (var b in B) {
                long own = m.u32(b.p + 0x28), enter = m.u32(b.p + 0x24), leave = m.u32(b.p + 0x2c); if (own != 0) { if (enter == 0) m.w32(b.p + 0x24, own); if (leave == 0) m.w32(b.p + 0x2c, own); continue; }
                foreach (var a in b.to()) { long n = m.u32(a.to.p + 0x24); if (leave == 0) leave = n; else if (n != 0 && within(m, leave, n)) leave = n; } foreach (var a in b.from()) { long n = m.u32(a.from.p + 0x2c); if (enter == 0) enter = n; else if (n != 0 && within(m, enter, n)) enter = n; }
                if (enter == 0) { if (leave == 0) continue; enter = leave; } if (leave == 0) leave = enter; if (leave == enter && leave == m.u32(b.p + 0x2c) && enter == m.u32(b.p + 0x24)) continue; changed = true;
                if (!within(m, enter, leave)) { while (!within(m, leave, enter)) enter = m.u32(enter + 0x10); leave = enter; } else if (!within(m, leave, enter)) while (!within(m, enter, leave)) leave = m.u32(leave + 0x10);
                m.w32(b.p + 0x24, leave); m.w32(b.p + 0x2c, leave);
            }
        }
        foreach (var b in B) {
            long r = m.u32(b.p + 0x28); if (r == 0) r = m.u32(b.p + 0x24); if (r == 0) r = root; if (m.T(0x123f4) != 0) r = 0;
            foreach (var x in b.list()) if (x.kind is >= 0xc and <= 0x1b && x.op is not (0xfb or 0x16b or 0x54c or 0x54d or 0x54e) && !(x.op == 0x590 && (m.u8(m.u32(x.p + 0x2c) + 0x47) & 8) != 0)) m.w32(x.p + 0x1c, r);
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        string name(Mem m, long r) => r == 0 ? "-" : r.ToString("x"); int i = 0; foreach (var (p, q) in a.blocks().Zip(b.blocks())) { foreach (long f in new[] { 0x24L, 0x28, 0x2c }) if (a.u32(p.p + f) != b.u32(q.p + f)) yield return $"block {i}, +{f:x}: model {name(a, a.u32(p.p + f))}, real {name(b, b.u32(q.p + f))}"; i++; }
        i = 0; foreach (var (p, q) in a.list().Zip(b.list())) { if (p.kind is >= 0xc and <= 0x1b && a.u32(p.p + 0x1c) != b.u32(q.p + 0x1c)) yield return $"{i} {p.op:x}: region model {name(a, a.u32(p.p + 0x1c))}, real {name(b, b.u32(q.p + 0x1c))}"; i++; }
    }
}
