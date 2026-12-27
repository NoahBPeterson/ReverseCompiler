using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>PpSsaIntExtractToStore 1019dfa0 (19b.43): a value on its way from a vector register to memory does not go through a general one</summary>
public static class PpSsaIntExtractToStore {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, d = x.dst; if (a.kind != 1 || a.phys.no || !(a.phys.id is >= 0x70 and < 0x80 or >= 0x90 and < 0xa0 or >= 0xa0 and < 0x160) || !Peep.physical(d) || !Adds.usable(d) || !Adds.whole(d) || Uses.count(d) != 1) return null; var (o, u) = Uses.of(d).First();
        if (!Peep.move(u) || u.src != o || u.dst.kind is not (6 or 2) || Peep.changed(x.next, u, a) || !Peep.reaches(a, x, u)) return null; long op = x.op, size = op switch { 0x250 or 0x375 => 1, 0x1b2 or 0x378 => 2, 0x13e or 0x328 or 0x251 or 0x376 => 4, _ => 8 };
        if (size == 2) { if (m.u8(m.T(0x850) + 0x363) == 0) return null; if (op == 0x378) op = 0x379; } if (Tests.size(u.dst) != size || d.phys.off != o.phys.off) return null; m.hit("late: a value goes from the vector register to memory at once"); var next = u.next;
        foreach (var s in new[] { a, a.next }) if (!s.no) { Uses.remove(u); u.append(Peep.twin(s)); Uses.add(u); } Uses.without(u, u.src); u.op = m.vex(op); return next;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>SsaPeepIterations 10076bf0 (19a.10): at most four rounds from the last instruction back to the first, every instruction asks its peepholes until one of them changes something</summary>
public static class SsaPeepIterations {
    public static void run(Mem m) {
        for (int round = 0; round < 4; round++) {
            bool some = false; Tu first = m.blocks().First().first, x = m.blocks().Last().end.prev;
            while (x != first) { var following = x.prev; if (x.instr) { Load.line(m, x.line); if (ask(x, round) is { } next) { some = true; if (!next.no) following = next; } } x = following; }
            if (!some) return; m.hit($"late: round {round + 1} changed something");
        }
    }
    static Tu? ask(Tu x, int round) {
        bool move = Peep.move(x); Tu? r;
        if (round == 0 && move && x.dst.kind == 1 && x.src.kind == 6 && (r = PpSsaIndirLoad.go(x)) is not null) return r; if (round == 0 && move && x.src.kind == 1 && x.dst.kind == 6 && (r = PpSsaIndirLoad.store(x)) is not null) return r;
        if (move && x.dst.kind == 1 && x.src.kind == 1 && (r = PpSsaRegCopy.go(x)) is not null) return r; if ((r = PpSsaForwardHighZero.go(x)) is not null) return r; if ((Tests.signed(x) || Tests.zeroed(x)) && (r = PpSsaSignZeroExtendProp.go(x)) is not null) return r;
        return x.op switch {
            0x114 => PpSsaLea.go(x) ?? PpSsaTryRewriteLea.go(x) ?? PpSsaSplitComplexLea.go(x) ?? PpSsaRetargetAddImmed.go(x) ?? PpSsaHoistAddImmed.go(x),
            0x13b => PpSsaMov.go(x) ?? PpSsaMovIndir.go(x) ?? (x.src.kind == 1 && x.dst.kind is 2 or 6 ? PpSsaFoldMemOpEq.go(x) : null) ?? PpSsaTryRemoveMOV.go(x) ?? PpSsaMoveUseUp.go(x) ?? PpSsaMovMinusOne.go(x, true) ?? PpSsaMovMinusOne.go(x, false) ?? PpSsaALUToLea.go(x) ?? swap(x),
            0x13c or 0x13d or 0x142 or 0x143 or 0x148 or 0x149 or 0x154 or 0x159 or 0x15e or 0x15f or 0x326 or 0x327 or 0x32a or 0x32b or 0x33e or 0x342 or 0x344 or 0x345 => PpSsaMovIndir.go(x) ?? PpSsaTryRemoveMOV.go(x),
            0x32 => PpSsaCmp.go(x) ?? PpSsaExtraCompare.go(x) ?? PpSsaLengthenCompare.go(x), 0x2a4 => PpSsaTest.go(x) ?? PpSsaSrcTest.go(x) ?? PpSsaExtraCompare.go(x),
            3 => PpSsaAddReg.go(x) ?? sum(x), 0x75 or 0xf7 or 0x29e => sum(x),
            0x15c or 0x15d => PpSsaTrySignExtendA.go(x) ?? PpSsaSignExtend.go(x), 0x15b => PpSsaSignExtend.go(x) ?? (x.op == 0x15b && Tests.size(x.dst) == 2 ? PpSsaExtendByteToWord.go(x) : null),
            0x161 => PpSsaMov.go(x) ?? PpSsaMovzxd.go(x) ?? PpSsaMoveUseUp.go(x) ?? PpSsaTryRemoveMOV.go(x) ?? PpSsaMOVZX.go(x), 0x160 or 0x162 => PpSsaMOVZX.go(x) ?? (x.op == 0x160 && Tests.size(x.dst) == 2 ? PpSsaExtendByteToWord.go(x) : null),
            0x21a => PpSsaSar.go(x), 0x288 => PpSsaShl.go(x) ?? PpSsaFoldShl.go(x), 0x13e or 0x151 or 0x1b2 or 0x250 or 0x251 or 0x252 or 0x328 or 0x33c or 0x375 or 0x376 or 0x377 or 0x378 => PpSsaIntExtractToStore.go(x),
            0x2b6 or 0x2b7 or 0x3e8 or 0x3e9 => PpSsaXOR.go(x), 0x126 or 0x2b2 => PpSsaXADD.go(x), 0x12 => PpSsaRemoveMovSxdBeforeBt.go(x), 0x200 or 0x203 or 0x215 or 0x216 => PpSsaExtendRotateCFlags.go(x),
            4 or 5 or 0x77 or 0x78 or 0x164 or 0x165 or 0x29f or 0x2a0 or 0x2d6 or 0x2d7 or 0x309 or 0x30a or 0x347 or 0x348 or 0x3dc or 0x3dd => PpSsaPackedFloatOp.go(x),
            0x28c or 0x28d or 0x2a8 or 0x2aa or 0x370 or 0x3d5 or 0x3d6 or 0x3e4 or 0x3e6 => PpSsaShuffleToScalar.go(x) ?? PpSsaShuffleToBroadcast.go(x) ?? PpSsaShuffleToBlend.go(x), 0x145 or 0x146 or 0x247 or 0x310 or 0x32d or 0x32e or 0x32f or 0x330 or 0x315 or 0x4c3 or 0x226 or 0x227 or 0x22b or 0x22c or 0x22d or 0x22e => Extract.go(x),
            _ => null
        };
    }
    static Tu? swap(Tu x) { PpSsaSwapMovs.go(x); return null; }
    static Tu? sum(Tu x) => PpSsaAddImmed.go(x) ?? PpSsaALUToLea.go(x) ?? PpSsaMovAddToLea.go(x) ?? (x.op == 0x29e ? PpSsaSubToCmp.go(x) : null) ?? PpSsaRetargetAddImmed.go(x) ?? PpSsaHoistAddImmed.go(x);
}
