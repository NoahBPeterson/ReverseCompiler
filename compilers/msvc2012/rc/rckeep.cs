/// <summary>rckeep: pointer variables that the late peephole took out again
///
/// `p = b + C` with several readers gets a register of its own.  Behind the allocator `PpSsaLea` 1008d760 deletes the `lea` when
/// every reader is a memory operand or a plain register move and b is unchanged there: the readers become [b + C + d] and
/// `lea r,[b+C]`.  What stays behind is the saved and never used register, which proves that such a variable was there.
///
///     empty(fn)      callee-saved registers a function saves without using them
///     objects(s, ..)  the text with the addresses of member objects in pointer variables (option van)
///     product(s)     the product back in place of the loop variable made for it (option iv)
///     truth(t)       result type bool (option wide)</summary>
public static partial class rckeep {
    public static readonly Lst<string> G = ["rbx", "rbp", "rsi", "rdi", "r12", "r13", "r14", "r15"];

    // rckeep.py:20
    public static Lst<string> empty(rcfn.Fn F) {
        Counter<(string, string)> n = new(); Lst<string> sv = [];
        foreach (var y in F.ins)
            foreach (var (k, o) in enumerate(y.ops))
                if (o.k == "r" && G.Contains(o.reg!)) {
                    if (y.mn is "push" or "pop" || y.mn == "mov" && o.w == 64 && any(y.ops, p => p.k == "m" && p.@base is "rsp" or "r11" or "rax" or "rbp")) {
                        if (!sv.Contains(o.reg!)) sv.Add(o.reg!);
                        n[(o.reg!, y.mn == "push" || y.mn != "pop" && k != 0 ? "s" : "l")] += 1;
                    } else n[(o.reg!, "u")] += 1;
                } else if (o.k == "m")
                    foreach (var r in new[] { o.@base, o.index })
                        if (G.Contains(r!)) n[(r!, "u")] += 1;
        return list(sv.Where(r => n[(r, "s")] == 1 && n[(r, "l")] != 0 && n[(r, "u")] == 0));
    }

    public static readonly Rx REF = re.compile(@"\*\((?:volatile )?([suf]\d|__m128\w?)\*\)\(\(s8\)([av]\d+) \+ (\d+)i64\)|(?:(?<=\()|(?<=, ))\(s8\)([av]\d+) \+ (\d+)i64(?=[,)])");

    /// <summary>[(line, start, end, offset, size of the access or 0 for an address)] of the places b + C in the order of the text</summary>
    // rckeep.py:41
    public static Lst<(long, long, long, long, long)> refs(rcread.Src s, string b) {
        Lst<(long, long, long, long, long)> @out = [];
        foreach (var (i, ln) in enumerate(s.body)) {
            long eq = ln.StartsWith("*") ? ln.Find(" = ") : -1;
            var L = list(REF.finditer(ln).Where(m => (on(m[2]) ? m[2] : m[4]) == b).Select(m => (i, m.start(), m.end(), int64(on(m[3]) ? m[3]! : m[5]!),
                on(m[1]) ? m[1]!.Cut(1, 2).IsDigit() ? int64(m[1]!.Cut(1, 2)) : 16 : 0)));
            @out.Extend(list(L.Where(r => r.Item2 > eq)) + list(L.Where(r => r.Item2 <= eq)));
        }
        return @out;
    }

    /// <summary>variables that hold one value</summary>
    // rckeep.py:53
    public static Lst<string> bases(rcread.Src s, Rx defs) {
        var D = new Counter<string>(s.body.Select(ln => defs.match(ln)).Where(m => m is not null).Select(m => m!.g(1)));
        var V = set(s.body.SelectMany(ln => REF.finditer(ln)).Select(m => on(m[2]) ? m[2]! : m[4]!));
        return sorted(V.Where(v => D[v] == (v.At(0) == 'v' ? 1 : 0)));
    }

    /// <summary>the references H of b (all at or above c) through a variable made in front of the first of them</summary>
    // rckeep.py:60
    public static rcread.Src? put(rcread.Src s, string b, long c, Lst<(long, long, long, long, long)> H, Func<rcread.Src, Set<long>, long> block, Func<string, bool> opens, Func<string, bool> simple, bool early = false) {
        var use = set(H.Select(r => r.Item1));
        long i = min(use), k = block(s, use);
        if (k >= i) return null;
        long st = 0;
        for (long j = i - 1; j > k; j--) {                     // the definition stands in the block that holds every use
            st += s.body[j].StartsWith("}") ? 1 : 0;
            st -= opens(s.body[j]) ? 1 : 0;
            if (st < 0) (i, st) = (j, 0);
        }
        while (i > 0 && !(simple(s.body[i - 1]) || opens(s.body[i - 1]) || s.body[i - 1] == "}")) i -= 1;
        var (o, w) = (s.copy(), s.@new());
        foreach (var r in sorted(H, reverse: true)) {
            string ln = o.body[r.Item1];
            string t = ln.Cut(r.Item2, r.Item3);
            string n = r.Item4 == c ? F("(s8)%s", w) : F("(s8)%s + %di64", w, r.Item4 - c);
            if (t.StartsWith("*")) n = t.Cut(null, t.Index("*)") + 2) + (r.Item4 == c ? n : F("(%s)", n));
            o.body[r.Item1] = ln.Cut(null, r.Item2) + n + ln.Cut(r.Item3);
        }
        o.body.Insert(i, F("%s = (P)((s8)%s + %di64);", w, b, c));
        o.decl.Add(F("P %s;", w));
        return o;
    }

    /// <summary>a call stands between two of the references (or hands one over and another one follows)</summary>
    // rckeep.py:87
    public static bool crosses(rcread.Src s, Lst<(long, long, long, long, long)> H, Rx call) {
        var (a, z) = (min(H.Select(r => r.Item1)), max(H.Select(r => r.Item1)));
        return any(range(a, z), i => call.Has(s.body[i]));
    }

    /// <summary>the references in the order of the text cut into objects: [(c, [refs])]</summary>
    // rckeep.py:93
    public static Lst<(long, Lst<(long, long, long, long, long)>)> split(rcread.Src s, Lst<(long, long, long, long, long)> R, long E, long rep, Func<string, string?> callee, bool at = false) {
        Lst<(long, Lst<(long, long, long, long, long)>)> @out = []; Lst<(long, long, long, long, long)> cur = []; long c = 0, hi = 1L << 40; Set<string> seen = [];
        foreach (var r in R) {
            string? f = r.Item5 == 0 ? callee(s.body[r.Item1]) : null;
            bool ok = on(cur) && c <= r.Item4 && r.Item4 < min(c + E, hi) && !(rep != 0 && on(f) && r.Item4 != cur[-1].Item4 && seen.Has(f));
            if (!ok && at && r.Item5 != 0) continue;           // an object begins with its address
            if (!ok) {
                if (on(cur)) {
                    @out.Add((c, cur));
                    hi = r.Item4 < c ? c : 1L << 40;
                }
                (cur, c, seen) = ([], r.Item4, []);
            }
            cur.Add(r);
            if (on(f)) seen.Add(f);
        }
        if (on(cur)) @out.Add((c, cur));
        return @out;
    }

    public static readonly Rx INIT = re.compile(@"^(v\d+) = (?:\(P\))?((?:\(s8\))?\((?:\([su]8\))+([av]\d+) \* (\d+)(?:u?i64)\)|\((?:\([su]8\))+([av]\d+) \* (\d+)(?:u?i64)\));$");

    public static readonly Rx STATE = re.compile(@"FUN_e0[0-9a-f]{2}\(");    // a change of the exception state (rclow.Lift.barred)

    /// <summary>index of the line that closes the block line k opens</summary>
    // rckeep.py:120
    public static long closing(Lst<string> B, long k) {
        long dep = 0;
        for (long j = k; j < B.Count; j++) {
            dep -= B[j].StartsWith("}") ? 1 : 0;
            if (dep == 0 && j > k) return j;
            dep += rcread.opens(B[j]) ? 1 : 0;
        }
        return B.Count;
    }

    /// <summary>`p = i * S; loop { .. p .. ; i = i + 1; p = p + S; }`: p is the variable LoptStrengthReduce 1015e900 made for the
    /// product i * S (LoptInsertIVUpdates puts its step behind the step of i); the source has the product at its uses</summary>
    // rckeep.py:131
    public static rcread.Src product(rcread.Src s) {
        long n = 0;
        foreach (string ln in list(s.body)) {
            var m = INIT.match(ln);
            if (m is null) continue;
            string p = m.g(1), e = m.g(2), i = on(m[3]) ? m[3]! : m[5]!; Int S = int128(on(m[4]) ? m[4]! : m[6]!);
            var B = s.body;
            long k;
            try {
                k = B.Index(ln);
            } catch (ValueError) {
                continue;
            }
            var D = list(enumerate(B).Where(t => t.x.StartsWith(p + " = ")).Select(t => t.i));
            var st = re.compile(F(@"^%s = (?:\(P\)\(\(s8\)%s \+ %di64\)|%s \+ %du?i64);$", p, p, S, p, S));
            if (D.Count != 2 || D[0] != k || !st.Is(B[D[1]])) continue;
            long z = D[1];
            var I = list(enumerate(B).Where(t => t.i > k && re.match(F(@"^%s = ", i), t.x) is not null).Select(t => t.i));
            if (I.Count != 1 || re.match(F(@"^%s = %s \+ 1(?:u|i64|ui64)?;$", i, i), B[I[0]]) is null) continue;
            var (a, b) = I[0] <= z ? (I[0], z) : (z, I[0]);
            if (any(B.Cut(a + 1, b), x => re.search(F(@"\b%s\b", p), x) is not null || x.StartsWith("}") || rcread.opens(x))) continue;
            long dep = 0; long? top = null;                    // the loop the steps stand in
            for (long j = z; j > k; j--) {
                dep += B[j].StartsWith("}") && j != z ? 1 : 0;
                if (rcread.opens(B[j])) {
                    if (dep == 0) {
                        if (B[j].StartsWith("do", "while", "for")) {
                            top = j;
                            break;
                        }
                    } else dep -= 1;
                }
            }
            var U = list(enumerate(B).Where(t => t.i != k && t.i != z && re.search(F(@"\b%s\b", p), t.x) is not null).Select(t => t.i));
            if (top is not null && STATE.Has("\n".Join(B.Cut(top, closing(B, top.Value))))) continue;
            if (top is null || !on(U) || min(U) < top || max(U) > b && any(U, j => j > b && !B[j].StartsWith("} while")) || max(U) > b) continue;
            var o = s.copy();
            o.body = list(enumerate(B).Select(t => t.i == k || t.i == z ? t.x : re.sub(F(@"(?:\((?:s8|P)\))?(?<![\w.])%s\b", p), _ => F("((s8)%s)", e), t.x)));
            o.body = list(enumerate(o.body).Where(t => t.i != k && t.i != z).Select(t => t.x));
            o.decl = list(o.decl.Where(d => re.search(F(@"\b%s;$", p), d) is null));
            (s, n) = (o, n + 1);
        }
        return s;
    }

    public static readonly Rx WIDE = re.compile(@"(?m)^(\s*return )\([us]1\)\(s4\)(?:\([us]1\))?(.*;)$");
    public static readonly Rx BYTE = re.compile(@"(?m)^\s*return (?!true;|false;)(?!\([us]1\)[01];)(?!\([us]1\)\(s4\)).*;$");

    /// <summary>results that were widened to int on their way into al: the function returns bool, `return a == b`.  Beside a byte that
    /// is no constant the type stays, and the way over int is written down: `(u1)(s4)(a == b)` keeps the zero in front of the comparison
    /// (QuesTrySetCCPattern 10045940, L149: the type of the choice is wider than a byte), `(u1)(a == b)` has none (probe zero4.cpp; over = false: as before)</summary>
    // rckeep.py:183
    public static string truth(string t, bool over = true) {
        if (!WIDE.Has(t)) return t;
        if (BYTE.Has(t) || re.search(@"(?m)^extern ""C"" [us]1 rt_fn\(", t) is null) return WIDE.sub(m => m.g(1) + (over ? "(u1)(s4)" : "(u1)") + m.g(2), t);
        t = WIDE.sub(m => m.g(1) + m.g(2), t);
        t = re.sub(@"(?m)^(\s*return )\([us]1\)([01]);", m => m.g(1) + (int64(m.g(2)) == 0 ? "false" : "true") + ";", t);
        return re.sub(@"(?m)^extern ""C"" [us]1 rt_fn\(", @"extern ""C"" bool rt_fn(", t, 1);
    }

    public static readonly Rx CALLEE = re.compile(@"\b(FUN_\w+)\)?\(");

    // rckeep.py:198
    public static string? callee(string ln) {
        var m = CALLEE.search(ln);
        return m is not null ? m.g(1) : null;
    }

    /// <summary>is the address b + C written, and again (or as the place of an access) behind a call it is on every way to?
    /// GlobalOptimize makes the second one a use of the first: a register of its own without any variable, the saved register is explained</summary>
    // rckeep.py:203
    public static bool twice(rcread.Src s, string b, Rx call, Func<string, bool> opens) {
        Dict<long, Lst<long>> first = new();
        foreach (var (i, _, _, c, n) in refs(s, b))
            if (n == 0 || first.Has(c)) first.SetDefault(c, () => []).Add(i);
        foreach (var L in first.Values)
            foreach (var (i, j) in zip(L, L.Cut(1))) {
                long st = 0; bool ok = i == j || any(range(i, j), k => call.Has(s.body[k]));
                for (long k = i + 1; k < j; k++) {
                    if (s.body[k].StartsWith("}")) {
                        st -= 1;
                        ok = ok && st >= 0;
                    }
                    if (opens(s.body[k])) st += 1;
                }
                if (ok && !s.body[i].StartsWith("}", "while")) return true;
            }
        return false;
    }

    /// <summary>a pointer variable for every member object of a base: the references b + C in the order of the text, a new object when
    /// one lies in front of the current start or E bytes and more behind it.  Only objects whose address is used on both sides
    /// of a call count: the others are folded into the operands before the allocator (AddrModes 10062620) and leave nothing</summary>
    // rckeep.py:224
    public static rcread.Src objects(rcread.Src s, Rx defs, Rx call, Func<rcread.Src, Set<long>, long> block, Func<string, bool> opens, Func<string, bool> simple, long E = 25, long rep = 1, bool at = false) {
        foreach (string b in bases(s, defs))
            while (!twice(s, b, call, opens)) {
                rcread.Src? o = null;
                foreach (var (c, H) in split(s, refs(s, b), E, rep, callee, at))
                    if (c >= 8 && H.Count > 1 && any(H, r => r.Item5 == 0) && crosses(s, H, call)) {
                        o = put(s, b, c, H, block, opens, simple);
                        if (o is not null) break;
                    }
                if (o is null) break;
                s = o;
            }
        return s;
    }
}
