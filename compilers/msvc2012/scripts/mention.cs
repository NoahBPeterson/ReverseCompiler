using System.Text.RegularExpressions;
namespace scripts;

/// <summary>mention FILE.jsonl OUT.jsonl [MAX]: experiment with the numbers of variables (order of first mention, SymNew order of the front end; OptCmpHashVal 100aabb0 breaks ties by them):
/// every stored text with at most MAX (8) differing rows, each variable in turn mentioned in front of the first statement in a form that leaves no code</summary>
public static class mention {
    static readonly string[] FORMS = ["{0} = {0};", "(void){0};", "if (0) {0} = {0};", "(void)&{0};"];
    public static object? f(Val q) {
        var r = Json.loads((string)q).As<Obj>()!; string t = r.Str("text"); long va = int64(r.Str("addr"), 16), size = r.Long("size");
        var fl = r["flags"].IsStr ? r.Str("flags").Words() : r.List("flags").Select(f => (string)f).ToLst();
        var L = t.Split('\n').ToList(); int i = L.FindIndex(x => x.Contains(" rt_fn(")), b = L.FindIndex(i, x => x.StartsWith('{')) + 1, e = b; while (e < L.Count && Regex.IsMatch(L[e], @"^\s*[\w ]+ \*?(v\d+);$|^\s*struct .*;$|^\s*union .*;$|^\s*volatile .*;$")) e++;
        var V = L.GetRange(b, e - b).Select(x => Regex.Match(x, @"^\s*\w+ (v\d+);$")).Where(m => m.Success).Select(m => m.Groups[1].Value).Concat(Regex.Matches(L[i], @"\b(a\d+)\b").Select(m => m.Value)).Distinct().ToList();
        var T = new Lst<(Val, string, long, long)>(); T.Add(("none", t, va, size));
        foreach (var v in V) for (int k = 0; k < FORMS.Length; k++) { var M = L.ToList(); M.Insert(e, "    " + string.Format(FORMS[k], v)); T.Add(($"{v} {k}", string.Join("\n", M), va, size)); }
        var R = rcbatch.run(T, fl); var o = new Obj(); foreach (var (k, x) in R.Items) o[(string)k] = rcread.dist(x);
        return new Obj([("addr", r.Str("addr")), ("rows", r.Long("rows")), ("res", Val.Of(o))]);
    }
    public static void main(Lst<string> argv) {
        long most = argv.Count > 2 ? int64(argv[2]) : 8; heavy.turn();
        var A = lines(argv[0]).Where(l => Json.loads(l).As<Obj>()! is var r && on(r.Get("text")) && r.Long("rows", 0) is > 0 and var n && n <= most).ToLst();
        var R = Pool.map("scripts.mention.f", A.Select(l => (object?)l), game.procs).Select(z => z.As<Obj>()!).ToLst();
        save(argv[1], string.Join("\n", R.Select(r => Json.dumps(Val.Of(r)))) + "\n");
        foreach (var r in R) { var D = r["res"].As<Obj>()!; var best = D.Items.OrderBy(q => (long)q.v).First(); if ((long)best.v < r.Long("rows")) print(r.Str("addr"), r.Long("rows"), "->", (long)best.v, best.k); }
        for (int k = 0; k < FORMS.Length; k++) print(FORMS[k], "same", R.Sum(r => r["res"].As<Obj>()!.Items.Count(q => ((string)q.k).EndsWith($" {k}") && (long)q.v == r.Long("rows"))), "other", R.Sum(r => r["res"].As<Obj>()!.Items.Count(q => ((string)q.k).EndsWith($" {k}") && (long)q.v != r.Long("rows"))));
    }
}
