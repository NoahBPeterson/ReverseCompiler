/// <summary>Compact reader for the decompiled compiler (local/c2decomp/fn, local/c1decomp/fn).
///
///   rc c2read NAME [NAME ..] [--full] [--calls] [--c1] [--lines A-B]
///   rc c2read --who NAME        callers of NAME
///   rc c2read --grep REGEX      functions whose decompiled text matches (name, hits)
///
/// NAME is a function name (exact, as in functions.tsv, namespace optional) or a hex va. Default output drops the
/// abort / progress boilerplate (AbortInProgress, ExitPass, the 0xdcbc progress word) and blank lines; --calls prints
/// only control flow and call lines (the pass order of a driver); --full prints everything.</summary>
public static partial class c2read {
    const string DOC = """
        Compact reader for the decompiled compiler (local/c2decomp/fn, local/c1decomp/fn).

          rc c2read NAME [NAME ..] [--full] [--calls] [--c1] [--lines A-B]
          rc c2read --who NAME        callers of NAME
          rc c2read --grep REGEX      functions whose decompiled text matches (name, hits)

        NAME is a function name (exact, as in functions.tsv, namespace optional) or a hex va. Default output drops the
        abort / progress boilerplate (AbortInProgress, ExitPass, the 0xdcbc progress word) and blank lines; --calls prints
        only control flow and call lines (the pass order of a driver); --full prints everything.

        """;

    /// <summary>(folder, [[address, size, name, number of callers, addresses of callees]], {address: file})</summary>
    // c2read.py:19
    public static (string d, Lst<Lst<string>> rows, Dict<string, string> files) load(bool c1 = false) {
        string d = rcpath.in_project("local/" + (c1 ? "c1decomp" : "c2decomp"));
        Lst<Lst<string>> rows = new(lines(d + "/functions.tsv").Skip(1).Select(l => l.SplitBy("\t")));
        Dict<string, string> files = new();
        foreach (var p in Directory.EnumerateFileSystemEntries(d + "/fn")) files[Path.GetFileName(p).SplitBy("_", 1)[0]] = p;
        return (d, rows, files);
    }

    // c2read.py:28
    public static Lst<Lst<string>> find(Lst<Lst<string>> rows, string name) {
        string n = name.ToLowerInvariant();
        return new(rows.Where(r => r[0].ToLowerInvariant() == n || r[2] == name || r[2].SplitBy("::")[-1] == name));
    }

    static readonly Rx _BOIL = re.compile(@"AbortInProgress|ExitPass\(|\+ 0xdcbc\) = 0;");
    static readonly Rx FLOW = re.compile(@"\b(if|else|while|for|do|switch|case|return|goto)\b|[A-Za-z_]\w*\(|^\S");

    // c2read.py:37
    public static string compact(string text, bool calls = false) {
        Lst<string> @out = [];
        var L = text.SplitBy("\n");
        long i = 0;
        while (i < L.Count) {
            string x = L[i];
            if (!on(x.Strip())) {
                i += 1;
                continue;
            }
            if (x.Contains("AbortInProgress") && x.Strip().StartsWith("if")) {
                // the compiler's abort check: skip the whole block up to its closing brace
                long j = i + 1;
                while (j < L.Count && L[j].Strip() != "}") j += 1;
                i = j + 1;
                continue;
            }
            if (_BOIL.search(x) is not null) {
                i += 1;
                continue;
            }
            if (calls && FLOW.search(x) is null) {
                i += 1;
                continue;
            }
            @out.Add(x.RStrip());
            i += 1;
        }
        return "\n".Join(@out);
    }

    // c2read.py:64
    public static void main(Lst<string> argv) {
        bool c1 = argv.Contains("--c1");
        bool full = argv.Contains("--full");
        bool calls = argv.Contains("--calls");
        Lst<string> args = new(argv.Where(a => !(a is "--c1" or "--full" or "--calls")));
        var (d, rows, files) = load(c1);
        if (on(args) && args[0] == "--who") {
            foreach (var h in find(rows, args[1])) {
                string va = h[0].ToLowerInvariant();
                Lst<Lst<string>> cs = new(rows.Where(r => r[4].SplitBy(",").Any(x => x.ToLowerInvariant() == va)));
                print(F("%s %s: called by %d: %s", h[0], h[2], cs.Count, " ".Join(cs.Select(r => F("%s:%s", r[2], r[1])))));
            }
            return;
        }
        if (on(args) && args[0] == "--grep") {
            var rx = re.compile(args[1]);
            Lst<(long, string, string)> res = [];
            foreach (var r in rows) {
                if (!files.TryGet(r[0].ToLowerInvariant(), out var p)) continue;
                string t = read(p);
                long n = rx.finditer(t).LongCount();
                if (n != 0) res.Add((n, r[2], r[1]));
            }
            foreach (var (n, name, sz) in sorted(res, reverse: true).Cut(null, args.Count > 2 ? int64(args[2]) : 60)) print(F("%4d %s:%s", n, name, sz));
            return;
        }
        (long, long)? rng = null;
        if (args.Contains("--lines")) {
            long k = args.Index("--lines");
            var ab = args[k + 1].SplitBy("-");
            if (ab.Count != 2) throw new ValueError(ab.Count < 2 ? F("not enough values to unpack (expected 2, got %d)", ab.Count) : "too many values to unpack (expected 2)");
            rng = (int64(ab[0]), int64(ab[1]));
            args = args.Cut(null, k) + args.Cut(k + 2);
        }
        foreach (var name in args) {
            var hs = find(rows, name);
            if (!on(hs)) {
                print(F("?? no function %s", name));
                continue;
            }
            foreach (var h in hs) {
                if (!files.TryGet(h[0].ToLowerInvariant(), out var p)) {
                    print(F("?? no file for %s %s", h[0], h[2]));
                    continue;
                }
                string t = read(p);
                string body = full ? t : compact(t, calls);
                if (rng is var (a, b)) body = "\n".Join(body.SplitBy("\n").Cut(a - 1, b));
                print(F("=== %s %s size=%s (%d lines, shown %d)", h[0], h[2], h[1], t.CountOf("\n"), body.CountOf("\n") + 1));
                print(body);
            }
        }
    }
}
