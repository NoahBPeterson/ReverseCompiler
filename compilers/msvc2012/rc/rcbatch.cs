/// <summary>rcbatch: many texts in one run of the real compiler, each compared with the game's bytes.
/// 
/// A compiler start costs far more than one small function, so the candidates of a function (or the functions of a sample
/// with the same flags) go into one file, every text in a namespace of its own.  The code is taken from the object file
/// (one COMDAT section per function), no listing is written.
/// 
///     run(items, flags) -> {key: result}      items = [(key, text, va, size)]; text = a file of the printer (rcil2c)
///     result = {"ok", "rows", "diff", "err", "O", "G"} like rccmp.compile_and_compare
/// 
///     rcbatch test [N]     functions known to be exact, compiled together: rows must stay 0, and the time</summary>
public static partial class rcbatch {
    public static readonly Rx _EXT = re.compile(@"^extern ""C"" (?=[^\n]*\b(?:FUN_|DAT_|rt_fn))", re.M);
    public static readonly Rx _ERR = re.compile(@"^(?:.*\\)?c\.cpp\((\d+)\)\s*: (?:fatal )?error (C\d+): (.*)$", re.M);
    public static readonly Dict<(long, long), rccmp.IL> _G = new();

    // rcbatch.py:29
    public static rccmp.IL game(long va, long size) {
        if (!_G.Has((va, size))) {
            if (_G.Count > 400) _G.Clear();
            _G[(va, size)] = rccmp.game(va, size);
        }
        return _G[(va, size)];
    }

    /// <summary>(lines that belong in front of every namespace, the rest)</summary>
    // rcbatch.py:37
    public static (Lst<string>, string) parts(string text) {
        Lst<string> head = [], body = [];
        foreach (var ln in text.Split('\n')) {
            if (ln.StartsWith("#include") || ln.StartsWith("typedef ") && !ln.Contains("struct")) head.Add(ln);
            else if (ln.StartsWith("typedef float") || ln.StartsWith("typedef signed") || ln.StartsWith("typedef unsigned")) head.Add(ln);
            else body.Add(ln);
        }
        return (head, string.Join("\n", body));
    }

    // rcbatch.py:50
    public static Lst<long> words(rccoff.Sec sec, long at, long n) => new(range(n).Select(i => (long)sec.data.Cut(at + 4 * i, at + 4 * i + 4).ToInt(signed: true)));

    /// <summary>the exception tables the compiler wrote for the function: ([(next state, symbol of the piece | None)], [[symbol of the
    /// catch piece per handler] per try block]), found through the relocations of $cppxdata$, or None</summary>
    // rcbatch.py:54
    public static (Lst<(long, rccoff.Sym?)>, Lst<Lst<rccoff.Sym?>>)? tables(rccoff.Obj obj, string name) {
        var s = obj.by_name.Get("$cppxdata$" + name);
        if (s is null || s.sec <= 0) return null;

        // the symbol an image-relative field names: (Sym, offset in its section)
        (rccoff.Sym?, long) at(rccoff.Sec sec, long o) {
            foreach (var (r, i, _) in sec.relocs)
                if (r == o) {
                    var q = obj.syms.Get(i);
                    return (q, q!.value + words(sec, o, 1)[0]);
                }
            return (null, 0);
        }
        {
            var (sec, o) = (obj.secs[s.sec - 1], s.value);
            var (n, nt) = (words(sec, o + 4, 1)[0], words(sec, o + 12, 1)[0]);
            Lst<(long, rccoff.Sym?)> st = []; Lst<Lst<rccoff.Sym?>> tr = [];
            var (q, b) = at(sec, o + 8);
            foreach (var i in range(q is not null ? n : 0)) {
                var z = obj.secs[q!.sec - 1];
                st.Add((words(z, b + 8 * i, 1)[0], at(z, b + 8 * i + 4).Item1));
            }
            (q, b) = at(sec, o + 16);
            foreach (var i in range(q is not null ? nt : 0)) {
                var z = obj.secs[q!.sec - 1];
                var (h, hb) = at(z, b + 20 * i + 16);
                tr.Add(h is not null ? new(range(words(z, b + 20 * i + 12, 1)[0]).Select(j => at(obj.secs[h.sec - 1], hb + 20 * j + 12).Item1)) : []);
            }
            return (st, tr);
        }
    }

    /// <summary>the size of a piece from its unwind record (several pieces of a function share a section), or up to the next symbol: a
    /// piece that only jumps to a destructor has no record</summary>
    // rcbatch.py:83
    public static long extent(rccoff.Obj obj, rccoff.Sym s) {
        foreach (var z in obj.secs)
            if (z.name.StartsWith(".pdata"))
                foreach (var k in range(0, z.data.Count - 11, 12)) {
                    Dict<long, long> R = new(z.relocs.Select(r => (r.Item1, r.Item2)));
                    var q = R.TryGet(k, out long i) ? obj.syms.Get(i) : null;
                    if (q is not null && q.sec == s.sec && q.value + words(z, k, 1)[0] == s.value) return words(z, k + 4, 1)[0] + obj.syms[R[k + 4]].value - s.value;
                }
        var sec = obj.secs[s.sec - 1];
        long n = min(new Lst<long>(obj.syms.Values.Where(q => q.sec == s.sec && q.value > s.value).Select(q => q.value)) + new Lst<long> { sec.data.Count });
        while (n > s.value && sec.data[n - 1] is 0xcc or 0x90) n -= 1;
        return n - s.value;
    }

    /// <summary>the symbol of the code that corresponds to a cleanup or catch piece of the game: par = (parent va, kind, state or try
    /// block, number of the catch).  With the same number of states the state decides; else None and all pieces are candidates</summary>
    // rcbatch.py:100
    public static Lst<rccoff.Sym?> piece(rccoff.Obj obj, string name, (long, string, long, long) par) {
        var T = tables(obj, name);
        if (T is null) return [];
        var (st, tr) = T.Value;
        var x = rceh.info(par.Item1)!;
        Lst<rccoff.Sym?> A;
        if (par.Item2 == "catch") {
            A = new(tr.SelectMany(t => t).Where(h => h is not null));
            if (tr.Count == x.tries.Count && par.Item4 < tr[par.Item3].Count) A = [tr[par.Item3][par.Item4]];
            return A;
        }
        A = new(st.Where(q => q.Item2 is not null).Select(q => q.Item2));
        if (st.Count == x.states.Count && st[par.Item3].Item2 is not null) A = [st[par.Item3].Item2];
        return A;
    }

    /// <summary>instructions of a function that has a section of its own, with relocations and jump tables (rccmp.ours without a
    /// listing); size: of a piece that shares its section with others</summary>
    // rcbatch.py:120
    public static rccmp.IL? code(rccoff.Obj obj, string name, long va, long? size = null) {
        if (obj.func(name) is not (rccoff.Sec sec, long @base)) return null;
        var data = size is null ? sec.data.Cut(@base) : sec.data.Cut(@base, @base + size);
        long end = data.Count;
        foreach (var (rva, sidx, rtyp) in sec.relocs) {                                                                // an image-relative reference to a label behind the code
            var s = obj.syms.Get(sidx);
            if (rtyp == 3 && s is not null && s.sec == sec.index && rva >= @base) {
                long t = s.value + (long)sec.data.Cut(rva, rva + 4).ToInt(signed: true) - @base;
                if (t > rva - @base) end = min(end, t);
            }
        }
        Lst<rccl.Ins> ins = new(rccmp.MD.disasm(data.Cut(null, end), 0).Select(i => new rccl.Ins(i.address, i.bytes, "", null)));
        return rccmp.ours(new rccl.Func { ins = ins }, obj, name, va);
    }

    public const long LONG = 12000;                                                                                    // a line beyond this is a value copied into itself again and again

    // rcbatch.py:149
    /// <summary>seconds spent inside cl.exe and its number of runs</summary>
    public static readonly long PER = int64(System.Environment.GetEnvironmentVariable("RC_PER") ?? "150");                    // texts in one run of cl.exe
    public static double inside; public static long runs;
    /// <summary>seconds per part of the work (RC_SAY=1 prints them)</summary>
    public static readonly System.Collections.Generic.SortedDictionary<string, double> spent = new();
    public static T timed<T>(string what, Func<T> f) { long t = System.Diagnostics.Stopwatch.GetTimestamp(); try { return f(); } finally { spent[what] = spent.GetValueOrDefault(what) + System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalSeconds; } }

    /// <summary>another way to compile a file (rcoracle: with a look at the lists), and who is told which decorated name belongs to which text</summary>
    public static Func<string, Lst<string>, (long, string, Bytes?)>? compiler; public static Action<Dict<Val, string>>? named;
    public static (long, string, Bytes?) compile_file(string text, Lst<string> flags, long n = 1) {
        if (compiler is { } other) { runs++; return other(text, flags); }
        var (d, env) = rccl.bin_dir(null, null);
        using var T = new rccl.Temp("rcbatch-");
        string t = T.path;
        save(t + @"\c.cpp", text, crlf: false);
        if (System.Environment.GetEnvironmentVariable("RC_CPP") is { } dir) save($"{dir}/b{runs}.cpp", text, crlf: false);
        Lst<string> args = [d + @"\cl.exe", "/nologo", "/c", "/w", .. flags.Where(f => f != "/w"), .. rccl.INC.Select(i => "/I" + i), "/Fo" + t + @"\c.obj", t + @"\c.cpp"];
        long rc; Bytes raw; double t0 = time(); runs++;
        try {
            (rc, raw) = rccl.call(args, env, t, 15 + fdiv(n, 2) + fdiv(text.Length, 50000)); inside += time() - t0;
        } catch (TimeoutExpired) {
            return (-9, "timeout", null);
        }
        string o = t + @"\c.obj";
        return (rc, raw.Utf8(), File.Exists(o) && rc == 0 ? readBytes(o) : null);
    }

    static readonly Rx SYNTAX = re.compile(@"^C(2143|2146|2059|2061|2062|2447|2449|2181|1075|1004|1003)");
    static readonly Rx FN = re.compile(@"\?(?:\?[01])?rt_fn@(?:[TQ]_@)?N(\d+)_@@");
    static readonly Rx MEMBER = re.compile(@"\?FUN_[0-9a-f]+@rt_fn@N(\d+)_@@[GOW]");

    /// <summary>the names without C linkage: under /EHsc a function that has it does not throw</summary>
    public static string linked(string b) => _EXT.sub(m => {
        long z = b.Find("\n", m.end());
        return b.Cut(m.end(), z < 0 ? null : z).Contains(';') ? "extern " : "";
    }, b);

    static readonly Rx QUOTED = re.compile("\"(?:[^\"\\\\]|\\\\.)*\"|'(?:[^'\\\\]|\\\\.)'");
    static bool closed(string t) { t = t.Contains('"') || t.Contains('\'') ? QUOTED.sub("", t) : t; return t.CountOf("{") == t.CountOf("}"); }

    /// <summary>compile the texts together; texts with errors are taken out and the rest compiled again
    /// -> [(obj, {key: decorated name})]</summary>
    // rcbatch.py:165
    public static Lst<(rccoff.Obj, Dict<Val, string>)> objects(Lst<(Val, string, long, long)> items, Lst<string> flags, Dict<Val, rccmp.Res> res) {
        Lst<(rccoff.Obj, Dict<Val, string>)> @out = [];
        // a text whose brackets do not close spoils all texts behind it: it goes through the compiler alone
        var todo = items.Count > 1 ? new(items.Where(q => closed(q.Item2))) : items.Copy();
        if (todo.Count < items.Count) foreach (var q in items) if (!closed(q.Item2)) @out.Extend(objects([q], flags, res));
        while (on(todo)) {
            Lst<string> head = [], buf = []; Set<string> seen = new(); Lst<(long, long)> at = [];
            Lst<string> P = [];
            foreach (var it in todo) {
                var (h, b) = parts(it.Item2);
                foreach (var ln in h)
                    if (!seen.Has(ln)) {
                        seen.Add(ln);
                        head.Add(ln);
                    }
                P.Add(linked(b));
            }
            buf.Add(string.Join("\n", head));
            long line = buf[0].CountOf("\n") + 2;
            foreach (var (n, b) in enumerate(P)) {
                string s = $"namespace N{n}_ {{\n{b}\n}}";
                at.Add((line, line + s.CountOf("\n")));
                line += s.CountOf("\n") + 1;
                buf.Add(s);
            }
            var (rc, msg, obj) = timed("cl", () => compile_file(string.Join("\n", buf) + "\n", flags, todo.Count));
            if (obj is not null) {
                var o = timed("obj", () => new rccoff.Obj(obj));
                Dict<Val, string> nm = new();
                foreach (var s in o.syms.Values) {
                    var m = FN.match(s.name);
                    if (m is not null && todo[int64(m.g(1))].Item2.Contains("rt_fn::FUN_")) m = null;                    // a member of a class of that name is the function there
                    m ??= MEMBER.match(s.name);
                    if (m is not null && s.sec > 0) nm[todo[int64(m.g(1))].Item1] = s.name;
                }
                foreach (var it in todo)
                    if (!nm.Has(it.Item1)) res[it.Item1] = new rccmp.Res { ok = false, err = "function not in the object" };
                named?.Invoke(nm); @out.Add((o, nm));
                break;
            }
            Dict<long, string> bad = new();
            foreach (var m in _ERR.finditer(msg)) {
                long k = int64(m.g(1));
                foreach (var (n, (a, z)) in enumerate(at))
                    if (a <= k && k <= z) {
                        bad.SetDefault(n, $"{m.g(2)}: {m.g(3).Cut(null, 200)}");
                        break;
                    }
            }
            if (!on(bad)) {                                                                                            // no place given: halves
                if (todo.Count == 1) {
                    res[todo[0].Item1] = new rccmp.Res { ok = false, err = msg.Cut(-300) };
                    break;
                }
                long h = fdiv(todo.Count, 2);
                @out.Extend(objects(todo.Cut(null, h), flags, res));
                todo = todo.Cut(h);
                continue;
            }
            long first = min(bad.Keys);
            if (bad.Count > 1 && SYNTAX.Has(bad[first])) {                                                             // a broken line spoils the texts behind it: those are asked again
                var rest = new Lst<(Val, string, long, long)>(bad.Keys.Where(n => n != first).Select(n => todo[n])); res[todo[first].Item1] = new rccmp.Res { ok = false, err = bad[first] };
                @out.Extend(objects(rest, flags, res));
            }
            else foreach (var (n, e) in bad.Items) res[todo[n].Item1] = new rccmp.Res { ok = false, err = e };
            todo = new(enumerate(todo).Where(q => !bad.Has(q.i)).Select(q => q.x));
        }
        return @out;
    }

    /// <summary>the comparison of one function of an object with the game's; a cleanup or catch piece is taken from the object by the
    /// parent's tables</summary>
    // rcbatch.py:224
    public static rccmp.Res judge(rccoff.Obj o, string name, long va, long size) {
        var G = timed("game", () => game(va, size));
        var par = rceh.parent(va);
        if (par is null) {
            var O = timed("code", () => code(o, name, va));
            var r = timed("compare", () => rccmp.compare(G, O!, o));
            (r.ok, r.O, r.G) = (true, O, G);
            return r;
        }
        rccmp.Res? best = null;
        foreach (var s in piece(o, name, par.Value)) {
            if (s is null || extent(o, s) == 0) continue;
            var O = code(o, s.name, va, extent(o, s));
            var r = rccmp.compare(G, O!, o);
            (r.ok, r.O, r.G) = (true, O, G);
            if (best is null || r.rows < best.rows) best = r;
        }
        return best ?? new rccmp.Res { ok = false, err = "no such piece in the object" };
    }

    /// <summary>a text in which a value used many times was written out at every use, again and again: the compiler takes minutes for it</summary>
    // rcbatch.py:247
    public static bool grown(string x) => x.Length > LONG && max(x.Split('\n').Select(ln => (long)ln.Length)) > LONG;

    /// <summary>items = [(key, text, va, size)] -> {key: result}</summary>
    // rcbatch.py:252
    public static Dict<Val, rccmp.Res> run(Lst<(Val, string, long, long)> items, Lst<string> flags, long per = 0) {
        if (per == 0) per = PER;
        Dict<Val, rccmp.Res> res = new(items.Where(it => grown(it.Item2)).Select(it => (it.Item1, new rccmp.Res { ok = false, err = "text grown" })));
        items = new(items.Where(it => !res.Has(it.Item1)).Select(it => (it.Item1, rctu.known(timed("raised", () => rcname.expand(rcobj.raised(it.Item2, it.Item3))), it.Item3), it.Item3, it.Item4)));      // RC_KNOWN: callees of the same file in front (rctu)
        foreach (var i in range(0, items.Count, per)) {
            var part = items.Cut(i, i + per);
            Dict<Val, (Val, string, long, long)> by = new(part.Select(it => (it.Item1, it)));
            foreach (var (o, nm) in objects(part, flags, res))
                foreach (var (k, name) in nm.Items) {
                    var (_, _, va, size) = by[k]; rccmp.Res r;
                    try {
                        r = judge(o, name, va, size); (r.obj, r.name) = (o, name);
                    } catch (Exception e) {                                                                            // one text must not stop the others
                        r = new rccmp.Res { ok = false, err = $"compare: {errname(e)} {e.Message.Cut(null, 120)}" };
                    }
                    res[k] = r;
                }
        }
        return res;
    }

    // rcbatch.py:271
    public static void test(long n) {
        Dict<Tup, Lst<(Val, string, long, long)>> F = new();
        string d = path(rcpath.ROOT, "runs", "fix", "GlobalOptimize_leave");
        foreach (var p in listdir(d)) {
            if (!p.EndsWith(".json")) continue;
            var j = Json.obj(path(d, p));
            if (j.Get("code") is { IsBool: true, Truth: true } && on(j.Get("text"))) {
                string a = p.Cut(null, -5);
                var c = rcprint.truth_cap(a);
                F.SetDefault(new Tup([.. c!.flags.Select(f => (Val)f)]), () => []).Add((a, (string)j["text"], int64(a, 16), rctruth.size_of(a)!.Value));
            }
        }
        double t0 = time(); long tot = 0; Lst<(string, long?, string?)> bad = [];
        static long? rows(rccmp.Res r) => r.ok == true ? r.rows : null;
        foreach (var (fl, all) in F.Items) {
            var L = all.Cut(null, n);
            var flags = new Lst<string>(fl.Select(f => (string)f));
            var r = run(L, flags);
            tot += L.Count;
            bad.Extend(L.Where(q => rows(r[q.Item1]) != 0).Select(q => ((string)q.Item1, rows(r[q.Item1]), r[q.Item1].err)));
            print(string.Join(" ", flags), L.Count, "not exact", sum(L.Select(q => rows(r[q.Item1]) != 0)));
            flush();
        }
        print(Fmt.F("%d texts, %d not exact, %.1f s", tot, bad.Count, time() - t0));
        foreach (var b in bad.Cut(null, 20)) print(b);
    }

    public static void main(Lst<string> argv) {
        if (argv[0] == "test") test(argv.Count > 1 ? int64(argv[1]) : 1000);
    }
}
