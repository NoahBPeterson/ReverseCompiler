using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>turns OUT @LIST FOLDER [steps]: the values the loops of our code and of the program step (rcrun.turning), text by text: in how many functions they are the same, and what differs.  Reach of the rules about loop variables; from the bytes alone</summary>
public static class turns {
    static string say(IEnumerable<rcrun.Turning> T) => string.Join(" ", T.Select(t => $"{(t.w == 0 ? "f" : t.w)}:{t.step}").Order(StringComparer.Ordinal));
    static int apart(string a, string b) { var A = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count()); var B = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count()); return A.Sum(q => Math.Max(0, q.Value - B.GetValueOrDefault(q.Key))) + B.Sum(q => Math.Max(0, q.Value - A.GetValueOrDefault(q.Key))); }
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string t = read($"{from}/{a}.cpp"); var A = new rcrun.Against(va, size, t); var r = rcbatch.run([(0L, t, va, size)], game.flags(a))[0L]; if (r?.obj is null) { res["err"] = "does not compile"; return res; } res["rows"] = rcread.dist(r); if (A.turnings(r.obj, r.name!) is not { } T) { res["err"] = "no answer: " + A.why; return res; }
            res["ours"] = say(T.ours); res["theirs"] = say(T.theirs); res["at"] = Val.Of(new Lst<Val>(T.theirs.Select(x => Val.Of(new Lst<Val> { (long)x.pc, x.step, x.w, (long)x.loop })))); res["mine"] = Val.Of(new Lst<Val>(T.ours.Select(x => Val.Of(new Lst<Val> { (long)x.pc, x.step, x.w, (long)x.loop })))); if (H.As<Lst<Val>>()!.Count < 3 || res.Str("ours") == res.Str("theirs")) return res;
            // which step of the search brings the loop variables nearer, and which gives exactly the program's
            var clock = System.Diagnostics.Stopwatch.StartNew(); int d0 = apart(res.Str("ours"), res.Str("theirs")), best = d0, n = 0; string name = ""; var S = new rcread.Src(t); var fl = game.flags(a); var P = rcread.places(S, va, size, fl, A, true, true).DistinctBy(q => q.text).ToList(); var K = new Dictionary<string, int>(); var been = new HashSet<string>();
            foreach (var part in P.Chunk(80)) { if (clock.Elapsed.TotalSeconds > 75) break; var R = rcbatch.run(new(part.Select((q, i) => ((Val)(long)i, q.text, va, size))), fl); for (int i = 0; i < part.Length && clock.Elapsed.TotalSeconds < 80; i++) if (R.TryGet((long)i, out var x) && x?.obj is not null) { n++; if (x.rows == (long)res["rows"]) continue; if (A.turnings(x.obj, x.name!) is not { } U) continue; int d = apart(say(U.ours), res.Str("theirs")); if (d < d0) { string k = part[i].name.Split(' ')[0]; K[k] = Math.Min(K.GetValueOrDefault(k, 99), d); } if (d < best) (best, name) = (d, part[i].name); } }
            res["was"] = (long)d0; res["best"] = (long)best; res["step"] = name; res["asked"] = (long)n; res["of"] = (long)P.Count; res["kinds"] = string.Join(" ", K.OrderBy(q => q.Value).Select(q => $"{q.Key}:{q.Value}"));
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); string from = System.IO.Path.GetFullPath(argv[2]); A = A.Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList();
        var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.turns.f", A.Select(a => (object?)(argv.Count > 3 ? new Lst<Val> { a, from, "steps" } : new Lst<Val> { a, from })).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(Val.Of(o)); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(R));
        var O = R.Select(x => x.As<Obj>()!).Where(o => o.Has("theirs")).ToList(); print($"{R.Count} texts, {O.Count} with an answer; the program steps something in a loop in {O.Count(o => o.Str("theirs") != "")}; the same in ours {O.Count(o => o.Str("theirs") != "" && o.Str("theirs") == o.Str("ours"))}");
    }
}
