namespace scripts;

/// <summary>oneall LIST.json OUT SECS [PROCS]: the whole reader on a list of addresses, results to runs/low/OUT.jsonl</summary>
public static class oneall {
    public static void main(Lst<string> argv) {
        Lst<string> A = new(Json.load(argv[0]).As<Lst<Val>>()!.Select(a => (string)a)); string p = rcpath.in_project($"runs/low/{argv[1]}.jsonl"); var o = new Obj { { "secs", float64(argv[2]) }, { "tops", 2 } };
        var done = new Dict<string, Obj>();
        if (File.Exists(p)) foreach (var l in lines(p)) { var r = Json.loads(l).As<Obj>()!; done[r.Str("addr")] = r; }
        var todo = A.Where(a => !done.Has(a)).ToLst();
        heavy.turn();
        double t0 = time();
        using (var f = writer(p, more: true, crlf: false))
            foreach (var (n, z) in enumerate(Pool.map("rcread.job", todo.Select(a => (object?)new Tup(a, Val.Of(o))), argv.Count > 3 ? int64(argv[3]) : 2))) {
                var r = z.As<Obj>()!;
                done[r.Str("addr")] = r;
                f.WriteLine(Json.dumps(r)); f.Flush();
                if (n % 60 == 59) print(F("%d of %d, %d exact, %.0f s", n + 1, todo.Count, done.Values.Count(x => x.Get("rows") == 0), time() - t0));
            }
        var D = A.Select(a => done[a]).ToLst();
        print(F("%d functions, exact %d, first text exact %d, no text %d, %.0f s", D.Count, D.Count(x => x.Get("rows") == 0), D.Count(x => x.Get("low") == 0), D.Count(x => !x.Has("rows")), time() - t0));
    }
}
