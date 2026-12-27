namespace scripts;

/// <summary>nearmiss FILE.jsonl OUT.json [MAX]: the differing machine rows of every stored best text with at most MAX (8) of them: {address: [[tag, [original rows], [our rows]], ..]}</summary>
public static class nearmiss {
    public static void main(Lst<string> argv) {
        long most = argv.Count > 2 ? int64(argv[2]) : 8; var res = new Obj();
        foreach (var l in lines(argv[0])) {
            var r = Json.loads(l).As<Obj>()!; if (!on(r.Get("text")) || r.Long("rows", 0) is not (> 0 and var n) || n > most) continue;
            long va = int64(r.Str("addr"), 16), size = r.Long("size"); var fl = r["flags"].IsStr ? r.Str("flags").Words() : r.List("flags").Select(f => (string)f).ToLst();
            var q = rcbatch.run([(1, r.Str("text"), va, size)], fl)[1]; if (q.ok != true) continue;
            string side(Lst<rccmp.GI> L) => string.Join("\n", L.Select(x => $"{x.addr:x}\t{x.mn}\t{x.ops}"));
            res[r.Str("addr")] = string.Join("\f", q.diff.Select(d => $"{d.tag}\v{side(d.G)}\v{side(d.O)}"));
        }
        save(argv[1], Json.dumps(res)); print(res.Count, "functions");
    }
}
