namespace scripts;

/// <summary>goal ADDR.. FILE.jsonl ..: the optimizer's result list (GlobalOptimize:leave) of the true source against that of the reader's best text,
/// canonical names, as a diff: what the reader's text says differently, free of spelling</summary>
public static class goal {
    static Obj? best(string addr, Lst<string> tags) {
        foreach (var t in tags)
            foreach (var l in lines(t))
                if (l.Cut(0, 60).Contains(addr)) {
                    var r = Json.loads(l).As<Obj>()!;
                    if (r["addr"] == addr && on(r.Get("text"))) return r;
                }
        return null;
    }
    static Lst<string> lists(string addr, string text, Lst<string> flags, string point = "GlobalOptimize:leave") {
        var c = rcil0.capture(text, flags, point: point); var G = c.funcs.Get("rt_fn") ?? next(c.funcs.Items.Where(q => q.k.Contains("rt_fn")).Select(q => q.v), null);
        if (G is null) return ["no list: " + c.@out.Cut(-300)];
        return new rcprint.Canon(G).lines;
    }
    public static void main(Lst<string> argv) {
        var tags = argv.Where(x => x.EndsWith(".jsonl")).ToLst(); var A = argv.Where(x => !x.EndsWith(".jsonl"));
        foreach (var ad in A) {
            var d = rcfix.truth(ad, "opt");
            var r = best(ad, tags);
            print("=====", ad, r?.Get("size"), "rows", r is null ? Val.None : r.Has("best_rows") ? r["best_rows"] : r.Get("rows"), "flags", r?.Get("flags"));
            var F = on(d) ? d!["F"].As<rcil.Fun>() : null;
            if (F is null || r is null) { print(F is null ? "   no truth list" : "   no text"); continue; }
            Lst<string> T = new rcprint.Canon(F).lines, O = lists(ad, r.Str("text"), left.flags(r));
            long n = 0;
            foreach (var x in difflib.unified_diff(T, O, lineterm: "", n: 1)) {
                if (x.Cut(0, 3).In("---", "+++")) continue;
                print("  ", x.Cut(0, 170)); n++;
                if (n > 60) { print("   ..."); break; }
            }
            print("   lines", T.Count, O.Count);
        }
    }
}
