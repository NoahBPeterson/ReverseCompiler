namespace scripts;

/// <summary>copysrc @LIST: TEST SET, analysis.  In the true first list of each function: every copy of a whole object from one variable into another (0x525, variable to variable, both of class 6) that our printed list lacks: is the source variable address-taken (+9 bit 1), named, a parameter, and how big.  Counts only</summary>
public static class copysrc {
    public static void main(Lst<string> argv) {
        var C = new Dictionary<string, int>();
        foreach (string a in read(argv[0].TrimStart('@')).Words()) {
            Obj? d0; try { d0 = rcfix.truth(a, "first"); } catch (Exception) { continue; } if (d0 is not { } d || d["F"].As<rcil.Fun>() is not { } F) continue;
            foreach (var r in F.rows) {
                if ((r.fl & 1) == 0 || r.op != 0x525 || (r.dst ?? []).Count != 1 || (r.src ?? []).Count != 1 || r.dst![0].k != 2 || r.src![0].k != 2) continue;
                var s = F.syms.Get(r.src[0].sym!.Value); var t = F.syms.Get(r.dst[0].sym!.Value); if (s is null || t is null) continue;
                string k = $"source {(s.kind == 5 ? "parameter" : s.kind == 4 ? (string.IsNullOrEmpty(s.name) ? "nameless local" : "named local") : "kind " + s.kind)}, address {(((s.f9 ?? 0) & 2) != 0 ? "taken" : "not taken")}; target {(string.IsNullOrEmpty(t.name) ? "nameless" : "named")}";
                C[k] = C.GetValueOrDefault(k) + 1;
            }
        }
        foreach (var (k, n) in C.OrderByDescending(q => q.Value)) print($"{n,5} {k}");
    }
}
