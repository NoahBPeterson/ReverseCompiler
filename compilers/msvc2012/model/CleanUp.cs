namespace model;

/// <summary>GoptCleanUp 100a3260, the last pass of the global optimizer: the list is made ready for the passes that know the machine. Operands take the type of their instruction, a select never sets a variable directly, a division and the
/// remainder next to it become one instruction</summary>
public static class GoptCleanUp {
    const long COPY = 0x510, KEPT = 0x511, CONVERT = 0x514, VIEW = 0x51d, SHL = 0x530, SHR = 0x537, DIV = 0x534, MOD = 0x535, BOTH = 0x536, NOTHING = 0x577, INTRINSIC = 0x553, INLOOP = 0x20000;
    static long K(long t) => t >> 12 & 0x1f; static bool named(Tu a) => a.kind is 1 or 2; static bool single(Tu a) => named(a) && !a.sym.def.no; static long number(Tu x) => x.m.u16(x.p + 0x48);
    /// <summary>IsShiftOp 100a42c0</summary>
    static bool shift(Tu x) => x.op is SHL or SHR || x.op == INTRINSIC && number(x) is >= 0xe9 and <= 0xeb;
    public static void run(Mem m) {
        m.w32(m.tls + 0xde6c, 0); bool again = false; long f = m.func;
        for (var x = m.first.next; !x.no && x != m.last;) {
            var next = x.next; m.line = x.line;
            if (x.op is COPY or KEPT) {
                if (x.dst.cmp(x.src) == 0 && !x.effect(true)) { m.hit("1 a copy into itself"); GoptRebuildHashTable.unlist(m, x); x.remove(); x = next; continue; }
                if (K(x.type) is 6 or 7) { bool vol = x.srcs().Concat(x.dsts()).Any(a => a.isvolatile); x.kind = 0xd; x.op = vol ? 0x527 : 0x525; m.hit("1 a copy of an object"); } else if (m.T(0x1073c) != 0) throw new NotImplementedException("GoptCleanUp 102a1803, profiling");
            }
            if (x.instr) {
                bool ordinary = x.kind == 0xc && x.op != CONVERT; var count = shift(x) ? x.src.next : m.tu(0);
                foreach (var a in x.srcs().ToList()) {
                    a.fl &= ~(long)INLOOP; bool takes = ordinary && a != count;
                    if (a.kind == 7) { long t = takes ? x.type : a.type; a.val = Expr.fix(t, a.val); a.type = a.type & ~0x1ffffL | t & 0x1ffff; } else if (a.kind is 5 or 6) { if (takes) a.type = a.type & ~0x1f000L | x.type & 0x1f000; } else if (named(a)) {
                        var v = a.sym; long t = a.type; if (takes && (a.fl & 0x80) == 0 && x.op != VIEW) { t = x.type; a.type = a.type & ~0x1ffffL | t & 0x1ffff; }
                        if (a.kind == 1 && !a.phys.no && v.cls == 3 && !v.def.no && a.phys.cls != 1 && (a.type & 0xfff) < a.phys.size && m.T(0xdcd8) != 0) { m.hit("2 a register that is read in part"); var c = m.tmp(CONVERT, a.type, x, v.def.dst); x.replace(a, c.dst); }
                        if (!Leaves.compatible(m, v.type, t)) { m.hit("2 a variable read with another type"); a.sym = m.part(v, 0, t, t & 0xfff); }
                    }
                }
                foreach (var d in x.dsts()) { d.fl &= ~(long)INLOOP; if (d.kind == 2 && m.u32(d.sym.p + 0x1c) != 0 && !Leaves.compatible(m, d.sym.type, d.type)) { m.hit("2 a value set with another type"); d.sym = m.part(d.sym, 0, d.type, d.type & 0xfff); } }
            }
            if (x.op == NOTHING && K(x.type) == 5 && !x.src.no && single(x.src) && x.src.sym.def is { op: COPY } D) {                    // 102a1872
                m.hit("3 a real value that ends"); var c = D.src; long t = c.type & 0xfffe2fff | 0x2000; if (c.kind == 2) c.sym = m.part(c.sym, 0, t, t & 0xfff); c.type = t; var y = m.tmp(COPY, t, x, c); x.replace(x.src, y.dst); x.type = t; GoptRebuildHashTable.unlist(m, D); D.remove();
            }
            if (m.glob(0x103e5f30) != 0 && m.T(0xdd00) == 0 && x.kind == 0x12 && number(x) == 0xba4) { x.kind = 0xe; x.op = 0x545; }
            if (x.kind == 0x10 && !x.dst.no && !single(x.dst)) {
                m.hit("5 a select that sets a variable"); var d = x.dst; var t = m.temp(d.type); var r = m.reg(d.type, t); m.w32(r.p + 0x28, t.p); var c = m.ins(COPY, d.type, d, m.tu(0), r); c.after(x); x.replaceDst(d, r); t.def = x; if ((m.u8(x.p + 0xd) & 0x80) != 0) t.ba |= 0x40; next = c;
            }
            if (x.kind == 0x12) switch (number(x)) {
                    case 0xac or 0xad: {
                            bool stays = false; long T = m.glob(0x103e790c); if (x.srcs().FirstOrDefault(a => a.kind == 7) is { } c) { T = c.val & 0xffffffff; stays = (c.fl & 0x2000) != 0; x.drop(c); }
                            if (!stays) { if (number(x) == 0xad) m.w8(x.p + 0x4b, 1); m.w16(x.p + 0x48, number(x) == 0xac ? 0x96 : 0x97); block(m, x, T); } else m.hit("6 a block intrinsic that stays"); break;
                        }
                    case 0xd8: again = true; break;
                }
            if (m.T(0x123f4) == 0 && x.next is { no: false } n && (x.op == MOD && n.op == DIV || x.op == DIV && n.op == MOD) && x.type == n.type && x.src.cmp(n.src) == 0 && x.src.next.cmp(n.src.next) == 0) {
                m.hit("7 one division for both"); var (q, r) = x.op == DIV ? (x.dst, n.dst) : (n.dst, x.dst); foreach (var d in new[] { q, r }) if (!single(d)) d.sym.bb |= 4; else GoptRebuildHashTable.plain(m, d.sym.def);
                x.op = BOTH; x.dst = q; q.next = r; r.next = m.tu(0); next = n.next; n.dst = m.tu(0); n.remove();
            }
            x = next;
        }
        if (!again) m.w32(f + 0xe4, m.u32(f + 0xe4) & 0xffffefff);
    }
    /// <summary>MscHandleBlockIntrinsic 1016dba0 (native code): the fill (0x97) or move (0x96) a loop has become gets elements of 1, 2, 4 or 8 bytes and its length in elements (x+0x40). Elements of another size: a fill writes the first one
    /// itself and becomes a move from the start of the block to the second element, whose copies then run through the whole block; reals are filled as integers</summary>
    static void block(Mem m, Tu x, long T) {
        long P = m.T(0xdca0), I = m.glob(0x103e8168), n = T & 0xfff; bool fill = number(x) == 0x97; var S = x.srcs().ToList(); Tu A = S[0].sym.def, V = S[1].sym.def, C = S[2].sym.def; long al = 1 + log(S[3].sym.def.src.val & 0xffffffff);
        static long log(long v) { long k = 0; while ((v >>= 1) != 0) k++; return k; }
        void shared(Tu a) { if (a.kind == 1 && m.u32(a.p + 0x28) != 0 && a.sym.cls == 3 && !a.sym.def.no) GoptRebuildHashTable.plain(m, a.sym.def); }
        void value(long t) { foreach (var a in new[] { V.dst, x.src.next }) m.recast(a, t); V.type = t; foreach (var a in new[] { V.dst, x.src.next }) m.w32(a.p + 0x28, a.sym.p); }
        if (fill && K(T) == 5 && V.src.kind == 8 && n is 4 or 8) {                                                                              // 1016dd3c
            m.hit("6 a fill with a real constant"); long bits = m.i64(V.src.p + 0x24), t = n == 4 ? I : m.glob(0x103e8194); if (n == 4) bits = BitConverter.SingleToUInt32Bits((float)BitConverter.Int64BitsToDouble(bits)); V.replace(V.src, m.num(t, bits)); value(t);
        }
        if (n <= 0 || (n & n - 1) != 0 || n > 8) {                                                                                                // 1016df46
            if (fill) {
                m.hit("6 a fill with elements of another size"); if (n < 8) m.w8(x.p + 0x4a, 1); shared(A.src); var a = A.src; Tu to;
                if (a.kind is 1 or 2) { to = m.ea(6, 0x4fe, T, m.sy(0), a, m.tu(0), 0, 1); to.aset = m.u32(x.dst.p + 0x24); m.w8(to.p + 0x3c, al); } else if (a.kind == 7) { to = m.ea(6, 0x504, T, m.sy(0), m.tu(0), m.tu(0), a.val, 1); to.aset = m.u32(x.dst.p + 0x24); m.w8(to.p + 0x3c, al); }
                else { to = m.make(2, a.op, T); to.sym = m.part(a.sym, 0, T, n); }
                var one = m.ins(K(T) is 6 or 7 ? 0x525 : COPY, T, to, x, V.src); if (K(T) is 6 or 7) one.kind = 0xd;
                var second = m.tmp(0x52c, P, A, a, m.num(P, n)); V.replace(V.src, a); value(P); A.replace(A.src, second.dst);
                if (V.op == 0x524) { var y = m.ins(0x50d, V.type, V.dst, V, V.src); if (y.dst.kind == 1 && !y.dst.sym.def.no) y.dst.sym.def = y; V.remove(); V = y; }
                x.append(x.dst); m.w16(x.p + 0x48, 0x96); fill = false; C.replace(C.src, m.tmp(0x52d, C.type, C, C.src, m.num(I, n)).dst);
            }
            for (long k = 8; k > 0; k >>= 1) if (n % k == 0) { n = k; break; }
        }
        if (fill && (K(V.type) == 5 || K(V.type) is 1 or 2 && n != (V.type & 0xfff))) { m.hit("6 a fill with a value of another type"); shared(V.src); long t = 0x1000 | n; m.recast(V.src, t); value(t); }   // 1016de5e
        if (n > 1) {
            if ((n & n - 1) == 0 && C.src.kind is 1 or 2 && C.src.sym.def is { no: false, op: SHL } D && D.src.next.kind == 7 && D.src.next.val == log(n)) { m.hit("6 a length whose factor goes"); var r = m.copy(D.src); D.remove(); C.replace(C.src, r); }
            else { m.hit("6 a length in elements"); C.replace(C.src, m.tmp(DIV, C.type, C, C.src, m.num(I, n)).dst); }
        }
        m.w16(x.p + 0x40, n);
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        if (a.u32(a.func + 0xe4) != b.u32(b.func + 0xe4)) yield return $"function +e4: model {a.u32(a.func + 0xe4):x}, real {b.u32(b.func + 0xe4):x}";
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) foreach (var (s, t) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) {
                    if (s.type != t.type) yield return $"type of {s} in {x.op:x} line {x.line}: model {s.type:x}, real {t.type:x}"; if (s.leaf && (s.fl & 0x2ffff) != (t.fl & 0x2ffff)) yield return $"flags of {s} in {x.op:x} line {x.line}: model {s.fl:x}, real {t.fl:x}";
                    if (named(s) && named(t) && (s.sym.id != t.sym.id || s.sym.bb != t.sym.bb || s.sym.ba != t.sym.ba)) yield return $"variable of {s} in {x.op:x}: model {s.sym.id} {s.sym.ba:x} {s.sym.bb:x}, real {t.sym.id} {t.sym.ba:x} {t.sym.bb:x}";
                }
    }
}

/// <summary>GoptTermFunc 1009b6a0 with HshTerm 10185270: the table of values is given back; no operand and no instruction knows its value any more</summary>
public static class GoptTermFunc {
    public static void run(Mem m) {
        m.w32(m.tls + 0x114c8, 0); m.w32(m.tls + 0xdd3c, 0); m.w32(m.tls + 0xdd40, 1); m.w32(m.tls + 0xde7c, 0);
        foreach (var x in m.list()) if (x.instr) { foreach (var a in x.srcs().Concat(x.dsts())) if (a.kind is 5 or 6) m.w32(a.p + 0x24, 0); m.w32(x.p + 0x2c, 0); }
        for (long b = 0; b < 101; b++) for (long e = m.T(0xe0f0 + b * 4); e != 0; e = m.u32(e)) m.w32(m.u32(e + 0x10) + 0x1c, 0);
        m.w32(m.tls + 0xeabc, 0); m.w32(m.tls + 0xeac0, 0);
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (long f in new[] { 0x114c8L, 0xdd3c, 0xdd40, 0xde7c, 0xeabc, 0xeac0 }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}: model {a.T(f):x}, real {b.T(f):x}";
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr && a.u32(x.p + 0x2c) != b.u32(y.p + 0x2c)) yield return $"{x.op:x} still knows its value";
        foreach (var (s, t) in a.symbols().Zip(b.symbols())) if (s.cls != 0x10 && a.u32(s.p + 0x1c) != 0 != (b.u32(t.p + 0x1c) != 0)) yield return $"entry of variable {s.id}: real {b.u32(t.p + 0x1c):x}";
    }
}
