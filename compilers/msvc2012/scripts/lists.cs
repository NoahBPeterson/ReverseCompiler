namespace scripts;

/// <summary>lists FILE.cpp [flags=..]: the list in front of the optimizer and the optimized list of every function of a source file.  lists SAMPLE.. | @LIST.json out=NAME [point=first|opt]: the compiler's true lists of functions with a known source as text:
/// runs/low/NAME.jsonl, one line per function: addr, lines, names (name -> kind, size, class, symbol bytes)</summary>
public static class lists {
    public static object? f(Val a) {
        string addr = (string)a[0], point = (string)a[1];
        try {
            var F = point == "first" ? rcprint.truth_cap(addr)?.F : rcfix.truth(addr, point)?.Get("F").As<rcil.Fun>();
            if (F is null) return null;
            var c = new rcprint.Canon(F);
            var N = new Obj();
            foreach (var (k, n) in c.names.Items) if (F.syms.Get(k) is { } d) N[n] = Val.Of(new Lst<object?> { d.kind, d.tsize, d.cls, d.hex });
            return new Obj([("addr", addr), ("lines", Val.Of(c.lines)), ("names", Val.Of(N))]);
        }
        catch (Exception e) { return new Obj([("addr", addr), ("err", $"{errname(e)}: {e.Message.Cut(0, 120)}")]); }
    }
    public static void main(Lst<string> argv) {
        string Opt(string k, string d) => argv.FirstOrDefault(x => x.StartsWith(k + "="))?[(k.Length + 1)..] ?? d;
        if (argv.FirstOrDefault(x => x.EndsWith(".cpp")) is { } file) {   // a probe: both lists of every function of the file, side by side
            var fl = new Lst<string>(Opt("flags", "/O2 /Ob2 /Oi /GS- /GR- /MT").SplitBy(" ")); string text = read(file);
            var (P, Q) = (rcil0.capture(text, fl, point: rcfix.POINTS["first"]), rcil0.capture(text, fl, point: rcfix.POINTS["opt"]));
            if (P.rc != 0) print(P.@out);
            foreach (var (k, F) in P.funcs.Items) {
                print("==", k); foreach (string x in new rcprint.Canon(F!).lines) print("  first ", x);
                if (Q.funcs.Get(k) is { } G) foreach (string x in new rcprint.Canon(G).lines) print("  opt   ", x);
            }
            return;
        }
        var A = new Lst<string>(argv.Where(x => !x.Contains('=')).SelectMany(x => x.StartsWith("@") ? Json.load(x[1..]).As<Lst<Val>>()!.Select(q => (string)q) : rcprint.sample(x)));
        string p = rcpath.in_project($"runs/low/{Opt("out", "lists")}.jsonl"), pt = Opt("point", "first");
        long n = 0;
        using (var h = writer(p))
            foreach (var r in Pool.map("scripts.lists.f", A.Select(a => (object?)new Tup(a, pt)), game.procs))
                if (r.As<Obj>() is { } o) { h.WriteLine(Json.dumps(o)); n += 1; }
        print(n, "of", A.Count, "lists,", p);
    }
}
