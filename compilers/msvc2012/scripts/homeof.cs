namespace scripts;

/// <summary>homeof FILE.cpp [FLAG ..]: where each function's locals lie, as home cell numbers (0 = first parameter's), from the compiler's listing</summary>
public static class homeof {
    public static void main(Lst<string> argv) {
        var R = rccl.compile_text(read(argv[0]), argv.Count > 1 ? argv.Cut(1) : ["/O2", "/Gy", "/GS-", "/c"]);
        string T = R.listing!;
        var V = new Dict<string, long>();
        foreach (var l in T.Lines()) {
            var m = re.match(@"^(\S+?)(\$\d*) = (-?\d+)", l);             // name$ = place; a local of an inner scope is name$1, name$2 ..
            if (m is not null) V[m.g(1) + (m.g(2) == "$" ? "" : m.g(2))] = int64(m.g(3));
            m = re.match(@"^(\S+)\s+PROC", l);
            if (m is not null) {
                string cur = m.g(1); long sub = 0, push = 0;
                var vals = V; V = new();
                string body = T.Cut(T.Index(l));
                body = body.Cut(null, body.Index("ENDP"));
                foreach (var x in body.Lines()) {
                    var q = re.search(@"\bsub\s+rsp, (\d+)", x);
                    if (q is not null) { sub = int64(q.g(1)); break; }
                    if (re.search(@"\bpush\s+r", x) is not null) push += 8;
                }
                long f = sub + push + 8;
                print(F("%-6s frame %3d  %s", cur, f, "  ".Join(sorted(vals.Items).Select(t => $"{t.k}:{(t.v >= f ? $"home {fdiv(t.v - f, 8)}" : $"{t.v - f}")}"))));
            }
        }
    }
}
