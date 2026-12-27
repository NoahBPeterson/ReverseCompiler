namespace scripts;

/// <summary>frmiss RUN [OPT=VALUE ..]: the missed functions of a stored first-text run (runs/low/RUN.json) whose text puts a local at another place of the frame than the game: pairs of rows that differ
/// in the displacement only, as places relative to the entry (homes >= 8, local area below 0), grouped by what is wrong</summary>
public static class frmiss {
    static readonly Rx MEM = re.compile(@"\[(rsp|rbp)( [+-] 0x[0-9a-f]+| [+-] \d+)?((?: \+ \w+\*?\d?)?)\]"), SUB = re.compile(@"^rsp, (0x[0-9a-f]+|\d+)$");
    /// <summary>per instruction the entry-relative place of its frame operand (null: none), and pushes, frame size</summary>
    static (Lst<long?> at, long push, long sub) places(rccmp.IL I) {
        var at = new Lst<long?>(); long sp = 0, push = 0, sub = 0; long? bp = null; long body = 0; bool pro = true;
        foreach (var x in I) {
            long? e = null;
            var m = MEM.search(x.ops);
            if (m is not null) {
                long d = m[2] is null ? 0 : int64(m.g(2).Replace(" ", "").Replace("+", ""), 0);
                e = m.g(1) == "rsp" ? sp + d : bp + d;
            }
            if (x.mn == "lea" && x.ops.StartsWith("rbp, [rsp") && pro) bp = e;
            if (x.mn == "mov" && x.ops == "rbp, rsp" && pro) bp = sp;
            at.Add(e);
            if (x.mn == "push") { sp -= 8; if (pro) push += 8; }
            else if (x.mn == "pop") sp += 8;
            else if (x.mn == "sub" && SUB.match(x.ops) is { } s) { long n = int64(s.g(1), 0); sp -= n; sub = n; body = sp; pro = false; }
            else if (x.mn == "add" && SUB.match(x.ops) is { } t) sp += int64(t.g(1), 0);
            else if (x.mn is "ret" or "jmp" && !pro) { if (x.mn == "ret" || sp != body) sp = body; }
        }
        return (at, push, sub);
    }
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        var T = new Dict<string, (Lst<string> fl, Lst<(string a, string t, long va, long size)> B)>();
        foreach (var h in H[0].As<Lst<Val>>()!) {
            long va = int64((string)h[0], 16), size = (long)h[1]; string a = hex(va);
            try { string t = rcread.start(a, H[1].As<Obj>()!); var fl = game.flags(a); T.SetDefault(string.Join("\n", fl), (fl, [])).B.Add((a, t, va, size)); } catch (Exception) { }
        }
        foreach (var (fl, B) in T.Values) {
            Dict<Val, rccmp.Res> X;
            try { X = rcbatch.run(new(B.Select(b => ((Val)b.a, b.t, b.va, b.size))), fl); } catch (Exception) { continue; }
            foreach (var (a, t, va, size) in B) {
                if (!X.TryGet(a, out var r) || r?.G is null || r.O is null || rcread.dist(r) == 0 || rcread.dist(r) >= 1 << 20) continue;
                var (g, pg, sg) = places(r.G); var (w, po, so) = places(r.O);
                var ig = new Dict<Id, long>(enumerate(r.G).Select(q => (new Id(q.x), q.i))); var io = new Dict<Id, long>(enumerate(r.O).Select(q => (new Id(q.x), q.i)));
                var P = new Counter<Tup>(); long same = 0;
                foreach (var d in r.diff) {
                    if (d.G.Count != d.O.Count) continue;
                    foreach (var (x, y) in zip(d.G, d.O)) {
                        if (x.mn != y.mn || first.norm(x) != first.norm(y) || !ig.TryGet(new Id(x), out long i) || !io.TryGet(new Id(y), out long j)) continue;
                        if (g[i] is long u && w[j] is long v && u != v) P[new(u, v)] += 1;
                        else same += 1;
                    }
                }
                Lst<long> saved = [];
                try { var L = new rclow.Lift(a, new Obj()); saved = new(sorted(L.saves)); } catch (Exception) { }
                o.Add(new(a, size, rcread.dist(r), pg, sg, po, so, Val.Of(new Lst<Tup>(P.Items.Select(q => new Tup(q.k[0], q.k[1], q.v)))), t, Val.Of(saved)));
            }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        double t0 = time();
        var opts = new Obj(argv.Cut(1).Where(x => x.Contains('=')).Select(x => { var p = x.SplitBy("=", 1); return (p[0], (Val)p[1]); }));
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!.Where(r => !r[2].IsNone && (long)r[2] > 0 && (long)r[2] < 1 << 20).ToLst();
        var Q = flat(Pool.map("scripts.frmiss.f", range(0, R.Count, 25).Select(i => (object?)new Tup(Val.Of(new Lst<Tup>(R.Cut(i, i + 25).Select(r => new Tup(r[0], r[1])))), Val.Of(opts))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/frame_miss.json"));
        var C = new Counter<string>(); var ex = new Dict<string, Lst<string>>();
        foreach (var q in Q) {
            var P = q[7].As<Lst<Val>>()!; long pg = (long)q[3], sg = (long)q[4], po = (long)q[5], so = (long)q[6];
            Set<string> k = [];
            if (pg + sg != po + so) k.Add(pg + sg > po + so ? "frame larger in the game" : "frame smaller in the game");
            if (pg != po) k.Add("pushes differ");
            foreach (var p in P) {
                long u = (long)p[0], v = (long)p[1];
                if (q[9].As<Lst<Val>>()!.Any(z => (long)z == u)) { k.Add("a saved register"); continue; }
                k.Add(u >= 8 && v >= 8 ? "home, other home in ours" : u >= 8 ? "home, local area in ours" : v >= 8 ? "local area, home in ours" : "both in the local area, other offset");
            }
            foreach (var z in k.Count > 0 ? k : ["none of these"]) { C[z] += 1; ex.SetDefault(z, () => []).Add($"{q[0]}:{q[2]}/{q[1]}"); }
        }
        print(R.Count, "missed functions,", Q.Count, F("compared, %d s", (long)(time() - t0)));
        foreach (var (k, m) in C.MostCommon()) print(F("%5d %s  %s", m, k, " ".Join(sorted(ex[k], z => (int64(z.SplitBy(":")[1].SplitBy("/")[0]), z)).Cut(0, 14))));
    }
}
