namespace scripts;

/// <summary>chkprt FILE.cpp [show=1] [NAME ..]: round trip of own functions through the printer: the compiler's first list of the file -> text -> compiled again: are statements, operations, alias numbers,
/// flow graph and code the same (`rcprint rt` for a file of one's own; RC_PRINT=rule switches a rule of the printer off)</summary>
public static class chkprt {
    public static void main(Lst<string> argv) {
        var W = argv.Cut(1).Where(x => !x.Contains('=')).ToLst(); string t = read(argv[0]); var fl = rcext.FLAGS.Copy();
        var c = rcil0.capture(t, fl); int n = 0, ok = 0;
        if (c.funcs.Count == 0) print((c.@out ?? "").Cut(-600));
        foreach (var (nm, F) in c.funcs.Items) {
            if (W.Count > 0 && !W.Contains(nm)) continue;
            var d = new rcprint.Cap { addr = "own_" + nm, F = F, flags = fl };
            (d.code, _) = rcprint.objcode(t, fl, nm);
            string x; Obj r;
            try { x = new rcil2c.Printer(F).text(); } catch (rcil2c.Unsupported e) { print(F_(nm), "unsupported", e.Message); continue; }
            try { r = rcprint.compare(d, x); } catch (Exception e) { print(F_(nm), errname(e), e.Message.Cut(0, 120)); continue; }
            n++;
            if (on(r.Get("code"))) ok++;
            print(F_(nm), " ".Join(new[] { "err", "stm", "ops", "al", "cfg", "code", "rows" }.Where(r.Has).Select(k => $"{k}={r[k]}")));
            if (argv.Contains("show=1")) {
                int i = x.LastIndexOf("extern \"C\"", x.IndexOf("rt_fn("));
                print(x[(i < 0 ? 0 : i)..]);
                foreach (var k in new[] { "diff", "asm" }) if (r.TryGet(k, out var q)) print("   " + "\n   ".Join(rcprint.texts(q)));
            }
        }
        print(n, "functions, same code", ok);
        static string F_(string s) => s.PadRight(12);
    }
}
