namespace scripts;

/// <summary>rbconst : for the output lines of rbtest (stdin): does a constant reach the shared `movzx eax, r8` on one of the ways into it?</summary>
public static class rbconst {
    static readonly Val UNK = "?";

    /// <summary>value of the byte in register r on the way from block p to block q: a constant or '?' (None: a way seen before)</summary>
    // rbconst.py:11
    static Val onway(rclow.Lift L, long p, long q, string? r, Set<(long, long)> seen) {
        var b = L.B0[p];
        if (seen.Has((p, q))) return Val.None;
        seen.Add((p, q));
        var E = L.ins.Cut(b.start, b.end);
        if (b.term == "jcc" && E.Count > 1) {
            var (t, j) = (E[-2], E[-1]);
            long? eq = j.mn == "je" ? b.succ[0] : j.mn == "jne" ? b.succ[-1] : null;
            if (eq == q && b.succ[0] != b.succ[-1] && t.ops.Count > 0 && t.ops[0].k == "r" && t.ops[0].reg == r && t.ops[0].w == 8) {
                if (t.mn == "test" && t.ops[1].k == "r" && t.ops[1].reg == r) return 0;
                if (t.mn == "cmp" && t.ops[1].k == "i") return t.ops[1].val & 255;
            }
        }
        foreach (var k in range(b.end - 1, b.start - 1, -1)) {
            var x = L.ins[k];
            if (L.written(x).Contains(r!)) {
                if (x.mn == "xor" && x.ops[1].k == "r" && x.ops[1].reg == x.ops[0].reg) return 0;
                if (x.mn == "mov" && x.ops[1].k == "i") return x.ops[1].val & 255;
                return UNK;
            }
        }
        if (!on(b.pred)) return UNK;
        var V = set(b.pred.Select(i => onway(L, i, p, r, seen)));
        V.Discard(Val.None);
        return V.Count == 1 ? V.Pop() : V.Count > 0 ? UNK : Val.None;
    }

    // rbconst.py:40
    static Lst<Val> ways(rclow.Lift L) {
        var @out = new Lst<Val>();
        foreach (var b in L.fn.blocks) {
            if (L.ins[b.end - 1].mn != "ret") continue;
            long? k = next(range(b.end - 1, b.start - 1, -1).Where(k => L.ins[k].mn == "movzx" && L.ins[k].ops[0].reg == "rax").Select(k => (long?)k), null);
            if (k is null) {
                @out.Add("other");
                continue;
            }
            string? r = L.ins[k.Value].ops[1].reg;
            long n = L.ins.Cut(b.start, b.end).Count(x => x.mn is not ("pop" or "ret") && !(x.mn == "add" && x.ops[0].reg == "rsp") &&
                !(x.mn.StartsWith("mov", StringComparison.Ordinal) && x.ops[1].k == "m" && x.ops[1].@base is "rsp" or "r11"));
            bool own = range(b.start, k.Value).Any(q => L.written(L.ins[q]).Contains(r!));
            @out.Add(new Tup(n, own ? "own" : Val.Of(new Lst<Val>(b.pred.Select(p => onway(L, p, b.idx, r, []))))));
        }
        return @out;
    }

    public static void main(Lst<string> argv) {
        while (Console.In.ReadLine() is string l) {
            var m = re.search(@"^ *(-?\d) .* (0x14\w+) ", l);
            if (m is null) continue;
            var L = new rclow.Lift(m.g(2), new Obj { { "rb", "0" } });
            var W = ways(L);
            bool c = W.Any(w => w != "other" && w[1] != "own" && w[1].As<Lst<Val>>()! is var V && V.Count > 1 && V.Any(v => v != UNK && !v.IsNone));
            print(F("%2s %s const %d %s  %s", m.g(1), m.g(2), c ? 1L : 0L, W, l.SplitBy("rows")[1].Strip()));
        }
    }
}
