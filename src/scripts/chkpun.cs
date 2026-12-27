namespace scripts;

/// <summary>chkpun N SEED [RUN]: frame cells that are a plain variable to the lifter (slot or home of a parameter, no address taken) and are accessed through registers of both classes (written from xmm and read into an integer
/// register, or the other way round), or in two widths: GrgIdentifyCandidates 100de7e0 makes every operand of such a variable a register candidate, so it goes through memory only because the operands differ in class or size</summary>
public static class chkpun {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj());
                Dict<long, (Set<string> w, Set<string> r)> C = new();
                foreach (var (k, x) in enumerate(L.ins))
                    foreach (var (i, p) in enumerate(x.ops)) {
                        if (p.k != "m" || L.soff(p, k) is not long at || L.saves.Contains(at) || !(L.slots.Contains(at) || L.homed.Contains(at))) continue;
                        var other = x.ops.Where((q, j) => j != i).ToLst();
                        string c = x.mn.StartsWith("cvtsi") ? "i" : other.Any(q => q.k == "r" && q.reg!.StartsWith("xmm")) ? "x" : other.Any(q => q.k == "r") ? "i" : "c";
                        var s = C.SetDefault(at, ([], []));
                        bool wr = i == 0 && !x.mn.StartsWith("cmp", "test", "ucomi", "comi", "call", "jmp", "push", "div", "idiv", "mul");
                        (wr ? s.w : s.r).Add(c + fdiv(p.w, 8));
                        if (wr && !x.mn.StartsWith("mov", "set")) s.r.Add(c + fdiv(p.w, 8));
                    }
                foreach (var (at, (w, r)) in C.Items) {
                    string k = "";
                    if (w.Any(c => c[0] == 'x') && r.Any(c => c[0] == 'i')) k = "float to int";
                    else if (w.Any(c => c[0] == 'i') && r.Any(c => c[0] == 'x')) k = "int to float";
                    else if ((w | r).Where(c => c[0] != 'c').Select(c => c[1..]).Distinct().Count() > 1) k = "two widths";
                    if (k != "") o.Add(new(a, k, at, "w " + ",".Join(sorted(w)) + " r " + ",".Join(sorted(r)), L.homed.Contains(at) ? "homed" : "slot"));
                }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        double t0 = time();
        var A = new Lst<string>(game.pick(int64(argv[0]), int64(argv[1])).Select(f => hex(f.va)));
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "first_go1")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkpun.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_pun.json"));
        print(A.Count, F("functions, %d s", (long)(time() - t0)));
        foreach (var k in new[] { "float to int", "int to float", "two widths" }) {
            var S = Q.Where(q => q[1] == k).Select(q => (string)q[0]).Distinct().ToLst();
            long d(string a) => rows.TryGet(a, out long v) ? v : -2;
            print(F("%-13s %4d functions: exact %d, missed %d", k, S.Count, S.Count(a => d(a) == 0), S.Count(a => d(a) != 0)), " ".Join(S.Where(a => d(a) != 0).OrderBy(a => d(a) < 0 ? 1 << 20 : d(a)).Take(30).Select(a => a + ":" + d(a))));
        }
    }
}
