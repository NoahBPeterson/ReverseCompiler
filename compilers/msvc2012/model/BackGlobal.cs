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

    /// <summary>Undo BtOpt "base with free bits" (BtOpt.cs:152):
    ///   ADD t1 <- v, #(-based); AND t2 <- t1, #bitsOff; CMP f <- t2, #0; JCC(EQ/NE) @L_out, f
    /// back into a chain of `v == val_i` equality tests so OptFuncExpr does not fold ADD #(-based) into SUB.</summary>
    static void undoBtOptFreeBits(Mem m) {
        bool changed = false;
        for (var add = m.first.next; !add.no && add != m.last;) {
            var next = add.next;
            if (!add.instr || add.op != 0x52c || add.size is not (1 or 2 or 4 or 8)) { add = next; continue; }
            if (add.src.no || add.src.next.no || !add.src.next.next.no || add.src.kind != 2 || add.src.next.kind != 7) { add = next; continue; }
            if (add.dst.no || !add.dst.next.no || add.dst.kind != 1 || add.dst.sym.cls != 3 || add.dst.sym.def != add) { add = next; continue; }
            var and = add.next;
            if (and.no || !and.instr || and.op != 0x531 || and.src.no || and.src.next.no || !and.src.next.next.no) { add = next; continue; }
            if (and.src.kind != 1 || and.src.sym != add.dst.sym || and.src.next.kind != 7) { add = next; continue; }
            if (and.dst.no || !and.dst.next.no || and.dst.kind != 1 || and.dst.sym.cls != 3 || and.dst.sym.def != and) { add = next; continue; }
            var cmp = and.next;
            if (cmp.no || !cmp.instr || cmp.op != 0x53d || cmp.src.no || cmp.src.next.no || !cmp.src.next.next.no) { add = next; continue; }
            if (cmp.src.kind != 1 || cmp.src.sym != and.dst.sym || cmp.src.next.kind != 7 || cmp.src.next.val != 0) { add = next; continue; }
            if (cmp.dst.no || !cmp.dst.next.no || cmp.dst.kind != 1 || cmp.dst.sym.cls != 3 || cmp.dst.sym.def != cmp) { add = next; continue; }
            var jcc = cmp.next;
            if (jcc.no || !jcc.instr || jcc.op != 0x546 || jcc.src.no || jcc.src.next.no) { add = next; continue; }
            if (jcc.src.next.kind != 1 || jcc.src.next.sym != cmp.dst.sym) { add = next; continue; }
            long cc = jcc.cc & 0x1f;
            if (cc is not (1 or 2)) { add = next; continue; }
            long cAdd = add.src.next.val, bitsOff = and.src.next.val;
            if (cAdd == 0) { add = next; continue; }
            ulong mask = add.size == 8 ? ulong.MaxValue : (1UL << (int)(add.size * 8)) - 1;
            ulong based = unchecked((ulong)(-cAdd)) & mask;
            ulong freeBits = (~unchecked((ulong)bitsOff)) & mask;
            int pop = System.Numerics.BitOperations.PopCount(freeBits);
            if (pop is < 1 or > 4) { add = next; continue; }
            // Enumerate all matching values: based + submask for every subset of freeBits
            var bitList = new List<ulong>();
            for (int b = 0; b < 64; b++) if (((freeBits >> b) & 1) != 0) bitList.Add(1UL << b);
            var vals = new List<long>(1 << pop);
            long vType = add.src.type;
            for (int maskIdx = 0; maskIdx < (1 << pop); maskIdx++) {
                ulong sub = 0;
                for (int b = 0; b < pop; b++) if (((maskIdx >> b) & 1) != 0) sub |= bitList[b];
                vals.Add(Expr.fix(vType, unchecked((long)((based + sub) & mask))));
            }
            var targetLbl = jcc.label();
            if (targetLbl.no) { add = next; continue; }
            Tu bodyLbl = m.tu(0);
            if (cc == 2) {
                var afterJcc = jcc.next;
                while (!afterJcc.no && afterJcc.kind == 0x19) afterJcc = afterJcc.next;
                if (!afterJcc.no && afterJcc.kind == 0x1a) bodyLbl = afterJcc;
                else { bodyLbl = m.label(new Bl(m, 0)); bodyLbl.before(afterJcc); }
            }
            Tu anchor = add.prev;
            Tu emitTest(long val, long brCc, Tu toLbl) {
                var f = m.temp(0x9000);
                var r = m.reg(0x9000, f);
                m.w32(r.p + 0x28, f.p);
                var vCopy = m.copy(add.src); vCopy.fl &= ~0xc0L;
                var c = m.ins(0x53d, vType, r, m.tu(0), vCopy, m.num(vType, val));
                c.line = add.line;
                c.after(anchor);
                f.def = c;
                var j = m.jump(toLbl, c);
                j.op = 0x546;
                j.cc = j.cc & ~0x1fL | brCc;
                j.src.next = m.use(c.dst);
                m.w32(j.p + 0x3c, 1);
                j.line = jcc.line;
                anchor = j;
                return j;
            }
            if (cc == 2) {
                for (int i = 0; i < vals.Count - 1; i++) emitTest(vals[i], 1, bodyLbl);
                emitTest(vals[^1], 2, targetLbl);
            } else {
                for (int i = 0; i < vals.Count; i++) emitTest(vals[i], 1, targetLbl);
            }
            var afterAll = jcc.next;
            Sy s1 = add.dst.sym, s2 = and.dst.sym, sf = cmp.dst.sym;
            jcc.unhook(); jcc.remove();
            cmp.remove();
            and.remove();
            add.remove();
            m.free(sf); m.free(s2); m.free(s1);
            changed = true;
            add = afterAll;
        }
        if (changed) { GoptRebuildFlowGraph.again(m); GdfInitFlowGraph.init(m, 1); }
    }

    public static void back(Mem m) {
        undoBtOptFreeBits(m);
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

        // Map each tuple to its basic block for CFG-aware cross-block safety checks
        var blockOf = new Dictionary<long, Bl>();
        foreach (var bl in m.blocks()) {
            for (var t = bl.first.next; !t.no && t != bl.end; t = t.next) blockOf[t.p] = bl;
        }

        // For each single-def pure instruction or non-volatile load writing a multi-temp (kind == 2, cls == 3, sym.def.no),
        // inline a fresh single-use temp copy (or cloned load, including any single-use sub-expression tree) before each use.
        var removed = new HashSet<long>();
        for (var x = m.first.next; !x.no && x != m.last;) {
            var next = x.next;
            bool isLoadCopy = x.op == 0x510 && !x.src.no && x.src.kind == 6 && !x.src.isvolatile && x.srcs().Count(s => (s.fl & 0x80) == 0) == 1;
            if (removed.Contains(x.p) || !x.instr || !(pureOp(x.op) || isLoadCopy) || x.effect(false)) { x = next; continue; }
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
                var reachedUses = new HashSet<long>();
                bool clobbers(Tu y) {
                    if (!y.instr || removed.Contains(y.p)) return false;
                    if (hasLoad && (y.kind == 0xe || y.kind is not (0xf or 0x11 or 0x13) && y.effect(false) || !y.dst.no && y.dst.kind == 6)) return true;
                    if (y.dsts().Any(wd => leafVars.Any(s => wd.meets(s)))) return true;
                    return false;
                }
                bool ok = blockOf.TryGetValue(x.p, out var xBl);
                if (ok) {
                    bool dirty = false;
                    for (var y = x.next; !y.no && y != xBl!.end; y = y.next) {
                        if (useInstrs.Contains(y.p)) {
                            if (dirty) { ok = false; break; }
                            reachedUses.Add(y.p);
                        }
                        if (clobbers(y)) dirty = true;
                    }
                    if (ok) {
                        var seen = new HashSet<(long, bool)>();
                        var q = new Queue<(Bl bl, bool dirty)>();
                        foreach (var arc in xBl!.to()) {
                            var nb = arc.to;
                            if (!nb.no && seen.Add((nb.p, dirty))) q.Enqueue((nb, dirty));
                        }
                        while (q.Count > 0 && ok) {
                            var (bl, d0) = q.Dequeue();
                            bool d1 = d0;
                            for (var y = bl.first.next; !y.no && y != bl.end; y = y.next) {
                                if (useInstrs.Contains(y.p)) {
                                    if (d1) { ok = false; break; }
                                    reachedUses.Add(y.p);
                                }
                                if (clobbers(y)) d1 = true;
                            }
                            if (!ok) break;
                            foreach (var arc in bl.to()) {
                                var nb = arc.to;
                                if (!nb.no && seen.Add((nb.p, d1))) q.Enqueue((nb, d1));
                            }
                        }
                    }
                }
                if (!ok || reachedUses.Count != useInstrs.Count) { x = next; continue; }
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
            static void replaceUse(Tu uy, Tu uo, Tu r) {
                uy.replace(uo, r);
                foreach (var ea in uy.srcs().Concat(uy.dsts())) {
                    if (ea.kind is not (5 or 6)) continue;
                    if (ea.@base == uo) ea.@base = r;
                    if (ea.index == uo) ea.index = r;
                }
            }
            foreach (var (uy, uo) in ul) {
                var map = new Dictionary<long, Tu>();
                foreach (var sub in tree) map[sub.dst.sym.p] = cloneOne(sub, uy, map);
                if (isLoadCopy && (uo.fl & 0x80) == 0) {
                    var ea = m.copy(x.src);
                    if (!ea.@base.no && ea.@base.kind == 1 && map.TryGetValue(ea.@base.sym.p, out var rb)) {
                        var nb = m.copy(rb); nb.fl |= 0x80; ea.@base = nb;
                    }
                    if (!ea.index.no && ea.index.kind == 1 && map.TryGetValue(ea.index.sym.p, out var ri)) {
                        var ni = m.copy(ri); ni.fl |= 0x80; ea.index = ni;
                    }
                    if (uo.type != ea.type) m.retype(ea, 0, uo.type);
                    replaceUse(uy, uo, ea);
                } else {
                    var rootT = cloneOne(x, uy, map);
                    var r = m.copy(rootT);
                    if (uo.type != x.type) m.retype(r, 0, uo.type);
                    r.fl = uo.fl;
                    replaceUse(uy, uo, r);
                }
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
        // Pass 1b: multi-def pure CSE multi-temps (e.g. PRE / loop-carried `n36. = v9. + 16` defined at multiple sites with identical RHS).
        // Rebuild defs/uses/pos fresh after Pass 1 so no removed tuples or freed symbols are referenced.
        allDefs.Clear(); uses.Clear(); pos.Clear(); idx = 0; removed.Clear();
        foreach (var x in m.list()) {
            pos[x.p] = idx++;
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
        static bool sameLeaf(Tu a, Tu b) {
            if (a.kind != b.kind || a.type != b.type) return false;
            return a.kind switch {
                2 or 3 => a.sym == b.sym,
                7 => a.val == b.val,
                8 => a.m.i64(a.p + 0x24) == b.m.i64(b.p + 0x24) && a.m.i64(a.p + 0x2c) == b.m.i64(b.p + 0x2c),
                _ => false,
            };
        }
        static bool sameExpr(Tu a, Tu b) {
            if (a.op != b.op || a.type != b.type) return false;
            var sa = a.srcs().ToList(); var sb = b.srcs().ToList();
            if (sa.Count != sb.Count) return false;
            for (int i = 0; i < sa.Count; i++) if (!sameLeaf(sa[i], sb[i])) return false;
            return true;
        }
        var freedSyms = new HashSet<long>();
        foreach (var (bp, dl) in allDefs) {
            if (dl.Count < 2) continue;
            var first = dl[0];
            if (removed.Contains(first.p) || !first.instr || !pureOp(first.op) || first.effect(false)) continue;
            var d0 = first.dst;
            if (d0.no || !d0.next.no || d0.kind != 2 || d0.sym.cls != 3 || !d0.sym.def.no || d0.sym != d0.sym.@base) continue;
            if (!uses.TryGetValue(bp, out var ul) || ul.Count == 0) continue;
            if (ul.Any(u => removed.Contains(u.instr.p) || u.op.size != first.size || u.op.sym.@base != d0.sym)) continue;
            // Every def must be pure, single-dst == d0.sym, leaf-only srcs, and identical to `first`
            var leaves = first.srcs().ToList();
            if (leaves.Any(s => s.kind is not (2 or 3 or 7 or 8) || s.kind == 2 && (!s.sym.def.no || freedSyms.Contains(s.sym.@base.p)))) continue;
            if (dl.Any(dx => removed.Contains(dx.p) || !dx.instr || dx.effect(false) || dx.dst.no || !dx.dst.next.no || dx.dst.kind != 2 || dx.dst.sym != d0.sym || !sameExpr(dx, first))) continue;
            var leafVars = leaves.Where(s => s.kind == 2).ToList();
            if (leafVars.Any(s => s.sym.@base.cls != 5 && (s.sym.@base.b9 & 2) != 0)) continue;
            // Safety check: whenever any leaf var is written by instruction w within [minDefPos, maxUsePos), s must be redefined before any subsequent use of s or block exit
            var defSet = dl.Select(dx => dx.p).ToHashSet();
            var useSet = ul.Select(u => u.instr.p).ToHashSet();
            int minDefPos = dl.Min(dx => pos[dx.p]);
            int maxUsePos = ul.Max(u => pos[u.instr.p]);
            bool safe = true;
            foreach (var lv in leafVars) {
                if (!allDefs.TryGetValue(lv.sym.@base.p, out var wlist)) continue;
                foreach (var w in wlist) {
                    if (removed.Contains(w.p)) continue;
                    int wPos = pos[w.p];
                    if (wPos < minDefPos || wPos >= maxUsePos) continue;
                    bool refreshed = false;
                    for (var y = w.next; !y.no && y.kind is not (0x19 or 0x1a); y = y.next) {
                        if (defSet.Contains(y.p)) { refreshed = true; break; }
                        if (useSet.Contains(y.p)) { safe = false; break; }
                        if (y.kind is 0xe or 0xf or 0x11 or 0x13) break;
                    }
                    if (!safe) break;
                    if (!refreshed) { safe = false; break; }
                }
                if (!safe) break;
            }
            if (!safe) continue;
            // Inline fresh single-use clone of `first` before each use and remove all defs of s
            foreach (var (uy, uo) in ul) {
                var t = m.reg(first.type, m.temp(first.type));
                var newSrcs = leaves.Select(s => { var cp = m.copy(s); cp.fl &= ~0xc0L; return cp; }).ToArray();
                var c = m.ins(first.op, first.type, t, uy, newSrcs);
                c.line = uy.line;
                t.sym.def = c;
                var r = m.copy(t);
                if (uo.type != first.type) m.retype(r, 0, uo.type);
                r.fl = uo.fl;
                uy.replace(uo, r);
                foreach (var ea in uy.srcs().Concat(uy.dsts())) {
                    if (ea.kind is not (5 or 6)) continue;
                    if (ea.@base == uo) ea.@base = r;
                    if (ea.index == uo) ea.index = r;
                }
            }
            foreach (var dx in dl) { removed.Add(dx.p); dx.remove(); }
            freedSyms.Add(d0.sym.p);
            m.free(d0.sym);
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
