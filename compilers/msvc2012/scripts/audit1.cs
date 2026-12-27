namespace scripts;

/// <summary>audit1: every option / alternative of the reader whose code names no compiler routine in its method, comment or notes</summary>
public static class audit1 {
    static readonly Rx OPT = re.compile(@"\bopts(?:\.(?:Get|Has|Opt|Str|Long|TryGet)\(|\[)\s*""(\w+)""|\bon\(""(\w+)""|RCOBJ_(\w+)|\bsw\(""(\w+)"""), WORD = re.compile(@"\b[A-Z][A-Za-z]+\b"),
        FROM = re.compile(@"^\s*// \w+\.py:\d+"), NAME = re.compile(@"(\w+)(?:<[^>()]*>)?\("), PROP = re.compile(@"(\w+)\s*(?:\{|=>|$)"),
        PLAIN = re.compile(@"^(?:    |        )(?!\s|else\b|return\b|new\b|throw\b|await\b|yield\b|var\b|//)(?:[\w<>\[\],.?]+|\([^=]*?\)\??)(?: [\w<>\[\],.?]+| \([^=]*?\)\??)* \w+(?:<[^>()]*>)?\([^;]*\)(?: where [^{]*)?\s*(?:\{|=>)"), CLASS = re.compile(@"\b(?:class|struct|record|interface|enum) ");

    /// <summary>a function of a source file: its first and last line (counted from 1, the summary belongs to it), name, summary</summary>
    sealed record Fun(long lo, long hi, string name, string doc);

    /// <summary>the line in which the declaration that begins in line i ends: its closing bracket, or the semicolon of a body behind `=>`</summary>
    static long end(Lst<string> L, long i) {
        long depth = 0; string? open = null;                                         // open: the text or remark the scan is inside of
        for (long n = i; n < L.Count; n++) {
            string s = L[n];
            for (int k = 0; k < s.Length; k++) {
                char c = s[k]; string two = s.Cut(k, k + 2);
                if (open == "@") { if (two == "\"\"") k++; else if (c == '"') open = null; }
                else if (open is not null) { if (c == '\\') k++; else if (c == open[0]) open = null; }
                else if (two == "//") break;
                else if (c == '"') open = k > 0 && s[k - 1] == '@' || k > 1 && s[k - 1] == '$' && s[k - 2] == '@' ? "@" : "\"";
                else if (c == '\'') open = "'";
                else if (c is '{' or '(' or '[') depth++;
                else if (c is '}' or ')' or ']') { if (--depth == 0 && c == '}') return n; }
                else if (c == ';' && depth == 0) return n;
            }
            if (open is not "@") open = null;
        }
        return L.Count - 1;
    }

    static Lst<Fun> functions(Lst<string> L) {
        var F_ = new Lst<Fun>();
        foreach (var (i, ln) in enumerate(L)) {
            bool from = i > 0 && FROM.Is(L[i - 1]);                                   // the remark `// module.py:LINE` stands above most functions, not above helpers
            if (!from && !PLAIN.Is(ln) || CLASS.search(ln) is not null) continue;
            long top = from ? i - 1 : i, lo = top; while (lo > 0 && L[lo - 1].Strip().StartsWith("///")) lo--;
            var m = NAME.search(ln) ?? PROP.search(ln.RStrip(" {")); if (m is null) continue;
            string doc = System.Net.WebUtility.HtmlDecode(re.sub("</?summary>", "", " ".Join(L.Cut(lo, top).Select(x => x.Strip().Cut(3).Strip()))));
            F_.Add(new(lo + 1, end(L, i) + 1, m.g(1), doc));
        }
        return F_;
    }

    public static void main(Lst<string> argv) {
        string R = rcpath.in_project("");
        var AG = listdir(R + "agents").Select(a => $"{R}agents/{a}/notes.md").Where(File.Exists);
        string notes = read(rcpath.in_compiler("docs/rc_passes.md")) + "".Join(AG.Select(read));
        var NAMES = set(lines(R + "local/c2decomp/functions.tsv").Where(l => l.CountOf("\t") > 3).Select(l => l.SplitBy("\t")[2]).Where(n => re.fullmatch("[A-Z][a-z]+[A-Za-z]*[A-Z][A-Za-z]*", n) is not null));
        var @out = new Dict<string, (Set<string> r, Set<string> at, string doc)>();
        foreach (var mod in "rclow rcvar rckeep rcloop rcobj rcscope rcdtor rcjoin rcsub rcfn rcread rcalt rcwhole rcframe".Words())
            foreach (var f in listdir(rcpath.in_compiler("rc")).Where(x => x == mod + ".cs" || x.StartsWith(mod + ".") && x.EndsWith(".cs") && !x.EndsWith(".types.cs"))) {
                var L = read(rcpath.in_compiler("rc/" + f)).SplitBy("\n"); var F_ = functions(L);
                foreach (var (i, ln) in enumerate(L, 1))
                    foreach (var m in OPT.finditer(ln)) {
                        string k = next(m.groups().Where(x => on(x)).Select(x => x!));
                        var E = F_.Where(x => x.lo <= i && i <= x.hi).ToLst();
                        var e = E.Count > 0 ? max(E, x => x.lo) : null;
                        string txt = "\n".Join(e is not null && e.hi - e.lo < 260 ? L.Cut(e.lo - 1, e.hi) : L.Cut(max(0, i - 12), i + 12));
                        // methods called on the line
                        foreach (var c in re.findall(@"(?<![\w.])(?:this\.|L\.)?(\w+)\(", ln + (i < L.Count ? L[i] : "")))
                            foreach (var x in F_) if (x.name == c) txt += "\n" + "\n".Join(L.Cut(x.lo - 1, x.hi));
                        var q = @out.Get(k, ([], [], ""));
                        q.r.Update(WORD.findall(txt).Where(NAMES.Has)); q.at.Add($"{mod}:{(e is not null ? e.name : i)}");
                        if (q.doc == "" && e is not null) q.doc = e.doc;
                        @out[k] = q;
                    }
            }
        var no = @out.Items.Where(q => q.v.r.Count == 0).ToLst();
        print(@out.Count, "options;", no.Count, "without a routine");
        foreach (var (k, v) in no) {
            long n = re.finditer($"`{k}`", notes).Count(); var near = new Set<string>();
            foreach (var m in re.finditer($@"`{k}`|\*\*{k}\*\*", notes)) near.Update(WORD.findall(notes.Cut(max(0, m.start() - 500), m.end() + 500)).Where(NAMES.Has));
            print(F("%-9s %-34s notes %d %s | %s", k, ",".Join(sorted(v.at)).Cut(null, 34), n, ",".Join(sorted(near)).Cut(null, 90), v.doc.Cut(null, 150)));
        }
    }
}
