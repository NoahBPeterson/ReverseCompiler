namespace scripts;

/// <summary>passtext ADDR [pass=NAME,NAME] [find=REGEX] [with=FILE: the function's own text] [dump=FILE: write the whole text and stop] [&lt; replacements]: which passes change the instruction list of a TEXT (the lifter's first text of a function, with 'old ==> new' lines applied as in subl).
/// Per pass the lines that went and came; a pass that only moves lines is shown with the first stretch that stands in another order.  find: only changes with such a line</summary>
public static class passtext {
    static string cut(string x) { int i = x.IndexOf("    ; line"); return i < 0 ? x : x[..i]; }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.FirstOrDefault(x => x.StartsWith(k + "="))?[(k.Length + 1)..];
        string a = argv[0], text = rcread.start(a, new Obj()); var rx = opt("find") is { } w ? new System.Text.RegularExpressions.Regex(w) : null;
        var want = opt("pass") is { } ps ? new Set<string>(ps.Split(',')) : null;
        if (Console.IsInputRedirected)
            foreach (var ln in Console.In.ReadToEnd().Replace("\r\n", "\n").Split('\n')) {
                var p = ln.SplitBy("==>"); if (p.Count != 2) continue;
                var (old, now) = (p[0].Strip().Replace(@"\n", "\n"), p[1].Strip().Replace(@"\n", "\n"));
                if (!text.Contains(old)) print("not found:", old);
                text = text.ReplaceN(old, now, -1);
            }
        if (opt("with") is { } own) text = text.Cut(null, text.RIndex("\n", 0, text.Index("rt_fn(")) + 1) + File.ReadAllText(own).Replace("\r", "");
        if (opt("dump") is { } to) { File.WriteAllText(to, text); print(game.flags(a)); return; }
        var had = new Set<string>(); var P = new Lst<(string, long)>();
        foreach (string l in lines(rcpath.in_compiler("docs/map/routines.tsv"))) {
            var x = l.Split('\t'); if (x.Length < 7 || x[0] == "chapter") continue;
            if (want is not null ? want.Has(x[3]) && had.Add(x[2]) : string.CompareOrdinal(x[0], "03") >= 0 && string.CompareOrdinal(x[0], "20") <= 0 && x[1] == x[3] && !x[3].StartsWith("FUN_") && !x[3].StartsWith("switchD") && int64(x[4]) >= 60 && had.Add(x[2])) P.Add((x[3], int64(x[2], 16)));
        }
        var t = new rctrace.Tracer(); var il = new rcil.IL(t); (long, string) was = (0, ""); var open = new Dict<(string, long), Lst<Lst<string>?>>(); var calls = new Counter<string>();
        Lst<string>? snap() {
            try {
                long f = il.func(); string nm = t.cstr(t.u32(t.u32(f) + 4), 400);
                if (!nm.Contains("rt_fn")) return null;
                if (was != (f, nm)) { was = (f, nm); il.reset(); }
                return new(il.text(il.read(f)).Select(cut));
            } catch (MemoryError) { return null; }
        }
        foreach (var (p, va) in P)
            t.on(va, (q, c) => {
                var S = calls.Get(p, 0) >= 40 ? null : snap(); if (S is not null) calls[p] = calls.Get(p, 0) + 1;
                open.SetDefault((p, q.tid), []).Add(S); return 1;
            }, (q, c, s) => {
                var L = open.Get((p, q.tid)); if (L is null || L.Count == 0) return;
                var A = L[-1L]; L.RemoveAt(L.Count - 1); if (A is null || snap() is not { } B || A.SequenceEqual(B)) return;
                Counter<string> x = new(A), y = new(B);
                var gone = A.Where(l => x[l] > y.Get(l, 0)).ToList(); var come = B.Where(l => y[l] > x.Get(l, 0)).ToList();
                if (gone.Count + come.Count == 0) {
                    int i = 0; while (A[i] == B[i]) i++;
                    int j = 1; while (A[^j] == B[^j]) j++;
                    gone = A.Skip(i).Take(Math.Min(10, A.Count - j - i + 1)).ToList(); come = B.Skip(i).Take(Math.Min(10, B.Count - j - i + 1)).ToList();
                    if (rx is null || gone.Concat(come).Any(l => rx.IsMatch(l))) { print($"== {p}: another order"); foreach (var l in gone) print("  < " + l); foreach (var l in come) print("  > " + l); }
                    return;
                }
                if (rx is not null && !gone.Concat(come).Any(l => rx.IsMatch(l))) return;
                print($"== {p}: {gone.Count} gone, {come.Count} new"); foreach (var l in gone.Where(l => rx is null || rx.IsMatch(l)).Take(14)) print("  - " + l); foreach (var l in come.Where(l => rx is null || rx.IsMatch(l)).Take(14)) print("  + " + l);
            });
        t.run(text, game.flags(a));
    }
}
