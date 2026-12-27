namespace scripts;

/// <summary>variadic scan (rcsig.variadic) against the debug records: the game (functions with a record) and the projects (all)</summary>
public static class vartest {
    /// <summary>number of the fixed parameters of a variadic function by its record, None for another function</summary>
    static long? fixed_(Obj s, bool member) => s.List("params").Cut(-1) == new Lst<Val> { "void" } ? s.List("params").Count - 1 + (member ? 1 : 0) : null;

    static string judge(Dict<long, long> V, Dict<long, long?> R) => F("true %d wrong count %d false %d missed %d", V.Items.Count(q => R.Has(q.k) && R[q.k] == q.v), V.Items.Count(q => R.Has(q.k) && R[q.k] is long n && n != q.v),
        V.Count(a => R.Has(a) && R[a] is null), R.Items.Count(q => q.v is not null && !V.Has(q.k)));

    public static void main(Lst<string> argv) {
        var old = dict(Json.obj(rcpath.in_project("data/variadic.json")).Items.Select(q => (int64(q.k, 16), (long)q.v)));
        var @new = rcsig.variadic();
        var rec = new Dict<long, long?>();
        foreach (var f in listdir(rcpath.in_project("local/pdbfull")))
            if (f.StartsWith("0x")) {
                var s = Json.obj(rcpath.in_project("local/pdbfull/") + f);
                if (s.Has("params") && s.Get("tier") == "high") rec[int64(f.Cut(null, -5), 16)] = fixed_(s, on(s.Get("class")) && !pdbfull._static_member(s));
            }
        print("game: list", old.Count, "->", @new.Count, "| records", rec.Count, "| old:", judge(old, rec), "| new:", judge(@new, rec));
        print("   missed", rec.Items.Where(q => q.v is not null && !@new.Has(q.k)).Select(q => hex(q.k)).ToLst().Cut(null, 12), "false", @new.Where(a => rec.Has(a) && rec[a] is null).Select(a => hex(a)).ToLst().Cut(null, 6));
        foreach (var p in rcext.PROJECTS) {
            var P = rcext.use(p)!; var V = rcsig.variadic(); var R = new Dict<long, long?>();
            foreach (var (a, _, _) in rcext.functions(p)) { var s = P.get(a)!; R[a] = fixed_(s, on(s.Get("class")) && !P.static_member(s)); }
            print(p, V.Count, judge(V, R), R.Items.Where(q => q.v is not null && !V.Has(q.k)).Take(4).Select(q => rcext.info(q.k)!.name.Cut(null, 40)).ToLst(), V.Where(a => R.Has(a) && R[a] is null).Take(4).Select(a => rcext.info(a)!.name.Cut(null, 40)).ToLst());
        }
    }
}
