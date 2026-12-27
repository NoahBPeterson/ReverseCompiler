namespace scripts;

/// <summary>chkwide N SEED [RUN]: places where a register is loaded with the constant that a compare in front proves it to hold (MdmGetLoadedImmed 101410b0, MdmRemoveOrModifyDef 101414d0
/// leave the load only when it is wider than what was compared): widths, whether an exit follows, rows of the first text</summary>
public static class chkwide {
    /// <summary>[index of the load, compared width, loaded width, exit]</summary>
    public static Lst<(long at, long was, long now, bool exit)> places(rcfn.Fn fn) {
        var o = new Lst<(long, long, long, bool)>(); var I = fn.ins;
        foreach (var b in fn.blocks) {
            if (b.end - b.start < 2 || I[b.end - 1].mn != "jne") continue;
            var x = I[b.end - 2];
            if (x.ops.Count == 0 || x.ops[0].k != "r" || x.ops[0].hi) continue;
            long c;
            if (x.mn == "cmp" && x.ops[1].k == "i") c = x.ops[1].val;
            else if (x.mn == "test" && x.ops[1].k == "r" && x.ops[1].reg == x.ops[0].reg || x.mn is "add" or "sub" or "and" or "or" or "xor" or "dec" or "inc") c = 0;
            else continue;
            var n = fn.blocks.FirstOrDefault(q => q.start == b.end);
            if (n is null || n.pred.Count != 1) continue;
            string r = x.ops[0].reg!;
            for (long k = n.start; k < n.end; k++) {
                var y = I[k];
                bool zero = y.mn == "xor" && y.ops[0].k == "r" && y.ops[1].k == "r" && y.ops[0].reg == y.ops[1].reg;
                if (y.ops.Count > 0 && y.ops[0].k == "r" && y.ops[0].reg == r && (zero && c == 0 || y.mn == "mov" && y.ops[1].k == "i" && y.ops[1].val == c)) {
                    bool exit = r == "rax" && I[n.end - 1].mn.EndsWith("ret") && !range(k + 1, n.end).Any(j => I[j].mn == "call");
                    o.Add((k, x.ops[0].w, y.ops[0].w, exit));
                    break;
                }
                if (y.mn == "call" || y.ops.Count > 0 && y.ops[0].k == "r" && y.ops[0].reg == r && y.mn is not ("cmp" or "test" or "push")) break;
            }
        }
        return o;
    }
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h[0];
            try {
                var fn = new rcfn.Fn(int64(a, 16), (long)h[1]); var P = places(fn);
                if (P.Count == 0) continue;
                string t = rcread.start(a); var m = re.search(@"extern ""C"" (.+?) ?rt_fn\(", t);
                foreach (var (k, was, now, exit) in P) o.Add(new(a, was, now, exit, m?.g(1) ?? "?", hex(fn.ins[k].addr), fn.ins[k].text));
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1])).Select(f => new Tup(hex(f.va), f.size)).ToLst();
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "first_go1")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkwide.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_wide.json"));
        foreach (var g in Q.GroupBy(q => $"{(long)q[1],3} -> {(long)q[2],3} {((bool)q[3] ? "exit" : "")}").OrderByDescending(g => g.Count())) {
            var S = g.ToLst();
            long d(Val q) => rows.Get((string)q[0], -1);
            print(F("%-20s %4d  exact %3d  missed %3d  %s", g.Key, S.Count, S.Count(q => d(q) == 0), S.Count(q => d(q) != 0), " ".Join(S.Where(q => d(q) != 0).OrderBy(d).Select(q => $"{(string)q[0]}:{d(q)}:{(string)q[4]}").Distinct().Take(14))));
        }
    }
}
