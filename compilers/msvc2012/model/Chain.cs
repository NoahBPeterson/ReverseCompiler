namespace model;

/// <summary>RdrConstantVectorInitToIntrin 1004f200: constants written one behind the other into an object that is aligned to 16 bytes become one store of a vector (or of two in a row with AVX), made by an intrinsic out of the single constants</summary>
public static class RdrConstantVectorInitToIntrin {
    public static void run(Mem m) => one(m, m.tu(m.arg[0]));
    /// <summary>what stands where the walk goes on</summary>
    public static Tu one(Mem m, Tu x) {
        var none = m.tu(0); if (x.src.kind is not (7 or 8) || x.dst.kind != 2) return none; var v = x.dst.sym; var b = v.@base; long sw = m.T(0x850), n = 1L << (int)(b.align - 1 & 63), T = x.type, at = v.off;
        if (n < 16) { n = m.u8(sw + 0x363) != 0 ? 16 : 0; if (n == 0) return none; } else { n = Math.Min(n, m.u8(sw + 0x364) != 0 ? 32 : 16); if (at % n != 0) return none; }          // MscGetMaximumVectorSize 1004f480
        long number = T switch { 0x1001 => n == 16 ? 0x30f : 0x83b, 0x1002 => n == 16 ? 0x30e : 0x83c, 0x1004 => n == 16 ? 0x30d : 0x83d, 0x1008 => n == 16 ? 0x546 : 0x83e, 0x5004 => n == 16 ? 0x1fe : 0x83a, 0x5008 => n == 16 ? 0x2ad : 0x839, _ => 0 }; if (number == 0) return none;
        long V = (T >> 12 != 5 ? 0xe000 : T == 0x5004 ? 0xc000 : 0xd000) | n; var y = row(m, x, b, T, at, at + n); if (y.no) return none; m.hit("constants as a vector");
        var s = m.temp(V); var t = m.reg(V, s); m.w32(t.p + 0x28, s.p); var i = m.make(0x12, 0x553, V); i.bd = 1; m.w16(i.p + 0x48, number); i.dst = m.use(t); i.line = m.line; i.after(y); s.def = i;
        m.ins(0x510, V, place(m, m.part(v, 0, V, n), V), none, t).after(i);
        for (long k = n / x.size; k > 0; k--) {
            var r = m.temp(T); var o = m.reg(T, r); m.w32(o.p + 0x28, r.p); y.replaceDst(y.dst, o); r.def = y; y.op = 0x50d; y.src.type = T; y.type = T; i.append(o); x = y; y = y.prev;
        }
        return x;
    }
    static Tu place(Mem m, Sy v, long type) { var a = m.make(2, m.glob(0x100025b8 + 4 * v.cls), type); a.sym = v; return a; }
    /// <summary>RdrConstantVectorInitHelper 101a6760: the last of the assignments that fill the bytes from `at` to `end`, one right behind the other</summary>
    static Tu row(Mem m, Tu x, Sy b, long T, long at, long end) {
        var last = m.tu(0);
        for (; !x.no; x = x.next) {
            if (at >= end) return last; if (!x.instr) break; if (x.op == 0x50d) return zeros(m, x, b, T, at, end);
            if (x.op != 0x510 || x.dst.kind != 2 || x.src.kind is not (7 or 8) || x.dst.sym.@base != b || x.type != T || x.dst.sym.off != at) break; at += T & 0xfff; last = x;
        }
        return m.tu(0);
    }
    /// <summary>RdrRevertZeroInit 101a6810: a memset with 0 for the rest becomes single assignments again</summary>
    static Tu zeros(Mem m, Tu x, Sy b, long T, long at, long end) {
        var none = m.tu(0); if (x.dst.def.no) return none; var u = x.user(); if (u.no || u.op != 0x553 || m.u16(u.p + 0x48) != 0xad) return none; var A = u.srcs().Select(a => a.sym.def).ToList();
        Tu p = A[0].src, c = A[1].src, n = A[2].src; if (p.kind is not (3 or 4) || p.sym.@base != b || p.sym.off != at || c.kind != 7 || c.val != 0 || n.kind != 7 || n.val != end - at) return none; m.hit("memset as single constants");
        var last = none; for (; at < end; at += T & 0xfff) {
            var v = m.part(b, at, T, T & 0xfff); Tu zero; if ((T >> 12 & 0x1f) is >= 1 and <= 4) zero = m.num(T, 0); else { zero = m.make(8, 0x4f9, T); for (long i = 0; i < 12; i += 4) m.w32(zero.p + 0x24 + i, m.glob(0x10304dc0 + i)); }
            last = m.ins(0x510, T, place(m, v, v.type), x, zero);
        }
        foreach (var a in A) a.remove(); u.remove(); return last;
    }
}

/// <summary>from the end of the global optimizer to the new alias sets (ItfFuncInterf2 100ddd30), the first part of dop2_PreLowerGlobalOpts 1004ef00 behind GlobalOptimize: every model works on what the last one left</summary>
public static class ChainToAlias {
    public const long at = 0x1009a970; public const string until = "ItfFuncInterf2"; public const bool chain = true;
    public static void run(Mem m) {
        if (m.T(0x123f4) != 0) throw new NotImplementedException("managed code"); m.line = 0; OpeqBitAssigns.run(m); m.line = 0; new Expr(m) { mode = 2 }.all(); m.line = 0; long f = m.u32(m.func);
        if (MscGlobalCtorOpt.allowed(m) && MscGlobalCtorOpt.gone(m)) throw new NoCode();
        for (var x = m.first.next; x != m.last;) { var nx = x.next; if (x.instr && x.op == 0x510 && RdrConstantVectorInitToIntrin.one(m, x) is { no: false } y) nx = y; x = nx; }
    }
}
/// <summary>from the new alias sets to the end of dop2_PreLowerGlobalOpts 1004ef00, what Lower begins with</summary>
public static class ChainToLower {
    public const long at = 0x100de7e0; public const string until = "InlCollectInfo"; public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) {
        void step(Action<Mem> pass) { m.line = 0; pass(m); m.line = 0; }
        step(GrgIdentifyCandidates.run); step(Opeq.run); step(SizeOpt.run); step(Mul2Shift.run); step(MscConvertVolatileOps.run); m.w32(m.tls + 0xdd44, 1); step(AddrModes.run); step(q => { while (FgDoEarlyLateFlowOptsOnce.once(q) != 0) { } }); step(MscBuildQuestion.run);
    }
}
