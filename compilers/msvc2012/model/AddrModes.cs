namespace model;

/// <summary>AddrModes 10062620 with BuildAddr 10062950: sums, products by 2, 4, 8 and small shifts become memory operands `[base + index * factor + distance]` and `lea`. Runs once in front of Lower, over all instructions from the last to the
/// first, so a user is treated before the instructions that make its address</summary>
public static class AddrModes {
    const long COPY = 0x510, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, SHL = 0x530, RETURN = 0x528, COMPARE = 0x53d, ARG = 0x50d;
    // machine instructions the pass makes, and the shapes of an address
    const long MOV = 0x13b, LEA = 0x114, MADD = 3, MSUB = 0x29e, MSHL = 0x288, CONST = 0x4f7, FRAME = 0x4fc, GLOBAL = 0x4fd, BASE = 0x4fe, INDEXED = 0x4ff, FRAMEIDX = 0x500, INDEX = 0x501, ABSOLUTE = 0x504;
    const long P8 = 0x103fa5ac, OBJ = 0x103fa5b0;

    public static void run(Mem m) {
        long sw = m.u32(m.T(0x850) + 0x398);
        if ((sw & 0x78000000) != 0 && m.T(0xb950) != 0) return;
        m.w32(m.tls + 0x115ac, (sw & 0x40) != 0 ? 0 : 1); m.w32(m.tls + 0x115b0, 0);
        for (var x = m.first; !x.no; x = x.next) {
            if (!x.instr || x.op is ARG or 0x524) continue;
            if (x.op != COPY) foreach (var a in x.srcs()) if (a.kind == 3 && a.op == GLOBAL && a.size == 8) {      // the address of a global cannot be part of another address: a register of its own
                m.line = x.line; var t = m.tmp(COPY, m.glob(P8), x, a); x.replace(a, t.dst); break;
            }
            if (!x.dst.no && x.dst.kind == 1) m.w32(x.dst.sym.p + 0x44, 0);
        }
        for (var x = m.last; !x.no; x = x.prev) {
            if (!x.instr) continue;
            m.line = x.line;
            var d = x.dst;
            if (!d.no) {
                if (d.op == BASE && d.msym.no) { if (!d.@base.no && !d.@base.def.no) build(m, x, d.@base.def, d, true); }
                else if (x.cls is >= 1 and <= 4 && x.size > 3 && d.kind == 1) build(m, x, x, m.tu(0), false);
            }
            if (x.src.no) continue;
            memory(m, x, x.src);
            if (x.src.next.no) continue;
            memory(m, x, x.src.next);
            for (var a = x.src.next; !a.no; a = a.next) if ((a.fl & 0x80) != 0) m.w32(a.sym.p + 0x44, 1);
        }
        m.volatiles();
    }
    static void memory(Mem m, Tu x, Tu a) { if (a.op == BASE && a.msym.no && !a.@base.no && !a.@base.def.no) build(m, x, a.@base.def, a, false); }

    static bool var(Tu a) => a.kind is 1 or 2;
    static bool value(Tu a) => a.kind is 1 or 2 or 6;

    /// <summary>LoadIndirs 10064330: the first two sources of an instruction that is taken apart, when they stand in memory, are loaded in front of it</summary>
    static void load(Mem m, Tu d) {
        if (d.src.kind == 6) { var a = d.src; d.replace(a, m.tmp(MOV, a.type, d, a).dst); }
        if (!d.src.next.no && d.src.next.kind == 6) { var a = d.src.next; d.replace(a, m.tmp(MOV, a.type, d, a).dst); }
    }

    /// <summary>address = A + B * factor + distance. The walk goes from one definition to the next, on the side of A or of B, and takes in what fits</summary>
    static void build(Mem m, Tu user, Tu d, Tu operand, bool target) {
        if (user.op == LEA) return;
        var none = m.tu(0); Tu A = none, B = none, seenA = none, seenB = none; long factor = 1, dist = operand.no ? 0 : operand.disp, width = d.size; bool onA = true, taken = false, frame = false;
        void outof(Tu x) { x.src = none; if (x != user) x.remove(); taken = true; }
        void flip() => onA = !onA;

        // two values: base and index, or, when both places are taken, another grouping of the sum
        void two() {
            if (onA && B.no || !onA && A.no && factor == 1) { load(m, d); A = d.src; B = A.next; A.next = none; outof(d); onA = onA ? !A.def.no : B.def.no; }
            else if (A.no) flip(); else exchange();
        }
        void exchange() {
            Tu X = d.src, Y = X.next; bool tx = !X.def.no, ty = !Y.def.no;
            if (B.no || factor != 1 || !tx && !ty) { flip(); return; }
            if (tx && ty) {                                                          // the part that cannot be followed goes into the inner sum
                var o = onA ? B : A;
                if (!o.def.no || o.kind is not (3 or 4 or 7 or 8) && killed(m, o, d, user)) { flip(); return; }
                if (onA) { o.next = Y; d.src = o; X.next = none; B = A; A = X; }
                else { X.next = o; A = B; B = Y; }
                return;
            }
            var (other, seen) = onA ? (B, seenB) : (A, seenA);                       // the part that can be followed comes out of the inner sum
            if (other.def.no || seen != other.def || between(seen, d, user)) { flip(); return; }
            Tu t; if (tx) { other.next = Y; d.src = other; X.next = none; t = X; } else { other.next = Y.next; Y.next = none; X.next = other; t = Y; }
            if (onA) B = t; else A = t; onA = !onA;
        }
        void number(long c) { load(m, d); dist = unchecked(dist + (onA ? c : c * factor)); }

        while (true) {
            if (d.srcs().Any(a => a.isvolatile)) break;
            var p = d.src; var q = p.no ? none : p.next;
            switch (d.op) {
                case COPY when d != user && var(p): { if (onA) A = p; else B = p; outof(d); if (p.def.no) flip(); break; }
                case COPY when d != user && p.kind == 3 && p.op == FRAME && !frame && (onA || factor == 1): { if (onA) A = p; else B = p; outof(d); frame = true; flip(); break; }
                case COPY when d != user && p.kind == 7: { dist = unchecked(dist + (onA ? p.val : p.val * factor)); if (onA) A = none; else B = none; outof(d); flip(); break; }
                case ADD when value(p) && q.kind == 7: { number(q.val); p = d.src; p.next = none; if (onA) A = p; else B = p; outof(d); if (p.def.no) flip(); break; }
                case ADD when p.kind == 7 && value(q): { number(p.val); q = d.src.next; if (onA) A = q; else B = q; outof(d); if (q.def.no) flip(); break; }
                case ADD when value(p) && value(q): {
                    if (p.kind == 6 && q.kind == 1 && !d.dst.def.no) {               // a load and a register: in this order when the sum is copied, compared, returned or passed on
                        var u = d.user(); if (!u.no && (u.op is COPY or RETURN or COMPARE || u.op == ARG && u.src.kind == 1)) d.swap();
                    }
                    two(); break;
                }
                case ADD when value(p) && q.kind == 3: {
                    if (q.op == FRAME && !frame && (onA ? B.no : A.no && factor == 1)) { load(m, d); B = d.src; A = B.next; B.next = none; outof(d); frame = true; onA = false; }
                    else if (A.no || !onA && q.op == FRAME && factor == 1 && A.no) flip(); else exchange();
                    break;
                }
                case ADD when p.kind == 3 && value(q): {
                    if (onA && p.op == FRAME && B.no && !frame) { load(m, d); A = d.src; B = A.next; A.next = none; outof(d); frame = true; onA = false; }
                    else if (A.no) flip(); else exchange();
                    break;
                }
                case ADD when p.kind == 3 && q.kind == 7: {
                    if (onA && p.op == FRAME && !frame) { dist = unchecked(dist + q.val); A = p; A.next = none; outof(d); frame = true; onA = false; }
                    else if (A.no) flip(); else exchange();
                    break;
                }
                case SUB when value(p) && q.kind == 7: { number(unchecked(-q.val)); p = d.src; p.next = none; if (onA) A = p; else B = p; outof(d); if (p.def.no) flip(); break; }
                case MUL when value(p) && q.kind == 7 && q.val is 1 or 2 or 4 or 8: scale(q.val); break;
                case SHL when value(p) && q.kind == 7 && q.val is 1 or 2 or 3: scale(1L << (int)q.val); break;
                default: flip(); break;
            }
            var side = onA ? A : B; if (side.no) break;
            var next = side.def; if (next.no || next == (onA ? seenA : seenB) || next.size != width) break;
            d = next; if (onA) seenA = d; else seenB = d;
        }
        void scale(long f) {
            if (factor != 1 && !(onA && B.no)) { flip(); return; }
            load(m, d); factor = f; if (onA) A = B; B = d.src; B.next = none; outof(d);
            if (onA) { if (!B.def.no) onA = false; } else if (B.def.no) onA = true;
        }

        if (!taken) return;
        foreach (var x in new[] { A, B }) if (!x.no) { x.fl &= ~0x40L; x.next = none; }
        if (A.no && !B.no && factor < 2) { A = B; B = none; }
        long shape = A.no ? B.no ? CONST : INDEX : A.kind == 3 ? B.no ? FRAME : FRAMEIDX : B.no ? BASE : INDEXED;
        if (!operand.no) place(m, user, operand, target, shape, A, B, factor, dist); else compute(m, user, shape, A, B, factor, dist);
    }

    /// <summary>AdrKilledBetween 101b0270: is the variable written between the two?</summary>
    static bool killed(Mem m, Tu v, Tu from, Tu to) { for (var x = from.next; x != to; x = x.next) if (x.instr) foreach (var a in x.dsts()) if (m.touches(a, v)) return true; return false; }
    /// <summary>DefBetween 101b0b80</summary>
    static bool between(Tu d, Tu from, Tu to) { for (var x = from; x != to; x = x.next) if (x == d) return true; return false; }

    /// <summary>the new memory operand takes the place of the old one (results at 10064068)</summary>
    static void place(Mem m, Tu user, Tu o, bool target, long shape, Tu A, Tu B, long factor, long dist) {
        var none = m.tu(0); Tu x;
        if (shape == INDEXED && factor <= 1 && A.kind != 1 && B.kind != 1) {           // two variables in memory: the sum stays a sum
            o.@base.sym.def = m.ins(MADD, A.type, o.@base, user, A, B); if (fits(dist)) o.disp = dist; else m.far(o, dist, user); return;
        }
        if (shape == CONST && !fits(dist)) { m.hit("an absolute address of more than 32 bits"); var b = o.@base; var d = m.ins(0x13b, b.type, b, user, m.num(b.type, dist)); if (b.sym.@base.part.no) b.sym.def = d; else m.defines(b.sym, d); return; }  // 102d3db1: the address goes into the variable
        if (shape == CONST) { user.drop(o.@base); o.@base = none; o.disp = dist; o.op = ABSOLUTE; return; }
        if (shape == FRAME) {
            if (!equiv(A.sym, dist)) { o.@base.sym.def = m.ins(ADD, m.glob(P8), o.@base, user, A, m.num(m.glob(P8), dist)); return; }
            x = m.make(2, FRAME, o.type); x.sym = m.part(A.sym, dist, o.type, o.size);
        } else {
            x = m.ea(6, shape, o.type, shape == FRAMEIDX ? A.sym : null, shape is FRAMEIDX or INDEX ? none : A, B, fits(dist) ? dist : 0, factor); if (!fits(dist)) m.far(x, dist, user); x.aset = o.aset; m.w8(x.p + 0x3c, m.u8(o.p + 0x3c));
            if (shape != FRAMEIDX) x.fl |= o.fl & 0x1c00;
        }
        x.fl |= o.fl & 0x2100;
        if (target) user.replaceDst(o, x); else user.replace(o, x);
    }
    static bool fits(long dist) => dist == unchecked((int)dist);
    /// <summary>SymCheckEquiv 101b2230: may a part of the object start there?</summary>
    static bool equiv(Sy v, long dist) => (v.ba & 0x40) == 0 && v.@base.off <= v.off + dist;

    /// <summary>the instruction itself computes the address (results at 10064094)</summary>
    static void compute(Mem m, Tu x, long shape, Tu A, Tu B, long factor, long dist) {
        var none = m.tu(0); var to = x.dst; bool link = !to.def.no, same = !A.no && A.kind == 1 && var(to) && A.sym == to.sym;
        void two(long op, Tu a, Tu b) { x.op = op; x.append(a); x.append(b); }
        void lea() {
            x.op = LEA; var a = m.ea(5, shape, x.type, shape == FRAMEIDX ? A.sym : null, shape is FRAMEIDX or INDEX ? none : A, B, fits(dist) ? dist : 0, factor);
            if (shape == BASE) a = x.append(a);                                     // here the address is a source already when the distance is looked at (10062fec)
            if (!fits(dist)) m.far(a, dist, x);
            if (shape != BASE) x.append(a);
        }
        switch (shape) {
            case CONST: x.op = MOV; x.append(m.num(x.type, dist)); break;
            case BASE:
                if (dist == 0) { x.op = MOV; x.append(A); }
                else if (link && !(A.kind == 1 && A.def.no) || same) two(dist < 0 ? MSUB : MADD, A, m.num(x.type, dist < 0 ? unchecked(-dist) : dist));
                else lea();
                break;
            case INDEXED:
                if (factor > 1 || dist != 0) { lea(); break; }
                bool variable(Tu a) => !a.phys.no && a.phys.cls == 2;
                if (A.kind != 1 ? !link && A.sym == to.sym : B.kind == 1 && to.kind == 1 && (variable(to) || variable(A)) && A.sym != to.sym) { lea(); break; }   // 1006309c: two-operand form for intermediate results only
                two(MADD, A, B);
                { var b = x.src.next; var from = b.def; if (!from.no && from.op == MOV) { x.replace(b, from.src); from.remove(); } }
                break;
            case FRAMEIDX: lea(); break;
            case INDEX: {
                bool self = B.kind == 1 && var(to) && B.sym == to.sym, shift = link && !(B.kind == 1 && B.def.no) && !usedinaddress(x) || self;
                if (dist != 0 || !shift || m.u32(B.sym.p + 0x44) != 0) { lea(); break; }
                two(MSHL, B, m.num(x.type, factor switch { 1 => 0, 2 => 1, 4 => 2, _ => 3 })); break;
            }
            case FRAME:
                if (dist == 0) { x.op = LEA; x.append(A); }
                else if (equiv(A.sym, dist)) { x.op = LEA; var a = m.make(3, FRAME, A.type); a.sym = m.part(A.sym, dist, m.glob(OBJ), A.size); x.append(a); }
                else two(ADD, A, m.num(x.type, dist));
                break;
        }
    }
    /// <summary>AdrUsedInAdr 101a7c10: the value is copied into a variable that is part of an address</summary>
    static bool usedinaddress(Tu x) { var u = x.user(); return !u.no && u.op == COPY && u.dst.kind == 1 && x.m.u32(u.dst.sym.p + 0x44) != 0; }
}
