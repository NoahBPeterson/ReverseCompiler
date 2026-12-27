namespace model;

/// <summary>OpeqBitAssigns 1009a970 (in front of Opeq): `[M] = t` with `t = ([M] & c) | v` becomes `[M] = [M] & c; t = [M] | v; [M] = t`, so that both parts can be done in place. Not when v itself reads something that may be M</summary>
public static class OpeqBitAssigns {
    public static void run(Mem m) {
        bool strict = (m.u32(m.T(0x850) + 0x398) & 0x4000) != 0;                                                          // MscAvoidGlobalRefetching 1009b080: nothing is written that the source does not write
        for (var x = m.first; !x.no;) { var nx = x.next; if (x.op == 0x510 && x.dst.kind == 6 && !strict && x.prev.op == 0x532) rewrite(m, x, x.prev); x = nx; }
    }
    static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    /// <summary>OpeqTryBitAssignRewrite 101a45b0</summary>
    static void rewrite(Mem m, Tu C, Tu O) {
        Tu d = O.dst, M = C.dst; if (d.kind is not (1 or 2) || d.sym.cls != 3 || d.cmp(C.src) != 0 || M.op != 0x4fe || made(M.@base) || masked(O, M).no) return;
        if (!made(d)) { O = new SingleUse(m).optimize(O); if (O.op != 0x532) return; }
        else { C = new SingleUse(m).optimize(C); if (C.op != 0x510 || !made(C.src)) return; O = C.src.sym.def; if (O.op != 0x532) return; M = C.dst; }
        var A = masked(O, M); if (A.no) return;
        for (var x = above(O); x != C; x = x.next) if (x != A && x.instr) foreach (var a in x.srcs()) if (a.meets(M)) return;
        var u = A.user(out var by); m.swapSrc(u, by, M); m.swapDst(A, A.dst, M); m.hit("a bit field in two steps");
    }
    /// <summary>OpeqSearchForAndOfOpr 101a4720: below x an AND of M itself with a constant</summary>
    static Tu masked(Tu x, Tu M) {
        if (x.op == 0x531 && x.src.cmp(M) == 0 && x.src.next.kind == 7) return x;
        foreach (var a in x.srcs()) if (made(a) && masked(a.sym.def, M) is { no: false } r) return r; return x.m.tu(0);
    }
    /// <summary>SduTreeTop 1005fd90: what stands in front of the first instruction of a tree</summary>
    public static Tu above(Tu x) { var left = x.tree().Select(t => t.p).ToHashSet(); do { left.Remove(x.p); x = x.prev; } while (left.Count > 0); return x; }
}

/// <summary>MscConvertVolatileOps 100974a0: the copies the optimizer had to leave alone (0x511, 0x527: volatile places) become ordinary ones, and each is joined with its neighbour once: a value that is only stored, passed or returned needs no load
/// of its own</summary>
public static class MscConvertVolatileOps {
    public static void run(Mem m) {
        for (var x = m.first.next; x != m.last;) {
            var nx = x.next; if (x.instr && x.op is 0x511 or 0x527) one(m, x); x = nx;
        }
    }
    static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    static void one(Mem m, Tu x) {
        long was = x.op; bool obj = x.kind == 0xd; x.op = obj ? 0x525 : 0x510;
        if (made(x.dst)) {
            var u = x.user(out var by); if (u.op != x.op && u.op != (obj ? 0x524 : 0x50d) && u.op != 0x528 && u.op != was || by != u.src || !Leaves.compatible(m, by.type, x.src.type) || !movable(m, x.next, u.prev, x)) return;
            m.swapSrc(u, by, x.src); x.remove(); m.hit("a volatile load goes to its reader");
        } else if (made(x.src)) {
            var d = x.src.sym.def; if (d.op != x.op || !Leaves.compatible(m, x.src.type, d.dst.type) || !movable(m, d.next, x.prev, x)) return;
            m.swapDst(d, d.dst, x.dst); x.remove(); m.hit("a volatile store goes to its value");
        }
    }
    /// <summary>MscMovableInRange 101acb80, ItfMovableInRange 100dd090: nothing from `a` to `b` writes what x reads or writes, or reads what it writes</summary>
    public static bool movable(Mem m, Tu a, Tu b, Tu x) {
        var end = b.next; if (a == end) return true; if (m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0) return false;
        for (; a != end; a = a.next) if (a.instr && (a.dsts().Any(o => x.srcs().Any(s => o.meets(s)) || x.dsts().Any(s => o.meets(s))) || a.srcs().Any(o => x.dsts().Any(s => o.meets(s))))) return false; return true;
    }
}
