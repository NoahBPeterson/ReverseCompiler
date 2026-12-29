namespace scripts;

/// <summary>resrows RESULT.jsonl [max=ROWS] [ADDR ..]: the texts of a result file (runs/low, one line per function with "addr", "size", "text") compiled again, each with its differing rows</summary>
public static class resrows {
    public static void main(Lst<string> argv) {
        long most = argv.Where(x => x.StartsWith("max=")).Select(x => long.Parse(x[4..])).FirstOrDefault(1 << 19); var W = argv.Where(x => !x.Contains('=')).ToList(); var want = W.Skip(1).ToHashSet();
        foreach (string l in System.IO.File.ReadLines(rcpath.in_project("runs/low/" + W[0]))) {
            var r = Json.loads(l).As<Obj>()!; string a = r.Str("addr"); if (want.Count > 0 && !want.Contains(a) || !r.Get("text").IsStr) continue; if (want.Count == 0 && r.Get("rows").IsInt && ((long)r.Get("rows") == 0 || (long)r.Get("rows") > most)) continue;
            var x = rcbatch.run([(0, r.Str("text"), int64(a, 16), (long)r.Get("size"))], game.flags(a))[0]; static string g(Lst<rccmp.GI> I) => "; ".Join(I.Select(i => str(i).Cut(null, 70)));
            print("==", a, "rows", rcread.dist(x), (x.err ?? "").Cut(null, 160)); foreach (var d in x.diff) print(F("   %s | %s | %s", d.tag, g(d.G), g(d.O)));
        }
    }
}
