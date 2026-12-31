using System; using System.Linq; using System.Collections.Generic; using U = System.UInt128;

/// <summary>rcrun: which decisions of the passes in front of the register allocator differ?  Differing lines and differing operations are full of what the allocator makes of one wrong decision: copies, places of the frame, constants made again, the form of an instruction.
/// Here two codes are compared by what they calculate: every instruction has a signature, the values it produced in all runs, one after the other, and instructions of one kind with one signature belong together.  What is left over on either side was decided in front of the allocator: a calculation the
/// text does not have or shares, another order of a sum, a value read again or kept, another width, another way of the control.  Left out: copies between registers, places of the frame, constants, addresses of the frame.
/// A load counts as a load whether it stands alone or inside another instruction, and `lea` counts like `add`</summary>
public static partial class rcrun {
    const byte WHOLE = 1, FLOAT = 2, VECTOR = 3, WIDTH = 4, SELECT = 5, SETCC = 6, COMPARING = 7, JUMP = 8, CALLS = 9, LOAD = 10, STORE = 11, HELD = 12, HOLD = 13; const int KEPT = 12, SHORT = 6000;
    /// <summary>what is noted of one instruction: a load of a place outside the frame, its result, a store outside the frame</summary>
    public sealed class Probe { internal byte kind; internal Place a, b; internal bool pair, zero, scalar, wide, loads, stores; internal Place from, to; internal ulong pc; }
    static readonly HashSet<string> NUMBERS = new("add sub imul mul div idiv and or xor shl sal sar shr neg not inc dec sbb adc bts btr btc rol ror lea xadd".Split(' ')), WIDTHS = new("movsxd movzx movsx cvtsi2ss cvttss2si cvtss2sd cvtsd2ss cvtdq2ps cvttps2dq cvtps2pd cvtpd2ps cvtsi2sd cvttsd2si".Split(' '));
    static readonly HashSet<string> LANES = new("shufps unpcklps unpckhps movhlps movlhps andps andnps orps xorps pshufd pand pandn por pxor movmskps punpckldq punpckhdq punpcklqdq packssdw psrldq pslldq pinsrw pextrw".Split(' '));
    static Probe? probe(rcfn.Ins i, ulong next) {
        string mn = i.mn; if (i.rep || mn is "push" or "pop" or "ret" or "nop" or "leave" || mn.StartsWith("prefetch") || i.ops.Any(o => o.k == "r" && o.reg == "rsp") && mn is "add" or "sub" or "mov") return null; ulong pc = next - (ulong)i.size; if (mn == "jmp") return null; if (mn == "call") return new() { kind = CALLS, pc = pc }; if (mn[0] == 'j') return new() { kind = JUMP, pc = pc };
        if (i.ops.Count == 0) return null; Place[] O; try { O = i.ops.Select(o => place(o, next)).ToArray(); } catch (Exception e) when (e is not SystemExit) { return null; } var q = new Probe { pc = pc, a = O[0] }; if (O.Length > 1) q.b = O[1]; bool vec = O.Any(o => o.xmm);
        for (int k = 0; k < O.Length; k++) if (O[k].a is not null && mn != "lea") { if (k > 0 || !(mn.StartsWith("mov") || mn.StartsWith("set"))) (q.loads, q.from) = (true, O[k]); if (k == 0 && !(mn is "cmp" or "test" or "ucomiss" or "comiss" or "ucomisd" or "comisd" or "bt")) (q.stores, q.to) = (true, O[k]); }
        if (mn is "cmp" or "test" or "ucomiss" or "comiss" or "ucomisd" or "comisd") { q.kind = COMPARING; q.pair = true; q.zero = mn == "test" && i.ops[0].k == "r" && i.ops[1].k == "r" && i.ops[0].reg == i.ops[1].reg; }
        else if (mn is "xor" or "xorps" or "pxor" or "sub" && i.ops.Count == 2 && i.ops[0].k == "r" && i.ops[1].k == "r" && i.ops[0].reg == i.ops[1].reg) { }                                          // a zero is a constant
        else if (mn.StartsWith("cmov")) q.kind = SELECT; else if (mn.StartsWith("set")) q.kind = SETCC; else if (NUMBERS.Contains(mn)) q.kind = WHOLE; else if (WIDTHS.Contains(mn)) q.kind = WIDTH;
        else if (vec && (LANES.Contains(mn) || SHIFT.IsMatch(mn) || PACKED.IsMatch(mn) || UNPACK.IsMatch(mn) || mn.EndsWith("ps") && !mn.StartsWith("mov"))) q.kind = VECTOR; else if (vec && !mn.StartsWith("mov")) q.kind = FLOAT;
        q.scalar = vec && O[0].xmm && (mn.EndsWith("ss") || mn.EndsWith("sd") || mn.StartsWith("cvt") && !mn.Contains("ps") && !mn.Contains("dq")); q.wide = mn.EndsWith("sd"); return q.kind == 0 && !q.loads && !q.stores ? null : q;
    }
    /// <summary>signature of every instruction met in the runs so far: kind and hash of what it produced</summary>
    internal sealed class Trace {
        readonly Dictionary<ulong, (byte kind, ulong hash, int n)> S = new(); int seed;
        void note(ulong at, byte kind, ulong x, ulong y) { ulong id = at * 4 + (kind is LOAD or HELD ? 1u : kind is STORE or HOLD ? 2u : 0u); if (!S.TryGetValue(id, out var v)) v = (kind, 0x9e3779b97f4a7c15, 0); if (v.n >> 8 != seed) v.n = seed << 8; if ((v.n & 255) >= KEPT) { S[id] = v; return; } unchecked { v.hash = mix(v.hash ^ mix(x + 0x51ed270b * (ulong)(seed + 1)) + 31 * mix(y ^ 0xabcdef)); } v.n++; S[id] = v; }
        Part[] own = [];
        /// <summary>an address of the frame is one of the frame, an address of a constant is what stands there</summary>
        ulong plain(ulong v) { if (frame(v)) return 0xf7a3e; if (v >> 28 is < 0x14 or > 0x17) return v; foreach (var q in own) if (q.lo <= v && v < q.hi) return mix(word(q.data, v - q.lo)); foreach (var q in program()) if (q.lo <= v && v < q.hi) return mix(word(q.data, v - q.lo)); return v; }
        ulong value(Mach m, Probe p) { if (p.a.xmm) { U v = p.a.gx(m); return p.scalar ? (ulong)(v & (p.wide ? LOW : (U)0xffffffff)) : (ulong)(v & LOW) ^ mix((ulong)(v >> 64)); } return plain(p.a.g(m)); }
        /// <summary>one run of the code; own: the constants of this code, places there are no loads</summary>
        internal void run(Code code, Mach m, Part[] own, int seed) {
            this.seed = seed + 1; this.own = own; bool fixedplace(ulong a) { if (frame(a)) return true; foreach (var q in own) if (q.lo <= a && a < q.hi) return true; foreach (var q in program()) if (q.lo <= a && a < q.hi) return true; return false; }
            m.start(code); ulong pc = code.at; int n = 0; try {
                while (n < SHORT) {
                    var i = code.get(pc); var p = i.see; ulong to = 0; if (p is not null) {
                        if (p.loads) { ulong a = p.from.a!(m); ulong v = p.from.n > 8 ? (ulong)(p.from.gx(m) & LOW) : p.from.g(m); if (frame(a)) note(p.pc, HELD, plain(v), 0); else if (!fixedplace(a)) note(p.pc, LOAD, a, v); }
                        if (p.pair) { ulong x = p.a.xmm || p.b.xmm ? (ulong)(p.a.gx(m) & 0xffffffff) : plain(p.a.g(m)), y = p.zero ? 0 : p.b.xmm || p.a.xmm ? (ulong)(p.b.gx(m) & 0xffffffff) : plain(p.b.g(m)); note(p.pc, p.kind, x, y); } else if (p.kind is JUMP or CALLS) note(p.pc, p.kind, 0, 0); if (p.stores) to = p.to.a!(m);
                    }
                    ulong t = i.f(m); if (p is not null && !p.pair) {
                        if (p.stores) { ulong v = p.to.n > 8 ? (ulong)(p.to.gx(m) & LOW) : plain(p.to.g(m)); if (frame(to)) note(p.pc, HOLD, v, 0); else note(p.pc, STORE, to, v); }
                        if (p.kind is > 0 and not JUMP and not CALLS) { if (p.a.a is null) { if (p.a.xmm || !frame(p.a.g(m))) note(p.pc, p.kind, value(m, p), 0); } else if (!frame(to)) note(p.pc, p.kind, plain(p.a.g(m)), 0); }
                    }
                    pc = t == 0 ? i.next : t; n++;
                }
            } catch (Halt) { }
        }
        internal Dictionary<(byte, ulong), int> all() { var D = new Dictionary<(byte, ulong), int>(); foreach (var (_, v) in S) D[(v.kind, v.hash)] = D.GetValueOrDefault((v.kind, v.hash)) + 1; return D; }
    }
    public sealed partial class Against {
        Dictionary<(byte, ulong), int>? want; const int INPUTS = 24;
        /// <summary>how many instructions only one of the two codes has, copies, frame and constants left out; held: loads and stores of the frame, by the value (objects that live in memory, and what the allocator puts there); -1: no answer</summary>
        public (long early, long held) early(rccoff.Obj o, string name) {
            try {
                if (want is null) { var P = new Trace(); foreach (int s in Enumerable.Range(0, INPUTS)) P.run(code, new Mach([], (ulong)s, protos), [], s); want = P.all(); }
                if (linked(o, name) is not { } L) return (-1, 0); var Q = new Trace(); foreach (int s in Enumerable.Range(0, INPUTS)) Q.run(L.code, new Mach(L.own, (ulong)s, protos), L.own, s); var have = Q.all();
                long d = 0, h = 0; foreach (var (k, c) in want) { int x = Math.Abs(c - have.GetValueOrDefault(k)); if (k.Item1 >= HELD) h += x; else d += x; } foreach (var (k, c) in have) if (!want.ContainsKey(k)) { if (k.Item1 >= HELD) h += c; else d += c; } return (d, h);
            } catch (Unknown e) { why = e.Message; return (-1, 0); }
        }
    }
}
