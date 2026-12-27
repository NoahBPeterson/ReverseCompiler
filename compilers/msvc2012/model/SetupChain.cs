using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// WrnEmitWarnings (10065850). Model the surviving list and instruction marks.
/// The temporary dataflow sets and the diagnostic text are not outputs here.
/// </summary>
public static class WrnEmitWarnings {
    public const long at = 0x10065850;

    public static void run(Mem m) {
        long func = m.func;
        if ((m.u8(func + 0xe6) & 1) != 0) return;
        m.w32(m.tls + 0x1155c, 0);
        if ((m.u8(m.T(0x850) + 0x388) & 4) != 0 && (m.u32(func + 0xe8) & 0x4000) != 0)
            throw new NotImplementedException("WrnEmitWarnings 10065905: alternate module mode");
        FlowGraph.minimal(m);
        FlowGraph.number(m);
        if (m.T(0xdc50) < 32000) {
            FoldWarningEdges(m, PrepareFlowGraph(m));
            if (m.T(0xdd34) != 0 && m.T(0x123f4) == 0 && (m.u8(func + 0xe8) & 1) == 0)
                InjectMainReturn0(m, func);
            if (EnumerateAutomatics(m) != 0) UninitGenKill(m);
        }
        FlowGraph.one(m);
        WrnRemoveWarnPragmas.remove(m, func);
    }

    // GrInitDFOWalk 101086b0. Keep reverse postorder separately so the
    // dominator bit sets can use the existing FlowGraph.number indices.
    static List<Bl> Walk(Mem m) {
        var result = new List<Bl>();
        var work = new Stack<(Bl block, bool leave)>();
        foreach (var b in m.blocks()) b.fl &= ~1L;
        work.Push((m.blocks().First(), false));
        while (work.Count > 0) {
            var (b, leave) = work.Pop();
            if (leave) { result.Add(b); continue; }
            if ((b.fl & 1) != 0) continue;
            b.fl |= 1;
            work.Push((b, true));
            foreach (var a in b.to().Reverse()) work.Push((a.to, false));
        }
        result.Reverse();
        return result;
    }

    // WrnPrepareFlowGraph 101085e0 -> FgNaturalLoopRecog 10108730.
    // Only the reachable flag and surviving transfers feed the mark scan.
    static List<Bl> PrepareFlowGraph(Mem m) {
        var order = Walk(m);
        if ((m.u32(m.func + 0xe4) & 0x4800000) != 0) return order;
        // A dominated predecessor cannot precede its header in reverse postorder.
        var index = order.Select((b, i) => (b, i)).ToDictionary(z => z.b, z => z.i);
        if (!order.Any(b => b.from().Count(a => index.TryGetValue(a.from, out int i)
                                               && i >= index[b]) > 1)) return order;
        FlowGraph.dominators(m);
        // LpCanonicalizeLoops 101082b0. The first back edge keeps the
        // header. Each further edge gets its own header in front of it.
        foreach (var header in order) {
            var incoming = header.from().Where(a => (a.from.fl & 1) != 0).ToList();
            var back = incoming.Where(a => a.from.under(header)).ToList();
            if (back.Count < 2) continue;
            var next = header;
            foreach (var arc in back.Skip(1)) {
                var before = FlowGraph.split(next.prev, next.first);
                before.first.line = next.first.line;
                before.fl |= 1;
                Redirect(m, arc, before);
                m.way(before, next);
                next = before;
            }
            foreach (var arc in incoming.Where(a => !a.from.under(header))) {
                if (arc.from == next.prev) FlowGraph.sink(arc, next);
                else Redirect(m, arc, next);
            }
        }
        return Walk(m);
    }

    // WrnVirtualConstantFoldCompare 10101080. MarkArcs 101010a0 ignores
    // back edges on the first pass. PropagateVisited 10101250 removes a
    // block when it loses its last incoming edge. In reverse postorder
    // every remaining predecessor has already been processed.
    static void FoldWarningEdges(Mem m, List<Bl> order) {
        var reached = new HashSet<Bl> { order[0] };
        var seen = new HashSet<Bl>();
        foreach (var b in order) {
            seen.Add(b);
            if (!reached.Contains(b)) { b.fl &= ~1L; continue; }
            Tu x = b.end.prev;
            while (x != b.first && !x.instr) x = x.prev;
            Arc? omitted = null;
            if (x.kind == 0x11 && !FgDoEarlyLateFlowOptsOnce.always(x) && (x.bd & 8) == 0
                    && !x.src.no && !x.src.next.no) {
                var cmp = x.src.next.def;
                if (!cmp.no && cmp.op == 0x53d && cmp.src.kind == 7 && cmp.src.next.kind == 7) {
                    bool taken = ConstFold.holds(x.cc & 31, cmp.type, cmp.src.val, cmp.src.next.val);
                    var skip = taken ? b.next : new Bl(m, m.u32(x.label().p + 0x28));
                    omitted = b.to().FirstOrDefault(a => a.to == skip);
                }
            }
            foreach (var arc in b.to())
                if (arc.p != omitted?.p && !seen.Contains(arc.to)) reached.Add(arc.to);
        }
    }

    // FgRedirectTransfer 100470c0 and FgMakeLabelInBlock 10045790.
    static void Redirect(Mem m, Arc arc, Bl target) {
        Tu label = target.first.next;
        if (label.kind != 0x1a) {
            // newlabel 101231f0 also enters the function's symbol table.
            long sym = CxxEhCanon.NewLabelSym(m);
            m.w32(sym + 8, m.T(0x850));
            m.w32(sym + 0x43, m.T(0xf708));
            m.w32(m.tls + 0xf708, m.T(0xf708) + 1);
            label = CxxEhCanon.MakeLabel(m, sym);
            label.after(target.first);
            m.w32(label.p + 0x28, target.p);
            label.line = target.first.line;
        }
        Tu old = arc.to.list().First(x => x.kind == 0x1a);
        Tu x = arc.from.end.prev;
        while (x != arc.from.first && x.kind is not (0x11 or 0x13)) x = x.prev;
        while (x.kind is 0x11 or 0x13) {
            Tu use = FlowGraph.leads(x, old);
            if (!use.no) {
                FgDoEarlyLateFlowOptsOnce.move(use, label);
                FlowGraph.sink(arc, target);
                return;
            }
            do x = x.prev; while (x.kind == 0x1b);
        }
        FlowGraph.jump(m, label, arc.from.end.prev);
        FlowGraph.sink(arc, target);
    }

    // EnumerateAutomatics 10104070, called by WrnUninitSyms 10103f90.
    static long EnumerateAutomatics(Mem m) {
        long count = 0;
        foreach (var s in m.symbols()) {
            if (s.cls == 0x10 || s.@base != s) continue;
            long fe = m.u32(s.p + 4);
            bool auto = fe != 0 && s.cls == 4 && m.u8(fe + 0x35) == 0;
            for (var v = s; !v.no; v = v.part)
                m.w32(v.p + 0x38, auto ? ++count : 0);
        }
        return count;
    }

    // WrnUninitGenKill 101047b0. Walk live blocks backwards. Warning
    // suppression spans block boundaries, but hides only ordinary reads.
    static void UninitGenKill(Mem m) {
        int depth = 0;
        foreach (var b in m.blocks().Reverse()) {
            if ((b.fl & 1) == 0) continue;
            for (var x = b.end.prev; x != b.first; x = x.prev) {
                if (x.op == 0x5a3) depth--;
                if (x.op == 0x5a4) depth++;
                if (x.op == 0x5ae) depth += m.u32(x.p + 0x28) == 0 ? 1 : -1;
                if (!x.instr) continue;
                m.w16(x.p + 0x24, Marks(m, x, depth));
            }
        }
    }

    static int Marks(Mem m, Tu x, int depth) {
        // WrnUninitGenKillCatch 101aa430, SSGetBESym via FESYMMAP.
        long fe = x.op == 0x57e ? m.u32(m.u32(m.u32(x.p + 0x3c)) + 0x14) : 0;
        if (fe != 0) {
            long e = m.T(0x858 + (m.u32(fe + 0x28) & 0x3ff) * 4);
            while (e != 0 && m.u32(e + 4) != fe) e = m.u32(e);
            return e != 0 && m.u32(e + 8) != 0 && m.u32(m.u32(e + 8) + 0x38) != 0 ? 0x400 : 0;
        }
        // WrnUninitGenKillIntrinsic 1016a5b0 -> DefAll 1016a5f0.
        if (x.kind == 0x12 && m.u16(x.p + 0x48) == 0xdb) return 0x800;
        int bits = 0;
        for (Tu d = x.dst; !d.no; d = d.next)
            if (d.kind == 2 && m.u32(d.sym.p + 0x38) != 0) bits |= 0x100;
        if (x.op == 0x50d && !x.src.no && x.src.kind == 2) {
            var use = x.user();
            if (!use.no && use.op == 0x553 && m.u16(use.p + 0x48) == 0x5fd) return bits;
        }
        for (Tu s = x.src; !s.no; s = s.next) {
            if (s.kind is not (2 or 3) || m.u32(s.sym.p + 0x38) == 0) continue;
            // WrnUninitGenKillSrcDataAddr 10104da0, ordinary non-WPA path.
            if (s.kind == 3) { bits |= 0x200; continue; }
            if (depth != 0) continue;
            if (s.sym.@base == s.sym && (s.type == m.glob(0x103f9834) ||
                    (s.type & 0x1ffff) is 0x6001 or 0x7001)) continue;
            bits |= 1;
        }
        return bits;
    }

    static void InjectMainReturn0(Mem m, long func) {
        Tu exit = m.last;
        while (!exit.no && exit.kind != 0x18) exit = exit.prev;
        if (exit.no) return;

        // Check if any non-return path reaches exit
        bool hasReturn = false;
        for (Tu t = m.first; !t.no; t = t.next) {
            if (t.instr && t.op == 0x528) { hasReturn = true; break; }
        }
        if (!hasReturn) {
            long s4 = CxxEhCanon.TypeU4(m); // 4/1
            Tu ret = m.make(0xd, 0x528, s4);
            m.w8(ret.p + 0xd, 1);
            ret.line = exit.line;
            ret.append(m.num(s4, 0));
            // Insert right before exit (after any preceding label)
            ret.before(exit);
        }
    }
}

/// <summary>
/// Chapter 03 first chain (dop2_GetInitialTuples tail: MscRVOProcessFunc -> dop2_GetInitialTuples:leave):
///   MscRVOProcessFunc -> MscRVOCleanup -> [CxxEhCanon -> FgCppDestructorMerge] -> FgBuildFlowGraphMinimal/Free
/// </summary>
public static class SetupToInline {
    public const long at = 0x10093ce0; // MscUpdateMnUnmRatio (called only in dop2_GetInitialTuples)
    public const string until = "dop2_GetInitialTuples:leave";
    public const bool chain = true;
    public static long who(Mem m) => m.u32(m.arg[0]);

    public static void run(Mem m) {
        long func = m.arg[0];
        m.on(func, () => {
            MscRVOProcessFunc.run(m);
            MscRVOCleanup.run(m);
            if ((m.u32(func + 0xe4) & 0x1800000) != 0) {
                CxxEhCanon.RunFull(m, func, 0);
                if (m.T(0xdcf4) != 0 && m.glob(0x103e8444) == 0) {
                    FgCppDestructorMerge.run(m);
                }
            }
            if ((m.u32(func + 0xe4) & 0x4000000) != 0) {
                SehCanon.run(m, func);
            }
            if (m.T(0xdcf4) != 0 && m.glob(0x103e8444) == 0) {
                StripInteriorBlocks(m);
            }
        });
    }

    static void StripInteriorBlocks(Mem m) {
        Tu end = m.last;
        Tu cur = m.first.next;
        while (!cur.no && cur.p != end.p) {
            Tu next = cur.next;
            if (cur.kind == 0x19) cur.remove();
            cur = next;
        }
    }
}

/// <summary>
/// Chapter 03 second chain (post-Inline -> FgSimpleFoldCmps where FrontHalf starts):
///   DetectCantPack -> copy F+e4 bits -> GSShadowPtrParams -> RgnCreateRegionTree
///   -> EhSynchronousCleanup -> EhStateNumbering -> WrnEmitWarnings
///   -> MscFixGotoLinenumber -> RgnCleanupInitialEh -> FgSimpleFoldCmps
/// </summary>
public static class SetupAfterInline {
    public const long at = 0x10185320; // StackPack::DetectCantPack
    public const string until = "FgSimpleFoldCmps";
    public const bool chain = true;
    public static long who(Mem m) => m.u32(m.arg[2]);

    public static void run(Mem m) {
        long func = m.arg[2];
        m.on(func, () => {
            DetectCantPack.mark(m, func);

            // Copy F+e4 bit 21 -> 22 and bit 24 -> 25
            long e4 = m.u32(func + 0xe4);
            e4 = (e4 & ~0x400000L) | ((e4 & 0x200000L) << 1);
            e4 = (e4 & ~0x2000000L) | ((e4 & 0x1000000L) << 1);
            m.w32(func + 0xe4, e4);

            m.w32(m.tls + 0xdcd0, func);

            // M+396 bit 0 -> GSShadowPtrParams
            long mod = m.T(0x850);
            if (mod != 0 && (m.u8(mod + 0x396) & 1) != 0) {
                GSShadowPtrParams.shadow(m, func);
            }

            // Native -> RgnCreateRegionTree
            if (m.T(0x123f4) == 0) {
                RgnCreateRegionTree.run(m);
            }
            if ((m.u32(func + 0xe4) & 0x4000000) != 0) {
                SehCanon.postprocess(m, func);
            }

            // EH liveness & state numbering / SEH optimization constraints
            e4 = m.u32(func + 0xe4);
            if ((e4 & 0x8a00000) != 0) {
                if ((e4 & 0xa00000) != 0) {
                    EhSynchronousCleanup.run(m);
                }
                e4 = m.u32(func + 0xe4);
                if ((e4 & 0x8a00000) != 0) {
                    EhStateNumbering.run(m);
                }
            } else if ((e4 & 0x4000000) != 0) {
                SehCanon.addOptConstraints(m, func);
            }

            // Warnings + goto line fix + initial EH region cleanup
            WrnEmitWarnings.run(m);
            MscFixGotoLinenumber.fix(m, func);
            if ((m.u32(func + 0xe4) & 0x4a00000) != 0 && m.u32(func + 0x2c) != 0) {
                RgnCleanupInitialEh.run(m);
            }
        });
    }
}
