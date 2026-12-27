using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoptOptimizeLoop 1015d8c0: all steps of the loop optimizer for one loop, each on what the last one left</summary>
public static class LoptOptimizeLoop {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; if (!l.before.no && l.before.dead) return; void flag(long off, long v) => m.w8(m.tls + off, v); void defs() => LoptCalcDefUse.at(l);
        LoptInit.at(l); LoptFindNonInductionVariables.at(l); bool changed = LoptFindInductionVariables.at(l); defs(); LoptCheckEquivClassVars.at(l);
        if (!LoptCalcLoopCount.at(l)) { LoptOptimizeBlocks.at(l, 0); LoptDeadStores.at(l, 0); LoptTerm.at(l); return; }
        flag(0xde5f, 1); changed |= new Join(m, l).all(); changed |= LoptScalarReplace.at(l); flag(0xde04, 1); m.fill(m.T(0xdd90), []); new Reduce(m).all(l, changed); LoptOptimizeLandingPadPhase1.at(l); LoptSaveInitInfo.at(l); LoptEliminateInductionVariables.at(l); LoptBlockMoveInit.at(l); defs();
        new Join(m, l).all(); defs(); new EndTest(m, l).all(); LoptEliminateInductionVariables.at(l); defs(); new AddressForms(m, l).all(); flag(0xde04, 0); defs(); LoptCountedLoop.at(l); defs(); LoptHoistFinalValues.at(l); LoptSaveSubsumeInductionVariableInfo.at(l); LoptSubsumeInductionVariables.at(l);
        bool gone = LoptRemoveEmptyLoop.at(l); LoptOptimizeLandingPadPhase2.at(l); if (gone) { LoptOptimizeBlocks.at(l, 5); LoptDeadStores.at(l, 3); } LoptCleanUpLoop.at(l); flag(0xde5f, 0); LoptTerm.at(l);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ChainToLoops.known(a, b));
}

/// <summary>GoptOptimizeLoop 1015c3a0, GoptOptimizeLoopHelper 1015c4c0: a loop with everything inside it, the inner loops first: data flow, a sweep, dead stores, code that stays the same goes in front, then the loop optimizer.
/// When less is known behind the loop than before, the blocks up to the end of its last neighbour are calculated again</summary>
public static class GoptOptimizeLoop {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    static HashSet<long> get(Bl b, long f) => b.m.members(b.m.u32(b.p + f)).ToHashSet();
    public static void at(Lp l) {
        var m = l.m; bool more = !l.next.no; HashSet<long> outs() => GoptCalcLoopDataFlow.exits(l).SelectMany(b => get(b, 0x54)).ToHashSet(); HashSet<long> A = more ? outs() : [], B = more ? get(LoptOptimizeBlocks.last(l), 0x54) : []; one(l); if (!more) return;
        new Avail(m).all(!l.pad.no ? l.pad : l.head, LoptOptimizeBlocks.last(l)); A.ExceptWith(outs()); bool lost = A.Count > 0; if (!lost) { B.ExceptWith(get(LoptOptimizeBlocks.last(l), 0x54)); lost = B.Count > 0; } if (!lost) return;
        var q = !l.sink.no ? l.sink : l.tail.next; var end = l; while (!end.next.no) end = end.next; var r = !end.sink.no ? end.sink : end.tail; if (q.id <= r.id) { m.hit("less is known behind a loop"); new Avail(m).again(q, r); }
    }
    static void one(Lp l) {
        var m = l.m; if (!l.child.no) foreach (var c in l.child.row().ToList()) at(c); void ends() { m.w32(m.tls + 0xde28, m.u32(l.pad.p + 0x54)); m.w32(m.tls + 0xde2c, l.sink.no ? 0 : m.u32(l.sink.p + 0x54)); m.w32(m.tls + 0xde54, l.pad.end.p); } bool small() => l.tail.id - l.head.id + 1 <= unchecked((int)(uint)m.glob(0x103e77c0));
        GoptUpdateDataFlow.look(l); if ((l.fl & 5) != 0) return; m.w8(m.tls + 0xde64, 0);
        if (small()) { GoptCalcLoopDataFlow.at(l, false); ends(); m.w32(m.tls + 0xde70, 0); LoptOptimizeBlocks.at(l, 0); LoptDeadStores.at(l, 0); m.w32(m.tls + 0xde70, 0xffffffff); } GoptUpdateDataFlow.look(l); if ((l.fl & 1) != 0) return;
        GoptCalcLoopDataFlow.at(l, m.u8(m.tls + 0xde64) != 0); ends(); m.w8(m.tls + 0xde5a, 1); foreach (var b in GoptUpdateDataFlow.body(l).ToList()) if (!b.dead) GoptCodeMotionBlock.at(b, l); m.w8(m.tls + 0xde5a, 0); if (small()) LoptOptimizeLoop.at(l);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ChainToLoops.known(a, b));
}
