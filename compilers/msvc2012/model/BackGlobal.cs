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
        // inline a fresh single-use temp copy (including any single-use sub-expression tree) before each use.
        var removed = new HashSet<long>();
        for (var x = m.first.next; !x.no && x != m.last;) {
            var next = x.next;
            if (removed.Contains(x.p) || !x.instr || !pureOp(x.op) || x.effect(false)) { x = next; continue; }
            var d = x.dst;
            if (d.no || !d.next.no || d.kind != 2 || d.sym.cls != 3 || !d.sym.def.no || d.sym != d.sym.@base) { x = next; continue; }
            long bp = d.sym.p;
            if (!allDefs.TryGetValue(bp, out var dl) || dl.Count != 1) { x = next; continue; }
            if (!uses.TryGetValue(bp, out var ul) || ul.Count == 0) { x = next; continue; }
            if (ul.Any(u => u.op.size != x.size || u.op.sym.@base != d.sym)) { x = next; continue; }
            int xPos = pos[x.p];
            if (ul.Any(u => pos[u.instr.p] <= xPos)) { x = next; continue; }

            // Collect any single-use (sdsu) sub-expression tree feeding x
            var tree = new List<Tu>();
            var treeSet = new HashSet<long> { x.p };
            var leafVars = new List<Tu>();
            bool hasLoad = false;
            bool collect(Tu node) {
                foreach (var s in node.srcs()) {
                    if (s.kind is 3 or 7 or 8) continue;
                    if (s.kind == 2) { if (!s.sym.def.no) return false; leafVars.Add(s); continue; }
                    if (s.kind == 6) { if (s.isvolatile) return false; hasLoad = true; continue; }
                    if (s.kind == 1) {
                        if (s.sym.def.no || s.sym.cls != 3) return false;
                        var def = s.sym.def;
                        if (removed.Contains(def.p) || !def.instr || def.effect(false)) return false;
                        if (!(pureOp(def.op) || def.op == 0x510 && !def.src.no && def.src.kind is 2 or 6 && !def.src.isvolatile)) return false;
                        if (def.dst.no || !def.dst.next.no || def.dst.kind != 1 || def.dst.sym != s.sym) return false;
                        if (!treeSet.Add(def.p)) return false;
                        if (!collect(def)) return false;
                        tree.Add(def);
                        continue;
                    }
                    return false;
                }
                return true;
            }
            if (!collect(x)) { x = next; continue; }

            int maxUsePos = ul.Max(u => pos[u.instr.p]);
            bool needSameBlock = hasLoad || tree.Count > 0 || leafVars.Any(s =>
                (s.sym.@base.cls != 5 && (s.sym.@base.b9 & 2) != 0) ||
                allDefs.TryGetValue(s.sym.@base.p, out var sdl) && sdl.Any(w => pos[w.p] > xPos && pos[w.p] < maxUsePos)
            );
            if (needSameBlock) {
                var useInstrs = ul.Select(u => u.instr.p).ToHashSet();
                int found = 0; bool ok = true;
                for (var y = x.next; !y.no && found < ul.Count; y = y.next) {
                    if (y.kind is 0x19 or 0x1a) { ok = false; break; }
                    if (useInstrs.Contains(y.p)) found += ul.Count(u => u.instr.p == y.p);
                    if (found < ul.Count && y.instr) {
                        if (hasLoad && (y.kind == 0xe || y.effect(false) || !y.dst.no && y.dst.kind == 6)) { ok = false; break; }
                        if (y.dsts().Any(wd => leafVars.Any(s => wd.meets(s)))) { ok = false; break; }
                    }
                }
                if (!ok || found != ul.Count) { x = next; continue; }
            }

            // Clone tree + x into fresh single-use temps before each use
            Tu cloneOne(Tu node, Tu before, Dictionary<long, Tu> map) {
                var t = m.reg(node.type, m.temp(node.type));
                var newSrcs = new List<Tu>();
                foreach (var s in node.srcs()) {
                    if ((s.fl & 0x80) != 0) continue; // base/index will be appended via m.copy(ea)
                    if (s.kind == 1 && !s.sym.def.no && map.TryGetValue(s.sym.p, out var rep)) {
                        var r = m.copy(rep); r.fl = s.fl & ~0xc0L; newSrcs.Add(r);
                    } else if (s.kind == 6) {
                        var ea = m.copy(s);
                        if (!ea.@base.no && ea.@base.kind == 1 && map.TryGetValue(ea.@base.sym.p, out var rb)) {
                            var nb = m.copy(rb); nb.fl |= 0x80; ea.@base = nb;
                        }
                        if (!ea.index.no && ea.index.kind == 1 && map.TryGetValue(ea.index.sym.p, out var ri)) {
                            var ni = m.copy(ri); ni.fl |= 0x80; ea.index = ni;
                        }
                        newSrcs.Add(ea);
                    } else {
                        var cp = m.copy(s); cp.fl &= ~0xc0L; newSrcs.Add(cp);
                    }
                }
                var c = m.ins(node.op, node.type, t, before, newSrcs.ToArray());
                c.line = node.line;
                t.sym.def = c;
                return t;
            }
            foreach (var (uy, uo) in ul) {
                var map = new Dictionary<long, Tu>();
                foreach (var sub in tree) map[sub.dst.sym.p] = cloneOne(sub, uy, map);
                var rootT = cloneOne(x, uy, map);
                var r = m.copy(rootT);
                if (uo.type != x.type) m.retype(r, 0, uo.type);
                r.fl = uo.fl;
                uy.replace(uo, r);
            }
            var oldSym = d.sym;
            removed.Add(x.p);
            x.remove();
            m.free(oldSym);
            for (int i = tree.Count - 1; i >= 0; i--) {
                var sub = tree[i];
                var sSym = sub.dst.sym;
                removed.Add(sub.p);
                sub.remove();
                m.free(sSym);
            }
            x = next;
        }
    }
}

/// <summary>ChainToLower 100de7e0 backwards: restore volatile COPY (0x510 with volatile src -> 0x511 COPYV) so MscConvertVolatileOps does not re-split it.</summary>
public static class ChainToLowerBack {
    public const long at = ChainToLower.at;
    public const string until = ChainToLower.until;
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => ChainToLower.check(a, b);
    public static void run(Mem m) { ChainToLower.run(m); back(m); ChainToLower.run(m); }

    public static void back(Mem m) {
        for (var x = m.first.next; !x.no && x != m.last; x = x.next) {
            if (!x.instr) continue;
            if (x.op == 0x510 && !x.dst.no && !x.src.no && x.src.isvolatile && !x.dst.isvolatile) {
                x.op = 0x511;
            }
        }
    }
}
