/// <summary>rcjoin: one call the compiler made of two
///
/// `if (c) v = X; else v = Y; f(.., v, ..);` becomes a conditional move (SsaSearchCmovs, in front of register allocation).  So a
/// fork of the final code whose two arms only load the same argument registers did not exist at that time: the two arms held a call
/// each, and the tails that are equal were joined behind register allocation (the branch pass FgTryTailMerge).  The text gets the
/// statement back in both arms, with the load of the function's address that stands in front of the fork.
///
///   diamonds(fn)    number of such forks in the bytes
///   both(text, n)   the text; n = how many forks it may have
/// Switched off by the option fork="0" or RCOBJ_fork=0.</summary>
public static partial class rcjoin {
    public static readonly Lst<string> ARG = ["rcx", "rdx", "r8", "r9"];
    public static readonly Rx SET = re.compile(@"^(v\d+) = (.*);$");

    // rcjoin.py:21
    public static long diamonds(rcfn.Fn fn) {
        var ins = fn.ins; var B = fn.blocks.ToDict(b => b.idx, b => b);

        // an instruction that fills an argument register: a register, a constant or the address of a variable
        bool fills(rcfn.Ins x) => x.ops is { Count: 2 } o && o[0].k == "r" && ARG.Contains(o[0].reg!) && (x.mn == "mov" && o[1].k is "r" or "i" || x.mn == "xor" && o[1].k == "r" && o[1].reg == o[0].reg ||
            x.mn == "lea" && !on(o[1].index) && (o[1].@base is "rsp" or "rip" || !on(o[1].@base)));
        // `lea r,[A]; jcc J; lea r,[B]; J: .. call`: the arm that falls into J was taken in front of the jump (its one instruction needs no jump of its own then).  Written as `f(c ? A : B)`, or as a variable
        // set in two arms, it is a cmov: QuesTryCMovPattern 100468b0 / SsaSearchCmovs.  So each arm held a call; FgDoCommonTailMerge 100b4e10 joined the two (probe: runs/low/claude/pr/B_q1.cpp q4 against q0 to q3)
        bool ahead(rcfn.Block b, Set<string> p) => p.All(r => next(range(b.end - 1, b.start - 1, -1).Where(k => ins[k].ops.Count > 0 && ins[k].ops[0] is { k: "r" } d && d.reg == r && ins[k].mn is not ("cmp" or "test")), -1) is var k && k >= 0 && fills(ins[k]));
        // {register: source} of a block that only fills argument registers, else None
        Set<string>? arm(rcfn.Block b) {
            var @out = new Set<string>();
            foreach (long k in range(b.start, b.end)) {
                var x = ins[k];
                if (x.mn == "jmp" && k == b.end - 1 || x.mn == "nop") continue;
                var o = x.ops;
                if (o.Count != 2 || o[0].k != "r" || !ARG.Contains(o[0].reg!) || @out.Has(o[0].reg!)) return null;
                if (!(x.mn == "mov" && o[1].k is "r" or "i" || x.mn == "xor" && o[1].k == "r" && o[1].reg == o[0].reg ||
                    x.mn == "lea" && !on(o[1].index) && (o[1].@base == "rsp" || o[1].@base == "rip" && env("RCOBJ_ahead") != "0" || !on(o[1].@base)))) return null;      // the address of a variable, of a function
                @out.Add(o[0].reg!);
            }
            return @out;
        }
        long n = 0;
        foreach (var b in fn.blocks) {
            if (b.term != "jcc" || b.succ.Count != 2) continue;
            var (x, y) = (B[b.succ[0]], B[b.succ[1]]);
            if (env("RCOBJ_ahead") != "0")
                foreach (var (a, j) in new[] { (x, y), (y, x) })
                    if (!ReferenceEquals(a, j) && a.pred.Count == 1 && a.succ.Count == 1 && a.succ[0] == j.idx && j.pred.Count == 2 && arm(a) is { Count: > 0 } r1 && ahead(b, r1) &&
                        next(range(j.start, j.end).Where(k => ins[k].mn is "call" or "jmp"), -1) is var c1 && c1 >= 0 &&
                        !any(range(j.start, c1), k => ins[k].ops.Count > 0 && ins[k].ops[0].k == "r" && r1.Has(ins[k].ops[0].reg!) && ins[k].mn is not ("cmp" or "test"))) { n++; break; }
            if (ReferenceEquals(x, y) || x.pred.Count != 1 || y.pred.Count != 1 || x.succ.Count != 1 || x.succ != y.succ) continue;
            var (p, q) = (arm(x), arm(y));
            if (!on(p) || !on(q) || p! != q!) continue;
            var J = B[x.succ[0]];
            long call = next(range(J.start, J.end).Where(k => ins[k].mn is "call" or "jmp"), -1);
            if (call >= 0 && !any(range(J.start, call), k => ins[k].ops.Count > 0 && ins[k].ops[0].k == "r" && p!.Has(ins[k].ops[0].reg!) && ins[k].mn is not ("cmp" or "test"))) n++;
        }
        return n;
    }

    static readonly Rx FLOWS = re.compile(@"^(?:goto|L\d+:)"), LOADED = re.compile(@"^(?:\((?:s8|P)\))?\*\(s8\*\)\(s8\)\w+$"), OUTCAST = re.compile(@"^\((?:s8|P)\)"),
        OPERAND = re.compile(@"(?:\(\w+\))*\w+"), DECLARED = re.compile(@"\b(v\d+);$");
    static long uses(string v, string tx) => re.compile($@"\b{v}\b").findall(tx).Count;
    // rcjoin.py:57
    public static string both(string t, long n) {
        if (rcobj.split(t) is not { } w) return t;
        var tree = rcalt.parse(w.Item5);
        string lines = "\n".Join(rcalt.lines(tree));
        var hits = new Lst<(Lst<Nd>, Lst<M>, Lst<M>, Nd)>();

        static Lst<M>? values(Lst<Nd> L) {
            var r = L.Select(z => z.line ? SET.match(z.h) : null).ToLst();
            return any(r, m => m is null) ? null : new(r.Select(m => m!));
        }
        void go(Lst<Nd> L) {
            for (int i = 0; i < L.Count; i++) {
                var x = L[i];
                if (x.line) continue;
                go(x.b!);
                go(x.e ?? []);
                var q = i + 1 < L.Count ? L[i + 1] : null;
                if (x.h.StartsWith("if (") && on(x.e) && q is { line: true } && !FLOWS.Is(q.h)) {
                    Lst<M>? a = values(x.b!), b = values(x.e!);
                    if (a is null || b is null || sorted(a.Select(m => m.g(1))) != sorted(b.Select(m => m.g(1))) || a.Count > 2) continue;
                    var V = a.Select(m => m.g(1)).ToLst();
                    var c = rcdtor.calls(q.h, new()).Where(z => all(V, v => any(z.Item3, y => uses(v, y) != 0))).ToLst();
                    if (c.Count > 0 && all(V, v => uses(v, lines) == 3 && uses(v, q.h) == 1)) hits.Add((L, a, b, q));
                }
            }
        }
        go(tree);
        if (hits.Count == 0 || hits.Count > n) return t;
        foreach (var (L, a, b, q0) in hits) {
            long j = next(range(L.Count).Where(k => k + 1 < L.Count && ReferenceEquals(L[k + 1], q0) && !L[k].line));
            var x = L[j]; string q = q0.h;
            var m = j != 0 && L[j - 1].line ? SET.match(L[j - 1].h) : null;
            if (m is not null && LOADED.Is(m.g(2)) && uses(m.g(1), lines) == 2 && uses(m.g(1), q) == 1) {
                q = re.sub($@"\(s8\){m[1]}\b", _ => OUTCAST.sub("", m.g(2)), q);
                L.Del(j - 1);
                j--;
            }
            Lst<Nd> put(Lst<M> S) {
                string z = q;
                foreach (var y in S) {
                    string e = y.g(2);
                    z = re.sub($@"\b{y[1]}\b", _ => OPERAND.fullmatch(e) is not null ? e : $"({e})", z);
                }
                return [new Nd(z)];
            }
            L[j] = new Nd(x.h, put(a), put(b), x.z!);
            L.Del(j + 1);
        }
        var T = t.SplitBy("\n");
        long at = next(range(T.Count).Where(k => rcobj.SIG.Is(T[k])));
        var B = rcalt.lines(tree);
        string left = "\n".Join(B);
        var kept = w.Item4.Where(d => !(DECLARED.search(d) is M m && uses(m.g(1), left) == 0));
        return "\n".Join(T.Cut(null, at + 2).Concat(kept.Concat(B).Select(x => "    " + x)).Append("}")) + "\n";
    }
}
