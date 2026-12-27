namespace scripts;

/// <summary>chkset N SEED [RUN]: `setcc r8 [; mov [cell], r8]; test r,r; jcc` in one block, by: stored into a cell or not, a locked instruction can follow or not, width of the test, rows of the run</summary>
public static class chkset {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h[0];
            try {
                var L = new rclow.Lift(a, new Obj()); var fn = L.fn; var I = L.ins;
                foreach (var b in fn.blocks)
                    foreach (long k in range(b.start, b.end)) {
                        if (!I[k].mn.StartsWith("set") || I[k].ops[0].k != "r") continue;
                        string r = I[k].ops[0].reg!; string stored = "";
                        for (long j = k + 1; j < b.end; j++) {
                            var y = I[j];
                            if (y.mn == "mov" && y.ops[0].k == "m" && y.ops[0].@base is "rsp" or "rbp" && y.ops[0].index is null && y.ops[1].k == "r" && y.ops[1].reg == r) { stored = "stored"; continue; }
                            if (y.mn == "test" && y.ops[0].k == "r" && y.ops[1].k == "r" && y.ops[0].reg == r && y.ops[1].reg == r) {
                                if (j + 1 < b.end && I[b.end - 1].mn[0] == 'j') {
                                    var seen = new Set<long>(); var todo = new Lst<long>(b.succ); bool locked = range(j, b.end).Any(q => I[q].@lock);
                                    while (todo.Count > 0) { long q = todo.Pop(); if (seen.Has(q)) continue; seen.Add(q); todo.Extend(fn.blocks[q].succ); locked |= range(fn.blocks[q].start, fn.blocks[q].end).Any(i => I[i].@lock || I[i].mn == "xchg"); }
                                    o.Add(new(a, stored, locked ? "locked" : "", y.ops[0].w, hex(I[k].addr)));
                                }
                                break;
                            }
                            if (L.reads(y).Has(r) || L.written(y).Contains(r)) break;
                        }
                    }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1])).Select(f => new Tup(hex(f.va), f.size)).ToLst();
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "first_go1")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkset.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_set.json"));
        long d(Val q) => rows.Get((string)q[0], -1);
        foreach (var g in Q.GroupBy(q => $"{(string)q[1],-7} {(string)q[2],-7} {(long)q[3],3}").OrderByDescending(g => g.Count())) {
            var S = g.ToLst();
            print(F("%-20s %4d  exact %3d  missed %3d  %s", g.Key, S.Count, S.Count(q => d(q) == 0), S.Count(q => d(q) != 0), " ".Join(S.Where(q => d(q) != 0).OrderBy(d).Select(q => $"{(string)q[0]}:{d(q)}").Distinct().Take(12))));
        }
    }
}
