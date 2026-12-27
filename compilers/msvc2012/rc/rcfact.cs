/// <summary>FactCanonSort seen from inside: operands of each sorted node with kind, key, symbol id and name, before / after</summary>
public static partial class rcfact {
    /// <summary>an operand of a node; name, sid and defd belong to its symbol or to the symbol it is based on</summary>
    public sealed class Operand { public long p, kind, key, op; public long? sid, defd, disp, bkind, val; public string? name; }
    /// <summary>a node when FactCanonSort is called with it</summary>
    public sealed class Node { public long node, op, kind; public Lst<Operand> before = []; }

    internal static rctrace.Tracer t = null!;
    internal static rcil.IL il = null!;
    /// <summary>(node, its operands after the call, its key after the call) of the nodes with two operands and more</summary>
    internal static readonly Lst<(Node saved, Lst<Operand> after, long key)> @out = [];

    // rcfact.py:10
    public static Lst<Operand> ops(long node) {
        var (res, p, n) = (new Lst<Operand>(), t.u32(node + 0x30), 0);
        void named(Operand d, long s) => (d.sid, d.defd, d.name) = s != 0 ? ((long?)t.u32(s + 0x20), (long?)t.u32(s + 0x18), il.symtext(s)) : (null, null, "None");
        while (p != 0 && n < 40) {
            long kind = t.u8(p + 0xc);
            long key = t.u32(p + 0x18);
            var d = new Operand { p = p, kind = kind, key = key, op = t.u16(p + 8) };
            if (kind is 1 or 2) named(d, t.u32(p + 0x24));
            else if (kind is 5 or 6) {
                long b = t.u32(p + 0x30); d.disp = t.i32(p + 0x38);
                if (b != 0) {
                    long bk = t.u8(b + 0xc); d.bkind = bk;
                    if (bk is 1 or 2) named(d, t.u32(b + 0x24));
                }
            }
            else if (kind == 7) d.val = t.i32(p + 0x28);
            res.Add(d);
            p = t.u32(p + 4); n += 1;
        }
        return res;
    }

    // rcfact.py:36
    public static Val enter(rctrace.Tracer t, rctrace.Ctx c) {
        long node = c.ecx;
        il.reset();                                              // the next function has its symbols at the same addresses
        return Val.Of(new Node { node = node, before = ops(node), op = t.u16(node + 8), kind = t.u8(node + 0xc) });
    }

    // rcfact.py:40
    public static void leave(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
        if (saved.As<Node>() is not Node s) return;
        var a = ops(s.node);
        if (a.Count < 2) return;
        @out.Add((s, a, t.u32(s.node + 0x18)));
    }

    // rcfact.py:49
    public static string fmt(Operand d) {
        string s = $"k{d.kind}";
        if (d.name is not null) s += F(" %s#%s", d.name, d.sid);
        if (d.disp is not null) s += $" [+{d.disp}]";
        if (d.val is not null) s += $" {d.val}";
        if (on(d.defd)) s += " def";
        return s;
    }

    // rcfact.py:56
    internal static void show() {
        foreach (var (saved, a, nk) in @out) {
            var b = saved.before;
            bool moved = !b.Select(x => x.p).SequenceEqual(a.Select(x => x.p));
            print(F("node op %#x kind %d key %08x %s", saved.op, saved.kind, nk, moved ? "REORDERED" : ""));
            print("   before: " + " | ".Join(b.Select(fmt)));
            print("   after : " + " | ".Join(a.Select(x => F("%s key %08x", fmt(x), x.key))));
        }
    }

    // rcfact.py:4
    public static void main(Lst<string> argv) {
        string src = read(argv[0]);
        Lst<string> flags = argv.Count > 1 ? argv.Cut(1) : ["/O2"];
        t = new();
        il = new(t);
        @out.Clear();
        t.on("FactCanonSort", enter: enter, leave: leave);
        var r = t.run(src, flags);
        print("rc", r.Get("rc"), "sorted nodes with >= 2 operands:", @out.Count);
        show();
    }
}
