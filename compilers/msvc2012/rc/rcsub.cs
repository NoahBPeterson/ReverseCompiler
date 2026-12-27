/// <summary>rcsub: pointers to a part of an object that the code shows only by a register which is saved in vain.
///
/// The allocator gives a callee-saved register to every value that lives across a call.  A value it can compute again at each use
/// (`NColCanRecalc` 1009ae10: one register plus a constant, a global's address, a constant) is then written out at its uses, its
/// definition goes away - and the register stays in the list of registers the prologue saves.  Recorded with rcncol: in
/// `v = this + 8; f(v); g(v + 16);` the value v gets rbx, the code holds `lea rcx, [rdi + 8]` and `lea rcx, [rdi + 0x18]`, and rbx is
/// saved and restored without ever being named.
///
/// So a register that is saved and never named = a value `pointer + C` that lives across a call.  In the source this is the `this` of an
/// inlined member function of a sub-object (constructor, destructor, Clear, a lock guard) or an address that is written twice.  The bytes
/// do not say which address; the candidates are the runs of accesses to one pointer at offsets >= C with a call inside the run.
///
///     unused(addr)          the game's registers that are saved and never named
///     spans(s)              [(pointer, first offset, last offset, first line, last line)], short runs first
///     routed(s, z)          the text with the accesses of one run going through a variable of their own</summary>
public static partial class rcsub {
    public static readonly Lst<string> SAVED = ["rbx", "rbp", "rsi", "rdi", "r12", "r13", "r14", "r15"];
    /// <summary>name of a register or of a part of it -> the 64-bit register</summary>
    public static readonly Dict<string, string> _F = families();
    static Dict<string, string> families() {
        var F = new Dict<string, string>();
        foreach (var (q, n) in new[] { ("ax", "a"), ("bx", "b"), ("cx", "c"), ("dx", "d") })
            foreach (string r in new[] { "r" + q, "e" + q, q, n + "l", n + "h" }) F[r] = "r" + q;
        foreach (string q in new[] { "si", "di", "bp", "sp" })
            foreach (string r in new[] { "r" + q, "e" + q, q, q + "l" }) F[r] = "r" + q;
        foreach (long i in range(8, 16))
            foreach (string s in new[] { "", "d", "w", "b" }) F[$"r{i}{s}"] = $"r{i}";
        return F;
    }
    public static readonly Rx REG = re.compile(@"\b(?:" + "|".Join(sorted(_F, x => len(x), true)) + @")\b");
    public static readonly Rx SAVE = re.compile(@"^qword ptr \[r(?:sp|ax|11)(?: \+ \w+)?\], (\w+)$");
    public static readonly Rx BACK = re.compile(@"^(\w+), qword ptr \[r(?:sp|11)(?: \+ \w+)?\]$");
    public static readonly Rx ACC = re.compile(@"\(\(s8\)([av]\d+) \+ (\d+)i64\)|\(s8\)([av]\d+) \+ (\d+)i64");
    public static readonly Rx CALL = re.compile(@"\bFUN_[0-9a-f]+\)?\(|->v\(|\(\*\)\(|\brt_fn\(|\b(?:mem|str|wcs)[a-z]+\(");

    /// <summary>(registers saved at the front, registers restored, registers named otherwise) of [(mnemonic, operands)]</summary>
    // rcsub.py:42
    public static (Lst<string>, Set<string>, Set<string>) named(Lst<(string, string)> I) {
        Lst<string> sv = []; Set<string> rs = [], us = [];
        foreach (var (m, o) in I) {
            if (m == "push" && SAVED.Contains(o) && !sv.Contains(o) && !us.Has(o)) {
                sv.Add(o);
                continue;
            }
            var q = m == "mov" ? SAVE.match(o) : null;
            if (q is not null && SAVED.Contains(q.g(1)) && !sv.Contains(q.g(1)) && !us.Has(q.g(1))) {
                sv.Add(q.g(1));
                continue;
            }
            if (m == "pop" && SAVED.Contains(o)) {
                rs.Add(o);
                continue;
            }
            q = m == "mov" ? BACK.match(o) : null;
            if (q is not null && sv.Contains(q.g(1)) && !us.Has(q.g(1))) {
                rs.Add(q.g(1));
                continue;
            }
            us.Update(REG.findall(o).Select(k => _F[k]));
        }
        return (sv, rs, us);
    }

    // rcsub.py:64
    public static Lst<string> idle(Lst<(string, string)> I) {
        var (sv, rs, us) = named(I);
        return new(sv.Where(r => rs.Has(r) && !us.Has(r)));
    }

    /// <summary>callee-saved registers the game's function saves, restores and never names</summary>
    // rcsub.py:69
    public static Lst<string> unused(string addr) {
        rcfn.Fn F;
        try {
            F = new rcfn.Fn(int64(addr, 16), rctruth.size_of(addr) ?? throw new TypeError("the size of " + addr + " is not known"));
        } catch (Exception) {
            return [];
        }
        return idle(new(F.ins.Select(x => (x.text.Partition(" ").Item1, x.text.Partition(" ").Item3))));
    }

    static readonly Rx LOOP = re.compile(@"(?:while|for) \(");
    /// <summary>[(first line, last line)] of the loops</summary>
    // rcsub.py:80
    public static Lst<(long, long)> loops(Src s) {
        Lst<(long, long)> @out = []; Lst<long> st = [];
        foreach (var (i, ln) in enumerate(s.body)) {
            if (ln.StartsWith('}') && on(st)) {
                long j = st.Pop();
                if (s.body[j] == "do {" || LOOP.Is(s.body[j])) @out.Add((j, i));
            }
            if (ln.EndsWith('{')) st.Add(i);
        }
        return @out;
    }

    static readonly Rx SETS = re.compile(@"([av]\d+) = ");
    // rcsub.py:93
    public static Lst<(string, long, long, long, long)> spans(Src s) {
        Lst<(long, string, long)> A = [];
        foreach (var (i, ln) in enumerate(s.body))
            foreach (var m in ACC.finditer(ln)) A.Add((i, on(m[1]) ? m.g(1) : m.g(3), int64(on(m[2]) ? m.g(2) : m.g(4))));
        var calls = range(s.body.Count).Where(i => CALL.Has(s.body[i])).ToLst();
        var sets = new Counter<string>(s.body.Select(ln => SETS.match(ln)).Where(m => m is not null).Select(m => m!.g(1)));
        var R = loops(s);

        bool across(long i, long j) {
            if (any(calls, k => i <= k && k < j)) return true;
            return any(R, r => r.Item1 <= j && j <= r.Item2 && !(r.Item1 <= i && i <= r.Item2) && any(calls, k => r.Item1 <= k && k <= r.Item2));
        }
        Dict<(string, long, long, long, long), long> @out = new();
        foreach (var (p, (i, v, c)) in enumerate(A)) {
            if (sets[v] > (v[0] == 'v' ? 1 : 0)) continue;    // the pointer changes: no one address
            long up = c;
            foreach (var (j, w, d) in A.Cut(p + 1)) {
                if (w != v) continue;
                if (d < c) break;
                up = max(up, d);
                if (j > i && across(i, j)) @out.SetDefault((v, c, up, i, j), @out.Count);
            }
        }
        return sorted(@out, z => (z.Item5 - z.Item4, @out[z]));
    }

    /// <summary>the accesses of pointer v at offsets c..u in the lines i..j go through a variable that is set in front of them; top: where v
    /// has its value, the object pointer of an expanded member function whose other arguments were computed behind it</summary>
    // rcsub.py:119
    public static Src? routed(Src s, (string, long, long, long, long) z, bool top = false) {
        var (v, c, u, i, j) = z;
        var o = s.copy();
        string w = o.@new();

        string rep(M m) {
            long d = int64(on(m[2]) ? m.g(2) : m.g(4));
            if ((on(m[1]) ? m[1] : m[3]) != v || !(c <= d && d <= u)) return m.g(0);
            string x = d > c ? $"(s8){w} + {d - c}i64" : $"(s8){w}";
            return on(m[1]) ? $"({x})" : x;
        }
        var use = range(i, j + 1).Where(n => ACC.sub(rep, s.body[n]) != s.body[n]).ToSet();
        if (use.Count < 2) return null;
        long k = rcread.block(s, use), at = i, st = 0;
        foreach (long n in range(i - 1, k, -1)) {             // the variable is set in the block that holds all of them
            if (s.body[n].StartsWith('}')) st += 1;
            if (rcread.opens(s.body[n])) st -= 1;
            if (st < 0) (at, st) = (n, 0);
        }
        while (at > 0 && !(rcread.simple(s.body[at - 1]) || rcread.opens(s.body[at - 1]))) at -= 1;
        if (top) {
            var D = range(at).Where(n => s.body[n].StartsWith(v + " = ")).ToLst();
            long e = on(D) ? D[-1] + 1 : 0;
            if (v[0] == 'v' && !on(D) || e >= at || !any(s.body.Cut(e, at), x => CALL.Has(x))) return null;
            at = e;
        }
        foreach (long n in use) o.body[n] = ACC.sub(rep, o.body[n]);
        o.body.Insert(at, $"{w} = (P)((s8){v} + {c}i64);");
        o.decl.Add($"P {w};");
        return o;
    }

    public static bool TOP = env("RC_SUBTOP", "1") != "0";

    // rcsub.py:162
    public static string label((string, long, long, long, long) z) => $"part {z.Item1}+{z.Item2}..{z.Item3} in {z.Item4}..{z.Item5}";

    /// <summary>[(label, text)] : one run through its own variable, or all accesses of the function at these offsets</summary>
    // rcsub.py:166
    public static Lst<(string, string)> candidates(Src s, long cap = 90) {
        Lst<(string, string)> @out = []; Set<string> seen = [s.text()];
        foreach (var z in spans(s)) {
            foreach (var (how, o) in new (string, Src?)[] { ("", routed(s, z)), ("all ", rcread.based(z.Item1, z.Item2, z.Item3 - z.Item2 + 1)(s)), ("top ", TOP ? routed(s, z, true) : null) }) {
                string? t = o is not null ? o.text() : null;
                if (on(t) && !seen.Has(t)) {
                    seen.Add(t);
                    @out.Add((how + label(z), t));
                }
            }
            if (@out.Count >= cap) break;
        }
        return @out;
    }

    /// <summary>candidates of one text, then pairs built on the best of them -> [(rows, registers saved in vain, label, text)] best first</summary>
    // rcsub.py:181
    public static Lst<(long, long, string, string)> tried(string text, string addr, Lst<string> flags, long? size = null, long rounds = 2, long width = 6) {
        size = on(size) ? size : rctruth.size_of(addr);
        long va = int64(addr, 16), want = unused(addr).Count;
        Dict<string, (long, long, string, string)> best = new(); Lst<(string, string)> @base = [("", text)];
        Lst<(long, long, string, string)> ranked() => sorted(best.Values, x => (x.Item1, abs(x.Item2 - want), len(x.Item4)));
        foreach (long _ in range(rounds)) {
            Dict<string, string> @new = new();
            foreach (var (k0, t0) in @base)
                foreach (var (k, t) in candidates(new Src(t0)))
                    if (!best.Has(t) && t != text) @new.SetDefault(t, (on(k0) ? k0 + " + " : "") + k);
            if (!on(@new)) break;
            var res = rcbatch.run(new(@new.Select(t => ((Val)t, t, va, size!.Value))), list(flags));
            foreach (var (t, k) in @new.Items) {
                var r = res[t];
                if (r.ok != true) continue;                   // no rows
                best[t] = (r.rows, idle(new(r.O!.Select(x => (x.mn, x.ops)))).Count, k, t);
            }
            var top = ranked();
            if (!on(top) || top[0].Item1 == 0 || want < 2) break;
            @base = new(top.Cut(null, width).Select(x => (x.Item3, x.Item4)));
        }
        return ranked();
    }

    // rcsub.py:210
    public static void main(Lst<string> argv) {
        foreach (string a in argv) {
            string t = rcread.start(a); var f = list(rcread.L0_flags(a)[0]);
            var r = rcbatch.run([("t", t, int64(a, 16), rctruth.size_of(a)!.Value)], f)["t"];
            var R = tried(t, a, f);
            print(a, "never named:", " ".Join(unused(a)) is var u && on(u) ? u : "-", F("| %d texts | as it is %s |", R.Count, r.ok == true ? (long?)r.rows : null),
                "; ".Join(R.Cut(null, 4).Select(x => $"{x.Item1} ({x.Item2} idle) {x.Item3}")));
        }
    }
}
