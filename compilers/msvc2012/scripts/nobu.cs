namespace scripts;

/// <summary>nobu OUT @LIST FOLDER: TEST SET, a question to the compiler.  For known sources whose first list we print right and whose code still differs: the bytes of the source's own compile and of our printed text (rcil2c.Printer of the true first list, kept in FOLDER) are compared, without the fields the linker fills.
/// Run once as it is and once with RC_CLPATCH=10197eb0=31C0C3 (SSGetIsBottomUpSafe answers 0: no callee counts as known, ItfBuildCallInterf 100d0d40 step 1): when the two compiles agree only then, what the source's compile knew about its callees is the whole difference.  Result {addr, size, same, srclen, ourlen}</summary>
public static class nobu {
    static byte[]? code(string text, Lst<string> fl, string name, out Lst<long> skip) {
        skip = []; var r = rccl.compile_text(text, fl + ["/w"], want_obj: true); if (!on(r.obj) || rcprint.codebytes(new rccoff.Obj(r.obj!), name) is not { } C) return null;
        foreach (var q in C.rel) for (int k = 0; k < (q.typ == 1 ? 8 : 4); k++) skip.Add(q.o + k); return C.code.b;
    }
    public static object? f(Val H) {
        string a = (string)H[0], dir = (string)H[1]; long va = Convert.ToInt64(a[2..], 16); var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            var T = levels.truths("game", [va]); var t = T[va]; if (t.text is null || t.first is null) { res["err"] = "no source " + t.err; return res; }
            string p = $"{dir}/{a}.cpp"; if (!System.IO.File.Exists(p)) System.IO.File.WriteAllText(p, new rcil2c.Printer(t.first).text()); string ours = System.IO.File.ReadAllText(p);
            var S = code(t.text, t.flags!, t.name!, out var ks); var O = code(ours, t.flags!, "rt_fn", out var ko); if (S is null || O is null) { res["err"] = "no code"; return res; }
            var skip = new HashSet<long>(ks.Concat(ko)); res["srclen"] = (long)S.Length; res["ourlen"] = (long)O.Length; res["same"] = S.Length == O.Length && Enumerable.Range(0, S.Length).All(k => skip.Contains(k) || S[k] == O[k]);
            res["diff"] = (long)Enumerable.Range(0, Math.Min(S.Length, O.Length)).Count(k => !skip.Contains(k) && S[k] != O[k]) + Math.Abs(S.Length - O.Length);
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        string dir = System.IO.Path.GetFullPath(argv[2]).Replace('\\', '/'); System.IO.Directory.CreateDirectory(dir); var A = read(argv[1].TrimStart('@')).Words().ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.nobu.f", A.Select(a => (object?)new Lst<Val> { a, dir }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(o); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        var G = R.Where(o => o.Has("same")).ToList(); print($"{A.Count} functions, {G.Count} compiled, same bytes {G.Count(o => (bool)o["same"])}, same length {G.Count(o => (long)o["srclen"] == (long)o["ourlen"])}; differing bytes {G.Sum(o => (long)o["diff"])}; errors {string.Join("; ", R.Where(o => o.Has("err")).GroupBy(o => o.Str("err").Cut(0, 40)).Select(g => $"{g.Count()} {g.Key}"))}");
    }
}
