namespace scripts;

/// <summary>feat GAMEFILE EXTFILE [EXTFILE2 ..]: what the functions contain (loops, float code, exception tables, calls ..): share of the functions
/// and exact share, the game next to the projects; then the difference forms (clus) that are clearly more frequent in the projects</summary>
public static class feat {
    static readonly long[] CL = [60, 120, 300, 901];

    // feat.py:9
    static Set<string> feats(string a, long n) {
        rccmp.IL G;
        try { G = rccmp.game(int64(a, 16), n); } catch (Exception) { return ["undecoded"]; }
        Set<string> F_ = []; Lst<(string m, string o)> T = new(G.Select(g => (g.mn, g.ops)));
        bool has(Func<string, string, bool> f) => T.Any(t => f(t.m, t.o));
        var back = G.Where(g => g.kind == "jin" && g.target <= g.addr).ToLst();
        if (back.Count > 0) F_.Add("loop");
        if (back.Count > 1) F_.Add("two or more loops");
        if (rcpe.has_cxx_eh(int64(a, 16))) F_.Add("exception table");
        if (has((m, o) => m.StartsWith("movss", "addss", "mulss", "subss", "divss", "comiss", "ucomiss", "sqrtss", "andps", "xorps", "cvt") && o.Contains("xmm"))) F_.Add("scalar float");
        if (has((m, o) => m.EndsWith("sd", StringComparison.Ordinal) && o.Contains("xmm") || m is "cvtss2sd" or "cvtps2pd" or "unpcklps")) F_.Add("double");
        if (has((m, o) => m is "addps" or "mulps" or "subps" or "shufps" or "divps" or "maxps" or "minps" or "movaps" or "movups" or "dpps" or "unpckhps" && !o.Contains("[r")) &&
            has((m, o) => m is "addps" or "mulps" or "subps" or "shufps" or "dpps")) F_.Add("packed float");
        if (has((m, o) => m is "jp" or "jnp")) F_.Add("float compare == (parity)");
        long c = T.Count(t => t.m == "call");
        if (c != 0) F_.Add("call");
        if (c > 4) F_.Add("five or more calls");
        if (has((m, o) => m == "call" && o.Contains("[r") && !o.Contains("rip") || m == "jmp" && o.StartsWith("r", "q") && !o.Contains("rip"))) F_.Add("indirect call");
        if (has((m, o) => m == "call" && o.Contains("rip"))) F_.Add("import call");
        if (has((m, o) => m.StartsWith("rep", StringComparison.Ordinal))) F_.Add("string instruction");
        if (has((m, o) => m is "idiv" or "div")) F_.Add("division");
        if (has((m, o) => m is "mul" or "imul" && !o.Contains(','))) F_.Add("high product");
        if (has((m, o) => m.StartsWith("cmov", StringComparison.Ordinal))) F_.Add("cmov");
        if (has((m, o) => m.StartsWith("set", StringComparison.Ordinal))) F_.Add("setcc");
        if (G.Any(g => g.kind == "tab")) F_.Add("jump table");
        if (has((m, o) => m is "movsxd" or "cdqe")) F_.Add("sign extension 32 to 64");
        if (has((m, o) => m.StartsWith("lock", StringComparison.Ordinal))) F_.Add("lock");
        if (has((m, o) => re.match(@"rsp, 0x[0-9a-f]+$", o) is not null && m == "sub" && int64(o.SplitBy(", ")[1], 0) >= 0x80)) F_.Add("frame of 80h or more");
        if (has((m, o) => m == "lea" && o.Contains("[rsp") || m == "lea" && o.Contains("[rbp"))) F_.Add("address of a frame object");
        if (c == 0 && back.Count == 0 && !G.Any(g => g.kind == "jin")) F_.Add("straight line, no call");
        return F_;
    }

    static Lst<Val> load(string f) => Json.load(rcpath.in_project($"runs/low/{f}.json")).As<Lst<Val>>()!;
    static long cls(long n) => next(CL.Where(c => n < c));
    static double div(double a, double b) => b == 0 ? throw new ZeroDivisionError() : a / b;

    // feat.py:60
    static (Dict<(string, string, string), Lst<(long, string)>>, long) forms(Lst<Val> R, long m) {
        Dict<(string, string, string), Lst<(long, string)>> G = new(() => []); long n = 0;
        static string row(Val L) => "; ".Join(L.As<Lst<Val>>()!.Select(y => rownorm.norm((string)y)));
        foreach (var r in R) {
            var k = r[2];
            if (!on(k) || k > m) continue;
            n += 1;
            foreach (var x in set(r[4].As<Lst<Val>>()!.Select(t => ((string)t[0], row(t[1]), row(t[2]))))) G[x].Add(((long)k, (string)r[0]));
        }
        return (G, n);
    }

    public static void main(Lst<string> argv) {
        var E = flat(argv.Cut(1).Select(load)); var D = load(argv[0]);
        rcext.use(null); Lst<(long c, bool ok, Set<string> f)> A = new(D.Select(r => (cls((long)r[1]), r[2] == 0, feats((string)r[0], (long)r[1]))));
        Lst<(long c, bool ok, Set<string> f)> B = []; string? cur = null;
        foreach (var r in sorted(E, x => ((string)x[0]).SplitBy(":")[0])) {
            var q = ((string)r[0]).SplitBy(":"); if (q.Count != 2) throw new ValueError("not PROJECT:ADDRESS: " + (string)r[0]);
            var (p, a) = (q[0], q[1]); long n = (long)r[1];
            if (p != cur) { rcext.use(p); cur = p; }
            B.Add((cls(n), r[2] == 0, feats(a, n)));
        }
        rcext.use(null);
        var KN = sorted(set((A + B).SelectMany(x => x.f)));
        Dict<long, string> NAME = new([(60, "24-60"), (120, "60-120"), (300, "120-300"), (901, "300-900")]);
        print(F("%-28s", ""), " ".Join(CL.Select(c => F("%-33s", F("%s B: share / exact, game | ext", NAME[c])))));
        foreach (var k in new Lst<string> { "(all)" } + KN) {
            var L = new Lst<string>();
            foreach (var c in CL) {
                var s = new Lst<string>();
                foreach (var X in new[] { A, B }) {
                    var Q = X.Where(x => x.c == c).ToLst(); var q = Q.Where(x => k == "(all)" || x.f.Has(k)).ToLst();
                    s.Add(F("%3.0f%% %s", 100.0 * q.Count / max(1, Q.Count), q.Count > 0 ? F("%3.0f%% n%-4d", 100.0 * q.Count(x => x.ok) / q.Count, q.Count) : "   -      "));
                }
                L.Add(" | ".Join(s));
            }
            print(F("%-28s", k), "  ".Join(L.Select(x => F("%-31s", x))));
        }
        foreach (var m in new long[] { 3, 12 }) {
            var ((g, ng), (e, ne)) = (forms(D, m), forms(E, m));
            print(F("---- forms among the misses of 1-%d rows: game %d functions, projects %d; per 1000 of these", m, ng, ne));
            var L = sorted(e.Items.Where(q => q.v.Count >= (m == 3 ? 5 : 7)).Select(q => (q: div(div(q.v.Count, ne), div(g.Get(q.k, []).Count + .5, ng)), c: (long)q.v.Count, q.k, q.v)));
            L.Sort(x => -x.q * min(1.0, x.c / 12.0));
            foreach (var (q, c, k, v) in L.Cut(null, 32))
                print(F("%5.0f %5.0f x%-5.1f %s | %s | %s | %s", 1000.0 * g.Get(k, []).Count / ng, 1000.0 * c / ne, q, k.Item1.Cut(null, 3), k.Item2.Cut(null, 80), k.Item3.Cut(null, 80), " ".Join(sorted(v).Cut(null, 3).Select(x => x.Item2))));
        }
    }
}
