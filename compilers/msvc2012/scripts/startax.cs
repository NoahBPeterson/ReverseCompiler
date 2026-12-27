namespace scripts;

/// <summary>startax N SEED: for every axis whose first value is not the lifter's own default: the first text with it and without it
/// (random functions 24-900 B, no search), exact counts by axis and value; examples where the lifter's default is the better one</summary>
public static class startax {
    /// <summary>[address, size] -> [address, size, {"" | axis=value: text}, flags]</summary>
    public static object? f(Val q) {
        string a = (string)q[0]; long size = (long)q[1];
        try {
            var L0 = new rclow.Lift(a, new()); var A = rclow.axes(L0); var @base = A.Items.ToDict(x => x.k, x => x.v[0]);
            var T = new Dict<string, string> { { "", rcread.made(a, @base, A, L0) } };
            foreach (var (k, v) in @base.Items) {
                if (v is "" or null) continue;
                var q2 = dict(@base.Items.Where(x => x.k != k));
                if (k == "exit") q2[k] = "";
                string t;
                try { t = rcread.made(a, q2, A, L0); } catch (Exception) { continue; }
                if (t != T[""]) T[$"{k}={(!k.StartsWith("a") || !k.Cut(1).IsDigit() ? v : "n")}"] = t;
            }
            return new Tup(a, size, Val.Of(T), Val.Of(game.flags(a)));
        }
        catch (Exception) { return new Tup(a, size, Val.Of(new Obj()), Val.Of(new Lst<string>())); }
    }
    /// <summary>results of f -> [[address, axis=value, rows], ..]</summary>
    public static object? cmp_(Val b) {
        var o = new Lst<Tup>(); var D = new Dict<string, (Lst<string> fl, Lst<(Val, string, long, long)> J)>(); var B = b.As<Lst<Val>>()!;
        foreach (var x in B) {
            Lst<string> fl = new(x[3].As<Lst<Val>>()!.Select(g => (string)g)); string a = (string)x[0];
            D.SetDefault("\n".Join(fl), (fl, [])).J.Extend(x[2].As<Obj>()!.Items.Select(q => ((Val)new Tup(a, q.k), (string)q.v, int64(a, 16), (long)x[1])));
        }
        foreach (var (fl, J) in D.Values)
            if (J.Count > 0) {
                var R = rcbatch.run(J, fl);
                foreach (var (k, _, _, _) in J) o.Add(new(k[0], k[1], R.TryGet(k, out var r) ? rcread.dist(r) : 1 << 20));
            }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();                                                                // one heavy run at a time over all copies
        var P = game.functions().Where(x => 24 <= x.size && x.size <= 900).ToLst();
        var X = new Rand(int64(argv[1])).sample(P, int64(argv[0])); double t0 = time(); var B = new Lst<Val>(); var D = new Dict<(string, string), long>();
        foreach (var r in Pool.map("scripts.startax.f", X.Select(x => (object?)new Tup(hex(x.va), x.size)), 2)) if (r[2].As<Obj>()!.Count > 1) B.Add(r);
        foreach (var o in Pool.map("scripts.startax.cmp_", range(0, B.Count, 25).Select(i => (object?)B.Cut(i, i + 25)), 2))
            foreach (var x in o.As<Lst<Val>>()!) D[((string)x[0], (string)x[1])] = (long)x[2];
        var C = new Dict<string, Counter<string>>(() => new()); var E = new Dict<string, Lst<(long s, string a, long w)>>(() => []);
        foreach (var r in B) {
            string a = (string)r[0]; long size = (long)r[1];
            foreach (var k in r[2].As<Obj>()!) {
                if (k == "") continue;
                long w = D[(a, "")], o = D[(a, k)]; var c = C[k];
                c["n"] += 1; c["start exact"] += w == 0 ? 1 : 0; c["default exact"] += o == 0 ? 1 : 0; c["start fewer"] += w < o ? 1 : 0; c["default fewer"] += o < w ? 1 : 0;
                if (o == 0 && w != 0) E[k].Add((size, a, w));
            }
        }
        print(F("%d functions, %d with such an axis, %.0f s", X.Count, B.Count, time() - t0));
        foreach (var (k, c) in sorted(C.Items, x => -x.v["n"])) print(F("%-12s", k), c, " ".Join(sorted(E[k]).Cut(0, 5).Select(x => $"{x.a}:{x.w}")));
        Json.dump(B.Select(r => new Tup(r[0], r[1], Val.Of(new Obj(r[2].As<Obj>()!.Keys.Select(k => (k, (Val)D[((string)r[0], k)])))))).ToLst(), rcpath.in_project("runs/low/main_startax.json"));
    }
}
