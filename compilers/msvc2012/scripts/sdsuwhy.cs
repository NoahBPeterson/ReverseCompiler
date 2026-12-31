namespace scripts;

/// <summary>sdsuwhy [PASSES.txt]: TEST SET, ranking only.  For the statements of the known source's optimized list that our printed text loses in GoptRebuildSdsu 1009b970 (rcfix passes): why did the source's own symbol stay without a link?  GdfInstrSdsu 100dbb80 links only a temporary (kind 3) without the mark +0xb bit 2, read once, in the same block, movable to the read (ch05.md 05.13.6);
/// so the answer is one of: a local (kind 4: named, or nameless as the value an inlined function returns), a parameter, the mark, no read, two reads, a read in another block, or none of these (movability, GdfSDSUInterf 1016c1c0).  Prints the counts and an example of each</summary>
public static class sdsuwhy {
    public static void main(Lst<string> argv) {
        string pf = argv.Count > 0 ? argv[0] : $"{rcfix.where("opt").dir}/passes.txt"; var L = System.IO.File.ReadAllLines(pf).Select(l => l.Split(" | ")).Where(q => q.Length >= 3 && q[1] == "GoptRebuildSdsu").GroupBy(q => q[0]);
        var C = new Dictionary<string, (int n, HashSet<string> f, string ex)>(); void add(string why, string a, string ex) { var c = C.GetValueOrDefault(why, (n: 0, f: new HashSet<string>(), ex: ex)); c.n++; c.f.Add(a); C[why] = c; }
        foreach (var g in L) {
            string a = g.Key; if (rcfix.truth(a) is not { } d || d["F"].As<rcil.Fun>() is not { } F) continue; var c = new rcprint.Canon(F); var (D, U) = rcfix.table(F); var blk = new Dictionary<long, int>(); var kind = new Dictionary<long, string>(); foreach (var (k, _, r) in c.@out) if (r?.i is long ri) kind[ri] = k;
            int b = 0; foreach (var r in F.rows) { if (r.i is not long ri) continue; string k = kind.GetValueOrDefault(ri, ""); if (k == "label") b++; blk[ri] = b; if (k is "if" or "goto" or "switch" or "ret") b++; }
            var lines = c.lines.Select(rcfix.bare).ToList(); var used = new HashSet<int>();
            foreach (var q in g) {
                string w = q[2]; int at = Enumerable.Range(0, lines.Count).FirstOrDefault(i => lines[i] == w && !used.Contains(i), -1); if (at < 0) { add("line not found", a, w); continue; } used.Add(at); var row = c.@out[at].Item3;
                var x = row.dst?.FirstOrDefault(); if (x?.sym is not long s || x.k is not (1 or 2) || !F.syms.Has(s)) { add("no symbol destination", a, w); continue; }
                var S = F.syms[s]; long rows0 = row.i ?? -1; var R = U.Get(s) ?? []; var Df = D.Get(s) ?? []; bool mark = S.hex is { Length: >= 24 } h && (Convert.ToInt32(h.Substring(22, 2), 16) & 4) != 0; string nm = S.name ?? "";
                string why = S.kind == 4 ? (nm == "" || nm.StartsWith('$') ? "local without a name" : "named local") : S.kind == 5 ? "parameter" : S.kind != 3 ? $"kind {S.kind}" : mark ? "temporary, never-link mark" : R.Count == 0 ? "temporary, no read" : R.Count > 1 ? "temporary, two or more reads" : R.Any(i => blk.GetValueOrDefault(i, -1) != blk.GetValueOrDefault(rows0, -2)) ? "temporary, read in another block" : Df.Count > 1 ? "temporary, written more than once" : "temporary, none of these";
                add(why, a, $"{a}: {w}  [{nm} k{S.kind} reads {R.Count} defs {Df.Count}]");
            }
        }
        foreach (var (why, (n, f, ex)) in C.OrderByDescending(q => q.Value.f.Count)) print($"{f.Count,4} functions {n,5} lines  {why}\n          e.g. {ex.Cut(0, 200)}");
    }
}
