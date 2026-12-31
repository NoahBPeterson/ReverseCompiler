namespace scripts;

/// <summary>namelesskind @LIST: TEST SET, analysis of the inliner's inverse (ch04: ActualsToFormals 10060930 makes a nameless local for a parameter bound by a copy; InlineInlinee 100ba7b0 one for a returned value).  Nameless locals of the true first list and of our list printed from it, by how they are first set: copy of a variable, copy of a constant, other calculation, call result, never set (only address or object use).  Counts only</summary>
public static class namelesskind {
    static Dictionary<string, int> kinds(rcil.Fun F) {
        var D = new Dictionary<string, int>(); var first = new Dictionary<long, rcil.Row>();
        foreach (var r in F.rows) { if ((r.fl & 1) == 0) continue; foreach (var o in r.dst ?? []) if (o.k == 2 && o.sym is long s && !first.ContainsKey(s)) first[s] = r; }
        foreach (var (s, d) in F.syms.Items) {
            if (d.kind != 4 || !string.IsNullOrEmpty(d.name)) continue; string k;
            if (!first.TryGetValue(s, out var r)) k = "never set (address or object only)";
            else if (r.op is 0x510 or 0x525 && (r.src ?? []).Count == 1) k = r.src![0].k == 2 ? $"copy of a variable ({(r.op == 0x525 ? "object" : "value")})" : r.src[0].k is 0 or 7 or 8 ? "copy of a constant" : r.src[0].k == 1 ? "copy of a calculation" : "copy of memory or address";
            else if (r.op == 0x545) k = "call result"; else k = "other calculation";
            D[k] = D.GetValueOrDefault(k) + 1;
        }
        return D;
    }
    public static void main(Lst<string> argv) {
        var A = new Dictionary<string, int>(); var B = new Dictionary<string, int>(); int n = 0;
        foreach (string a in read(argv[0].TrimStart('@')).Words()) {
            Obj? d0; try { d0 = rcfix.truth(a, "first"); } catch (Exception) { continue; } if (d0 is not { } d || d["F"].As<rcil.Fun>() is not { } T) continue;
            string text; try { text = new rcil2c.Printer(T).text(); } catch (Exception) { continue; }
            var M = rcil0.capture(text, d["flags"].As<Lst<string>>()!.Concat(["/w"]), point: "GlobalOptimize:enter", only: q => q == "rt_fn").funcs.Get("rt_fn"); if (M is null) continue; n++;
            foreach (var (k, v) in kinds(T)) A[k] = A.GetValueOrDefault(k) + v; foreach (var (k, v) in kinds(M)) B[k] = B.GetValueOrDefault(k) + v;
        }
        print($"{n} functions; nameless locals by how they are first set: source | ours");
        foreach (string k in A.Keys.Union(B.Keys).OrderByDescending(k => A.GetValueOrDefault(k))) print($"{A.GetValueOrDefault(k),6} {B.GetValueOrDefault(k),6}  {k}");
    }
}
