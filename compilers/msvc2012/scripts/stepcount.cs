namespace scripts;

/// <summary>stepcount ADDR REGEX..: TEST SET, analysis.  The canonical list after every step of GlobalOptimize, for the known source and for our text printed from its optimized list (runs/fix, rcfix rt): how many statements match each REGEX.  Says which step makes a form that one side has and the other not</summary>
public static class stepcount {
    public static void main(Lst<string> argv) {
        string a = argv[0]; var R = argv.Cut(1).Select(x => new System.Text.RegularExpressions.Regex(x)).ToList(); var d = rcfix.truth(a)!; var fl = d["flags"].As<Lst<string>>()!; var cap = rcprint.truth_cap(a)!; var ours = Json.obj($"{rcfix.where("opt").dir}/{a}.json").Str("text");
        var (pts0, names) = rcfork.callees("GlobalOptimize"); var SKIP = new System.Text.RegularExpressions.Regex("memset|freemem|InDPStub|BvAlloc|HshInit|GoptList|security|IsHuge|WorthIt|WorthGlob|SearchCmovs|GrInit"); var pts = new Lst<string>(pts0.Where(x => !SKIP.IsMatch(x) && !SKIP.IsMatch(names.Get(x, x))));
        foreach (var (who, text, name) in new[] { ("source", cap.text, cap.name!), ("ours", ours, "rt_fn") }) {
            print($"== {who}"); string prev = "";
            foreach (var (w, F) in rcfork.steps(text, fl, name, pts)) { var L = new rcprint.Canon(F).lines; string n = string.Join(" ", R.Select(r => L.Count(l => r.IsMatch(l)))); if (n != prev) print($"   {names.Get(w, w),-34} {n}"); prev = n; }
        }
    }
}
