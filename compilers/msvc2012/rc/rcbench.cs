/// <summary>rcbench: the acceptance test of the reverse compiler core (rcdec).
/// 
/// For every function of a sample: build candidates from the game's BYTES alone, compile each with the function's
/// flags, compare with the game exactly (rccmp). Results: runs/rcbench_&lt;sample>.jsonl, one row per
/// function {addr, size, n, status, flags, first_rows, best_rows, best_label, best_opts, tried, compile_errors, ...}.
/// 
///   rc rcbench run SAMPLE [--cap 40] [--procs N] [--first] [--only ADDR,ADDR] [--search stream] [--tag T]
///       SAMPLE = a name with data/samples/sample_&lt;NAME>.txt (11, 23, g41a, t42d, ...) or a file of addresses.
///       --cap: compiles per search start (rcdec.msearch: the canonical greedy search, then one greedy search per
///       structural reading); --procs: worker processes, one function each; --first: the canonical reading only
///       (results rcbench_SAMPLE_first.jsonl); --only: these addresses only (printed; the results file is not
///       written); --search stream: two-level score (rcsearch); --tag T: results rcbench_SAMPLE_T.jsonl.
///   rc rcbench mksample NAME --lo LO --hi HI --n N --seed S [--matched] [--truth] [--fresh]
///       a seeded random sample of the kit's function index (kinds pdata + leaf) with LO &lt;= size &lt; HI, written to
///       data/samples/sample_NAME.txt. --matched: only functions with our own matched source; --truth: only functions with
///       a stored text, ours or the other teams' (rctruth); --fresh: leave out every function of the other
///       sample_*.txt files (development samples, pools, validation pools and holdouts: addresses only).
///   rc rcbench table SAMPLE..      the results of several samples as one table by size class, with
///                                                  the whole-game estimate
///   rc rcbench report SAMPLE       the summary of one results file
///   rc rcbench show SAMPLE ADDR    the best candidate and its diff
/// 
/// Statuses: ok (a candidate compiled; best_rows = differing rows of the best one, 0 = exact), nobuild (no candidate
/// compiled), unsupported (the reader refused, rcfn.Unsupported, or the function belongs to another compiler), error
/// (an internal fault, kept with its traceback), thunk (a compiler-made adjustor thunk `sub rcx, N; jmp f`: it comes
/// with its class and counts as not produced).
/// Whole-game line (table): a stratified estimate, one stratum per size class (0-32, 32-60, 60-120, 120-300, 300-900,
/// 900-2000, 2000-5000, 5000+ bytes) of the game's pdata / leaf functions. Functions = sum over the sampled classes of
/// (class share of all functions) x (exact / sampled); bytes = sum over the classes of (functions in the class /
/// sampled) x (bytes of the exact hits) / all code bytes. A class without a sample counts as nothing exact; both
/// numbers carry a 95 % interval from the per-class sampling error (the table shows the Wilson interval per class).
/// Version copies: rcbench_&lt;sample>_&lt;version>.jsonl (v14e, v14f, ...); archive/agent5_tools/cmp5.py compares two.
/// Pools and rules: docs/METHOD.md (development pools, validation pools, holdouts).</summary>
public static partial class rcbench {
    public static readonly string OUT = rcpath.in_project("runs");
    public static string SAMPLES = rcpath.in_project("data/samples");
    public static readonly Lst<string> BASE_FLAGS = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"];
    /// <summary>data/flt_fpruns.json: the first addresses, and (first, end, mode)</summary>
    static (Lst<long>, Lst<(long, long, string)>)? _FP;
    // rcbench.py:53
    public static Lst<string> sample(string name) {
        string p = $"{SAMPLES}/sample_{name}.txt";
        if (!File.Exists(p)) p = name;
        return new(read(p).Split('\n').Select(l => l.Strip()).Where(l => l != ""));
    }
    // rcbench.py:60
    public static Lst<string> flags_of(string addr) => rcbase.flags_for(addr);
    /// <summary>"fast" / "precise": the command line of the object file the function comes from (LF_BUILDINFO of the debug
    /// information; made by the scripts modflags and fpruns), "?" when the file has none, None without the table.  Off: RC_FPMODE=0</summary>
    // rcbench.py:71
    public static string? fpmode(Val addr) {
        if (env("RC_FPMODE") == "0") return null;
        if (env("RC_FPMODE") is "fast" or "precise") return env("RC_FPMODE");           // own probes: their code lies at addresses the table knows as the game's
        if (rcpe.EXT is not null) return null;                                          // the table holds the game's addresses: an outside program has the flags it was built with (rcread.L0_flags)
        if (_FP is null) {
            string p = rcpath.in_project("data/flt_fpruns.json");
            var T = new Lst<(long, long, string)>();
            if (File.Exists(p)) foreach (var r in Json.load(p).As<Lst<Val>>()!) T.Add(((long)r[0], (long)r[1], (string)r[2]));
            _FP = (new(T.Select(r => r.Item1)), T);
        }
        var (S, R) = _FP.Value;
        long va = addr.IsInt ? (long)addr : int64((string)addr, 16);
        long i = bisect_right(S, va) - 1;
        if (i < 0 || !(R[i].Item1 <= va && va < R[i].Item2)) return R.Count > 0 ? "?" : null;
        return R[i].Item3.Words()[0];
    }
    /// <summary>the flags of a known source with the mode of its object file: a source can match under both</summary>
    // rcbench.py:90
    public static Lst<string> fpset(string addr, Lst<string> flags) {
        string? m = fpmode(addr);
        if (m == "fast" && !flags.Contains("/fp:fast")) return [.. flags, "/fp:fast"];
        if (m == "precise" && flags.Contains("/fp:fast")) return new(flags.Where(f => f != "/fp:fast"));
        return flags;
    }
    /// <summary>the flag sets to try: the checker's flags when a true source is known, else the sets the game's own code
    /// allows, read from its instructions (the rule of the checker, rc/weak.py _alt_can_differ): /GS only when the
    /// function uses the stack cookie, /fp:fast only when it uses XMM registers (alone when it has a comis without a
    /// parity jump). The flags are part of what is unknown about a function.</summary>
    // rcbench.py:100
    public static Lst<Lst<string>> flag_sets_of(string addr, rccmp.IL? G = null) {
        if (rcpe.EXT is not null) {                                                  // another project: its own command line
            bool size = env("RC_SIZED") != "0" && env("RCEXT_FLAGS") is null or "" && sized(int64(addr, 16));
            return [new(rcpe.EXT.flags.Select(f => f == "/GS-" && G is not null && guarded(G) ? "/GS" : size && f is "/O2" or "/Ox" ? "/O1" : f))];
        }
        bool has;
        try { has = on(rcbase.true_source(addr)); } catch (Exception) { has = false; }
        if (has) return [fpset(addr, new(rcbase.flags_for(addr)))];
        return guess_sets(addr, G);
    }
    static (object im, long[] at, Dictionary<long, long> size, Dictionary<long, long> seen)? _MODE;
    static readonly Rx STORED = re.compile(@"^(?:word|dword|qword) ptr \[[^\]]*\], (?:0|-1|0xffff|0xffffffff|0xffffffffffffffff)$");
    /// <summary>is the function of another program optimized for size (/O1, /Os), although the program is built for speed?  A library linked into it has its own command line.  What shows it:
    ///   `and [m], 0`, `or [m], -1` in place of a store: only for size; `mov [m], 0` of 2, 4 or 8 bytes where nothing reads the flags: only for speed (PpSsaMovZero 10076230, PpSsaMovMinusOne 100762b0)
    ///   a start that is no multiple of 16: only for size, which aligns to 4; four filler bytes and more in front of it: only for speed, where the segment's alignment holds (GetSegmentAlign 1011cbf0)
    /// and where the function itself shows nothing, the nearest functions on both sides that do: an object file has one command line, and the linker keeps its functions together</summary>
    public static bool sized(long va) {
        var im = rcpe.image(); var X = rcpe.EXT!;
        if (_MODE is not { } M || !ReferenceEquals(M.im, im)) { var at = X.sizes.Items.Select(q => q.Item1).Order().ToArray(); _MODE = M = (im, at, X.sizes.Items.ToDictionary(q => q.Item1, q => q.Item2), new()); }
        long mode(long a) {
            lock (M.seen) if (M.seen.TryGetValue(a, out long k)) return k;
            long r = 0;
            try {
                var G = rccmp.game(a, M.size[a]); bool part = G.Count > 3 && G.Take(6).Any(g => g.mn == "mov" && g.ops == "rbp, rdx");      // a piece of exception handling stands behind its function
                for (int i = 0; i < G.Count && r == 0 && !part; i++) {
                    if (G[i].mn is not ("and" or "or" or "mov") || !STORED.Has(G[i].ops)) continue;
                    if (G[i].mn == (G[i].ops.EndsWith(" 0", StringComparison.Ordinal) ? "and" : "or")) r = 1;
                    else if (G[i].mn == "mov") for (int j = i + 1; j < G.Count; j++) {
                        string m = G[j].mn; if (m[0] == 'j' || m.StartsWith("set") || m.StartsWith("cmov") || m is "adc" or "sbb") break;
                        if (m is "add" or "sub" or "and" or "or" or "xor" or "cmp" or "test" or "inc" or "dec" or "neg" or "shl" or "shr" or "sar" or "imul" or "mul" or "call" or "ret" or "bt" or "comiss" or "comisd" or "ucomiss" or "ucomisd") { r = -1; break; }
                    }
                }
                if (r == 0 && !part) r = a % 16 != 0 ? 1 : im.read(a - 4, 4) == new Bytes([0xcc, 0xcc, 0xcc, 0xcc]) ? -2 : 0;
            }
            catch (Exception e) when (e is not SystemExit) { }
            lock (M.seen) M.seen[a] = r; return r;
        }
        if (mode(va) is var own && own is 1 or -1) return own > 0;                         // the filler (-2) can belong to assembler code in front, so the neighbours decide
        int p = Array.BinarySearch(M.at, va); if (p < 0) return false;
        long side(int d) { for (int i = p + d; i >= 0 && i < M.at.Length; i += d) if (mode(M.at[i]) is not 0 and long k) return k; return 0; }
        return side(-1) > 0 && side(1) > 0;
    }
    /// <summary>does the function test the security cookie (/GS)?</summary>
    static bool guarded(rccmp.IL G) => G.Any(g => g.mn == "xor" && g.ops.Replace(" ", "").EndsWith(",rsp", StringComparison.Ordinal));
    /// <summary>the flag sets the instructions of the function allow (no known source is looked at)</summary>
    // rcbench.py:118
    public static Lst<Lst<string>> guess_sets(string addr, rccmp.IL? G = null) {
        if (G is null) return [new(BASE_FLAGS)];
        bool cookie = guarded(G);
        bool xmm = G.Any(g => $"{g.mn} {g.ops}".Contains("xmm", StringComparison.Ordinal));
        bool comis = G.Any(g => g.mn is "comiss" or "comisd" or "ucomiss" or "ucomisd");
        bool parity = G.Any(g => g.mn is "jp" or "jnp");
        var @base = new Lst<string>(BASE_FLAGS.Select(f => f == "/GS-" && cookie ? "/GS" : f));
        string? m = fpmode(addr);
        if (m == "?")                                                                // no command line on record: a test for equality without the
            m = comis && !parity && range(G.Count).Any(i =>                          // parity jump is /fp:fast, an order test shows nothing
                G[i].mn is "ucomiss" or "ucomisd" && i + 1 < G.Count && G[i + 1].mn is "je" or "jne" or "sete" or "setne") ? "fast" : "precise";
        Lst<Lst<string>> sets;
        if (on(m)) sets = [m == "fast" && xmm ? [.. @base, "/fp:fast"] : new(@base)];
        else if (comis && !parity) sets = [[.. @base, "/fp:fast"]];
        else if (xmm) sets = [@base, [.. @base, "/fp:fast"]];
        else sets = [@base];
        return _kit_sets(addr, sets);
    }
    /// <summary>the flag sets the checker itself knows for this address, in front of the inferred ones (local/f4check
    /// compare.py: its lists are facts about the game, the same ones f4check.py tries after a miss):
    ///   size_opt_functions.json  4,984 functions built favouring size (the 104-byte setting initialisers: /O2 units,
    ///                            yet the same source gives the game's bytes only under /O1; measured 2026-12-22:
    ///                            9 of 9 sampled exact under /O1, 7 rows each under /O2)
    ///   ROUTES / OD_FUNCTIONS    address ranges of other flag sets (static CRT /O1 /MT /GS, /Od pockets, C files) and
    ///                            of other compilers (VS2005 / 2008 / 2010: 1,415 functions; such a set comes first,
    ///                            so the function is reported as `unsupported: other compiler`, not as a miss)
    /// Measured and left out: without /EHsc and the /Ox /Ob1 unit set change no instruction of a flat candidate
    /// (0 of 153 non-exact sampled functions, runs/flagalt.jsonl); the /MT /GS /fp:precise unit set only made
    /// candidates worse (5 of 18: it adds a stack cookie the function does not have).</summary>
    // rcbench.py:144
    public static Lst<Lst<string>> _kit_sets(string addr, Lst<Lst<string>> sets) {
        try {
            var r = new Lst<Lst<string>>();
            var o1 = size_opt(addr, sets[0]);
            if (o1 is not null && o1.Count > 0) r.Add(o1);
            r.AddRange(route_sets(addr, sets[0]));
            var other = r.Where(x => x.Any(f => f.StartsWith("/compiler:", StringComparison.Ordinal))).ToList();
            if (other.Count > 0) return [other[0]];
            var all = new Lst<Lst<string>>(); foreach (var x in r.Concat(sets)) if (!all.Any(y => y == x)) all.Add(x);
            return all;
        }
        catch (Exception) { return sets; }
    }
    static Set<long>? _SIZE_OPT, _EH; static Obj? _ROUTES;
    static Set<long> Listed(string file) => new(Json.load(rcpath.in_project("local/f4check/" + file)).As<Obj>()!["functions"].As<Lst<Val>>()!.Select(a => int64((string)a, 16)));
    /// <summary>the /O1 set of a function in a family built for size (its flags with /O2 replaced, without /EHsc unless it has an exception frame); null when it is in no such family</summary>
    static Lst<string>? size_opt(string addr, Lst<string> flags) {
        long a = int64(addr, 16);
        if (!(_SIZE_OPT ??= Listed("size_opt_functions.json")).Has(a)) return null;
        var eh = _EH ??= Listed("eh_functions.json");
        var alt = new Lst<string>(flags.Where(f => f != "/EHsc" || eh.Has(a)).Select(f => f is "/O2" or "/Ox" ? "/O1" : f));
        return alt.Contains("/O1") ? alt : null;
    }
    /// <summary>the flag sets of the address ranges of other compilers and command lines (data/routes.json: routes [first, end, flags], od: functions built with /Od), the function's own set left out</summary>
    static Lst<Lst<string>> route_sets(string addr, Lst<string> flags) {
        long a = int64(addr, 16); var r = new Lst<Lst<string>>(); var T = _ROUTES ??= Json.load(rcpath.in_project("data/routes.json")).As<Obj>()!;
        foreach (var q in T["routes"].As<Lst<Val>>()!) if (int64((string)q[0], 16) <= a && a < int64((string)q[1], 16)) r.Add(new(q[2].As<Lst<Val>>()!.Select(f => (string)f)));
        if (T["od"].As<Lst<Val>>()!.Any(f => int64((string)f, 16) == a)) r.Add(new(flags.Select(f => f is "/O2" or "/Ox" or "/O1" ? "/Od" : f)));
        var o = new Lst<Lst<string>>(); foreach (var (i, x) in enumerate(r)) if (x != flags && !r.Take((int)i).Any(y => y == x)) o.Add(x);
        return o;
    }
    // rcbench.py:172
    public static Obj one(string addr, long cap = 40, bool first_only = false, bool keep_text = false, string mode = "rows") {
        var sk = pdbfull.get(addr) ?? new();
        long va = int64(addr, 16);
        long? sz = rcdec._kit_size(addr) is long z && z != 0 ? z : sk.Opt("size");       // the kit's index describes the game
        var row = new Obj([("addr", addr), ("size", sz)]);
        long size = sz ?? throw new TypeError("the size of " + addr + " is not known");
        var G = rccmp.game(va, size);
        row["n"] = G.Count;
        if (G.Count == 2 && G[0].mn == "sub" && G[0].ops.StartsWith("rcx, ", StringComparison.Ordinal) && G[1].mn == "jmp") {
            // `sub rcx, N; jmp f`: an adjustor thunk. The compiler writes it for a class's vtable; no function body
            // gives it (a plain function compiles to `add rcx, -N`), so it comes with its class, not from the reader
            row["status"] = "thunk";
            return row;
        }
        var fls = flag_sets_of(addr, G);
        var fl = fls[0];
        if (fl.Any(f => f.StartsWith("/compiler:", StringComparison.Ordinal))) {
            (row["status"], row["unsupported"]) = ("unsupported", $"other compiler ({fl.First(f => f.StartsWith("/compiler:", StringComparison.Ordinal))})");
            return row;
        }
        (long rows, string? label, string? text, rccmp.Res r)? best = null;
        long? first = null;
        long tried = 0;
        long errs = 0;
        string? lasterr = null;
        var all = new Lst<(long rows, string text, rccmp.Res r)>();
        Obj opts;

        rccmp.Res? compiled(string text) {
            var r = rccmp.compile_and_compare(text, fl, va, size);
            if (r.ok != true) {
                lasterr = r.err!.Cut(-300);
                return null;
            }
            all.Add((r.rows, text, r));
            return r;
        }
        rcsearch.Score? check_stream(string text) => compiled(text) is rccmp.Res r ? rcsearch.score(r) : null;
        (long, Lst<long>)? check(string text) => compiled(text) is rccmp.Res r ? (r.rows, r.gaddr) : null;
        try {
            if (fls.Count > 1) {                                   // the canonical reading under each flag set: best one wins
                string text0 = rcdec.decompile(addr, new()).Item1;
                var sc = new Lst<(long, long)>();
                foreach (var (n2, f2) in enumerate(fls)) {
                    var r0 = rccmp.compile_and_compare(text0, f2, va, size);
                    sc.Add((r0.ok == true ? r0.rows : 1L << 30, n2));
                }
                fl = fls[min(sc).Item2];
                row["flag_sets"] = fls.Count;
            }
            row["flags"] = " ".Join(fl);
            string? label, text; long? b;
            if (mode == "stream") {
                var res = rcsearch.search(addr, check_stream, first_only ? 1 : cap);
                (row["first_stream"], row["best_stream"]) = (res.first_stream, res.stream);
                (tried, errs, first, b, label, text, opts) = (res.tried, res.errors, res.first, res.best, res.label, res.text, res.opts);
            }
            else {
                rcdec.Found res;
                if (first_only) res = rcdec.search(addr, check, 1);
                else {                                             // one greedy search per structural reading (rcdec.msearch)
                    res = rcdec.msearch(addr, check, cap);
                    if (res.starts is not null && res.starts.Count > 1) {
                        row["start"] = res.start;
                        row["starts"] = Val.Of(new Lst<Val>(res.starts.Select(q => Val.Of(new Lst<Val>([q.name, q.best, q.tried])))));
                    }
                }
                (tried, errs, first, b, label, text, opts) = (res.tried, res.errors, res.first, res.best, res.label, res.text, res.opts);
            }
            if (first is null && on(lasterr)) row["first_err"] = lasterr;
            if (b is not null) {
                var rr = all.First(q => q.text == text).r;
                best = (b.Value, label, keep_text ? text : null, rr);
            }
        }
        catch (rcfn.Unsupported ex) {
            (row["status"], row["unsupported"]) = ("unsupported", ex.Message);
            return row;
        }
        catch (Exception ex) {
            (row["status"], row["error"], row["tb"]) = ("error", $"{errname(ex)}: {ex.Message.Cut(null, 200)}", $"{ex.StackTrace}\n{errname(ex)}: {ex.Message}\n".Cut(-600));
            return row;
        }
        row["tried"] = tried;
        row["compile_errors"] = errs;
        if (best is null) {
            row["status"] = "nobuild";
            return row;
        }
        (row["status"], row["first_rows"], row["best_rows"], row["best_label"]) = ("ok", first, best.Value.rows, best.Value.label);
        Val lists(Val v) => Val.Of(new Lst<Val>(((IEnumerable<Val>)v.Obj!).Select(f => Val.Of(new Lst<Val>((IEnumerable<Val>)f.Obj!)))));
        row["best_opts"] = Val.Of(new Obj(opts.Items.Select(q => (q.k, q.k == "flip" ? lists(q.v) : q.v))));
        if (keep_text) {
            row["text"] = best.Value.text;
            row["diff"] = rccmp.show(best.Value.r, 400);
        }
        return row;
    }
    // rcbench.py:251
    public static Obj _one_safe(string addr, long cap, bool first_only, string mode) {
        try { return one(addr, cap, first_only, mode: mode); }
        catch (Exception e) {                                        // one function never ends a whole run
            return new([("addr", addr), ("status", "error"), ("error", $"{errname(e)}: {e.Message.Cut(null, 200)}")]);
        }
    }
    /// <summary>_one_safe of a list of its arguments, for a worker process</summary>
    public static Obj _job(Val q) => _one_safe((string)q[0], (long)q[1], (bool)q[2], (string)q[3]);
    /// <summary>a seeded sample of the game's functions of lo &lt;= size &lt; hi from the kit's function index (every function of
    /// the image, matched or not: the benchmark compares against the game's bytes and needs no true source).
    /// matched: only functions with our own matched source; truth: only functions with at least one stored text (ours
    /// or the other teams', rctruth); fresh: leave out every function of the other sample_*.txt files
    /// (development samples and holdouts: their addresses are read only to leave them out).</summary>
    // rcbench.py:258
    public static void mksample(string name, long lo, long hi, long n, long seed, bool matched = false, bool truth = false, bool fresh = false) {
        var (pick, of) = drawn(name, lo, hi, n, seed, matched, truth, fresh);
        save($"{SAMPLES}/sample_{name}.txt", "\n".Join(pick) + "\n");
        print(F("sample_%s.txt: %d of %d functions of %d <= size < %d%s%s%s",
            name, pick.Count, of, lo, hi, matched ? " (with our matched source)" : "",
            truth ? " (with a stored text)" : "", fresh ? " (not in another sample)" : ""));
    }
    /// <summary>(the addresses of a sample, number of functions they were drawn from)</summary>
    static (Lst<string>, long) drawn(string name, long lo, long hi, long n, long seed, bool matched, bool truth, bool fresh) {
        var F = Json.obj(rcpath.in_project("local/f4check/function_index.json")).List("functions").Select(q => q.As<Obj>()!);
        var pool = sorted(F.Where(f => lo <= f.Long("size") && f.Long("size") < hi && f.Str("kind") is "pdata" or "leaf").Select(f => f.Str("address").ToLowerInvariant()));
        if (fresh) {
            var taken = new Set<string>();
            foreach (string p in Directory.EnumerateFiles(SAMPLES, "sample_*.txt"))
                if (Path.GetFileName(p) != $"sample_{name}.txt") taken.Update(read(p).Split('\n').Where(l => l.Strip() != "").Select(l => l.Strip().ToLowerInvariant()));
            pool = new(pool.Where(a => !taken.Has(a)));
        }
        if (truth) pool = new(pool.Where(rctruth.has_truth));
        if (matched) {
            using var c = new Sql(rcpath.in_project("local/truth/ours.sqlite"), true);
            var ours = new Set<string>(c.execute(
                "select addr from items where state in ('submitted','taken') and source is not null and length(source) > 20").Select(r => ((string)r[0]).ToLowerInvariant()));
            pool = new(pool.Where(ours.Has));
        }
        new Rand(seed).shuffle(pool);
        return (sorted(pool.Cut(null, n)), pool.Count);
    }

    public static readonly Lst<(long, long)> CLASSES = [(0, 32), (32, 60), (60, 120), (120, 300), (300, 900), (900, 2000), (2000, 5000), (5000, 1L << 40)];
    public static readonly Lst<(long, long)> POW2_CLASSES = [(0, 32), (32, 64), (64, 128), (128, 256), (256, 512), (512, 1024), (1024, 2048), (2048, 4096), (4096, 8192), (8192, 16384), (16384, 32768), (32768, 1L << 40)];
    /// <summary>95 % interval of a share k of n (Wilson score).</summary>
    // rcbench.py:293
    public static (double, double) _wilson(long k, long n, double z = 1.96) {
        if (n == 0) return (0.0, 0.0);
        double p = k / (double)n;
        double d = 1 + z * z / n;
        double c = p + z * z / (2.0 * n);
        double h = z * Math.Pow(p * (1 - p) / n + z * z / (4.0 * n * n), 0.5);
        return (max(0.0, (c - h) / d), min(1.0, (c + h) / d));
    }
    /// <summary>the result files of several runs as one table by size class, with the share of all the game's functions and
    /// bytes each class stands for, and the estimate for the whole game.
    /// Estimators (stratified sample, one stratum per size class; a class without a sample counts as nothing exact):
    ///   functions: sum over classes of (class share of functions) * (exact / sampled); compiler-made thunks count
    ///              as exact when the reader wrote the class that makes them, else as not produced;
    ///   bytes:     sum over classes of (functions in class / sampled) * (bytes of the exact hits) / all code bytes
    ///              (the hits' own sizes: inside a class the exact ones are the smaller ones).
    /// Both with a 95 % interval from the per-class sampling error.</summary>
    // rcbench.py:304
    public static void table(Lst<string> names, bool pow2 = false) {
        var classes = pow2 ? POW2_CLASSES : CLASSES;
        var F = Json.obj(rcpath.in_project("local/f4check/function_index.json")).List("functions");
        var rows = new Dict<string, Obj>();
        foreach (string nm in names)
            foreach (string l in read($"{OUT}/rcbench_{nm}.jsonl").Split('\n'))
                if (l.Strip() != "") {
                    var r = Json.loads(l).As<Obj>()!;
                    rows[r.Str("addr")] = r;
                }
        var fn = new Counter<(long, long)>();
        var by = new Counter<(long, long)>();
        foreach (var f in F) {
            long size = f.As<Obj>()!.Long("size");
            foreach (var c in classes)
                if (c.Item1 <= size && size < c.Item2) {
                    fn[c] += 1;
                    by[c] += size;
                }
        }
        long tf = sum(fn.Values), tb = sum(by.Values);
        print("size class     sample thunk  read compile exact  exact%   95% interval   rows / instr   per 100 ins " +
            "| share of fn  of bytes");
        double wf = 0.0, wb = 0.0, vf = 0.0, vb = 0.0, cf_ = 0.0, cb = 0.0;
        foreach (var c in classes) {
            var A = new Lst<Obj>(rows.Values.Where(r => r.Opt("size") is long s && c.Item1 <= s && s < c.Item2));
            if (A.Count == 0) {
                print(Fmt.F("%5d-%-7s  not tried                                                                            | %5.1f %%     %5.1f %%",
                    c.Item1, c.Item2 < (1L << 40) ? c.Item2 : "up", 100.0 * fn[c] / tf, 100.0 * by[c] / tb));
                continue;
            }
            long n = A.Count;
            A = new(A.Select(r => r.Str("status") == "thunk" && r.Get("best_rows") == 0 ? new Obj(r.Items) { ["status"] = "ok" } : r));     // written as such
            var R = new Lst<Obj>(A.Where(r => r.Str("status") != "thunk"));           // compiler-made thunks come with their class
            var rd = new Lst<Obj>(R.Where(r => r.Str("status") is "ok" or "nobuild"));
            var ok = new Lst<Obj>(R.Where(r => r.Str("status") == "ok"));
            var ex = new Lst<Obj>(ok.Where(r => r["best_rows"] == 0));
            long ins = sum(ok, r => r.Long("n"));
            long dr = sum(ok, r => r.Long("best_rows"));
            double pr = ex.Count / (double)n;
            var (lo, hi) = _wilson(ex.Count, n);
            wf += pr * fn[c] / tf;
            vf += Math.Pow(fn[c] / (double)tf, 2) * pr * (1 - pr) / n;
            var y = new Lst<long>(A.Select(r => r.Str("status") == "ok" && r["best_rows"] == 0 ? r.Long("size") : 0));
            double my = sum(y) / (double)n;
            wb += fn[c] * my / tb;
            if (n > 1) vb += Math.Pow(fn[c] / (double)tb, 2) * (sum(y.Select(v => Math.Pow(v - my, 2))) / (n - 1.0)) / n;
            cf_ += fn[c] / (double)tf;
            cb += by[c] / (double)tb;
            print(Fmt.F("%5d-%-7s %6d %5d %5d %7d %5d  %5.1f %%  %4.0f - %-3.0f %%  %6d / %-6d  %6.1f      | %5.1f %%     %5.1f %%",
                c.Item1, c.Item2 < (1L << 40) ? c.Item2 : "up", n, n - R.Count, rd.Count, ok.Count, ex.Count, 100.0 * pr,
                100.0 * lo, 100.0 * hi, dr, ins, 100.0 * dr / max(1, ins), 100.0 * fn[c] / tf, 100.0 * by[c] / tb));
        }
        print(Fmt.F("whole game (classes sampled: %.1f %% of functions, %.1f %% of bytes; the rest counted as not exact): exact " +
            "for %.1f %% of functions (+- %.1f), %.1f %% of code bytes (+- %.1f)",
            100.0 * cf_, 100.0 * cb, 100.0 * wf, 196.0 * Math.Pow(vf, 0.5), 100.0 * wb, 196.0 * Math.Pow(vb, 0.5)));
    }
    // rcbench.py:363
    public static void run(string name, long cap = 40, bool first_only = false, Set<string>? only = null, string mode = "rows", string tag = "", long procs = 1) {
        var addrs = sample(name);
        if (on(only)) addrs = new(addrs.Where(only!.Has));
        string @out = $"{OUT}/rcbench_{(name.Contains('/') || name.Contains('\\') ? Path.GetFileNameWithoutExtension(name) : name)}{(first_only ? "_first" : "")}{(tag != "" ? "_" + tag : "")}.jsonl";
        var rows = new Lst<Obj>();
        double t0 = time();

        void say(string a, Obj r) {
            string st = r.Str("status");
            Val first(params string[] k) { foreach (string q in k) if (on(r.Get(q))) return r[q]; return (r.StrOr("first_err") ?? "").Cut(-150).Replace("\n", " "); }
            print(F("%s %-11s %s", a, st, st == "ok" ? F("first %s best %s (%s) tried %s of %s ins",
                r.Get("first_rows"), r.Get("best_rows"), r.Get("best_label"), r.Get("tried"), r.Get("n"))
                : first("unsupported", "error")));
            flush();
        }

        if (procs > 1 && addrs.Count > 1)
            foreach (var (a, r) in zip(addrs, Pool.map("rcbench._job", addrs.Select(a => (object?)new Tup(a, cap, first_only, mode)), procs))) {
                rows.Add(r.As<Obj>()!);
                say(a, rows[-1]);
            }
        else
            foreach (string a in addrs) {
                var r = _one_safe(a, cap, first_only, mode);
                rows.Add(r);
                say(a, r);
            }
        if (!on(only)) save(@out, "\n".Join(rows.Select(r => Json.dumps(r))) + "\n");
        summary(rows);
        print(F("%.0f s", time() - t0));
    }
    // rcbench.py:400
    public static void summary(Lst<Obj> rows) {
        long n = rows.Count;
        Lst<Obj> of(string status) => new(rows.Where(r => r.Str("status") == status));
        var (ok, uns, err, nb) = (of("ok"), of("unsupported"), of("error"), of("nobuild"));
        print(F("functions %d: supported %d (compiled %d, no candidate compiles %d, internal error %d), unsupported %d",
            n, ok.Count + nb.Count + err.Count, ok.Count, nb.Count, err.Count, uns.Count));
        print(F("exact matches: first candidate %d, any candidate %d",
            count(ok, r => r.Get("first_rows") == 0), count(ok, r => r["best_rows"] == 0)));
        var fr = new Lst<Obj>(ok.Where(r => !r.Get("first_rows").IsNone));
        print(F("rows of the best candidate: %d over %d instructions (first candidate: %d over %d)",
            sum(ok, r => r.Long("best_rows")), sum(ok, r => r.Long("n")),
            sum(fr, r => r.Long("first_rows")),
            sum(fr, r => r.Long("n"))));
        var c = new Counter<string>(uns.Select(r => r.Str("unsupported")));
        if (on(c)) print("unsupported: " + "; ".Join(c.MostCommon().Select(kv => $"{kv.k} x{kv.n}")));
        c = new Counter<string>(err.Select(r => r.Str("error").Cut(null, 70)));
        if (on(c)) print("errors: " + "; ".Join(c.MostCommon().Select(kv => $"{kv.k} x{kv.n}")));
    }
    // rcbench.py:422
    public static void main(Lst<string> argv) {
        string cmd = argv[0];
        string opt(string k, string d) => argv.Contains(k) ? argv[argv.Index(k) + 1] : d;
        if (cmd == "run")
            run(argv[1], int64(opt("--cap", "40")), argv.Contains("--first"), argv.Contains("--only") ? set(opt("--only", "").SplitBy(",")) : null,
                mode: opt("--search", "rows"),
                tag: opt("--tag", ""),
                procs: int64(opt("--procs", "1")));
        else if (cmd == "mksample")
            mksample(argv[1], int64(opt("--lo", "0"), 0), int64(opt("--hi", "0x7fffffff"), 0), int64(opt("--n", "60")),
                int64(opt("--seed", "41")), argv.Contains("--matched"), argv.Contains("--truth"), argv.Contains("--fresh"));
        else if (cmd == "table") table(new(argv.Cut(1).Where(x => x != "--pow2")), argv.Contains("--pow2"));
        else if (cmd == "report")
            summary(new(read($"{OUT}/rcbench_{argv[1]}.jsonl").Split('\n').Where(l => l.Strip() != "").Select(l => Json.loads(l).As<Obj>()!)));
        else if (cmd == "show") {
            var r = one(argv[2], argv.Count > 3 ? int64(argv[3]) : 40, argv.Contains("--first"), keep_text: true);
            print(on(r.Get("text")) ? r["text"] : Val.Of(r));
            print(F("== %s rows %s (%s)", r.Get("status"), r.Get("best_rows"), r.Get("best_label")));
            print(r.Get("diff", ""));
        }
    }
}
