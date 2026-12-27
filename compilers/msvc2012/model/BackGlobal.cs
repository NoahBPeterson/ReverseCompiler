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
            if (removed.Contains(x.p) || !x.instr || x.effect(false)) { x = next; continue; }
            if (!(pureOp(x.op) || x.op == 0x510 && !x.src.no && x.src.kind is 1 or 2 or 3 or 5 or 6 or 7 && !x.src.isvolatile)) { x = next; continue; }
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
                        if (!(pureOp(def.op) || def.op == 0x510 && !def.src.no && def.src.kind is 1 or 2 or 3 or 5 or 6 or 7 && !def.src.isvolatile)) return false;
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
        // Reverse signed Mul2Shift.divide:
        //   v = COPY/CONVERT n; h = MULHI v, #M; [h = ADD/SUB h, v]; [h = SHR h, #s];
        //   w = COPY h; sh = SHR w, #(bits-1); q = ADD/003 w, sh; dst = COPY q
        // -> dst = DIV n, #d
        for (var x = m.first.next; !x.no && x != m.last;) {
            var next = x.next;
            if (!x.instr || x.op != 0x52f || x.cls != 1 || x.size is not (4 or 8)) { x = next; continue; }
            int bits = (int)x.size * 8;
            var vOp = x.src;
            var mOp = vOp.no ? m.tu(0) : vOp.next;
            if (vOp.no || mOp.no || vOp.kind is not (1 or 2) || mOp.kind != 7) { x = next; continue; }
            var vDef = x.prev;
            if (vDef.no || !vDef.instr || vDef.op is not (0x510 or 0x514) || vDef.dst.no || vDef.dst.sym != vOp.sym) { x = next; continue; }
            long M = mOp.val;
            var cur = x;
            var toRemove = new List<Tu> { vDef, x };
            int addSub = 0; // +1 for ADD, -1 for SUB
            if (!cur.next.no && cur.next.instr && cur.next.op is 0x52c or 0x52d or 0x003 && cur.next.src.sym == cur.dst.sym && !cur.next.src.next.no && cur.next.src.next.sym == vOp.sym) {
                cur = cur.next;
                addSub = cur.op == 0x52d ? -1 : 1;
                toRemove.Add(cur);
            }
            long s = 0;
            if (!cur.next.no && cur.next.instr && cur.next.op == 0x537 && cur.next.src.sym == cur.dst.sym && !cur.next.src.next.no && cur.next.src.next.kind == 7) {
                cur = cur.next;
                s = cur.src.next.val;
                toRemove.Add(cur);
            }
            var wDef = cur.next;
            if (wDef.no || !wDef.instr || wDef.op != 0x510 || wDef.src.sym != cur.dst.sym) { x = next; continue; }
            var sh = wDef.next;
            if (sh.no || !sh.instr || sh.op != 0x537 || sh.src.sym != wDef.dst.sym || sh.src.next.no || sh.src.next.kind != 7 || sh.src.next.val != bits - 1) { x = next; continue; }
            var qAdd = sh.next;
            if (qAdd.no || !qAdd.instr || qAdd.op is not (0x52c or 0x003) || qAdd.src.sym != wDef.dst.sym || qAdd.src.next.no || qAdd.src.next.sym != sh.dst.sym) { x = next; continue; }
            var dstCopy = qAdd.next;
            if (dstCopy.no || !dstCopy.instr || dstCopy.op != 0x510 || dstCopy.src.sym != qAdd.dst.sym) { x = next; continue; }
            // Recover divisor d from (M, s, addSub, bits)
            System.Numerics.BigInteger two = System.Numerics.BigInteger.One << (bits + (int)s);
            System.Numerics.BigInteger mFull = M;
            if (addSub > 0 && M < 0) mFull += System.Numerics.BigInteger.One << bits;
            else if (addSub < 0 && M > 0) mFull -= System.Numerics.BigInteger.One << bits;
            if (mFull == 0) { x = next; continue; }
            long signD = mFull > 0 ? 1 : -1;
            var absM = System.Numerics.BigInteger.Abs(mFull);
            long dCand = (long)((two + absM - 1) / absM) * signD;
            long dFound = 0;
            for (long delta = -2; delta <= 2; delta++) {
                long d = dCand + delta;
                if (d is 0 or 1 or -1) continue;
                var (mCheck, sCheck) = Mul2Shift.signed(d, bits);
                if (mCheck == M && sCheck == s) { dFound = d; break; }
            }
            if (dFound == 0) { x = next; continue; }
            // Replace sequence with DIV dst <- n, #dFound
            toRemove.AddRange([wDef, sh, qAdd, dstCopy]);
            var div = m.ins(0x534, x.type, m.copy(dstCopy.dst), vDef, m.copy(vDef.src), m.num(x.type, dFound));
            div.line = dstCopy.line;
            if (div.dst.kind is 1 or 2 && !div.dst.sym.def.no) div.dst.sym.def = div;
            next = dstCopy.next;
            for (int i = toRemove.Count - 1; i >= 0; i--) toRemove[i].remove();
            x = next;
        }
    }
}
