namespace scripts;

/// <summary>
/// homepar FIRST.json [show=N]: functions of a first-text run in which a register parameter is stored in its own home cell in front of the prologue and only read back from there although callee-saved registers are free.
/// A register candidate would have got one of them (or been spilled by NCol only for cost), so it is no candidate: a struct handed over by value, a volatile, or its address is taken.
/// Kinds: how the cell is read (whole, parts), what for (argument at once, other), other writes, exact first texts against others.
/// </summary>
public static class homepar {
    static object? one(Val v) {
        string a = (string)v; rclow.Lift L;
        try { L = new rclow.Lift(a, new Obj()); } catch (Exception) { return null; }
        Lst<string> R = [];
        long free = 8 - L.saves.Count;
        for (int i = 0; i < Math.Min(4, L.@params.Count); i++) {
            long o = 8 + 8 * i;
            if (!L.homed.Has(o)) continue;
            string reg = L.@params[i].Item1.IsStr ? (string)L.@params[i].Item1 : "";
            HashSet<long> rd = [], wr = []; long arg = 0, other = 0, lea = 0; bool entry = true;
            foreach (var b in L.fn.blocks)
                for (int k = (int)b.start; k < b.end; k++) {
                    var x = L.ins[k];
                    for (int j = 0; j < x.ops.Count; j++) {
                        var p = x.ops[j]; if (p.k != "m") continue;
                        long? f = L.soff(p, k); if (f is null || f < o || f >= o + 8) continue;
                        if (x.mn == "lea") { lea++; continue; }
                        bool w = j == 0 && x.mn.StartsWith("mov");
                        if (w) { if (!(entry && f == o && b.idx == L.fn.blocks[0].idx)) wr.Add(p.w / 8); entry = false; continue; }
                        rd.Add((f.Value - o) * 100 + p.w / 8);
                        // loaded into an argument register and not touched before the next call
                        bool ok = false;
                        if (x.mn.StartsWith("mov") && x.ops[0].k == "r") {
                            var r = x.ops[0].reg!;
                            for (int q = k + 1; q < b.end; q++) {
                                if (L.ins[q].mn == "call") { ok = r is "rcx" or "rdx" or "r8" or "r9" || r.StartsWith("xmm"); break; }
                                if (L.ins[q].ops.Any(z => z.k == "r" && z.reg == r || z.k == "m" && (z.@base == r || z.index == r))) break;
                            }
                        }
                        if (ok) arg++; else other++;
                    }
                }
            // the register itself used elsewhere (copied to another one)
            bool copied = false;
            foreach (var b in L.fn.blocks.Take(1))
                for (int k = (int)b.start; k < b.end; k++) {
                    var x = L.ins[k]; if (x.mn == "call") break;
                    if (x.ops.Count > 1 && x.mn.StartsWith("mov") && x.ops[0].k == "r" && x.ops[^1].k == "r" && x.ops[^1].reg == reg) copied = true;
                    if (x.ops.Count > 0 && x.ops[0].k == "r" && x.ops[0].reg == reg) break;
                }
            string w0 = rd.Count == 0 ? "never read" : rd.All(z => z < 100) && rd.Count == 1 ? $"read whole {rd.First()}" : "read in parts";
            R.Add($"{(free > 0 ? "free" : "full")} | {w0} | {(lea > 0 ? "address taken" : wr.Count > 0 ? "written again" : "only read")} | {(other == 0 ? "arguments" : arg == 0 ? "other uses" : "both")}{(copied ? " | copied too" : "")}");
        }
        return R.Count == 0 ? null : a + "\t" + string.Join("\t", R.Distinct());
    }

    public static void main(Lst<string> argv) {
        var F = Json.loads(File.ReadAllText(argv[0])).As<Lst<Val>>()!; int show = argv.Count > 1 ? int.Parse(argv[1][5..]) : 6;
        Dictionary<string, long> rows = [];
        foreach (var f in F) { var l = f.As<Lst<Val>>()!; rows[(string)l[0]] = l[2].IsInt ? (long)l[2] : -1; }
        Dictionary<string, (List<string> ok, List<string> no)> K = [];
        var L = rows.Keys.Select(x => (object?)x).ToList();
        foreach (var v in Pool.map("scripts.homepar.one", L, game.procs)) {
            if (v.IsNone) continue; var p = ((string)v).Split('\t');
            foreach (var k in p.Skip(1)) { if (!K.TryGetValue(k, out var z)) K[k] = z = ([], []); (rows[p[0]] == 0 ? z.ok : z.no).Add(p[0]); }
        }
        foreach (var (k, z) in K.OrderByDescending(x => x.Value.no.Count)) print(Fmt.F("%4d exact %4d not  %-75s %s", z.ok.Count, z.no.Count, k, string.Join(" ", z.no.OrderBy(a => rows[a]).Take(show))));
    }
}
