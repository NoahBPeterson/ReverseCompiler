namespace scripts;

/// <summary>frthru RUN [N]: `obj.f = E; .. E ..` in the first text of the functions of a stored run: rows with every later E up to the next call read as obj.f, against the text as it is.
/// The value a store hands on to a later read takes the read's place in GoptOptimizeBlock, the statement keeps its own place in the list</summary>
public static class frthru {
    static readonly Rx SET = re.compile(@"^\s*(v\d+\.(?:m\d+_\d+_\d+\.f|o\d+)) = ((?:\([su]\d\))?([av]\d+));$"), CALL = re.compile(@"FUN_|\)->v\(|\(\*\)\(|_Interlocked|_mm_");
    public static bool load;
    /// <summary>[(number of the line, the member, E)] and the text with the reads turned, one per store that has a later use</summary>
    public static Lst<(long, string, string)> forms(string text) {
        var L = text.SplitBy("\n"); var o = new Lst<(long, string, string)>();
        long top = next(range(L.Count).Where(i => L[i].StartsWith("{")), 0);
        for (long i = top; i < L.Count; i++) {
            var m = SET.match(L[i]);
            if (m is null) continue;
            var (M_, E, w) = (m.g(1), m.g(2), m.g(3));
            var rx = re.compile($@"(?<![\w.&]){re.escape(E)}\b(?!\.)"); var def = re.compile($@"^\s*{w} = |&{w}\b"); var again = re.compile($@"^\s*{re.escape(M_)} = ");
            var N = L.Copy(); bool any = false;
            if (load && !L.Any(x => x.Contains("&" + M_.SplitBy(".")[0]))) continue;                      // the object's address stays here: nothing can reach it
            if (load) rx = re.compile($@"(?<=\*\(\w{{1,3}}\*\)\(?){re.escape(E)}\b(?!\.)");               // only a load or store through the value
            for (long k = i + 1; k < L.Count; k++) {
                if (def.Has(L[k]) || again.Has(L[k])) break;
                string t = rx.sub(M_, L[k]);
                if (t != L[k]) { N[k] = t; any = true; }
                if (CALL.Has(L[k]) || L[k].Contains("}") || re.match(@"^\s*L\d+:", L[k]) is not null) break;
            }
            if (any) o.Add((i, M_, "\n".Join(N)));
        }
        return o;
    }
    public static object? f(Val h) {
        string a = (string)h[0]; long va = int64(a, 16), size = (long)h[1]; load = h.As<Lst<Val>>()!.Count > 2 && (string)h[2] == "load";
        try {
            string? t = rcread.start(a, new());
            if (!on(t)) return new Lst<Val>();
            var F_ = forms(t!);
            if (F_.Count == 0) return new Lst<Val>();
            var J = new Lst<string>([t!]); foreach (var q in F_) J.Add(q.Item3);
            // all of them at once
            string all = t!; for (long n = 0; n < 12; n++) { var g = forms(all); if (g.Count == 0) break; all = g[0].Item3; }
            J.Add(all);
            var X = rcbatch.run(new(new Set<string>(J).Select(x => ((Val)x, x, va, size))), game.flags(a));
            long d(string x) => rcread.dist(X[x]);
            return new Lst<Tup>([new Tup(a, size, d(t!), d(all), Val.Of(new Lst<long>(F_.Select(q => d(q.Item3)))))]);
        } catch (Exception) { return new Lst<Val>(); }
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!;
        string how = argv.Count > 1 ? argv[1] : "";
        var Q = flat(Pool.map("scripts.frthru.f", R.Select(r => (object?)new Tup(r[0], r[1], how)), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/frame_thru.json"));
        print(R.Count, "functions,", Q.Count, "with such a store");
        print("exact as it is", Q.Count(q => q[2] == 0), "all turned", Q.Count(q => q[3] == 0));
        print("all turned: fewer", Q.Count(q => q[3] < q[2]), "more", Q.Count(q => q[3] > q[2]), "same", Q.Count(q => q[3] == q[2]));
        print("lost", Q.Where(q => q[2] == 0 && q[3] != 0).Select(q => (string)q[0]).ToLst().Cut(0, 20));
        print("gained", Q.Where(q => q[2] != 0 && (q[3] == 0 || q[4].As<Lst<Val>>()!.Any(x => x == 0))).Select(q => (string)q[0]).ToLst().Cut(0, 30));
        print("one of them exact", Q.Count(q => q[2] != 0 && q[4].As<Lst<Val>>()!.Any(x => x == 0)), "one of them fewer", Q.Count(q => q[2] != 0 && q[4].As<Lst<Val>>()!.Any(x => x < q[2])));
    }
}
