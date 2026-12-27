namespace scripts;

/// <summary>markcen SAMPLE..: known functions, true first lists against the stored lists of the printed texts (RC_RUNS): how often an add with a constant is marked as member access (+0xf = 0x1e, RdrOpField 100b86e0) or a
/// multiplication as index (0x1f, RdrOpIndex 10176030), and in how many functions the marks of the two lists differ, by equal and different code</summary>
public static class markcen {
    static string m(rcil.Leaf o) => o.hex is null ? "?" : (int64(o.hex.Cut(0x1e, 0x20), 16) & 0x1f) switch { 0x1e => "member", 0x1f => "index", _ => "none" };
    public static void main(Lst<string> argv) {
        var C = new Counter<string>(); var D = new Dict<string, Lst<string>>(); var W = new Counter<string>();
        foreach (var a in argv.SelectMany(rcprint.sample)) {
            var F1 = rcprint.truth_cap(a)?.F; var F2 = rcprint.stored<rcil.Fun>($"{rcprint.RT}/{a}.il0");
            if (F1 is null) continue;
            static Lst<rcil.Row> I(rcil.Fun F) => new(F.rows.Where(r => (r.fl & 1) != 0));
            foreach (var r in I(F1)) if (r.op is 0x52c or 0x52d or 0x52e && r.src!.Count == 2 && r.src[1].k == 7) C[$"{r.op:x} first source kind {r.src[0].k} {(r.src[1].val == 0 ? "zero " : "")}{m(r.src[1])}"] += 1;
            if (F2 is null) continue;
            var (A, B) = (I(F1), I(F2)); string p = $"{rcprint.RT}/{a}.json";
            if (A.Count != B.Count || !File.Exists(p)) continue;
            bool code = Json.load(p).As<Obj>()!["code"].Truth; long n = 0;
            foreach (var (x, y) in zip(A, B)) foreach (var (o, q) in zip(x.src!, y.src!)) if (o.k == 7 && q.k == 7 && m(o) != m(q)) { n += 1; W[$"{(code ? "equal" : "other")} code: {x.op:x} on kind {x.src![0].k}: {m(o)} | {m(q)}"] += 1; }
            D.SetDefault($"{(code ? "equal" : "other")} code, {(n > 0 ? "marks differ" : "marks equal")}", []).Add(a);
        }
        foreach (var (k, v) in C.Items.OrderByDescending(x => x.v)) print($"{v,6} {k}");
        foreach (var (k, v) in W.Items.OrderByDescending(x => x.v)) print($"{v,6} {k}");
        foreach (var (k, v) in D.Items) print(v.Count, k, v.Count < 40 ? string.Join(" ", v) : "");
    }
}
