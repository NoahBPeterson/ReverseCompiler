namespace scripts;

/// <summary>names [DIR ..]: jobs for worker processes (`Pool.map("module.function", ..)`) whose name leads to no function: the compiler finds every other name that is used
/// but not defined, these are looked up only when the program runs (src and the copies in agents; after every merge)</summary>
public static class names {
    public static void main(Lst<string> argv) {
        var D = argv.Count > 0 ? argv : [rcpath.COMPILER, "src", .. listdir(rcpath.in_project("agents")).Select(a => $"agents/{a}/src").Where(d => Directory.Exists(rcpath.in_project(d)))]; long n = 0;
        foreach (var d in D) {
            var P = new Lst<string>(); string dir = rcpath.in_project(d);
            foreach (var sub in new[] { "", "/rc", "/scripts", "/test", "/base" }) if (Directory.Exists(dir + sub)) P.Extend(listdir(dir + sub).Where(f => f.EndsWith(".cs")).Select(f => $"{sub}/{f}".LStrip("/")));
            var T = P.ToDict(p => p, p => "\n".Join(lines(dir + "/" + p).Where(l => !l.Strip().StartsWith("//")))); n += T.Count;
            foreach (var (p, s) in T.Items) {
                var bad = new Lst<string>();
                foreach (var m in re.finditer(@"Pool\.map\(""([\w.]+)""", s)) {
                    var q = m.g(1).SplitBy("."); var cls = re.compile($@"^(?:public |internal )?static [\w ]*class @?{q[max(0, q.Count - 2)]}\b", re.M); var fn = re.compile($@"\bstatic [^\n(=]*\b{q[-1]}\(Val \w+\)");
                    if (q.Count < 2 || !T.Values.Any(t => cls.Has(t) && fn.Has(t))) bad.Add(m.g(1));
                }
                if (bad.Count > 0) print($"{d}/{p}", sorted(bad).Cut(null, 12));
            }
        }
        print(n, "files");
    }
}
