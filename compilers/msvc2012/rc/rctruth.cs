/// <summary>rctruth: the stored true texts of game functions, and the first one that verifies byte-exact.
/// 
/// Sources (lookup only, nothing is changed):
///   ours     local/truth/ours.sqlite `items` (state 'submitted' or 'taken', source not empty)
///   foreign  local/truth/solves.jsonl (the other teams' solves, one JSON object per line; an address index of
///            byte offsets is built once and cached in local/truth/truth_index.json, rebuilt when the file changes)
/// 
///   truths(addr)    -> [(origin, text)]  ours first, then the foreign records in file order; equal texts once
///   verified(addr)  -> {"origin", "text", "flags", "rows": 0, "name", "tried"} for the first text that compiles to 0
///                      differing rows under one of the function's flag sets (rcbench.flag_sets_of), the function found
///                      by name (FUN_&lt;addr>, the debug record's name) or by the picker (rcwhy.pick_target: the listing's
///                      function closest to the game's instructions, for class members and other names); None when no
///                      text verifies. Results (also the misses) are cached in local/truth/truth_cache.jsonl.
/// 
///   rc rctruth count              per size class: game functions, functions with a stored text
///   rc rctruth show ADDR          the stored texts' origins and sizes
///   rc rctruth verify ADDR..      verified() of each address (cached)</summary>
public static partial class rctruth {
    public static readonly string OUT = rcpath.in_project("runs"), DB = rcpath.in_project("local/truth/ours.sqlite"), FOREIGN = rcpath.in_project("local/truth/solves.jsonl");
    public static string INDEX = rcpath.in_project("local/truth/truth_index.json"), CACHE = rcpath.in_project("local/truth/truth_cache.jsonl");
    public static readonly Lst<(long, long)> CLASSES = [(0, 32), (32, 60), (60, 120), (120, 300), (300, 900), (900, 1L << 40)];

    static readonly Dict<string, Lst<long>> _IDX = new();
    static readonly Set<string> _OURS = [];
    /// <summary>address -> record of truth_cache.jsonl (addr, md5s, ok, tried, t, rows, and of a hit origin, md5, flags, name)</summary>
    static readonly Dict<string, Obj> _CACHE = new();

    // rctruth.py:41
    public static string _norm(string a) => hex(int128(a, 16));
    /// <summary>{address: [byte offset of each record]} of solves.jsonl, cached with the file's size and mtime</summary>
    // rctruth.py:45
    public static Dict<string, Lst<long>> foreign_index() {
        if (_IDX.Count > 0) return _IDX;
        var st = new FileInfo(FOREIGN);
        string key = $"{st.Length}:{fdiv(new DateTimeOffset(st.LastWriteTimeUtc).ToUnixTimeMilliseconds(), 1000)}";
        if (File.Exists(INDEX)) {
            var d = Json.load(INDEX).As<Obj>()!;
            if (d.Get("key") == key) {
                foreach (var (k, v) in d["idx"].As<Obj>()!.Items) _IDX[k] = new(v.As<Lst<Val>>()!.Select(o => (long)o));
                return _IDX;
            }
        }
        var idx = new Dict<string, Lst<long>>();
        using (var fh = File.OpenRead(FOREIGN))
            foreach (var (off, line) in Lines(fh)) {
                if (line.Strip() == "") continue;
                var r = Json.loads(line).As<Obj>()!; var src = r.Get("source");
                if (on(src) && ((string)src).Strip() != "") idx.SetDefault(_norm((string)r["address"]), []).Add(off);
            }
        string tmp = INDEX.Cut(0, -5) + ".tmp";
        Json.dump(new Dict<string, object?>([("key", key), ("idx", idx)]), tmp);
        File.Move(tmp, INDEX, true);
        foreach (var (k, v) in idx.Items) _IDX[k] = v;
        return _IDX;
    }
    /// <summary>(offset, text) of the lines of a file from the place it stands at</summary>
    static IEnumerable<(long, string)> Lines(FileStream f) {
        var b = new byte[1 << 20]; var s = new MemoryStream(); long at = f.Position;
        for (int n; (n = f.Read(b)) > 0;) {
            int i = 0;
            for (int k; (k = Array.IndexOf(b, (byte)10, i, n - i)) >= 0; i = k + 1) {
                s.Write(b, i, k + 1 - i); long len = s.Length;
                yield return (at, System.Text.Encoding.UTF8.GetString(s.GetBuffer(), 0, (int)len)); at += len; s.SetLength(0);
            }
            s.Write(b, i, n - i);
        }
        if (s.Length > 0) yield return (at, System.Text.Encoding.UTF8.GetString(s.GetBuffer(), 0, (int)s.Length));
    }
    /// <summary>addresses with a stored text of our own</summary>
    // rctruth.py:72
    public static Set<string> ours_set() {
        if (_OURS.Count == 0) {
            using var c = new Sql(DB, true);
            foreach (var t in c.rows("select addr from items where state in ('submitted','taken') and source is not null and length(trim(source)) > 0")) _OURS.Add(_norm((string)t[0]));
        }
        return _OURS;
    }
    // rctruth.py:82
    public static bool has_truth(string addr) { string a = _norm(addr); return ours_set().Has(a) || foreign_index().Has(a); }
    // rctruth.py:87
    public static Lst<(string, string)> truths(string addr) {
        string a = _norm(addr);
        var r = new Lst<(string, string)>(); var seen = new Set<string>();
        using (var c = new Sql(DB, true))
            foreach (var t in c.execute("select state, source from items where addr=? and state in ('submitted','taken') and source is not null", a)) {
                string src = (string)t[1];
                if (src.Strip() != "" && !seen.Has(src)) { seen.Add(src); r.Add(("ours:" + str(t[0]), src)); }
            }
        if (foreign_index().TryGet(a, out var offs) && offs.Count > 0) {
            using var fh = File.OpenRead(FOREIGN);
            foreach (long off in offs) {
                fh.Seek(off, SeekOrigin.Begin);
                var o = Json.loads(Lines(fh).First().Item2).As<Obj>()!; var v = o.Get("source");
                string src = on(v) ? (string)v : "";
                if (src.Strip() != "" && !seen.Has(src)) { seen.Add(src); r.Add(($"foreign:{str(o.Get("team"))}:{str(o.Get("status"))}", src)); }
            }
        }
        return r;
    }
    // rctruth.py:109
    /// <summary>the size from the debug record, else size_of; TypeError when neither knows it.  In Python the tools took it from the debug record alone and stopped for a function without one</summary>
    public static long size(string addr) => (rcprog.USE is null ? (pdbfull.get(addr) ?? new()).Opt("size") : null) ?? size_of(addr) ?? throw new TypeError("the size of " + addr + " is not known");     // RC_PROG: the program table's size
    public static long? size_of(string addr) => rcdec._kit_size(addr) is long n && n != 0 ? n : rcprog.USE is not null ? null : (pdbfull.get(addr) ?? new()).Get("size") is var v && v.IsNone ? null : (long)v;
    /// <summary>result of build: number of differing rows, name of the compared function, the comparison; or the error text</summary>
    public sealed record Built(bool ok, long? rows = null, string? name = null, rccmp.Res? res = null, string? err = null);
    /// <summary>compile text under flags and compare the target function with the game: the named function (FUN_&lt;addr>,
    /// the debug record's name) and the picker's choice are both scored, the fewer rows win.
    /// -> {"ok", "rows", "name", "res"} or {"ok": False, "err"}</summary>
    // rctruth.py:115
    public static Built build(string addr, string text, Lst<string> flags, rccmp.IL? G = null) {
        long va = int64(addr, 16);
        var r = rccl.compile_text(text, [.. flags.Where(f => f != "/w"), "/w"], want_obj: true);
        if (r.rc != 0 || r.obj is null || r.obj.Count == 0) return new(false, err: (r.@out ?? "").Cut(-600));
        G ??= rccmp.game(va, size_of(addr)!.Value);
        var names = new Lst<string>();
        string? hint;
        try { hint = rcbase.target_name(addr, text); } catch (Exception) { hint = null; }
        foreach (var nm in (string?[])[on(hint) ? rccl.pick(r.funcs, hint!) : null, rccl.pick(r.funcs, "FUN_" + va.ToString("x")), rcwhy.pick_target(r.funcs, G, va)])
            if (on(nm) && !names.Contains(nm!)) names.Add(nm!);
        if (names.Count == 0) return new(false, err: "function not in the listing");
        var obj = new rccoff.Obj(r.obj);
        Built? best = null;
        foreach (var nm in names) {
            var O = rccmp.ours(r.funcs[nm], obj, nm, va);
            var res = rccmp.compare(G, O, obj);
            (res.G, res.O, res.name) = (G, O, nm);
            if (best is null || res.rows < best.rows) best = new(true, res.rows, nm, res);
        }
        return best!;
    }
    // rctruth.py:152
    public static Dict<string, Obj> _load_cache() {
        if (_CACHE.Count == 0 && File.Exists(CACHE))
            foreach (string l in read(CACHE).Split('\n'))
                if (l.Strip() != "") {
                    var r = Json.loads(l).As<Obj>()!;
                    _CACHE[r.Str("addr")] = r;
                }
        return _CACHE;
    }
    /// <summary>the first stored text at 0 rows under one of the function's flag sets (cached, misses too)</summary>
    // rctruth.py:161
    public static Val verified(string addr, long max_texts = 8, bool refresh = false) {
        string a = _norm(addr);
        var c = _load_cache();
        var T = truths(a);
        var md5s = new Lst<Val>(T.Select(q => (Val)md5(q.Item2).Cut(null, 12)));
        Val words(IEnumerable<string> s) => Val.Of(new Lst<Val>(s.Select(q => (Val)q)));
        if (!refresh && c.TryGet(a, out var r) && r.Get("md5s") == Val.Of(md5s)) {
            if (!on(r.Get("ok"))) return default;
            return Val.Of(new Obj([("origin", r["origin"]), ("text", T[md5s.Index(r["md5"])].Item2), ("flags", words(r.Str("flags").Words())), ("rows", 0),
                ("name", r.Get("name")), ("tried", r.Get("tried"))]));
        }
        long va = int64(a, 16);
        var G = rccmp.game(va, size_of(a) ?? throw new TypeError("the size of " + a + " is not known"));
        var sets = new Lst<Lst<string>>(rcbench.flag_sets_of(a, G).Where(s => !s.Any(f => f.StartsWith("/compiler:", StringComparison.Ordinal))));
        var rows = new Lst<Val>(); long tried = 0;
        var rec = new Obj([("addr", a), ("md5s", Val.Of(md5s)), ("ok", false), ("tried", 0), ("t", strftime("%Y-%m-%d %H:%M:%S")), ("rows", Val.Of(rows))]);
        (long i, string org, string text, Lst<string> fl, string name)? got = null;
        foreach (var (i, (org, text)) in enumerate(T.Cut(null, max_texts))) {
            foreach (var fl in sets) {
                rec["tried"] = tried += 1;
                var b = build(a, text, fl, G);
                rows.Add(b.ok ? b.rows : default(Val));
                if (b.ok && b.rows == 0) {
                    got = (i, org, text, fl, b.name!);
                    break;
                }
            }
            if (got is not null) break;
        }
        if (got is var (n, org2, _, fl2, nm)) (rec["ok"], rec["origin"], rec["md5"], rec["flags"], rec["name"]) = (true, org2, md5s[n], " ".Join(fl2), nm);
        if (sets.Count == 0) rec["why"] = "no supported flag set";
        append(CACHE, Json.dumps(rec) + "\n");
        c[a] = rec;
        if (got is not var (_, o, t, f2, name)) return default;
        return Val.Of(new Obj([("origin", o), ("text", t), ("flags", words(f2)), ("rows", 0), ("name", name), ("tried", tried)]));
    }
    // rctruth.py:203
    public static void count() {
        var F = Json.obj(rcpath.in_project("local/f4check/function_index.json")).List("functions").Select(q => q.As<Obj>()!).ToLst();
        var (ours, fi) = (ours_set(), foreign_index());
        print("size class   functions  with a text      %   ours only  foreign only   both   (kinds pdata + leaf, the " +
            "benchmark's population)");
        Lst<long> tot = [0, 0, 0, 0, 0];
        foreach (var (lo, hi) in CLASSES) {
            var A = new Lst<string>(F.Where(f => lo <= f.Long("size") && f.Long("size") < hi && f.Str("kind") is "pdata" or "leaf").Select(f => f.Str("address").ToLowerInvariant()));
            long o = Py.count(A, q => ours.Has(_norm(q)) && !fi.Has(_norm(q)));
            long g = Py.count(A, q => fi.Has(_norm(q)) && !ours.Has(_norm(q)));
            long b = Py.count(A, q => fi.Has(_norm(q)) && ours.Has(_norm(q)));
            long n = o + g + b;
            foreach (var (k, v) in enumerate((Lst<long>)[A.Count, n, o, g, b])) tot[k] += v;
            print(Fmt.F("%5d-%-6s %9d %11d  %5.1f %% %10d %13d %6d", lo, hi < (1L << 40) ? hi : "up", A.Count, n,
                100.0 * n / max(1, A.Count), o, g, b));
        }
        print(Fmt.F("all          %9d %11d  %5.1f %% %10d %13d %6d", tot[0], tot[1], 100.0 * tot[1] / max(1, tot[0]),
            tot[2], tot[3], tot[4]));
    }
    // rctruth.py:223
    public static void main(Lst<string> argv) {
        string cmd = argv.Count > 0 ? argv[0] : "count";
        if (cmd == "count") count();
        else if (cmd == "show")
            foreach (var (org, t) in truths(argv[1])) print(F("%-50s %6d chars", org, t.Length));
        else if (cmd == "verify")
            foreach (string a in argv.Cut(1)) {
                double t0 = time();
                var v = !a.StartsWith("--", StringComparison.Ordinal) ? verified(a, refresh: argv.Contains("--refresh")).As<Obj>() : null;
                if (a.StartsWith("--", StringComparison.Ordinal)) continue;
                print(F("%s %s %.1fs", a, v is not null ? F("0 rows: %s, %s, %s", v["origin"], " ".Join(v.List("flags").Select(f => (string)f)), v["name"])
                    : "no verified text", time() - t0));
            }
    }
}
