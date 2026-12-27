namespace scripts;

/// <summary>subb TAGS ADDR [diff] &lt; variants (block = name line + lines `old ==> new` (\n = line break), empty line between): on the best stored text of the runs</summary>
public static class subb {
    public static void main(Lst<string> argv) {
        string P = rcpath.in_project("runs/low/"), a = argv[1]; Obj? B = null;
        foreach (var t in argv[0].SplitBy(","))
            foreach (var l in lines(!t.StartsWith("rcbench", StringComparison.Ordinal) ? P + t + ".jsonl" : rcpath.in_project("runs/") + t + ".jsonl"))
                if (l.Cut(null, 60).Contains(a)) {
                    var r = Json.loads(l).As<Obj>()!; r["rows"] = r.Get("rows", r.Get("best_rows")); r["flags"] = on(r.Get("flags")) ? r["flags"] : r.Get("best_flags");
                    if (r["addr"] == a && on(r.Get("text")) && (B is null || r["rows"] < B["rows"])) B = r;
                }
        if (B is null) throw new TypeError("no stored text of " + a);
        long va = int64(a, 16), n = rctruth.size_of(a)!.Value; var T = new Dict<string, string> { ["base"] = B.Str("text") };
        foreach (var b in Console.In.ReadToEnd().Replace("\r\n", "\n").Strip("\n").SplitBy("\n\n")) {
            var L = b.SplitBy("\n"); string t = T["base"];
            if (L[0].StartsWith('+')) {                             // +NAME of an earlier variant
                var (nm, _, @base) = L[0].Cut(1).Partition(" on "); t = T[@base]; L[0] = nm;
            }
            foreach (var x in L.Cut(1)) {
                var (o, _, w) = x.Partition(" ==> "); (o, w) = (o.Replace(@"\n", "\n"), w.Replace(@"\n", "\n"));
                if (t.CountOf(o) < 1) { print(L[0], "NOT FOUND", o.Cut(null, 80)); continue; }
                t = t.ReplaceN(o, w, 1);
            }
            T[L[0]] = t;
        }
        var R = rcbatch.run(new(T.Items.Select(q => ((Val)q.k, q.v, va, n))), new(B["flags"].As<Lst<Val>>()!.Select(f => (string)f)));
        static Lst<string> side(Lst<rccmp.GI> D) => new(D.Select(x => $"{x.mn} {x.ops}").Take(7));
        foreach (var k in T) {
            var r = R[k]; print(F("%-26s rows %s %s", k, r.ok == true ? r.rows : null, (r.err ?? "").Cut(-200).Replace("\n", " ")));
            if (argv.Contains("diff") && k != "base")
                foreach (var d in r.diff.Cut(null, 10)) print(F("     G %s\n     O %s", side(d.G), side(d.O)));
        }
    }
}
