namespace scripts;

/// <summary>listrt FILE.cpp [text] [NAME ..]: round trip of a probe file through the printer: the compiler's first list of each function is printed as a text, that text is compiled again, the two lists are
/// compared (rcprint.Canon). One line per function; with "text" the printed function too</summary>
public static class listrt {
    public static void main(Lst<string> argv) {
        bool text = argv.Contains("text"); var W = argv.Cut(1).Where(x => x != "text").ToLst();
        Lst<string> fl = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"];
        var c = rcil0.capture(read(argv[0]), fl); long ok = 0, n = 0;
        foreach (var (nm, F) in c.funcs.Items) {
            if (nm.StartsWith("??$") || W.Count > 0 && !W.Any(w => nm == w || nm.Contains("?" + w + "@"))) continue;
            n += 1;
            string t; Lst<string> A = new rcprint.Canon(F).lines, B = [];
            try { t = new rcil2c.Printer(F).text(); }
            catch (Exception e) { print(F_("%-8s not printed: %s", nm, e.Message)); continue; }
            var q = rcil0.capture(t, fl).funcs.Get("rt_fn");
            if (q is not null) B = new rcprint.Canon(q).lines;
            bool same = A == B; if (same) ok += 1;
            print(F_("%-8s %s", nm, same ? "the same list" : q is null ? "does not compile" : "OTHER LIST"));
            if (!same) foreach (var x in difflib.unified_diff(A, B, lineterm: "", n: 0).Where(x => !x.StartsWith("---", "+++", "@@"))) print("      " + x);
            if (text) print(t.Cut(t.RIndex("\n", 0, t.Index("rt_fn(")) + 1).TrimEnd());
        }
        print(F_("%d functions, %d with the same list", n, ok));
    }
    static string F_(string f, params object?[] a) => Fmt.F(f, a);
}
