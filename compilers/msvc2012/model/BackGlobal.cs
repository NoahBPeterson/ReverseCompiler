using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>GlobalOptimize 1009c270 backwards: undo CSE / multi-def temp materializations so GoptCanonicalize does not re-split them on a second pass.</summary>
public static class GlobalOptimizeBack {
    public const long at = 0x1009c270;
    public const string until = "GlobalOptimize:leave";
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => GlobalOptimize.check(a, b);
    public static void run(Mem m) { GlobalOptimize.run(m); back(m); GlobalOptimize.run(m); }

    static bool pureOp(long op) => op is 0x514 or 0x515 or 0x516 or 0x52c or 0x52d or 0x52e or 0x530 or 0x531 or 0x532 or 0x533 or 0x537;

    public static void back(Mem m) {
        // Count defs and uses of every symbol (all classes for clobber check, cls==3 for CSE candidates)
        var allDefs = new Dictionary<long, List<Tu>>();
        var uses = new Dictionary<long, List<(Tu instr, Tu op)>>();
        foreach (var x in m.list()) {
            if (!x.instr) continue;
            foreach (var d in x.dsts()) {
                if (d.kind is 1 or 2) {
                    long bp = d.sym.@base.p;
                    if (!allDefs.TryGetValue(bp, out var dl)) allDefs[bp] = dl = [];
                    dl.Add(x);
                }
            }
            foreach (var o in x.srcs()) {
                if (o.kind is 1 or 2 && o.sym.cls == 3) {
                    long bp = o.sym.@base.p;
                    if (!uses.TryGetValue(bp, out var ul)) uses[bp] = ul = [];
                    ul.Add((x, o));
                }
            }
        }

        // Track instruction positions to check whether any source is modified after x
        var pos = new Dictionary<long, int>();
        int idx = 0;
        foreach (var x in m.list()) pos[x.p] = idx++;

        // For each single-def pure instruction writing a multi-temp (kind == 2, cls == 3, sym.def.no),
        // inline a fresh single-use temp copy before each use (within block or across blocks if sources are never modified after x).
        for (var x = m.first.next; !x.no && x != m.last;) {
            var next = x.next;
            if (!x.instr || !pureOp(x.op) || x.effect(false)) { x = next; continue; }
            var d = x.dst;
            if (d.no || !d.next.no || d.kind != 2 || d.sym.cls != 3 || !d.sym.def.no || d.sym != d.sym.@base) { x = next; continue; }
            long bp = d.sym.p;
            if (!allDefs.TryGetValue(bp, out var dl) || dl.Count != 1) { x = next; continue; }
            if (!uses.TryGetValue(bp, out var ul) || ul.Count == 0) { x = next; continue; }
            var srcs = x.srcs().ToList();
            if (srcs.Any(s => s.kind is not (2 or 3 or 7 or 8) || s.kind == 2 && !s.sym.def.no)) { x = next; continue; }
            if (ul.Any(u => u.op.size != x.size || u.op.sym.@base != d.sym)) { x = next; continue; }
            int xPos = pos[x.p];
            if (ul.Any(u => pos[u.instr.p] <= xPos)) { x = next; continue; }
            // Check if sources are unmodified between x and the last use (either same block or unmodified anywhere after x)
            int maxUsePos = ul.Max(u => pos[u.instr.p]);
            bool srcClobbered = srcs.Any(s => s.kind == 2 && (
                (s.sym.@base.b9 & 2) != 0 || // address-taken: skip cross-block
                allDefs.TryGetValue(s.sym.@base.p, out var sdl) && sdl.Any(w => pos[w.p] > xPos && pos[w.p] < maxUsePos)
            ));
            if (srcClobbered) {
                // Fall back to strict same-block check
                var useInstrs = ul.Select(u => u.instr.p).ToHashSet();
                int found = 0; bool ok = true;
                for (var y = x.next; !y.no && found < ul.Count; y = y.next) {
                    if (y.kind is 0x19 or 0x1a) { ok = false; break; }
                    if (useInstrs.Contains(y.p)) found += ul.Count(u => u.instr.p == y.p);
                    if (found < ul.Count && y.instr && y.dsts().Any(wd => srcs.Any(s => s.kind == 2 && wd.meets(s)))) { ok = false; break; }
                }
                if (!ok || found != ul.Count) { x = next; continue; }
            }

            // Clone x into a fresh single-use temp before each use
            foreach (var (uy, uo) in ul) {
                var t = m.reg(x.type, m.temp(x.type));
                var copiedSrcs = srcs.Select(s => { var cp = m.copy(s); cp.fl &= ~0xc0L; return cp; }).ToArray();
                var c = m.ins(x.op, x.type, t, uy, copiedSrcs);
                c.line = x.line;
                t.sym.def = c;
                var r = m.copy(t);
                if (uo.type != x.type) m.retype(r, 0, uo.type);
                r.fl = uo.fl;
                uy.replace(uo, r);
            }
            var oldSym = d.sym;
            x.remove();
            m.free(oldSym);
            x = next;
        }
    }
}
