namespace scripts;

/// <summary>bareexit OUT [OPT=VALUE ..]: functions of a sample of `first` with an exit that holds nothing but the epilogue and is only reached by falling through a conditional jump:
/// result type of the first text and rows</summary>
public static class bareexit {
    static bool epi(rcfn.Ins x) => x.mn == "ret" || x.mn == "pop" || x.mn == "add" && x.text.StartsWith("add rsp") || x.mn == "mov" && x.text.Contains("[rsp") && x.text.StartsWith("mov r") || x.mn == "nop" || x.mn == "movaps" && x.text.StartsWith("movaps xmm") && x.text.Contains("[rsp");
    /// <summary>starts of the bare exits of a function</summary>
    public static Lst<long> bare(rcfn.Fn fn) {
        var o = new Lst<long>();
        foreach (var b in fn.blocks) {
            if (b.end <= b.start || fn.ins[b.end - 1].mn != "ret" || b.pred.Count != 1) continue;
            var p = fn.blocks[b.pred[0]];
            if (p.end != b.start || p.end <= p.start || fn.ins[p.end - 1].mn is "jmp" or "ret" || fn.ins[p.end - 1].mn[0] != 'j') continue;
            if (range(b.start, b.end).All(k => epi(fn.ins[k])) && b.end < fn.ins.Count) o.Add(b.start);
        }
        return o;
    }
    public static object? f(Val h) {
        string a = (string)h[0]; long size = (long)h[1];
        try {
            var fn = new rcfn.Fn(int64(a, 16), size); var B = bare(fn);
            if (B.Count == 0) return null;
            string t = rcread.start(a); var m = re.search(@"extern ""C"" (\S+) rt_fn\(", t);
            long k = B[0]; string test = k >= 2 ? fn.ins[k - 2].text + "; " + fn.ins[k - 1].mn : "";
            return new Tup(a, size, h[2], m?.g(1) ?? "?", test);
        } catch (Exception e) { return new Tup(a, size, h[2], "error " + errname(e), ""); }
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var R = Json.loads(read(rcpath.in_project($"runs/low/{argv[0]}.json"))).As<Lst<Val>>()!;
        var C = new Counter<string>(); var L = new Lst<string>();
        foreach (var v in Pool.map("scripts.bareexit.f", R.Select(r => (object?)new Tup(r[0], r[1], r[2])), game.procs)) {
            if (v.IsNone) continue;
            string k = $"{((string)v[3] == "void" ? "void" : "value")} {(v[2].IsNone ? "none" : (long)v[2] == 0 ? "exact" : "not")}";
            C[k] += 1;
            L.Add($"{k} {v[2]} {v[0]} {v[1]} {v[3]} | {v[4]}");
        }
        print(C);
        foreach (var x in sorted(L)) print(x);
    }
}
