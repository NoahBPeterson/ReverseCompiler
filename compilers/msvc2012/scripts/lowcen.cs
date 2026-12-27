namespace scripts;

/// <summary>lowcen OUT [show=FEATURE]: what the machine code of a sample of `first` contains (jump tables, subtract chains, vector instructions,
/// setcc / cmov / sbb ..) and how many of these functions the first text reproduces: ranks the branches of the lowering routines by how often they are taken</summary>
public static class lowcen {
    static readonly Set<string> PACKED = ["movaps", "movups", "movapd", "movupd", "movdqa", "movdqu", "mulps", "addps", "subps", "divps", "shufps", "unpcklps", "unpckhps", "minps", "maxps", "pshufd", "andps", "andnps", "orps",
        "movhlps", "movlhps", "cvtdq2ps", "cvttps2dq", "rsqrtps", "rcpps", "sqrtps", "cmpps", "movmskps", "pand", "por", "pxor", "paddd", "psubd", "movhps", "movlps"];
    static readonly Rx XMM = re.compile(@"\bxmm\d+\b");

    /// <summary>[address, size] -> [address, features]</summary>
    public static object? f(Val h) {
        long va = (long)h[0], size = (long)h[1]; var S = new Set<string>();
        try {
            var I = new Lst<(string mn, string ops, long addr)>(new rcfn.Fn(va, size).ins.Select(z => (z.mn, z.text.Cut(z.text.Contains(" ") ? z.text.Index(" ") + 1 : z.text.Length), z.addr)));
            for (long i = 0; i < I.Count; i++) {
                var x = I[i]; string m = x.mn, y = x.ops; (string mn, string ops, long addr)? p = i > 0 ? I[i - 1] : null, q = i + 1 < I.Count ? I[i + 1] : null;
                if (m == "jmp" && !y.StartsWith("0x") && !y.Contains("[")) S.Add("table");
                if (m == "movzx" && q?.mn == "mov" && I.Cut(i, i + 5).Any(z => z.mn == "jmp" && !z.ops.StartsWith("0x") && !z.ops.Contains("["))) S.Add("table2");
                if (m == "je" && p?.mn is "dec" or "sub" && i >= 2 && I[i - 2].mn is "je" && q is not null) S.Add("chain");
                if (m.StartsWith("set")) S.Add("setcc");
                if (m.StartsWith("cmov")) S.Add("cmov");
                if (m == "sbb") S.Add("sbb");
                if (m == "neg" && q?.mn == "sbb") S.Add("neg sbb");
                if (PACKED.Has(m)) {
                    bool regs = !y.Contains("["), frame = y.Contains("[rsp") || y.Contains("[rbp") || y.Contains("[r11") || y.Contains("[rax");
                    if (m is "andps" or "xorps" or "orps" or "andnps") S.Add("vec logic");
                    else if (m is "movaps" or "movups" or "movapd" or "movupd" or "movdqa" or "movdqu") { if (!regs) S.Add(frame ? "vec move frame" : "vec move memory"); }
                    else S.Add("vec arithmetic");
                    if (m is "shufps" or "unpcklps" or "movhlps" or "movlhps" or "pshufd") S.Add("vec shuffle");
                }
                if (m == "xorps" && q?.mn is "movups" or "movaps" or "movdqu" or "movdqa" && q.Value.ops.Contains("[")) S.Add("vec zero store");
                if (m == "rep" || m.StartsWith("rep ")) S.Add("rep");
                if (m.StartsWith("bt")) S.Add("bit test");
                if (m == "jmp" && y.StartsWith("0x") && int64(y, 16) is long to && (to < va || to >= va + size)) S.Add("tail jump");
                if (m == "jmp" && y.StartsWith("0x") && int64(y, 16) is long t2 && t2 >= va && t2 < x.addr) S.Add("jump back");
                if (m == "ret" && q is not null) S.Add("two exits");
                if (m[0] == 'j' && m != "jmp") S.Add("branch");
                if (m == "call") S.Add("call");
            }
        } catch (Exception e) { S.Add("error " + errname(e)); }
        return new Tup(hex(va), Val.Of(new Lst<string>(S)));
    }

    public static void main(Lst<string> argv) {
        heavy.turn();
        var R = Json.loads(read(rcpath.in_project($"runs/low/{argv[0]}.json"))).As<Lst<Val>>()!;
        string? show = argv.Where(x => x.StartsWith("show=")).Select(x => x.Cut(5)).FirstOrDefault();
        var D = new Dict<string, Val>(); foreach (var r in R) D[(string)r[0]] = r;
        var C = new Dict<string, Counter<string>>(); var ex = new Dict<string, Lst<string>>(); long all = 0, ok = 0;
        foreach (var v in Pool.map("scripts.lowcen.f", R.Select(r => (object?)new Tup((string)r[0] is string a ? int64(a, 16) : 0, r[1])), game.procs)) {
            string a = (string)v[0]; var r = D[a]; long? rows = r[2].IsNone ? null : (long)r[2]; string k = game.rowclass(rows);
            all += 1; if (rows == 0) ok += 1;
            foreach (var s in v[1].As<Lst<Val>>()!) {
                C.SetDefault((string)s, () => new())[k] += 1;
                ex.SetDefault((string)s, () => []).Add($"{a}:{r[1]}:{(rows is null ? "-" : str(rows.Value))}");
            }
        }
        print(all, "functions, exact", ok);
        foreach (var (s, c) in sorted(C.Items, t => -t.v.Values.Sum())) {
            long n = c.Values.Sum();
            print(F("%-18s %5d = %5.2f %%  exact %5d = %5.1f %%   not exact %5d  %s", s, n, 100.0 * n / all, c["0"], 100.0 * c["0"] / n, n - c["0"], string.Join(" ", new[] { "1-3", "4-8", "9-20", "21+", "error", "none" }.Select(x => $"{x}:{c[x]}"))));
        }
        if (show is not null) foreach (var x in sorted(ex.Get(show) ?? [], x => (x.EndsWith(":-") ? 1L << 30 : int64(x.RSplitBy(":", 1)[1])))) print("  ", x);
    }
}
