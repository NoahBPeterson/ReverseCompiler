namespace model;

/// <summary>GoptCanonicalize 10110030: every instruction gets the shape the sharing passes need: one operation, its loads in instructions of their own, its result in a temporary with one definition. Runs twice; the second time (behind the vectorizer)
/// temporaries with several definitions stay as they are</summary>
public static class GoptCanonicalize {
    public static void run(Mem m) => new Canon(m, (m.arg[1] & 0xff) != 0).all();
    public static IEnumerable<string> check(Mem a, Mem b) => Canon.check(a, b);
}

public sealed class Canon(Mem m, bool first) {
    const long COPY = 0x510, COPYV = 0x511, LOAD = 0x512, CONVERT = 0x514, PAREN = 0x517, MOVE = 0x525, MOVEV = 0x527, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, DIV = 0x534, MOD = 0x535, COMPARE = 0x53d, NEVER = 0x12;
    readonly Tu none = m.tu(0); Tu next = m.tu(0); Bl here = new(m, 0);
    static bool whole(Tu a) => a.cls is >= 1 and <= 4; static bool obj(Tu a) => a.cls is 6 or 7; static bool mem(Tu a) => a.kind is 5 or 6;
    static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    /// <summary>a temporary that is set in more than one place</summary>
    static bool multi(Tu a) => a.kind is 1 or 2 && a.sym.cls == 3 && a.sym.def.no;
    static bool power(long v) { if (v < 0) v = unchecked(-v); return v > 0 && (v & v - 1) == 0; }

    public void all() {
        m.w32(m.tls + 0xde70, 0); references = MscGlobalCtorOpt.allowed(m); if (references) m.w32(m.tls + 0xde7c, m.emptySet(0xc));
        for (var x = here0().next; x != m.last; x = next) {
            next = x.next; if (x.kind == 0x19) here = new(m, m.u32(x.p + 0x28));
            if (x.instr && x.op != LOAD) { m.line = x.line; one(x); }
        }
        // what `used` and `defined` wrote down is wiped again
        foreach (var s in m.symbols()) if (s.cls != 0x10) { m.w32(s.p + 0x40, 0); m.w32(s.p + 0x3c, 0); }
    }
    bool references;
    Tu here0() => m.blocks().First().first;

    void one(Tu x) {
        if (x.kind == 0x12) wild(x);
        if (x.op == DIV && x.cls == 5 && m.u8(m.tls + 0xf5b4) != 0 && inverse(x)) return;
        var reading = references ? x.srcs().Where(a => a.kind == 2 || a.op == 0x4fe).ToList() : [];
        for (var a = x.src; !a.no; a = a.next) if (mem(a)) { if (a.op != 0x4fe) direct(x, a); } else if (multi(a) && (x.bd & 0x40) == 0) used(a.sym, x);
        if (references) foreach (var a in reading) MscGlobalCtorOpt.track(m, a);
        for (var a = x.dst; !a.no; a = a.next) if (mem(a)) { if (a.op != 0x4fe) direct(x, a); } else if (multi(a)) defined(a.sym, x);
        if (x.op == MOD && whole(x) && remainder(x)) return;
        if (x.op == MOVE) assign(x);
        if (x.op == COPYV && x.srcs().Any(a => a.isvolatile)) fromVolatile(x);
        if (!obj(x)) { if (x.op == COPY) enter(x); else if (first && !x.dst.no && multi(x.dst) && !obj(x.dst) && !(x.kind == 0xe && inPlace(x))) result(x); }
        if (first) operands(x);
        if (!obj(x)) loads(x);
        if (first && x.kind == 0xe && call(x)) return;
        cheap(x);
        switch (x.kind) {
            case 0x12: if (first && m.u16(x.p + 0x48) is 0xac or 0xad) { m.hit("14 memcpy"); var a = x.append(m.num(m.glob(0x103e7908), 0x2001)); a.fl |= 0x2000; } break;
            case 0x14:
                if (x.op == 0x577 && !x.src.no && made(x.src) && x.src.def.op == COMPARE) { m.hit("14 unwanted compare"); x.src.def.op = SUB; }
                else if (x.op == 0x58d && m.u32(x.p + 0x3c) != 0) assume(x);
                break;
            case 0x10: { var c = x.src.def; if (c.next != x) { m.hit("14 compare moved to select"); c.remove(); c.before(x); } break; }
            default: if (x.op == COPY && obj(x)) joined(x); break;
        }
    }

    /// <summary>an intrinsic that touches all of memory: the loops around it know (loop +0x4c, bit 0x10)</summary>
    void wild(Tu x) {
        long at = 0x102e7678 + 24 * m.u16(x.p + 0x48); if ((m.glob(at) & 0x2200000) == 0 && (m.glob(at + 4) & 2) == 0) return;
        m.hit("1 wild intrinsic"); for (long l = m.u32(here.p + 0xac); l != 0; l = m.u32(l + 8)) m.w32(l + 0x4c, m.u32(l + 0x4c) | 0x10);
    }
    /// <summary>x / y is x * (1 / y): for a power of two unless /fp:strict, for all under /fp:fast. Second run only: the vectorizer sets the switch</summary>
    bool inverse(Tu x) {
        Tu a = x.src, b = a.next; if (a.kind == 8 && (b.kind == 8 || Num.real(a) == 1) || b.kind != 8 && (b.fl & 0x100) != 0) return false;
        bool exact = b.kind == 8 && Num.allowed(m, 7) && twopower(b); if (!exact && !Num.allowed(m, 6)) return false; m.hit(exact ? "3 power of two" : "3 inverse");
        var one = m.make(8, 0x4f9, x.type); m.w64(one.p + 0x24, BitConverter.DoubleToInt64Bits(1)); m.w16(one.p + 0x2e, 4);
        next = m.tmp(DIV, x.type, x, one, b); x.replace(b, next.dst); x.op = MUL; return true;
    }
    /// <summary>FPMIsPowTwo 101ab3e0: no bit of the mantissa set</summary>
    static bool twopower(Tu a) => a.size == 4 ? (BitConverter.SingleToInt32Bits((float)Num.real(a)) & 0x7fffff) == 0 : (a.m.i64(a.p + 0x24) & 0xfffffffffffff) == 0;
    /// <summary>an absolute address goes into a temporary that becomes the base. The front end does that already: no probe comes here</summary>
    void direct(Tu x, Tu a) {
        m.hit("4 absolute address"); long P = m.glob(0x103e7920); var r = like(x, m.tmp(LOAD, P, x, m.num(P, a.disp)));
        a.op = 0x4fe; a.disp = 0; a.@base = m.copy(r.dst); a.@base.fl |= 0xc0; m.regsOf(x, a);
    }
    /// <summary>what is made for an instruction that must not be shared must not be shared either</summary>
    static Tu like(Tu x, Tu y) { if (mark(x) == NEVER) mark(y, NEVER); return y; }

    // ---------------------------------------------------------------- where a temporary with several definitions lives: symbol +0x40 the first block it is read in, +0x3c the first it is set in, +0xb mask 4 = it lives across blocks.
    // The two are compared only when a second read or a second definition comes
    void used(Sy s, Tu x) {
        if ((s.bb & 4) != 0) return; long u = m.u32(s.p + 0x40), d = m.u32(s.p + 0x3c);
        if (u == 0) m.w32(s.p + 0x40, here.p); else if (x.kind != 0x13 && (u != here.p || d != 0 && d != here.p)) { m.hit("4 read across blocks"); s.bb |= 4; }
    }
    void defined(Sy s, Tu x) {
        if ((s.bb & 4) != 0) return; long u = m.u32(s.p + 0x40), d = m.u32(s.p + 0x3c);
        if (d == 0) m.w32(s.p + 0x3c, here.p); else if (!(x.op == COPY && x.src.kind is 7 or 8) && (d != here.p || u != 0 && u != here.p)) { m.hit("5 set across blocks"); s.bb |= 4; }
    }

    /// <summary>x % c = x - x / c * c, for a variable and a constant that is no power of two. true: nothing more to do for this instruction</summary>
    bool remainder(Tu x) {
        Tu a = x.src, c = a.next; if (made(a) || c.kind is not (7 or 8) || c.kind == 7 && power(c.val) || !c.next.no) return false;
        if (c.kind != 7 || a.kind == 7 || !fits(x, c.val)) { m.hit("6 no division"); m.temp(x.type); return true; }           // MsIntConsiderDiv says no: the division that was made for the question is thrown away, its symbol is used up
        m.hit("6 remainder"); var q = m.tmp(DIV, x.type, x, a, c); var p = m.tmp(MUL, x.type, x, q.dst, c); x.op = SUB; x.replace(x.src.next, p.dst);
        foreach (var y in new[] { q, p, x }) m.w8(y.p + 0x38, m.u8(y.p + 0x38) | 1); next = q; return true;
    }
    static bool fits(Tu x, long c) => c >> 32 == 0 || x.cls == 1 && c == unchecked((int)c);
    /// <summary>GoptCanonMbAssign 10197160: the copy of an object is an ordinary copy; one that fits a register is the copy of a number</summary>
    void assign(Tu x) {
        while (true) {
            bool vol = x.srcs().Concat(x.dsts()).Any(a => a.isvolatile); if (!vol && made(x.src) && x.src.def.op == MOVEV) { m.hit("7 from a volatile copy"); assign(x.src.def); }
            x.kind = 0xc; x.op = vol ? COPYV : COPY;
            if (x.size is 1 or 2 or 4 or 8) {
                m.hit("7 object as a number"); static long number(long t) => t & ~0x1f000L | 0x2000;
                foreach (var a in new[] { x.dst, x.src }) { m.retype(a, 0, number(a.type)); if (made(a)) { a.kind = 1; a.op = 0x4fb; a.phys = a.sym; } } x.type = number(x.type);
            } else m.hit("7 object");
            if (vol || !made(x.dst)) return; var u = x.user(); if (u.op != MOVEV) return; m.hit("7 into a volatile copy"); x = u;
        }
    }
    /// <summary>a volatile load is an instruction of its own</summary>
    void fromVolatile(Tu x) {
        if (!x.dsts().Any(a => a.isvolatile)) { m.hit("8 volatile load"); x.op = LOAD; return; }
        m.hit("8 volatile to volatile"); var r = m.tmp(LOAD, x.src.type, x, x.src); m.volatilize(r); x.replace(x.src, like(x, r).dst); cheap(r);
    }

    // ---------------------------------------------------------------- the lists GoptReverseCopyProp works on: TLS+0xde34 temporaries with several definitions (linked by +0x34, the last one has -1), of each +0x5c the copies that set it, +0x60 the copies that read it, +0x50 the temporaries that are copied from it
    void enter(Tu x) {
        Tu d = x.dst, s = x.src; if (d.kind is 1 or 2 && d.sym.cls == 3 && s.kind is 1 or 2 && s.sym.cls == 3) d.sym.bb |= s.sym.bb & 4;
        if (d.kind != 2 && s.kind != 2) return; bool to = multi(d), from = multi(s);
        if (to) push(enter(d.sym.@base), 0x5c, x.p); if (from) push(enter(s.sym.@base), 0x60, x.p); if (to && from) push(s.sym.@base, 0x50, d.sym.@base.p);
    }
    Sy enter(Sy s) { if (m.u32(s.p + 0x34) == 0) { m.w32(s.p + 0x34, m.T(0xde34)); m.w32(m.tls + 0xde34, s.p); } return s; }
    void push(Sy s, long at, long item) { long c = m.alloc(8); m.w32(c, m.u32(s.p + at)); m.w32(c + 4, item); m.w32(s.p + at, c); }
    /// <summary>GoptIsExpressionRootCallInstruction 101a2780: a call that builds its result in place</summary>
    bool inPlace(Tu x) => (x.dst.sym.bb & 4) != 0 && x.srcs().Skip(1).Any(a => made(a) && a.sym.def.op == 0x524 && made(a.sym.def.src) && a.sym.def.src.def is { kind: 0x12 } y && m.u16(y.p + 0x48) == 0xdf);
    /// <summary>T = a op b is r = a op b; T = r</summary>
    void result(Tu x) {
        m.hit("9 result"); var t = x.dst; var r = m.reg(t.type, m.temp(t.type)); m.w32(r.p + 0x28, r.sym.p); var c = like(x, m.ins(COPY, t.type, t, none, r)); c.after(x); next = c; r = x.replaceDst(t, r); r.sym.def = x; c.bd |= 0x40;
    }
    /// <summary>a temporary with several definitions is read through a copy, one for each reader</summary>
    void operands(Tu x) {
        var made = none; foreach (var a in x.srcs().ToList()) {
            bool inner = (a.fl & 0x80) != 0; if (inner && a.isvolatile || !multi(a) || obj(a) || x.op == COPY && !inner) continue;
            m.hit(inner ? "10 base" : "10 operand"); var r = m.reg(a.type, m.temp(a.type)); m.w32(r.p + 0x28, r.sym.p); var c = like(x, m.ins(COPY, a.type, r, x, a)); push(enter(a.sym.@base), 0x60, c.p); x.replace(a, r); r.sym.def = c; if (made.no) next = made = c; c.bd |= 0x40;
        }
    }
    /// <summary>every read of memory is an instruction of its own, in front of its reader</summary>
    void loads(Tu x) {
        if (x.op == COPY && made(x.dst) && x.src.kind == 6 && !multi(x.src.@base) && !x.src.isvolatile) { m.hit("11 load"); x.op = LOAD; return; }
        foreach (var a in x.srcs().ToList()) if (a.kind == 6 && !a.isvolatile && (a.@base.no || !a.@base.isvolatile)) { m.hit("11 split off"); var r = like(x, m.tmp(LOAD, a.type, x, a)); x.replace(a, r.dst); cheap(r); }
    }

    /// <summary>a call without effect goes when nobody wants its result; when it only calculates it becomes an intrinsic, which can be shared. true: it is gone</summary>
    bool call(Tu x) {
        if (!m.graph() || m.T(0x1073c) == 1 || x.acts()) return false; var d = x.dst; if (!d.no && (x.vast() || !made(d) || d.effectOfSetting())) { m.hit("12 result goes elsewhere"); return false; }
        long f = x.callee(); if (f == 0 || f == m.u32(m.func) || (m.u32(f + 0x3b) & 0x8000) == 0 || (m.u8(f + 0x20) & 0x80) != 0 || Effects.noreturn(m, f)) { m.hit(Effects.noreturn(m, f) ? "12 does not come back" : "12 itself or a special function"); return false; }
        if (d.no) {
            m.hit(Effects.recursive(m, f) ? "12 recursive call goes" : "12 call goes"); if ((m.u32(m.func + 0xe4) & 0x200000) != 0 && x.srcs().Skip(1).Any(a => made(a) && a.sym.def.op == 0x57a)) DeadPopState.rewrite(m, x);
            m.useless(x); return true;
        }
        if (x.dsts().Any(a => a.kind == 0xb) || !Effects.shareable(m, f)) { m.hit("12 not to be shared"); return false; }
        m.hit("12 call as intrinsic"); x.kind = 0x12; x.op = 0x553; m.w16(x.p + 0x48, 0xba4); return false;
    }

    // ---------------------------------------------------------------- +0x25: 3 = too cheap to be shared, 0x12 = never shared
    static long mark(Tu x) => x.m.u8(x.p + 0x25); static void mark(Tu x, long v) => x.m.w8(x.p + 0x25, v);
    /// <summary>GoptCheckTooCheapCse 10111310</summary>
    public static void cheap(Tu x) {
        var m = x.m;
        if (x.op == COPY || mark(x) == NEVER) return;
        switch (x.op) {
            case PAREN: m.hit("13 parentheses"); mark(x, 3); break;
            case CONVERT:
                if (x.cls == 5 && x.src.cls == 5 && x.src.size <= x.size) { bool argument = made(x.dst) && x.user() is { no: false, op: 0x50d } u && u.user().op == 0x545; m.hit(argument ? "13 real for a call" : "13 real to real"); mark(x, argument ? 0 : 3); }
                if (x.src.kind == 2 && m.u32(x.src.sym.p + 4) is var f && f != 0 && (m.u32(f + 0x20) & 0x1000000) != 0) { m.hit("13 special variable"); mark(x, 3); }
                break;
            case ADD: if (managed(x)) { m.hit("13 managed pointer"); mark(x, 3); } break;
            case 0x51c: m.hit("13 51c"); mark(x.src.sym.def, 3); break;
        }
    }
    /// <summary>GCAddIsInteriorPointer 10111430: only managed code has such pointers</summary>
    static bool managed(Tu x) => x.op == ADD && (x.srcs().Take(2).Any(a => a.kind is 1 or 2 && (a.sym.ba & 0x40) != 0) || x.srcs().Take(2).Any(a => made(a) && ((a.sym.def.bd & 0x80) != 0 || managed(a.sym.def))));

    /// <summary>__assume keeps its condition as a tree of its own (+0x3c). The tree goes into the list, in front of the mark, and nothing in it may be shared; a condition with an effect or with a temporary of several definitions is not worth anything</summary>
    void assume(Tu x) {
        var end = m.tu(m.u32(x.p + 0x3c)); while (!end.next.no) end = end.next; while (!end.no && end.op != 0x58e) end = end.prev;
        var c = end.src; Tu tree() => made(c) ? c.sym.def : c.kind == 6 && (c.@base.no || made(c.@base)) && (c.index.no || made(c.index)) ? c.@base.sym.def : none;
        bool good(Tu y) => !y.effect(true) && !y.srcs().Any(multi) && y.srcs().Where(made).All(a => good(a.sym.def)); bool never(Tu y) { if (mark(y) == NEVER) return false; mark(y, NEVER); return y.srcs().Where(made).All(a => never(a.sym.def)); }
        var t = multi(c) || c.effect(true) ? none : tree(); if (multi(c) || c.effect(true) || !t.no && !good(t)) { m.hit("14 assume goes"); x.remove(); return; }
        var front = x.prev; mark(x, NEVER); if (!t.no) { m.hit("14 assume with a tree"); never(t); m.moveTree(t, x); } else m.hit("14 assume of a leaf");
        end.drop(c); c.fl &= ~0x40L; x.append(c); m.w32(x.p + 0x3c, 0); next = front.next;
    }
    /// <summary>T = object; V = T: the instruction in front sets V itself</summary>
    void joined(Tu x) {
        Tu v = x.dst, t = x.src, p = x.prev; if (v.kind != 2 || t.kind is not (1 or 2) || t.sym.cls != 3 || (v.fl & 0x2100) != 0 || !p.instr || p.dst.no || p.dst.cmp(t) != 0 || p.type != v.type) return;
        p.replaceDst(p.dst, v); if (made(t)) { m.hit("14 object joined"); x.remove(); return; }
        m.hit("14 object turned round"); x.replaceDst(x.dst, t); x.replace(x.src, p.dst);
    }

    /// <summary>what the pass leaves behind besides the list: marks of the instructions, of the temporaries, the lists of copies</summary>
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s;
        List<Tu> A = a.list().ToList(), B = b.list().ToList();
        for (int i = 0; i < A.Count; i++) {
            Tu x = A[i], y = B[i]; if (!x.instr) continue; string at = $"{x.op:x} line {x.line}";
            if (mark(x) != mark(y)) yield return $"sharing mark of {at}: model {mark(x):x}, real {mark(y):x}";
            if ((x.bd & 0x40) != (y.bd & 0x40)) yield return $"own copy, {at}: model {x.bd:x}, real {y.bd:x}";
            if (x.op is DIV or MUL or SUB && ((a.u8(x.p + 0x38) ^ b.u8(y.p + 0x38)) & 1) != 0) yield return $"part of a remainder, {at}: model {a.u8(x.p + 0x38):x}, real {b.u8(y.p + 0x38):x}";
            foreach (var (s, t) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (s.kind is 1 or 2 && s.sym.cls == 3) {
                if (((s.sym.bb ^ t.sym.bb) & 4) != 0) yield return $"lives across blocks, {at}, operand of type {s.type:x}: model {s.sym.bb & 4}, real {t.sym.bb & 4}";
                if (s.sym.def.no != t.sym.def.no) yield return $"definition known, {at}: model {!s.sym.def.no}, real {!t.sym.def.no}";
            }
        }
        string la = lists(a, A), lb = lists(b, B); if (la != lb) yield return $"lists of copies:\n    model {la}\n    real  {lb}";
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) for (long l = a.u32(x.p + 0xac), k = b.u32(y.p + 0xac); l != 0 && k != 0; l = a.u32(l + 8), k = b.u32(k + 8)) if (((a.u32(l + 0x4c) ^ b.u32(k + 0x4c)) & 0x10) != 0) yield return "a loop with an intrinsic that touches everything";
    }
    /// <summary>the lists as text: instructions by their place, temporaries by the order in which they appear</summary>
    static string lists(Mem m, List<Tu> L) {
        var place = new Dictionary<long, int>(); for (int i = 0; i < L.Count; i++) place[L[i].p] = i; var name = new Dictionary<long, int>(); foreach (var x in L) if (x.instr) foreach (var a in x.dsts().Concat(x.srcs())) if (a.kind is 1 or 2) name.TryAdd(a.sym.@base.p, name.Count);
        IEnumerable<long> chain(long c) { for (; c != 0; c = m.u32(c)) yield return m.u32(c + 4); }
        var o = new List<string>(); for (long s = m.T(0xde34); s != 0xffffffff; s = m.u32(s + 0x34))
            o.Add($"n{name.GetValueOrDefault(s, -1)} set {string.Join(",", chain(m.u32(s + 0x5c)).Select(x => place.GetValueOrDefault(x, -1)))} read {string.Join(",", chain(m.u32(s + 0x60)).Select(x => place.GetValueOrDefault(x, -1)))} to {string.Join(",", chain(m.u32(s + 0x50)).Select(x => "n" + name.GetValueOrDefault(x, -1)))}");
        return string.Join("; ", o);
    }
}

/// <summary>GoptRewriteDeadPopState 101a29b0: a call goes that ended a state of the exception handling through one of its arguments. The end stays as a mark of its own (EhgUpdateEhState 100b9ca0: 0x581 with the new state)</summary>
static class DeadPopState {
    internal static void rewrite(Mem m, Tu x) {
        foreach (var a in x.srcs().Skip(1).ToList()) {
            if (a.kind is not (1 or 2) || a.sym.def is not { no: false, op: 0x57a } d) continue; long info = m.u32(d.p + 0x3c), h = m.u32(info + 4), state = d.src.kind == 7 ? m.i32(d.src.p + 0x28) : m.i32(info + 8);
            var y = m.make(0x14, 0x581, m.glob(0x103fa630)); y.bd |= 1; y.line = m.line; y.append(m.num(m.glob(0x103fa630), state)); y.after(d); long n = m.alloc(0x1c); m.w32(y.p + 0x3c, n); m.w32(n + 4, h); m.w32(n + 8, unchecked((uint)state)); m.w32(n + 0xc, m.u32(h + 0x14));
            m.hit("a call that ends a state goes, the end stays"); d.remove(); x.drop(a);
        }
    }
}
