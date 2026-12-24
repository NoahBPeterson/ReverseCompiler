namespace scripts;

/// <summary>ehshare OUT: exact share of the functions with an exception table by the kinds of their unwind actions, projects and game (first2)</summary>
public static class ehshare {
    static Lst<Val> L(string f) => Json.load(rcpath.in_project($"runs/low/{f}.json")).As<Lst<Val>>()!;
    static string kinds(long a) => rceh.info(a) is { } x ? "+".Join(sorted(set(x.states.Select(s => s.act != 0 ? rceh.funclet(s.act).Item1 : "none")))) : "unread";

    sealed class Share { public long n, exact, gn, gexact; public Lst<string> names = []; }

    public static void main(Lst<string> argv) {
        Dict<string, Share> T = new(() => new Share()); string? cur = null;
        foreach (var r in sorted(L(argv[0]), r => (string)r[0])) {
            var q = ((string)r[0]).SplitBy(":"); if (q.Count != 2) throw new ValueError("not PROJECT:ADDRESS: " + (string)r[0]);
            string p = q[0]; long a = int64(q[1], 16);
            if (p != cur) { rcext.use(p); cur = p; }
            if (rcpe.has_cxx_eh(a)) { var t = T[kinds(a)]; t.n += 1; t.exact += r[2] == 0 ? 1 : 0; t.names.Add((string)r[0]); }
        }
        rcext.use(null);
        foreach (var r in L("first2")) {
            long a = int64((string)r[0], 16);
            if (rcpe.has_cxx_eh(a)) { var t = T[kinds(a)]; t.gn += 1; t.gexact += r[2] == 0 ? 1 : 0; }
        }
        foreach (var (k, t) in sorted(T.Items, x => -x.v.n)) print(F("%-24s projects %3d exact %3d | game %3d exact %3d  %s", k, t.n, t.exact, t.gn, t.gexact, " ".Join(t.names.Cut(null, 3))));
    }
}
