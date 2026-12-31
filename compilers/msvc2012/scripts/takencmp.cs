namespace scripts;

/// <summary>takencmp @LIST: TEST SET, analysis.  Per function: nameless locals (kind 4, no name) and how many have their address taken (+9 bit 1), and whole-object copies 0x525 variable to variable, in the true first list and in the list of our text printed from it.  Counts only</summary>
public static class takencmp {
    static (int nl, int tk, int cp) count(rcil.Fun F) {
        var N = F.syms.Values.Where(s => s.kind == 4 && string.IsNullOrEmpty(s.name)).ToList();
        int cp = F.rows.Count(r => (r.fl & 1) != 0 && r.op == 0x525 && (r.dst ?? []).Count == 1 && (r.src ?? []).Count == 1 && r.dst![0].k == 2 && r.src![0].k == 2);
        return (N.Count, N.Count(s => ((s.f9 ?? 0) & 2) != 0), cp);
    }
    public static void main(Lst<string> argv) {
        int[] S = new int[6]; int n = 0, fewer = 0;
        foreach (string a in read(argv[0].TrimStart('@')).Words()) {
            Obj? d0; try { d0 = rcfix.truth(a, "first"); } catch (Exception) { continue; } if (d0 is not { } d || d["F"].As<rcil.Fun>() is not { } T) continue;
            string text; try { text = argv.Count > 1 ? (System.IO.File.Exists($"{argv[1]}/{a}.cpp") ? rcname.expand(new rcread.Src(System.IO.File.ReadAllText($"{argv[1]}/{a}.cpp")).text()) : null!) : new rcil2c.Printer(T).text(); if (text is null) continue; } catch (Exception) { continue; }
            var M = rcil0.capture(text, d["flags"].As<Lst<string>>()!.Concat(["/w"]), point: "GlobalOptimize:enter", only: q => q == "rt_fn").funcs.Get("rt_fn"); if (M is null) continue;
            var (a1, b1, c1) = count(T); var (a2, b2, c2) = count(M); n++; S[0] += a1; S[1] += b1; S[2] += c1; S[3] += a2; S[4] += b2; S[5] += c2; if (c2 < c1) fewer++;
        }
        print($"{n} functions; source: nameless locals {S[0]}, address taken {S[1]}, object copies {S[2]} | ours: {S[3]}, {S[4]}, {S[5]}; functions with fewer copies in ours {fewer}");
    }
}
