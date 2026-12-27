namespace scripts;

/// <summary>fpmark [N]: functions with a true source and a float compare: does the pair (relation, jump) tell /fp:fast from /fp:precise?
/// LoCmp 101860b0: precise = == / != with a parity jump; an ordered relation whose jump was turned round (if (C) S) ends as jb / jbe, one that was not as ja / jae;
/// fast = no parity jump, relation and operands as written (a constant or memory operand goes to the right).</summary>
public static class fpmark {
    public static void main(Lst<string> argv) {
        var A = game.pick(1L << 40, 3, 24, 3999);
        long n = argv.Count > 0 ? int64(argv[0]) : 400;
        var C = new Counter<(string, string)>(); Dict<(string, string), Lst<string>> ex = new(() => []); long seen = 0;
        foreach (var (va, size) in A) {
            if (seen >= n) break;
            rcfn.Fn f;
            try { f = new rcfn.Fn(va, size); } catch (Exception) { continue; }
            var I = f.ins;
            var K = enumerate(I).Where(q => q.x.mn is "comiss" or "comisd" or "ucomiss" or "ucomisd").Select(q => q.i).ToLst();
            if (K.Count == 0) continue;
            string a = hex(va); Lst<string> fl;
            try {
                if (!rctruth.has_truth(a)) continue;
                fl = rcbase.flags_for(a);
            }
            catch (Exception) { continue; }
            seen += 1;
            string fast = fl.Contains("/fp:fast") ? "fast" : "precise";
            Set<string> M = [];
            foreach (var k in K) {
                var j = next(I.Cut(k + 1, k + 5).Where(x => x.mn.At(0) == 'j' || x.mn.StartsWith("set", "cmov")), null!);
                if (j is null) continue;
                if (I[k].mn.At(0) == 'u') M.Add(j.mn is "jp" or "jnp" ? "eq parity" : "eq plain");
                else if (j.mn.At(0) == 'j') {
                    bool fwd = (on(j.ops[0].target) ? j.ops[0].target!.Value : int64(j.text.Words()[-1], 16)) > j.addr;
                    M.Add((fwd ? "fwd " : "back ") + (j.mn is "jb" or "jbe" ? "jb*" : j.mn is "ja" or "jae" ? "ja*" : j.mn));
                }
                else M.Add("value");
            }
            foreach (var m in M) {
                C[(fast, m)] += 1;
                ex[(fast, m)].Add(a);
            }
            C[(fast, "ALL")] += 1;
        }
        print(seen);
        foreach (var ((q, m), c) in sorted(C.Items, x => (x.k.Item2, x.k.Item1))) print(F("%-8s %-12s %4d  %s", q, m, c, " ".Join(ex[(q, m)].Cut(null, 4))));
    }
}
