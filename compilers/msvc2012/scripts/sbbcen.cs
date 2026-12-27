namespace scripts;

/// <summary>sbbcen OUT ..: every `sbb r,r` of the samples OUT with what sets its carry and what is done to r right behind it, counted per form of
/// QuesTrySBBPattern 10045180</summary>
public static class sbbcen {
    /// <summary>[address, size] -> [[form, address of the sbb] ..]</summary>
    public static object? f(Val h) {
        long va = (long)h[0], size = (long)h[1]; var R = new Lst<Tup>();
        try {
            var I = new rcfn.Fn(va, size).ins;
            for (long i = 0; i < I.Count; i++) {
                var x = I[i];
                if (x.mn != "sbb" || x.ops[0].k != "r" || x.ops[1].k != "r" || x.ops[0].reg != x.ops[1].reg) continue;
                string how = "?", then = "";
                for (long j = i - 1; j >= 0 && j > i - 12; j--)
                    if (rclow.Lift.SETS.Has(I[j].mn)) { how = I[j].mn; break; }
                for (long j = i + 1; j < I.Count && j < i + 14; j++) {
                    var z = I[j];
                    if (z.mn is "ret" or "jmp" || z.mn[0] == 'j') { then += " | " + z.mn; break; }
                    if (z.mn == "call") { then += " | call"; break; }
                    if (!z.ops.Any(o => o.k == "r" && o.reg == x.ops[0].reg || o.k == "m" && (o.@base == x.ops[0].reg || o.index == x.ops[0].reg))) continue;
                    if (z.mn is "and" or "add" or "sub" or "or" or "neg" or "not" or "inc" or "dec" && z.ops[0].k == "r" && z.ops[0].reg == x.ops[0].reg) {
                        then += " " + z.mn + (z.ops.Count < 2 ? "" : z.ops[1].k == "i" ? " K" : z.ops[1].k == "r" ? " R" : " M");
                        continue;
                    }
                    then += " | " + z.mn; break;
                }
                R.Add(new Tup($"{how} sbb{x.ops[0].w}{then}", hex(x.addr)));
            }
        } catch (Exception e) { R.Add(new Tup("error " + errname(e), hex(va))); }
        return Val.Of(R);
    }

    public static void main(Lst<string> argv) {
        heavy.turn();
        var C = new Counter<string>(); var ex = new Dict<string, Lst<string>>();
        foreach (var name in argv) {
            var R = Json.loads(read(rcpath.in_project($"runs/low/{name}.json"))).As<Lst<Val>>()!;
            foreach (var v in Pool.map("scripts.sbbcen.f", R.Select(r => (object?)new Tup((string)r[0] is string a ? int64(a, 16) : 0, r[1])), game.procs))
                foreach (var t in v.As<Lst<Val>>()!) {
                    C[(string)t[0]] += 1;
                    ex.SetDefault((string)t[0], () => []).Add((string)t[1]);
                }
        }
        foreach (var (s, n) in sorted(C.Items, t => -t.Item2)) print(F("%4d  %-50s %s", n, s, string.Join(" ", ex[s].Cut(0, 4))));
    }
}
