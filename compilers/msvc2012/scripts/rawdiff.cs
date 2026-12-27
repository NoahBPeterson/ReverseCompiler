namespace scripts;

/// <summary>
/// rawdiff SAMPLE.. [show=ADDR]: known functions printed from their true first list (`rcprint rt` ran before): the raw instructions of both first lists, not the statements.
/// The statement form hides copies through temporaries of the compiler and the order of evaluation; both are visible to the optimizer. Kinds of difference, counted for functions with equal and with other code.
/// </summary>
public static class rawdiff {
    static Lst<rcil.Row> ins(rcil.Fun F) => new(F.rows.Where(z => (z.fl & 1) != 0));
    static string kindof(rcil.Fun F, rcil.Leaf o) => o.sym is long s && F.syms.Get(s) is { } y ? "k" + y.kind : o.k == 1 ? "tmp" : "K" + o.k;
    static string shape(rcil.Fun F, rcil.Row z) => Fmt.F("%03x:%x ", z.op, z.ty) + ",".Join(z.dst!.Select(o => kindof(F, o))) + "<-" + ",".Join(z.src!.Select(o => kindof(F, o)));
    static string raw(rcil.Fun F, rcil.Row z) => Fmt.F("%03x:%x ", z.op, z.ty) + ", ".Join(z.dst!.Select(o => rcil0.leaftext(F, o, true))) + " <- " + ", ".Join(z.src!.Select(o => rcil0.leaftext(F, o, true)));

    public static void main(Lst<string> argv) {
        string? only = argv.FirstOrDefault(x => x.StartsWith("show="))?[5..];
        Dict<string, Counter<string>> N = new([("same code", new()), ("other code", new())]); Dict<string, Lst<string>> ex = new(); Counter<string> n = new();
        foreach (var nm in argv.Where(x => !x.StartsWith("show=")))
            foreach (var a in rcprint.sample(nm)) {
                string p = $"{rcprint.RT}/{a}.json", q = $"{rcprint.RT}/{a}.il0";
                if (only is not null && a != only || !File.Exists(p) || !File.Exists(q)) continue;
                var r = Json.obj(p); if (rcprint.truth_cap(a)?.F is not { } F1) continue;
                var F2 = rcprint.stored<rcil.Fun>(q)!; string c = on(r.Get("code")) ? "same code" : "other code"; string l = on(r.Get("stm")) ? "list equal" : "list other";
                var (A, B) = (ins(F1), ins(F2)); Lst<string> la = new(A.Select(z => shape(F1, z))), lb = new(B.Select(z => shape(F2, z)));
                n[c] += 1; Set<string> K = new(); K.Add(l);
                if (l == "list equal") {
                    if (la == lb) K.Add("list equal, raw equal");
                    else {
                        Counter<string> x = new(la), y = new(lb);
                        if (la.Count == lb.Count && sorted(la) == sorted(lb)) K.Add("list equal, raw: order of evaluation only");
                        foreach (var k in set(x.Keys) | set(y.Keys)) if (x[k] != y[k]) K.Add((x[k] > y[k] ? "only true  " : "only ours  ") + k);
                    }
                }
                foreach (var k in K) { N[c][k] += 1; ex.SetDefault(k, new Lst<string>()).Add(a); }
                if (only is not null)
                    foreach (var (how, i1, i2, j1, j2) in new SequenceMatcher<string>(la, lb).get_opcodes())
                        if (how != "equal") {
                            for (long i = max(0, i1 - 3); i < min(A.Count, i2 + 2); i++) print("  true ", i >= i1 && i < i2 ? "*" : " ", raw(F1, A[(int)i]).Cut(0, 150));
                            for (long i = max(0, j1 - 3); i < min(B.Count, j2 + 2); i++) print("  ours ", i >= j1 && i < j2 ? "*" : " ", raw(F2, B[(int)i]).Cut(0, 150));
                            print("");
                        }
            }
        print("functions", n["same code"], "with the same code,", n["other code"], "with other code");
        foreach (var k in sorted(set(N["same code"].Keys) | set(N["other code"].Keys), k => (-(double)N["other code"][k] / max(1, n["other code"]) + (double)N["same code"][k] / max(1, n["same code"]), k)).Cut(0, 60))
            print(F("%4d other %4d same  %-70s %s", N["other code"][k], N["same code"][k], k.Cut(0, 70), " ".Join(ex[k].Cut(0, 2))));
    }
}
