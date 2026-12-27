namespace model;

/// <summary>GoptRebuildHashTable 100a6240: behind GoptRebuildSdsu every instruction enters its value into the table again, those of the new temporaries too</summary>
public static class GoptRebuildHashTable {
    const long COPY = 0x510, COMPARE = 0x53d;
    public static void run(Mem m) {
        foreach (var x in m.list()) if (x.instr && x.dst is { no: false, kind: 1 or 2 } d) m.w32(d.sym.p + 0x1c, 0);
        var S = new Sweep(m);
        for (var x = m.first.next; !x.no && x != m.last;) {
            var n = x.next; if (!x.instr) { x = n; continue; } m.line = x.line;
            if (x.op == COPY && x.dst.kind is 1 or 2 && !x.dst.sym.def.no && GoptLocalCopyPropagation.forward(m, x)) { x = n; continue; }
            if (x.op == COMPARE) { if (x.user().kind == 0x10) { x = n; continue; } } else if (x.kind == 0x10) x = x.src.sym.def;
            S.again(x); x = n;
        }
        S.done(); m.w8(m.tls + 0xde61, 0);
    }
    /// <summary>GoptListRemove 1015f130: out of the work list T+0xde44 as well</summary>
    public static void unlist(Mem m, Tu x) { for (long at = m.tls + 0xde44; m.u32(at) != 0; at = m.u32(at)) if (m.u32(m.u32(at) + 4) == x.p) { m.w32(at, m.u32(m.u32(at))); return; } }
    /// <summary>ChangeSDSUtoSDMU 1016c6a0: a temporary becomes a variable</summary>
    public static void plain(Mem m, Tu x) { x.user(out var by); foreach (var a in new[] { x.dst, by }) if (!a.no && a.kind != 2) { a.kind = 2; a.op = 0x4fc; } m.defines(x.dst.sym, m.tu(0)); }
    public static IEnumerable<string> check(Mem a, Mem b) => Values.check(a, b).Concat(Flow.compare(a, b));
}
