namespace scripts;

/// <summary>sub TAG ADDR: reads variants from stdin: blocks 'NAME' / lines 'old ==> new' (regex off), separated by empty lines; compiles all</summary>
public static class sub {
    public static void main(Lst<string> argv) {
        var (tag, a) = (argv[0], argv[1]);
        var r = next(lines(rcpath.in_project($"runs/low/{tag}.jsonl")).Select(l => Json.loads(l).As<Obj>()!).Where(x => x["addr"] == a));
        string t = r.Str("text"); var Q = new Lst<(string k, string x)> { ("-", t) };
        foreach (var b in Console.In.ReadToEnd().Replace("\r", "").Strip().SplitBy("\n\n")) {
            var L = b.SplitBy("\n"); string x = t;
            foreach (var l in L.Cut(1)) {
                Lst<string> p = l.Contains(" ==> ") ? l.SplitBy(" ==> ") : [l.Replace(" ==>", ""), ""];
                if (p.Count != 2) throw new ValueError("one ==> expected: " + l);
                var (o, n) = (p[0].Replace(@"\n", "\n"), p[1].Replace(@"\n", "\n"));
                if (!x.Contains(o)) { print("NOT FOUND in", L[0], ":", o.Cut(null, 80)); continue; }
                x = x.ReplaceN(o, n, 1);
            }
            Q.Add((L[0], x));
        }
        long va = int64(a, 16), size = r.Long("size");
        var R = rcbatch.run(new(Q.Select(q => ((Val)q.k, q.x, va, size))), new(r.List("flags").Select(f => (string)f).Where(f => f != "/TC")));
        static Lst<string> side(Lst<rccmp.GI> D) => new(D.Select(i => str(i).SplitBy(" ", 1)[1].Cut(null, 60)).Take(6));
        foreach (var (k, _) in Q) {
            var e = R[k];
            print(F("%-22s rows %s %s", k, e.ok == true ? e.rows : null, (e.err ?? "").Cut(null, 200)));
            foreach (var d in e.diff.Cut(null, 4)) print("      G", side(d.G), " O", side(d.O));
        }
    }
}
