namespace scripts;

/// <summary>fltshare [RUN]: how many functions of a stored first-text run read a float constant that lies several times in the game, and how they do in the first text</summary>
public static class fltshare {
    static readonly Set<string> ARI = ["addss", "subss", "mulss", "divss", "comiss", "ucomiss", "sqrtss", "addsd", "subsd", "mulsd", "divsd", "comisd", "cvtss2sd", "cvtsd2ss", "minss", "maxss", "movss", "movsd",
        "cvtsi2ss", "cvttss2si", "cvtdq2ps", "addps", "mulps", "subps", "shufps"];

    public static void main(Lst<string> argv) {
        string W = rcpath.in_project("runs/low/");
        var im = rcpe.image();
        var J = Json.obj(W + "fltlit.json");
        var FL = new Set<long>(); Dict<(string, Bytes), Lst<long>> V = new(() => []);
        foreach (var w in new[] { "4", "8" })
            foreach (var k in J.Sub(w)) {
                FL.Add(int64(k, 16));
                V[(w, im.read(int64(k, 16), int64(w)))].Add(int64(k, 16));
            }
        var other = set(V.Values.SelectMany(x => x.Where(t => t != min(x))));
        var R = Json.load(W + (argv.Count > 0 ? argv[0] : "first5") + ".json").As<Lst<Val>>()!;
        var C = new Counter<Val>(); Dict<string, Lst<Tup>> ex = new(() => []);
        foreach (var h in R) {
            string a = (string)h[0]; long size = (long)h[1]; var rows = h[2]; long ok = rows == 0 ? 1 : 0;
            string c = size < 60 ? "<60" : size < 120 ? "<120" : size < 300 ? "<300" : "<901";
            rcfn.Fn fn;
            try { fn = new rcfn.Fn(int64(a, 16), size); } catch (Exception) { continue; }
            var mn = fn.ins.Select(i => i.mn).ToLst();
            bool fl = mn.Any(ARI.Has);
            bool ari = mn.Any(m => ARI.Has(m) && m is not ("movss" or "movsd"));
            string k = ari ? "float arithmetic" : fl ? "float moves" : "none";
            C[new Tup(c, k)] += 1; C[new Tup(c, k, "ok")] += ok;
            var T = fn.ins.Where(i => on(i.ops) && i.ops[-1].k == "m" && i.ops[-1].@base == "rip" && i.ops[-1].target is long t && FL.Has(t)).Select(i => (t: i.ops[-1].target!.Value, m: i.mn)).ToLst();
            if (T.Count == 0) continue;
            Dict<long, Lst<string>> G = new(() => []);
            foreach (var (t, m) in T) G[t].Add(m);
            var tw = G.Items.Where(q => q.v.Count(m => m is "movss" or "movsd") > 1).Select(q => q.k).ToLst();
            var odd = G.Where(other.Has).ToLst();
            void put(string key) { C[key] += 1; C[new Tup(key, "ok")] += ok; }
            put("with constants");
            if (tw.Count > 0) { put("loaded twice"); ex["loaded twice"].Add(new(a, size, rows)); }
            if (odd.Count > 0) { put("other copy"); ex["other copy"].Add(new(a, size, rows, hex(odd[0]))); }
        }
        foreach (var k in sorted(C.Where(k => !(k.IsTup && ((Tup)k)[-1] == "ok")), k => str(k))) {
            long n = C[k], o = C[(k.IsTup ? (Tup)k : new Tup(k)) + new Tup("ok")];
            print(F("%-40s %5d  exact %5d  %.1f %%", k.IsTup ? str(k) : (string)k, n, o, 100.0 * o / n));
        }
        foreach (var k in ex) print(k, ex[k].Count, ex[k].Where(x => on(x[2])).ToLst().Cut(null, 12));
    }
}
