namespace scripts;

/// <summary>drows TAGS ADDR..: only the differing rows of the best stored texts</summary>
public static class drows {
    public static void main(Lst<string> argv) {
        var W = argv.Cut(1).Where(x => x.StartsWith("0x")).ToLst(); var B = new Dict<string, Obj>();
        foreach (var t in argv[0].SplitBy(","))
            foreach (var l in lines(rcpath.in_project(t.StartsWith("rcbench") ? $"runs/{t}.jsonl" : $"runs/low/{t}.jsonl"))) {
                var r = Json.loads(l).As<Obj>()!; r["rows"] = r.Get("rows", r.Get("best_rows")); r["flags"] = on(r.Get("flags")) ? r["flags"] : r.Get("best_flags");
                string a = r.Str("addr");
                if (W.Contains(a) && on(r.Get("text")) && !r["rows"].IsNone && (!B.Has(a) || r["rows"] < B[a]["rows"])) B[a] = r;
            }
        foreach (var a in W) {
            var g = B[a]["flags"]; Lst<string> f = g.IsStr ? ((string)g).Words() : new(g.As<Lst<Val>>()!.Select(x => (string)x));
            long size = rctruth.size_of(a)!.Value;
            var r = rcbatch.run([(0, B[a].Str("text"), int64(a, 16), size)], f)[0];
            print("=====", a, size, "rows", r.ok == true ? r.rows : null, f.Contains("/fp:fast") ? "fast" : "", (r.err ?? "").Cut(-150));
            foreach (var d in r.diff) print(F("  G %s\n  O %s", d.G.Select(x => F("%x %s %s", x.addr, x.mn, x.ops)).ToLst().Cut(null, 8), d.O.Select(x => $"{x.mn} {x.ops}").ToLst().Cut(null, 8)));
        }
    }
}
