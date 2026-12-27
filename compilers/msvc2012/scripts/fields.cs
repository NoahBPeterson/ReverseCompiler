namespace scripts;

/// <summary>fields ADDR ..: known functions, the first list of the true source against that of the text the printer makes of it: the raw words of every pair of records that differ, statement by statement (rcprint fields counts them
/// over a sample).  For functions whose lists look equal and whose code differs: what the lists do not show</summary>
public static class fields {
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            var r = rcprint.roundtrip(a);
            print($"== {a} stm {r?.Get("stm")} code {r?.Get("code")} rows {r?.Get("rows")}");
            if (rcprint.truth_cap(a)?.F is not { } F1 || rcprint.stored<rcil.Fun>($"{rcprint.RT}/{a}.il0") is not { } F2) continue;
            var (A, B) = (new Lst<rcil.Row>(F1.rows.Where(x => (x.fl & 1) != 0)), new Lst<rcil.Row>(F2.rows.Where(x => (x.fl & 1) != 0)));
            if (A.Count != B.Count) {                              // a tuple only one of them has: what stands around it
                print("  instruction count", A.Count, B.Count);
                static string t(rcil.Row q) => $"{q.op:x3}({string.Join(",", q.src!.Select(o => o.k + (o.k == 7 ? "#" + o.val : "")))})";
                foreach (var l in difflib.unified_diff(new Lst<string>(A.Select(t)), new Lst<string>(B.Select(t)), lineterm: "", n: 2)) print("    " + l);
                continue;
            }
            var seen = new Set<(long, long)>();
            for (int i = 0; i < A.Count; i++) {
                var (x, y) = (A[i], B[i]);
                var D = new Lst<string>(rcprint.worddiff(x.hex!, y.hex!, 0x20, 0x34, 0x38).Select(z => "tuple " + z));
                foreach (var (w, la, lb) in new[] { ("src", x.src!, y.src!), ("dst", x.dst!, y.dst!) })
                    foreach (var (j, (m, n)) in enumerate(zip(la, lb))) {
                        if (m.hex is not null && n.hex is not null) {
                            var (p, q) = m.k is 5 or 6 ? (m.hex, n.hex) : (m.hex.Cut(0, 0x58), n.hex.Cut(0, 0x58));
                            foreach (var z in rcprint.worddiff(p, q, m.k == 6 ? [0x28] : [])) D.Add($"{w}{j} kind {m.k} {z}");
                        }
                        foreach (var (f, g) in new[] { (m.sym, n.sym), (m.msym, n.msym) })
                            if (on(f) && on(g) && !seen.Has((f!.Value, g!.Value))) {
                                seen.Add((f.Value, g.Value));
                                if (F1.syms.Get(f.Value) is { hex: string h1 } s1 && F2.syms.Get(g.Value) is { hex: string h2 } s2)
                                    foreach (var z in rcprint.worddiff(h1, h2, 0x20, 0x34, 0x38, 0x3c, 0x40)) D.Add($"{w}{j} symbol class {s1.kind}|{s2.kind} {z}");
                            }
                    }
                if (D.Count > 0) print($"  {i,4} op {x.op:x3} {string.Join("; ", D)}");
            }
        }
    }
}
