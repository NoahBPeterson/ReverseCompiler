using System;
using System.Linq;
namespace model;

/// <summary>VECT_CgTranslateToMachineDependent 10097700: the sum of the lanes of a vector (intrinsic 0xc09, left behind a loop with vectors) is written with instructions the machine has (VECT_CgMdTranslateReduce 10176ac0)</summary>
public static class VECT_CgTranslateToMachineDependent {
    const long HAND = 0x50d, COPY = 0x510, CONVERT = 0x514;
    public static void run(Mem m) { foreach (var x in m.list().ToList()) if (x.instr && x.kind == 0x12 && m.u16(x.p + 0x48) == 0xc09) sum(m, x); }                                                     // VECT_CgMdTranslationRequired 101a68f0
    static void sum(Mem m, Tu x) {
        Tu hand(long T, Tu o) => m.tmp(HAND, T, x, o).dst; Tu call(long n, long T, params Tu[] src) { var y = m.tmp(0x553, T, x, src); y.kind = 0x12; m.w16(y.p + 0x48, n); return y.dst; }
        long T = x.type; var from = x.src.sym.def; Tu v = from.src, r; long V = v.type;
        Tu reals(long V, Tu v) {
            if ((V >> 12 & 0x1f) == 0xc) {
                m.hit("the sum of four floats"); var a = hand(V, v); var b = hand(V, v); var high = hand(V, call(0x215, V, a, b)); var low = hand(V, v); var all = m.variable(V); var y = m.ins(0x553, V, all, x, high, low); y.kind = 0x12; m.w16(y.p + 0x48, 0x1b7);
                var c = hand(V, m.copy(all)); var d = hand(V, m.copy(all)); var how = hand(0x2004, m.num(0x2004, 0xf5)); var second = call(0x1ea, V, c, d, how); var first = hand(V, m.copy(all)); return call(0x1b6, V, first, hand(V, second));
            }
            m.hit("the sum of two doubles"); var whole = hand(V, v); var left = hand(V, v); var right = hand(V, v); return call(0x25a, V, whole, hand(V, call(0x2a0, V, left, right)));             // 102556b0
        }
        switch (V) {
            case 0xc010 or 0xd010: r = reals(V, v); break;
            case 0xc020 or 0xd020: {                                                                                                                                                                   // VECT_CgMdTranslateReduce256 10254700: each half gets its own sum, then both are added
                m.hit("the sum of a vector of 32 bytes"); long H = V & 0x1f000 | 16, I = m.glob(0x103fa87c), E = V == 0xd020 ? m.glob(0x103f38dc) : m.glob(0x103f38e0); int isa = 0;
                Tu half(Tu o) { var h = m.variable(H); m.ins(CONVERT, H, h, x, o); return reals(H, m.copy(h)); }
                var low = half(v); var a = hand(V, v); var b = hand(V, v); var upper = call(V == 0xc020 ? 0x7f5 : 0x7f6, V, a, b, hand(I, m.num(I, 1))); var high = half(upper);
                var one = hand(H, low); var two = hand(H, high); r = call(Vectorize.find(0x52c, E, E, 128, ref isa), H, one, two); break;
            }
            case 0xe010: {                                                                                                                                                                             // 10175ea0
                m.hit($"the sum of integers of {T & 0xfff}"); long I = m.glob(0x103fa87c); int size = (int)(T & 0xfff);
                for (int half = 8; half >= size; half /= 2) {
                    var whole = hand(V, v); var count = hand(I, m.num(I, half)); var upper = call(0x2e6, V, whole, count); if (Ssa.once(v)) GoptRebuildHashTable.plain(m, v.sym.def);                       // Tuple::ChangeSDSUtoSDMU
                    whole = hand(V, v); upper = hand(V, upper); int isa = 0; v = call(Vectorize.find(0x52c, T, T, 128, ref isa), V, whole, upper);
                }
                if (size is 4 or 8) r = call(size == 4 ? 0x2f7 : 0x75b, T, hand(V, v)); else { var low = m.make(2, 0x4fc, T); low.sym = m.part(v.sym, 0, T, size); r = m.tmp(COPY, T, x, low).dst; GoptRebuildHashTable.plain(m, v.sym.def); }
                break;
            }
            default: throw new NotImplementedException($"the sum of a vector of type {V:x}");                                                                                                          // no other vectors are made
        }
        var o = x.dst; bool once = Ssa.once(o); var z = m.ins(COPY, T, o, x, r); if (once) o.sym.def = z; from.remove(); x.remove();
    }
}
