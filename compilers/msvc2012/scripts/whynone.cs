using System.Diagnostics;
namespace scripts;

/// <summary>whynone OUT[,OUT] : functions of stored first-text runs without a text: message, module and routine the refusal comes from (present code)</summary>
public static class whynone {
    /// <summary>(module, routine) of every call on the way to the place of an exception, the innermost first; calls inside src/base are left out</summary>
    static Lst<(string module, string name)> way(Exception e) {
        Lst<(string, string)> L = [];
        foreach (var f in new StackTrace(e).GetFrames()) {
            if (f.GetMethod() is not { DeclaringType: { } t } m) continue;
            string name = m.Name; var top = t;
            if (name == "MoveNext" && re.match(@"<(\w+)>d", t.Name) is { } g) name = g.g(1);              // a generator
            while (top.DeclaringType is not null) top = top.DeclaringType;
            if (top.Assembly != typeof(whynone).Assembly || top.Name[0] is < 'a' or > 'z' || top.Name is "re" or "difflib" or "capstone") continue;
            if (re.match(@"<\w+>g__(\w+)\|", name) is { } inner) name = inner.g(1);                       // a function inside a function
            else if (re.match(@"<\.?(\w+)>", name) is { } o) name = o.g(1);
            L.Add((top.Name, name));
        }
        return L;
    }

    public static void main(Lst<string> argv) {
        var S = new Dict<string, long>();
        foreach (var q in argv[0].SplitBy(","))
            foreach (var r in Json.load(rcpath.in_project($"runs/low/{q}.json")).As<Lst<Val>>()!)
                if (r[2].IsNone) S[(string)r[0]] = (long)r[1];
        Dict<(string, string, string), Lst<(long, string)>> C = new(() => []);
        foreach (var (a, size) in sorted(S.Items, x => x.v)) {
            try {
                rcread.start(a);
                C[("has a text now", "", "")].Add((size, a));
            }
            catch (Exception e) {
                var tb = way(e); var t = tb.Count > 0 ? tb[0] : ("", "");
                string own = tb.Any(x => x.name == ".ctor" && x.module == "rcdec") ? "Dec" : tb.Any(x => x.module == "rclow") ? "Lift" : "print";
                C[(F("%s: %s", errname(e), e.Message.Cut(null, 60)), own, $"{t.Item1}:{t.Item2}")].Add((size, a));
            }
        }
        foreach (var ((m, own, w), L) in sorted(C.Items, x => -(long)x.v.Count))
            print(F("%3d %-5s %-26s %-58s %s", L.Count, own, w, m, " ".Join(L.Cut(null, 4).Select(q => $"{q.Item2}:{q.Item1}"))));
    }
}
