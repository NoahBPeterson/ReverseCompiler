namespace scripts;

/// <summary>scopecheck @LIST: TEST SET, analysis.  For the true first list (GlobalOptimize:enter) of each function: the scopes captured at ItfRemoveScopes 100cc6d0 (rcil0, F.scopes), and for every scope mark 0x577 with a variable whether that variable's base is in an inner scope there</summary>
public static class scopecheck {
    public static void main(Lst<string> argv) {
        int n = 0, marks = 0, inner = 0, noscopes = 0;
        foreach (string a in read(argv[0].TrimStart('@')).Words()) {
            if (rcfix.truth(a, "first") is not { } d || d["F"].As<rcil.Fun>() is not { } F) continue; n++;
            long bas(long s) => F.syms.Has(s) && F.syms[s].@base is long b && b != 0 ? b : s;
            var of = new HashSet<long>(); foreach (var s in F.scopes ?? []) if (!s.whole) foreach (long b in s.syms) of.Add(bas(b));
            if ((F.scopes ?? []).Count == 0) noscopes++;
            var M = F.rows.Where(r => (r.fl & 1) != 0 && r.op == 0x577 && (r.src ?? []).Count == 0 && (r.dst ?? []).Count > 0 && r.dst![0].k == 2).ToList();
            int i = M.Count(r => of.Contains(bas(r.dst![0].sym!.Value))); marks += M.Count; inner += i;
            print($"{a}: scopes {(F.scopes ?? []).Count} (inner {(F.scopes ?? []).Count(s => !s.whole)}), marks {M.Count}, their variable in an inner scope {i}");
        }
        print($"{n} functions, without captured scopes {noscopes}; marks {marks}, in an inner scope {inner}");
    }
}
