namespace scripts;

/// <summary>retkind OUT @LIST: known functions: does the source return a value (from the decorated name), and does the first text?  Says how often the reader's decision (Lift.leftover) is right</summary>
public static class retkind {
    static readonly System.Text.RegularExpressions.Regex NAME = new(@"@@(?:Y|[A-V]E?[A-D])A(?<r>.)");
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            var d = rcprint.truth_cap(a); if (d?.name is null) return null; res["name"] = d.name; string t = rcread.start(a); var m = System.Text.RegularExpressions.Regex.Match(t, @"extern ""C"" (.*?)\s*\brt_fn\("); res["ours"] = m.Success ? m.Groups[1].Value.Trim() : "?";
            var n = NAME.Match(d.name); if (n.Success) res["true"] = n.Groups["r"].Value; else { var q = System.Text.RegularExpressions.Regex.Match(d.text, @"(\w[\w\s\*]*?)\s*\b" + System.Text.RegularExpressions.Regex.Escape(d.name) + @"\s*\([^;{]*\)\s*(?:const\s*)?\{"); res["true"] = q.Success ? q.Groups[1].Value.Trim() : "?"; }
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = read(argv[1].TrimStart('@')).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Distinct().ToList(); var all = new Lst<Val>(); foreach (var z in Pool.map("scripts.retkind.f", S.Select(x => (object?)x), game.procs)) if (z.As<Obj>() is { } o) all.Add(Val.Of(o));
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(all)); print($"{all.Count} functions");
    }
}
