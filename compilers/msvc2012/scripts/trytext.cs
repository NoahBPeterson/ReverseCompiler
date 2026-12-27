namespace scripts;

/// <summary>
/// trytext ADDR FILE.cpp ..: compile hand-written variants of a known function (`rt_fn`) and compare each with the compiler's true first list and code.
/// FILE may hold `//@@ OLD => NEW` lines behind the text: every such line is one more variant of the text in front of it (OLD replaced by NEW).
/// trytext ADDR -        prints the text the printer makes from the true first list (a start for FILE)
/// </summary>
public static class trytext {
    static void show(string tag, Obj r) {
        print(F("%-34s list %-5s code %-5s rows %s %s", tag.Cut(0, 34), r.Get("stm"), r.Get("code"), r.Get("rows"), r.Get("err")));
        if (r.Get("diff") is Val d && on(d)) foreach (var x in d.As<Lst<string>>()!.Cut(0, 8)) print("      ", x.Cut(0, 150));
        if (on(r.Get("stm")) && !on(r.Get("code"))) {
            var F2 = rcprint.stored<rcil.Fun>($"{rcprint.RT}/{D!.addr}.il0")!;
            print("       hidden:", "; ".Join(sorted(rcprint.fielddiff(D.F!, F2).Items.Select(z => $"{z.k} x{z.v}"))).Cut(0, 900));
            Counter<string> ops(rcil.Fun F) => new(F.rows.Where(z => (z.fl & 1) != 0).Select(z => Fmt.F("%x:%x", z.op, z.ty)));
            var (a, b) = (ops(D.F!), ops(F2));
            foreach (var k in set(a.Keys) | set(b.Keys)) if (a[k] != b[k]) print(F("       op %s: true %d, ours %d", k, a[k], b[k]));
            static Lst<string> raw(rcil.Fun F, bool names) => new(F.rows.Where(z => (z.fl & 1) != 0).Select(z => Fmt.F("%03x:%x", z.op, z.ty) + (names ? " " + ", ".Join(z.dst!.Select(o => rcil0.leaftext(F, o, true))) + " <- " + ", ".Join(z.src!.Select(o => rcil0.leaftext(F, o, true))) : "")));
            var (la, lb, na, nb) = (raw(D.F!, false), raw(F2, false), raw(D.F!, true), raw(F2, true));
            if (la.Count != lb.Count)
                foreach (var (how, i1, i2, j1, j2) in new SequenceMatcher<string>(la, lb).get_opcodes())
                    if (how != "equal") {
                        for (long i = max(0, i1 - 3); i < min(na.Count, i2 + 2); i++) print("       true ", i >= i1 && i < i2 ? "*" : " ", na[(int)i].Cut(0, 130));
                        for (long i = max(0, j1 - 3); i < min(nb.Count, j2 + 2); i++) print("       ours ", i >= j1 && i < j2 ? "*" : " ", nb[(int)i].Cut(0, 130));
                    }
        }
    }

    static rcprint.Cap? D;

    public static void main(Lst<string> argv) {
        var d = rcprint.truth_cap(argv[0]);
        D = d;
        if (d is null || d.F is null) { print("no true list"); return; }
        if (argv[1] == "-") { print(new rcil2c.Printer(d.F).text()); return; }
        foreach (var f in argv.Cut(1)) {
            var L = File.ReadAllText(f).Replace("\r", "").Split('\n').ToLst();
            var text = "\n".Join(L.Where(x => !x.StartsWith("//@@ ")));
            show(f, rcprint.compare(d, text));
            foreach (var x in L.Where(x => x.StartsWith("//@@ "))) {
                var p = x.Cut(5).Split(" => ", 2);
                if (!text.Contains(p[0])) { print("not in the text:", p[0]); continue; }
                show(p[1], rcprint.compare(d, text.Replace(p[0], p[1])));
            }
        }
    }
}
