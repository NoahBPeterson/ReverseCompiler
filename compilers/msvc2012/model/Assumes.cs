namespace model;

/// <summary>GoptRemoveAssumes 10155fc0, behind the first sweep: the marks of `__assume` go. When the mark hands on a value, a plain copy takes its place; what is only read by the mark of dead code (0x577) goes with it.
/// Instructions that belong to the condition of an assume (mark 0x12) go too</summary>
public static class GoptRemoveAssumes {
    const long BEGIN = 0x58d, END = 0x58e, COPY = 0x510, DEAD = 0x577, ASIDE = 0x12;
    static bool single(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    static bool alone(Tu x) { bool any(Func<Tu, Tu> go) { for (x = go(x); !x.no && x.kind != 0x19; x = go(x)) if (x.instr) return true; return false; } var at = x; if (any(y => y.prev)) return false; x = at; return !any(y => y.next); }
    static void gone(Mem m, Tu x) { m.swept.Add(x.p); x.remove(); m.w8(m.tls + 0xde65, 1); }
    public static void run(Mem m) {
        var V = new Values(m); var none = m.tu(0); var g = m.u32(m.arg[0] + 8); var stop = new Bl(m, m.u32(g + 4)).end;
        for (Tu x = new Bl(m, m.u32(g)).first.next, n; x != stop; x = n) {
            n = x.next;
            if (x.op is BEGIN or END) {
                m.hit("an assume"); var d = x.dst;
                if (!d.no && single(d) && x.user() is { no: false } u && u.op == DEAD) { m.hit("only dead code reads it"); u.remove(); n = x.next; x.dropDst(d); d = none; }
                if (!d.no) { m.hit("a copy takes its place"); var c = m.ins(COPY, x.type, d, none, x.src); c.before(x); if (single(c.dst)) m.defines(c.dst.sym, none); V.assign(c, true); }
                if (alone(x)) { m.hit("the block is empty now"); m.w8(m.tls + 0xde50, 1); } gone(m, x);
            } else if (m.u8(x.p + 0x25) == ASIDE) { m.hit("part of the condition"); gone(m, x); }
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => new[] { 0xde50L, 0xde65 }.Where(f => a.u8(a.tls + f) != b.u8(b.tls + f)).Select(f => $"T+{f:x}").Concat(Values.check(a, b));
}
