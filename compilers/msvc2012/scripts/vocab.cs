namespace scripts;

/// <summary>vocab ADDR.. | @LIST.json  from=FILE.jsonl [out=NAME] [rounds=10] [procs=1]
/// Is the true form already in the reader's vocabulary?
/// The reader's alternatives are applied to its best text, judged NOT by the bytes but by the distance of the optimizer's
/// result list to that of the TRUE source.  That distance adds up over the places, so two changes that only help together are
/// found one by one.  Distance 0 / exact code reached = the forms exist and the search misses them (coupled changes);
/// stuck above 0 = the lines left over are forms no alternative makes.  A test, never a source of rules.</summary>
public static class vocab {
    static readonly Rx _T = re.compile(@":[suf]?(\d+)\b");
    static readonly Rx _O = re.compile(@"([-+*&|^]|<<|>>)[us][1248]\b");
    static readonly Rx DEF = re.compile(@"(V\d+):\w+ = "), BASE = re.compile(@"(V\d+):[su]8 = \(([PV]\d+):[su]8 \+ #(\d+)\)$");
    static readonly (long, long) FAR = (1 << 20, 0);

    /// <summary>`q = p + c` with one definition: the accesses are written with p and the sum, marked as going through a named
    /// base; at which byte of the object q stands is not in the code</summary>
    // vocab.py:17
    public static Lst<string> through(Lst<string> lines) {
        var D = new Counter<string>(lines.Select(x => DEF.match(x)).Where(m => m is not null).Select(m => m!.g(1)));
        var B = new Dict<string, (string q, long c)>();
        foreach (var x in lines) {
            var m = BASE.match(x);
            if (m is not null && D[m.g(1)] == 1 && D[m.g(2)] <= 1) B[m.g(1)] = (m.g(2), int64(m.g(3)));
        }
        if (B.Count == 0) return lines;
        var @out = new Lst<string>();
        foreach (var x0 in lines) {
            string x = x0;
            var m = BASE.match(x);
            if (m is not null && B.Has(m.g(1))) {
                @out.Add(F("base = %s", m.g(2)));
                continue;
            }
            foreach (var (v, (q, c)) in B.Items) {
                x = re.sub($@"\({v}:[su]8 \+ #(\d+)\)", m => $"({q}~ + #{c + int64(m.g(1))})", x);
                x = re.sub($@"\[{v}:[su]8\]", m => $"[({q}~ + #{c})]", x);
            }
            @out.Add(x);
        }
        return @out;
    }

    /// <summary>statement texts without names, signs that do not count, and spelling of a constant subtraction</summary>
    // vocab.py:41
    public static Lst<string> norm(Lst<string> lines) {
        var @out = new Lst<string>();
        lines = through(lines);
        foreach (var x0 in lines) {
            string x = x0;
            if (x.EndsWith(':') && x.Cut(null, 1) == "L") continue;
            if (!x.Contains("cmpf")) x = re.sub(@"ifN?\s*\(", "if (", x);
            x = _O.sub(@"\1", x);
            if (x.Contains("==") || x.Contains("!=")) x = x.Replace("cmpu(", "cmp(").Replace("cmps(", "cmp(");
            x = re.sub(@":[su](\d)\b", @":\1", x);
            x = re.sub(@"- #(\d+)", @"+ #-\1", x);
            x = re.sub(@"\bV\d+(\+\d+)?", "V", x);
            x = re.sub(@"@\d+", "@", x);
            x = re.sub(@"\bG\d+", "G", x);
            x = re.sub(@"\bL\d+", "L", x);
            @out.Add(x);
        }
        return @out;
    }

    /// <summary>lines only one of the two has, then the order</summary>
    // vocab.py:63
    public static (long, long) dist(Lst<string> T, Lst<string> G) {
        Counter<string> a = new(T), b = new(G);
        long m = sum((a - b).Values) + sum((b - a).Values);
        long s = sum(new SequenceMatcher<string>(T, G, autojunk: false).get_opcodes().Where(o => o.tag != "equal"), o => o.j2 - o.j1 + o.i2 - o.i1);
        return (m, s);
    }

    /// <summary>normal lists of many texts, compiled together</summary>
    // vocab.py:71
    public static Lst<Lst<string>?> lists(Lst<string> texts, Lst<string> flags, long per = 40) {
        var res = new Lst<Lst<string>?>(texts.Select(_ => (Lst<string>?)null));
        foreach (var k in range(0, texts.Count, per)) {
            Lst<(long n, string x)> part = new(enumerate(texts.Cut(k, k + per)));
            while (part.Count > 0) {
                Lst<string> head = [], P = []; Set<string> seen = [];
                foreach (var (_, x) in part) {
                    var (h, b) = rcbatch.parts(x);
                    foreach (var ln in h)
                        if (!seen.Has(ln)) {
                            seen.Add(ln);
                            head.Add(ln);
                        }
                    P.Add(rcbatch._EXT.sub(m => b.Cut(m.end()).SplitBy("\n", 1)[0].Contains(';') ? "extern " : "", b));
                }
                Lst<string> buf = ["\n".Join(head)];
                Lst<(long lo, long hi)> at = []; long line = buf[0].CountOf("\n") + 2;
                foreach (var (n, b) in enumerate(P)) {
                    string s = $"namespace N{n}_ {{\n{b}\n}}";
                    at.Add((line, line + s.CountOf("\n")));
                    line += s.CountOf("\n") + 1;
                    buf.Add(s);
                }
                var c = rcil0.capture("\n".Join(buf) + "\n", flags, point: "GlobalOptimize:leave", only: nm => nm.Contains("rt_fn@N"));
                long got = 0;
                foreach (var (nm, Fu) in c.funcs.Items) {
                    var m = re.search(@"rt_fn@N(\d+)_@", nm);
                    if (m is not null && Fu is not null) {
                        got += 1;
                        try { res[k + part[int64(m.g(1))].n] = norm(new rcprint.Canon(Fu).lines); }
                        catch (Exception) { }
                    }
                }
                if (got != 0) break;
                Set<long> bad = [];
                foreach (var ln in c.@out.Lines()) {
                    var m = re.search(@"\((\d+)\) : (?:fatal )?error", ln);
                    if (m is not null) {
                        long q = int64(m.g(1));
                        bad.Update(enumerate(at).Where(t => t.x.lo <= q && q <= t.x.hi).Select(t => t.i));
                    }
                }
                if (bad.Count == 0) break;
                part = new(enumerate(part).Where(t => !bad.Has(t.i)).Select(t => t.x));
            }
        }
        return res;
    }

    /// <summary>the lifter's open points, judged by the true list -> (distance, text, choices, texts tried)</summary>
    // vocab.py:116
    public static ((long, long) d, string? t, Dict<string, string> q, long n) axes(string addr, Lst<string> T, Lst<string> flags) {
        var L0 = new rclow.Lift(addr, new Obj());
        Dict<string, Lst<string>> A = new(rclow.axes(L0).Items.Select(x => (x.k, x.v.Copy())));
        (A["whole"], A["known"]) = (["", "1"], ["", "1"]);
        Dict<string, string> cur = new(A.Items.Select(x => (x.k, x.v[0])));
        var seen = new Dict<string, ((long, long) d, string? t, Dict<string, string> q)>();

        Lst<((long, long) d, string? t, Dict<string, string> q)> judge(Lst<Dict<string, string>> Q) {
            var todo = new Dict<string, string>();
            foreach (var q in Q) {
                string k = Json.dumps(q, sort: true);
                if (!seen.Has(k))
                    try { todo[k] = rcread.made(addr, q, A, L0); }
                    catch (Exception) { seen[k] = (FAR, null, q); }
            }
            var X = sorted(set(todo.Values));
            Dict<string, (long, long)> D = new(zip(X, lists(X, flags).Select(g => g is not null ? dist(T, g) : FAR)));
            foreach (var (k, t) in todo.Items) seen[k] = (D[t], t, new(Json.loads(k).As<Obj>()!.Items.Select(x => (x.k, (string)x.v))));
            return new(Q.Select(q => seen[Json.dumps(q, sort: true)]));
        }
        Dict<string, string> with(string k, string v) { var q = cur.Copy(); q[k] = v; return q; }
        var best = judge([cur])[0];
        foreach (var _ in range(3)) {
            var R = judge(new(A.Items.SelectMany(x => x.v.Where(v => v != cur[x.k]).Select(v => with(x.k, v)))));
            var good = sorted(R.Where(r => lt(r.d, best.d)), r => r.d);
            if (good.Count == 0) break;
            var @new = good[0].q.Copy();
            foreach (var r in good.Cut(1)) {
                Dict<string, string> d = new(r.q.Items.Where(x => x.v != cur[x.k]));
                if (d.Keys.All(k => @new[k] == cur[k])) @new.Update(d);
            }
            best = min(new[] { judge([@new])[0], good[0] }, r => r.d);
            cur = best.q.Copy();
        }
        return (best.d, best.t, new(best.q.Items.Where(x => x.v != A[x.k][0])), seen.Count);
    }

    // vocab.py:154
    public static Obj reach((string, string, long, long) a) {
        var (addr, text, size, rounds) = a;
        double t0 = time();
        var d = rcfix.truth(addr, "opt");
        if (d is null || !on(d["F"])) return new() { { "addr", addr }, { "err", "no true list" } };
        var flags = d["flags"].As<Lst<string>>() ?? new(d["flags"].As<Lst<Val>>()!.Select(f => (string)f)); long va = int64(addr, 16);
        var T = norm(new rcprint.Canon(d["F"].As<rcil.Fun>()!).lines);
        var G = lists([text], flags)[0];
        if (G is null) return new() { { "addr", addr }, { "err", "no list of the text" } };
        var (first, how, tried, seen) = (dist(T, G), new Lst<string>(), 0L, new Set<string> { text });
        var (cur, st) = (first, new Src(text));
        try {
            var (c2, t2, q2, n2) = axes(addr, T, flags);
            tried += n2;
            if (lt(c2, cur)) (cur, st, how) = (c2, new Src(t2), ["lifter " + " ".Join(q2.Items.Select(kv => $"{kv.k}={kv.v}"))]);
        }
        catch (rcfn.Unsupported) { }
        foreach (var _r in range(rounds)) {
            if (cur == (0, 0)) break;
            var C = new Lst<(string kind, string name, Alt f, Src o)>();
            foreach (var (kind, name, f) in rcread.alternatives(st)) {
                Src? o;
                try { o = f(st); }
                catch (Exception) { continue; }
                if (o is not null && !seen.Has(o.text()) && !rcbatch.grown(o.text())) {       // repeated "inline all": lines without end
                    seen.Add(o.text());
                    C.Add((kind, name, f, o));
                }
            }
            var L = lists(new(C.Select(c => c.o.text())), flags);
            tried += C.Count;
            Lst<(long, long)> D = new(L.Select(x => x is not null ? dist(T, x) : FAR));
            var good = sorted(range(C.Count).Where(i => lt(D[i], cur)), i => D[i]);
            if (good.Count == 0) break;
            var (best, bs, bh) = (D[good[0]], C[good[0]].o, new Lst<string> { C[good[0]].name });
            var J = new Lst<(Src o, Lst<string> n)>(); var x = st; var nm = new Lst<string>();
            foreach (var i in good.Cut(null, 12)) {             // the places add up: take all that help, one behind the other
                Src? o;
                try { o = C[i].f(x); }
                catch (Exception) { continue; }
                if (o is not null) {
                    (x, nm) = (o, nm + [C[i].name]);
                    J.Add((x, nm.Copy()));
                }
            }
            foreach (var ((o, n), g) in zip(J, lists(new(J.Select(j => j.o.text())), flags)))
                if (g is not null && lt(dist(T, g), best)) (best, bs, bh) = (dist(T, g), o, n);
            (cur, st, how) = (best, bs, how + bh);
        }
        G = lists([st.text()], flags)[0] ?? [];
        var r = rcbatch.run([(1, st.text(), va, size)], flags)[1];
        Counter<string> a_ = new(T), b_ = new(G);
        static Lst<string> elements(Counter<string> c) => new(c.Items.SelectMany(q => range(q.v).Select(_ => q.k)));
        return new() { { "addr", addr }, { "size", size }, { "first", new Tup(first.Item1, first.Item2) }, { "last", new Tup(cur.Item1, cur.Item2) }, { "rows", r.ok == true ? r.rows : Val.None }, { "ok", r.ok == true },
            { "how", Val.Of(how) }, { "tried", tried }, { "want", Val.Of(elements(a_ - b_)) }, { "have", Val.Of(elements(b_ - a_)) }, { "text", st.text() }, { "flags", Val.Of(flags) }, { "sec", round(time() - t0, 1) } };
    }

    // vocab.py:213
    public static Obj safe((string, string, long, long) a) {
        try { return reach(a); }
        catch (Exception e) { return new() { { "addr", a.Item1 }, { "err", $"{errname(e)}: {e.Message.Cut(null, 200)}" } }; }
    }
    /// <summary>safe((address, text, size, rounds)) for a worker process</summary>
    public static object? job(Val a) => safe(((string)a[0], (string)a[1], (long)a[2], (long)a[3]));

    public static void main(Lst<string> a) {
        var o = dict(a.Where(x => x.Contains('=')).Select(x => { var p = x.SplitBy("=", 1); return (p[0], p[1]); }));
        var A = new Lst<string>(a.Where(x => !x.Contains('=') && x.At(0) != '@'));
        foreach (var x in a) if (x.At(0) == '@') A.AddRange(Json.load(x.Cut(1)).As<Lst<Val>>()!.Select(v => (string)v));
        var B = new Dict<string, Obj>();
        foreach (var l in lines(o["from"])) {
            var r = Json.loads(l).As<Obj>()!;
            if (on(r.Get("text"))) B[r.Str("addr")] = r;
        }
        bool open(Obj b) => b.Get("rows", b.Get("best_rows")) is var n && on(n) && n > 0;
        var J = new Lst<Tup>((A.Count > 0 ? A : B.Keys.ToLst()).Where(x => B.Has(x) && (A.Count > 0 || open(B[x]))).Select(x => new Tup(x, B[x]["text"], B[x]["size"], int64(o.Get("rounds", "10")))));
        string? p = o.Has("out") ? rcpath.in_project($"runs/low/{o["out"]}.jsonl") : null;
        if (p is not null && File.Exists(p)) {                  // goes on where it was stopped
            var D = set(lines(p).Select(l => Json.loads(l).As<Obj>()!.Str("addr")));
            J = new(J.Where(j => !D.Has((string)j[0])));
        }
        if (J.Count > 20) heavy.turn();
        using var @out = p is not null ? writer(p, more: true, crlf: false) : null;
        foreach (var z in Pool.map("scripts.vocab.job", J, int64(o.Get("procs", "1")))) {
            var r = z.As<Obj>()!;
            if (@out is not null) {
                @out.Write(Json.dumps(r) + "\n"); @out.Flush();
            }
            if (r.Has("err")) {
                print(r["addr"], r["err"]); continue;
            }
            static string pair(Val v) => $"({(long)v[0]}, {(long)v[1]})";
            print(F("%s %4d B  distance %s -> %s  rows %s  %d texts %.0f s  %s", r.Str("addr"), r.Long("size"), pair(r["first"]), pair(r["last"]), r["rows"], r.Long("tried"), (double)r["sec"], "; ".Join(r.List("how").Select(x => (string)x)).Cut(null, 160)));
            flush();
            if (J.Count <= 6 || o.Has("full")) {
                foreach (var x in r.List("want").Cut(null, 14)) print("     want", ((string)x).Cut(null, 150));
                foreach (var x in r.List("have").Cut(null, 14)) print("     have", ((string)x).Cut(null, 150));
            }
        }
    }
}
