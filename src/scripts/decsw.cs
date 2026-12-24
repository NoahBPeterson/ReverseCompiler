namespace scripts;

/// <summary>decsw N SEED [MIN MAX]: functions with a subtract chain (`dec r; je` / `sub r,imm8; je` behind a test or another step), rows of the first text</summary>
public static class decsw {
    public static void main(Lst<string> argv) {
        var (lo, hi) = argv.Count > 3 ? (int64(argv[2]), int64(argv[3])) : (24L, 900L);
        long n = 0, m = 0, ok = 0;
        foreach (var (va, z) in game.pick(int64(argv[0]), int64(argv[1]), lo, hi)) {
            rcfn.Fn f;
            try { f = new rcfn.Fn(va, z); } catch (Exception) { continue; }
            n += 1;
            var I = f.ins;
            if (!any(range(1, I.Count - 1), k => I[k].mn is "dec" or "sub" && I[k].ops[0].k == "r" && (I[k].mn == "dec" || I[k].ops[1].k == "i") && I[k + 1].mn == "je" && I[k - 1].mn == "je")) continue;
            m += 1; string a = hex(va), t; Val d; rccmp.Res? r = null;
            try { t = rcread.start(a); r = rcbatch.run([(0, t, va, z)], game.flags(a))[0]; d = rcread.dist(r); }
            catch (Exception e) { (t, d) = ("", errname(e) + " " + e.Message.Cut(null, 60)); }
            ok += d == 0 ? 1 : 0;
            print(a, z, "rows", d, t.Contains("switch (") ? "switch" : "NO switch in the text", (r?.err ?? "").Cut(null, 80));
        }
        print(n, "functions,", m, "with a subtract chain, exact", ok);
    }
}
