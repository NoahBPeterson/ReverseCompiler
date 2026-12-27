namespace model;

public sealed partial class Expr {
    /// <summary>OptFinalPeeps 10074590: sums get their subtractions back. `a + -b` is `a - b`; the first operand that carries no sign goes to the front; `a + b + -c + d` is `(a + b - c) + d`</summary>
    Tu final(Tu x, Tu up) {
        foreach (var s in x.srcs().ToList()) if (s.instr) final(s, x); if (x.op != ADD) return x;
        Tu prev = none, sum = none, cur = none, nx = x.src;
        while (true) {
            Tu sum0 = sum, older = prev; prev = cur; cur = nx; if (cur.no) break; nx = cur.next; sum = cur; if (x.op != ADD || !sign(cur, x, x.cls == 5 ? 0 : 1)) continue;
            cur = nx; sum = sum0;
            if (prev.no) {
                while (!cur.no && cur.op == NEG) cur = cur.next; if (cur.no) cur = x.src.next;
                cut(x, cur); cur.next = x.src; x.src = cur; if (cur.leaf) cur.fl |= 0x40; nx = x.src.next.next; prev = sum = cur;
            }
            if (older.no && nx.no) { x.op = SUB; cur = prev; prev = older; continue; }
            cur = prev.next; cut(x, cur); var n = node(SUB, x.type, cur);
            if (!older.no) { cut(x, sum); var q = node(ADD, x.type, sum); older.next = sum; sum.next = none; q.src = x.src; sum = q; }
            prev = none; sum.next = n.src; n.src = sum; x.src = n; n.next = nx; sum = cur = n;
        }
        return x.src.next.no ? lift(x, up) : x;
    }
    /// <summary>OptLeftWeightTree 100abf60: the keys of all operands anew, through the whole expression, and the operands of commutative operations by falling keys</summary>
    Tu weigh(Tu x) {
        if (x.src.no) return x;
        foreach (var a in x.srcs()) {
            if (inter(a)) key(a, key(weigh(a.sym.def)));
            else if (a.kind is 5 or 6 && !a.@base.no && inter(a.@base)) key(a, key(weigh(a.@base.sym.def)));
            else if (a.kind is 5 or 6 && !a.index.no && inter(a.index)) key(a, key(weigh(a.index.sym.def)));
            else if (!a.leaf) weigh(a); else key(a, hash(a) & 0xffff | (constant(a) ? 0 : 0x10000));
        }
        foreach (var d in x.dsts()) if (d.kind is 5 or 6) { if (!d.@base.no && inter(d.@base)) key(d, key(weigh(d.@base.sym.def))); else if (!d.index.no && inter(d.index)) key(d, key(weigh(d.index.sym.def))); }
        if (commutes(x.op) || x.kind == 0x12 && (attrs(x) & 0x800000) != 0) order(x, (a, b) => key(b).CompareTo(key(a)));
        key(x, nodekey(x)); return x;
    }

    /// <summary>table Intrin_attrs: low four bits = kind of its operands, 0x800000 = operands may change places, 0x400000 = the second may be calculated first</summary>
    long attrs(Tu x) => m.glob(0x102e7678 + 24 * m.u16(x.p + 0x48));
    static bool two(long op) => op is >= ADD and <= 0x538 and not 0x52f || op is COMPARE or 0x53f or 0x540 || op is >= 0x541 and <= 0x544;
    /// <summary>in front of what stood behind the root (TLS+0xf6e4)</summary>
    void write(Tu x) { var p = place0.prev; x.prev = p; x.next = place0; place0.prev = x; if (!p.no) p.next = x; }
    /// <summary>AttachInstrMemRefRegs 1019b780, AppendSrcInstrMemRefRegs 100bcd90: the registers of memory operands are listed among the sources again, behind everything else</summary>
    void attach(Tu x) {
        var L = x.srcs().Concat(x.dsts()).Where(a => a.kind is 5 or 6).ToList(); foreach (var a in L) a.fl &= ~0x8000L;
        foreach (var a in L) foreach (var r in (Tu[])[a.@base, a.index]) if (!r.no && r.kind != 7 && !x.srcs().Contains(r)) { r.fl |= 0xc0; r.next = none; if (x.src.no) x.src = r; else x.srcs().Last().next = r; }
    }
    /// <summary>OptRebuildSrc 1018d860: an operand is calculated, where it is not simply there</summary>
    Tu operand(Tu a) {
        if (!a.leaf) { var r = rebuild(a); return r.instr ? r.dst : r; } a.fl &= ~0x40L; if (inter(a)) { rebuild(a.sym.def); return a; }
        if (a.kind is 5 or 6) { if (!a.index.no && inter(a.index)) rebuild(a.index.sym.def); if (!a.@base.no && inter(a.@base)) rebuild(a.@base.sym.def); } return a;
    }
    /// <summary>OptRebuildTuples 100a9020: the expression goes back into the list, operands first. Of two operands the one with the larger key is calculated first; the address of a store is calculated after the value. What holds the result comes back</summary>
    Tu rebuild(Tu x) {
        long st = state(x); state(x, 0);
        if (st == 1) {
            attach(x); bool turn = (x.kind == 0xe || x.kind == 0x12 && (attrs(x) & 0xf) is not (1 or 2 or 4 or 6 or 7 or 8)) && ((m.u8(m.T(0x850) + 0x388) & 4) == 0 || x.kind == 0xe && (m.u8(x.p + 0x40) & 0xc) == 0); if (turn) turnround(x); var L = x.srcs().ToList();
            if ((two(x.op) || x.kind == 0x12 && (attrs(x) & 0x400000) != 0) && x.cls != 5 && L.Count > 1 && key(L[1]) > key(L[0])) L = [L[1], L[0], .. L.Skip(2)];
            foreach (var a in L) if (inter(a)) { var r = rebuild(a.sym.def); if (r.leaf) { if (!equiv(a.type, r.type)) retype(r, a.type); swap(x, a, r); } }
            if (turn) turnround(x); write(x); return x;
        }
        Tu goal = x.dst, more = goal.next; goal.fl &= ~0x40L; goal.next = none; if (!more.no) more.fl &= ~0x40L; { var s = m.temp(goal.type); var r = m.reg(goal.type, s); m.w32(r.p + 0x28, s.p); x.dst = m.use(r); s.def = x; }
        long op = x.op, n = 0; var S = x.srcs().ToList(); long full = alone(op) ? 1 : op == SELECT ? S.Count > 3 && S[3].kind == 7 ? 5 : 3 : 2; x.src = none; var cur = x;
        if (two(op) && x.cls != 5 && key(S[1]) > key(S[0])) { var b = operand(S[1]); var a = operand(S[0]); a.next = none; b.next = none; append(x, a); append(x, b); }
        else foreach (var s in S) {
                s.next = none; if (n == full) { attach(cur); write(cur); } var a = operand(s); 
                if (n == full) { var t = node(op, x.type, cur.dst, a); t.line = x.line; state(t, 0); cur = t; n = 2; continue; }
                if (op == CONVERT) { var r = conversions(cur, a, goal, more, out bool finished); if (finished) return r; cur = r; n++; continue; }
                a.next = none; append(cur, a); n++;
            }
        release(cur); { var o = cur.dst; goal = m.use(goal); goal.next = o.next; cur.dst = goal; } if (inter(goal)) m.defines(goal.sym, cur); else if (goal.kind is 5 or 6) { operand(goal); goal.fl |= 0x40; } if (!more.no) cur.appendDst(more);                      // `/` and `%` in one instruction have two targets
        attach(cur); if (cur.op is COPY or 0x525 && leaves(cur.src, cur.dst) && !effect(cur)) { cur = m.make(0x14, 0x577, m.glob(0x103ea4b8)); cur.bd = 1; cur.line = m.line; } write(cur); return cur;      // x = x is nothing
    }
    void turnround(Tu x) { var p = none; for (var a = x.src; !a.no;) { var nx = a.next; a.next = p; p = a; a = nx; } x.src = p; }
    /// <summary>an instruction with a temporary of its own, in front of what stood behind the root</summary>
    Tu made(long op, Tu a, long type) { var x = node(op, type, a); state(x, 0); attach(x); write(x); return x; }
    /// <summary>const_cvt 10147fb0: a constant of another type. Nothing: the conversion has to be calculated</summary>
    Tu constant(Tu a, long type) { if (a.type == type) return a; if (a.kind == 7 && whole(type)) return m.num(type, a.val); return cvt(m.copy(a), type, none); }
    /// <summary>RdrAddCvts 10149ae0: the instructions that give `a` the type T; `a` is what holds the result then. The first of them comes back, nothing when the operand itself will do</summary>
    Tu convs(ref Tu a, long T) {
        var first = none; long c = T >> 12 & 0x1f, s = T & 0xfff; if (constant(a)) { var k = constant(a, T); if (!k.no) { a = k; return none; } }
        if (a.isvolatile) { if (a.cls is 6 or 7) throw new NotImplementedException("RdrAddCvts: volatile structure"); first = made(0x511, a, a.type); a = first.dst; } if (T == a.type) return none;
        if (c is 6 or 7 || a.cls is 6 or 7) { cast(ref a); return none; }
        if (floats(T)) {
            if (floats(a.type)) { if (a.size == s) { a.type = T; return first; } var x = made(CONVERT, a, T); a = x.dst; return x; }
            if (a.size < 4) { first = made(CONVERT, a, m.glob(0x103ea4bc)); a = first.dst; }
        } else {
            if (a.cls == 5) {
                var d = a.kind == 1 && !a.phys.no && a.sym.cls == 3 ? a.sym.def : none; if (!d.no && d.op == PAREN && (m.u8(m.T(0x850) + 0x388) & 4) == 0) { unlink(d); a = m.copy(d.src); } var x = made(CONVERT, a, T); a = x.dst; return x;
            }
            if (a.kind == 1 && !a.phys.no && a.sym.cls == 3 && !a.sym.def.no && a.sym.def.op == CONVERT) {                    // of two conversions one remains
                var d = a.sym.def; var f = d.src;
                if (a.size >= s && f.size >= s && whole(f.type) && f.size <= 8) { unlink(d); a = m.copy(f); a.fl &= ~0x40L; release(d); }
                else if (f.size <= a.size && !(a.cls == 2 && f.cls == 1) && !(whole(a.type) && f.cls == 5)) { renew(d, T); a = d.dst; return first; }
            }
            if (s == a.size || s < a.size && a.size <= 8 && m.T(0xdcd8) == 0) { cast(ref a); return first; } if (s > 8 && a.size < 8) first = convs(ref a, m.glob(0x103ea4bc));
        }
        var y = made(CONVERT, a, T); a = y.dst; return first.no ? y : first;
        void cast(ref Tu a) { if ((a.fl & 0x40) != 0) a = m.copy(a); a.type = T; if (a.kind is 1 or 2) a.sym = m.part(a.sym, 0, T, s); }
        static bool floats(long t) => (t >> 12 & 0x1f) is long k && (k == 5 || k is >= 0xc and <= 0xe && (t & 0xfff) <= 0x10);
    }
    /// <summary>the conversion `x` of the operand `a` as instructions; needs it none, the instruction that makes the operand writes the result itself, or a copy does</summary>
    Tu conversions(Tu x, Tu a, Tu goal, Tu more, out bool finished) {
        finished = false; var first = convs(ref a, x.type); Tu r; if (!first.no) m.w8(first.p + 0x25, m.u8(x.p + 0x25));          // "too cheap to be shared" goes over to the first of the new instructions
        if (first.no) {
            if (inter(a) && goal.kind is 1 or 2 && inter(goal)) { var d = a.sym.def; var g = m.copy(goal); recast(g, d.type); goal.phys = g.phys; release(d); g = m.use(g); g.next = d.dst.next; d.dst = g; m.defines(g.sym, d); finished = true; return goal; }
            r = node(COPY, a.type, a); state(r, 0);
        } else { r = a.sym.def; unlink(r); detach(r); }
        r.line = x.line; return r;
    }
}
