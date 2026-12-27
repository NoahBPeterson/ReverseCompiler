namespace scripts;

/// <summary>skel ADDR.. [now [OPTION=VALUE ..]]: flow skeletons of the compiler's own list text (T) and the lifted text (L)</summary>
public static class skel {
    static readonly Rx LOCALS = re.compile(@"^\{ ([\w ;]+;)+$"), FLOW = re.compile(@"^(if|\}|do|while|for|goto|return|L\d+|break|switch|case|default|continue|\{)"),
        COND = re.compile(@"^(\} )?(if|while|switch) \((.*)\)( \{| goto.*|;| break;)?$"), CASTS = re.compile(@"\((s8|u8|P|s4|u4|s1|u1)\)|i64|ui64"), CAST = re.compile(@"\((s8|u8|P|s4|u4|s1|u1)\)"),
        DECL = re.compile(@"^[\w ]+\*?[ \w]*(\[\d+\])?;$");
    static Lst<string> skeleton(string t) {
        t = t.Cut(t.Index("rt_fn("));
        var o = new Lst<string>(); long run = 0, ind = 0;
        foreach (var x in t.SplitBy("\n").Cut(2)) {
            string ln = LOCALS.sub("{", x.Strip());
            if (FLOW.Is(ln)) {
                if (run != 0) { o.Add($"{run}S"); run = 0; }
                if (ln.StartsWith("}")) ind--;
                var m = COND.match(ln);
                string q = ln;
                if (m is not null) q = $"{m[1]}{m.g(2)} ({CASTS.sub("", m.g(3)).Cut(0, 34)}){m[4]}";
                else if (ln.StartsWith("return")) q = CAST.sub("", ln).Cut(0, 22);
                o.Add(".".Times(max(0, ind)) + q.Cut(0, 60));
                if (ln.EndsWith("{")) ind++;
            }
            else if (on(ln) && !DECL.Is(ln)) run++;
        }
        if (run != 0) o.Add($"{run}S");
        return o;
    }
    public static void main(Lst<string> argv) {
        var R = new Dict<string, Obj>();
        foreach (var t in new[] { "r4", "r6cd" })
            foreach (var l in lines(rcpath.in_project($"runs/low/{t}.jsonl"))) { var r = Json.loads(l).As<Obj>()!; R[r.Str("addr")] = r; }
        var opt = dict(argv.Where(x => x.Contains('=')).Select(x => x.SplitBy("=")).Select(x => (x[0], x[1])));
        foreach (var a in argv.Where(x => x.StartsWith("0x"))) {
            var j = Json.obj(rcpath.in_project($"runs/fix/GlobalOptimize_leave/{a}.json"));
            var r = R[a];
            string text = argv.Contains("now") ? rclow.text(a, opt) : r.Str("text");
            Lst<string> A = skeleton(j.Str("text")), B = skeleton(text);
            print("==", a, r["s"], "rows", r["rows"], r["how"], "T form", j.Get("form"));
            foreach (var i in range(max(A.Count, B.Count))) print(F("  %-58s | %s", i < A.Count ? A[i] : "", i < B.Count ? B[i] : ""));
        }
    }
}
