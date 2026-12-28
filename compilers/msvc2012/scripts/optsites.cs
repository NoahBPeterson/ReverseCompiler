namespace scripts;

/// <summary>optsites ADDR,ADDR..|SAMPLE OUT: the lifter's options (rclow.axes) hold for a whole function. How many blocks of a function that is not exact would be right with another value of one option, and how often does that value break other blocks?
/// A measurement only, no part of the reader. Per function: the best settings of rcread.lifted, then every other value of every option alone; blocks of the function's bytes with a differing row before and after</summary>
public static class optsites {
    /// <summary>rows that differ in their form (registers and frame distances left out) per block of the original code: the longest common sequence of both lists; rows that only our code has count for the block they stand in</summary>
    static long[] wrong(rccmp.Res q, List<long> starts, long va) {
        var W = new long[starts.Count]; var G = q.G!.ToList(); var X = G.Select(leftover.shape).ToArray(); var Y = q.O!.Select(leftover.shape).ToArray(); var D = new int[X.Length + 1, Y.Length + 1];
        for (int i = X.Length - 1; i >= 0; i--) for (int j = Y.Length - 1; j >= 0; j--) D[i, j] = X[i] == Y[j] ? D[i + 1, j + 1] + 1 : Math.Max(D[i + 1, j], D[i, j + 1]);
        void count(int g) { long at = G[Math.Min(g, G.Count - 1)].addr; if (at < va) at += va; W[Math.Max(0, starts.FindLastIndex(s => s <= at))]++; }
        for (int i = 0, j = 0; i < X.Length || j < Y.Length;) if (i < X.Length && j < Y.Length && X[i] == Y[j]) { i++; j++; } else if (j >= Y.Length || i < X.Length && D[i + 1, j] >= D[i, j + 1]) count(i++); else { count(i); j++; }
        return W;
    }
    public static object? f(Val H) {
        string a = (string)H; var res = new Obj([("addr", a)]);
        try {
            long va = int64(a, 16), size = rctruth.size_of(a) ?? 0; res["size"] = size; var (R, _, _) = rcread.lifted(a); if (R.Count == 0 || R[0].Item1 >= 1 << 20) { res["err"] = "no text"; return res; }
            var (r0, q0, f0, t0) = R[0]; res["rows"] = r0; if (r0 == 0) return res;
            var L0 = new rclow.Lift(a, new Obj()); var A = rclow.axes(L0); var starts = L0.fn.blocks.Select(b => L0.ins[b.start].addr).Order().ToList();
            var q = dict(q0.Items.Where(x => x.k is not ("lock" or "root" or "known" or "loopix" or "idx" or "whole"))); string baset = rcread.made(a, q, A, L0);
            var T = new Dict<string, string>(); T["base"] = baset;
            foreach (var (k, vs) in A.Items) foreach (var v in vs) if (v != q.Get(k, "")) { var p = q.Copy(); p[k] = v; try { var t = rcread.made(a, p, A, L0); if (!T.Values.Contains(t)) T[k + "=" + v] = t; } catch (Exception) { } }
            var Z = rcbatch.run(new(T.Items.Select(x => ((Val)x.k, x.v, va, size))), f0!); if (Z["base"].ok != true) { res["err"] = "base"; return res; }
            var W0 = wrong(Z["base"], starts, va); res["base"] = W0.Sum(); res["blocks"] = (long)starts.Count; res["wrong"] = (long)W0.Count(x => x > 0); var V = new Obj(); var healed = new HashSet<int>();
            foreach (var (k, _) in T.Items) {
                if (k == "base" || Z[k].ok != true) continue; var W = wrong(Z[k], starts, va); int good = 0, bad = 0; for (int i = 0; i < W.Length; i++) { if (W0[i] > 0 && W[i] == 0) { good++; healed.Add(i); } if (W0[i] == 0 && W[i] > 0) bad++; }
                V[k] = Val.Of(new Tup(W.Sum(), (long)good, (long)bad));
            }
            res["options"] = Val.Of(V); res["healed"] = (long)healed.Count;
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var A = argv[0].StartsWith("0x") ? argv[0].Split(',').ToLst() : new Lst<string>(argv[0].Split(',').SelectMany(rcprint.sample)); using var w = writer(rcpath.in_project($"runs/low/{argv[1]}.jsonl"), crlf: false);
        foreach (var z in Pool.map("scripts.optsites.f", A.Select(a => (object?)a), game.procs)) { var r = z.As<Obj>()!; w.WriteLine(Json.dumps(r)); w.Flush(); print(r.Str("addr"), r.Get("size"), "rows", r.Get("base"), "blocks", r.Get("blocks"), "wrong", r.Get("wrong"), "right with another value", r.Get("healed"), r.Get("err")); }
    }
}
