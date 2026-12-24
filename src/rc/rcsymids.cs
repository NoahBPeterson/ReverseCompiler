/// <summary>symbol numbers (sym+0x20) of every named symbol of each function, as the optimizer first sees them</summary>
public static partial class rcsymids {
    internal static rcil.IL il = null!;
    /// <summary>(name of the function, its symbols: number, name)</summary>
    internal static readonly Lst<(string fname, Lst<(long id, string name)> syms)> got = [];

    // rcsymids.py:6
    public static void enter(rctrace.Tracer t, rctrace.Ctx c) {
        il.reset();
        long f = il.func();
        string fname;
        try { fname = t.cstr(t.u32(t.u32(f) + 4), 80); }
        catch (Exception) { fname = "?"; }
        var rows = il.read(f); var syms = new Dict<long, string>();
        var seen = new Set<long>();
        void walk(rcil.Leaf o, long depth = 0) {
            if (seen.Has(o.p!.Value) || depth > 6) return;
            seen.Add(o.p.Value);
            foreach (long? k in (long?[])[o.sym, o.msym])
                if (on(k)) {
                    var d = il.sym(k!.Value);
                    if (!on(d.phys)) syms[d.id!.Value] = on(d.name) ? d.name! : $"t{d.id}";
                }
            foreach (long? k in (long?[])[o.@base, o.index])
                if (on(k))
                    try { walk(il.leaf(k!.Value), depth + 1); }
                    catch (MemoryError) { }
        }
        foreach (var r in rows)
            foreach (var o in (r.src ?? []) + (r.dst ?? [])) walk(o);
        got.Add((fname, sorted(syms.Items.Select(q => (q.k, q.v)))));
    }

    // rcsymids.py:30
    internal static void show() {
        foreach (var (fname, s) in got)
            print(fname.Cut(null, 28), " ".Join(s.Select(q => $"{q.name}#{q.id}")).Cut(null, 200));
    }

    // rcsymids.py:4
    public static void main(Lst<string> argv) {
        string src = read(argv[0]);
        var t = new rctrace.Tracer(); il = new(t); got.Clear();
        t.on("GlobalOptimize", enter: enter);
        var r = t.run(src, (Lst<string>)["/O2"] + argv.Cut(1), timeout: 60);
        print("rc", r.Get("rc"));
        show();
    }
}
