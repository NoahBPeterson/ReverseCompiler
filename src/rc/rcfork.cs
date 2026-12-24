/// <summary>rcfork: where two compiles part.
/// 
/// Two sources whose instruction lists are equal at one point of the compiler but whose machine code differs made the
/// compiler decide differently somewhere behind that point, because of state the lists do not show (numbers, flags, list
/// order, alias sets, scopes).  Both are compiled under rctrace with a breakpoint at the entry and the return of every
/// routine of a family; each compile gives a log of events of the one function:
///     entry   (depth, routine, first argument in words)
///     return  (depth, routine, result: 0, small number or p)
/// The first entry that differs is where the control flow parted; the last returns before it that differ name the
/// deciding routine.
/// 
///     log(text, flags, name, start="GlobalOptimize", fam=None, skip=()) -> [event...]
///     fork(a, b)                                          -> (index of first differing entry, [differing returns before it])
/// 
/// CLI:  rcfork ADDR [--start ROUTINE] [--fam REGEX] [--skip REGEX] [--n N]     truth against rcprint's printed text
///       rcfork ADDR --lists opt|late                                             the first pass after which the two
///                                                                                   instruction lists differ
///       rcfork A.cpp B.cpp --name SUBSTR [--name2 SUBSTR] [...]                  two sources</summary>
public static partial class rcfork {
    const string DOC = """
        rcfork: where two compiles part.

        Two sources whose instruction lists are equal at one point of the compiler but whose machine code differs made the
        compiler decide differently somewhere behind that point, because of state the lists do not show (numbers, flags, list
        order, alias sets, scopes).  Both are compiled under rctrace with a breakpoint at the entry and the return of every
        routine of a family; each compile gives a log of events of the one function:
            entry   (depth, routine, first argument in words)
            return  (depth, routine, result: 0, small number or p)
        The first entry that differs is where the control flow parted; the last returns before it that differ name the
        deciding routine.

            log(text, flags, name, start="GlobalOptimize", fam=None, skip=()) -> [event...]
            fork(a, b)                                          -> (index of first differing entry, [differing returns before it])

        CLI:  rcfork ADDR [--start ROUTINE] [--fam REGEX] [--skip REGEX] [--n N]     truth against rcprint's printed text
              rcfork ADDR --lists opt|late                                             the first pass after which the two
                                                                                          instruction lists differ
              rcfork A.cpp B.cpp --name SUBSTR [--name2 SUBSTR] [...]                  two sources

        """;
    public const string FAM = "^(Gopt|Gdf|Hsh|Lopt|Lur|Ssa|Wpa|Vect|Lg[A-Z]|Msc|Fg[A-Z]|Itf|Pp[A-Z]|Peeps|Lo[A-Z]|NCol|Color|Glob|Reg[A-Z]|" +
        "Stk|Sch|Rgn|dop2_|Lower|Cgi|Mul2Shift|AddrModes|Lgo|Disam)";
    // tiny helpers entered very often; they decide nothing by themselves
    public const string SKIP = "(HshHash|HshLeaf|HshTuple|HshInsert|GetSize|IsReg$|ItfInterf$|HshFindBucket)";

    /// <summary>events of the function whose name is / contains `name`, from the first entry of `start` on: (in | out, depth, routine, word)</summary>
    // rcfork.py:35
    public static Lst<(string, long, string, string)> log(string text, IEnumerable<string>? flags, string name, string start = "GlobalOptimize", string? fam = null, string? skip = null, long cap = 400000) {
        var t = new rctrace.Tracer();
        Lst<(string, long, string, string)> ev = [];
        bool st_on = false; long st_tid = -1, st_depth = 0, st_f = -1;
        Dict<long, long> symno = new();

        // the first argument in words: opcode of a tuple, kind and number of a leaf
        string what(long p) {
            if (p == 0 || p < 0x10000) return F("%x", p);
            try {
                long k = t.u8(p + 0xc);
                if (0xc <= k && k <= 0x1d) {
                    long op = t.u32(p + 8);
                    return 0x80 <= op && op < 0x600 ? F("op%03x", op) : "p";
                }
                if (k is 1 or 2 or 3) {
                    long s = t.u32(p + 0x24);
                    if (s > 0x10000) return F("leaf%d#%d", k, symno.SetDefault(s, symno.Count));
                }
                if (k == 6) return "mem";
                if (k == 7) return "const";
            } catch (Exception) { }
            return "p";
        }

        bool mine(rctrace.Ctx c) {
            long f = t.u32(t.tls() + 0xdccc);
            if (f == 0) return false;
            string n = t.cstr(t.u32(t.u32(f) + 4), 400);
            return n == name || name.StartsWith('~') && n.Contains(name.Cut(1));
        }

        void begin(rctrace.Tracer t_, rctrace.Ctx c) {
            if (!st_on && mine(c)) (st_on, st_tid, st_f) = (true, t.tid, t.u32(t.tls() + 0xdccc));
        }

        (Func<rctrace.Tracer, rctrace.Ctx, Val>, Action<rctrace.Tracer, rctrace.Ctx, Val>) mk(string n) {
            Val enter(rctrace.Tracer t_, rctrace.Ctx c) {
                if (n == start) begin(t_, c);
                if (!st_on || t.tid != st_tid || ev.Count >= cap) return default;
                if (t.u32(t.tls() + 0xdccc) != st_f) return default;
                st_depth += 1;
                ev.Add(("in", st_depth, n, what(c.ecx)));
                return new Tup(st_depth);
            }

            void leave(rctrace.Tracer t_, rctrace.Ctx c, Val saved) {
                if (on(saved)) {
                    st_depth = (long)saved[0] - 1;
                    long r = c.eax & 0xffffffff;
                    ev.Add(("out", (long)saved[0], n, r == 0 ? "0" : r < 0x1000 ? F("%x", r) : (r & 0xff) == 0 ? "al0" : "p"));
                }
            }
            return (enter, leave);
        }

        var ns = new Lst<string>(rcfire.names(on(fam) ? fam : FAM).Where(n => re.search(on(skip) ? skip : SKIP, n) is null));
        if (!ns.Contains(start)) ns.Add(start);
        foreach (var n in ns)
            try {
                var (e, lv) = mk(n);
                t.on(n, enter: e, leave: lv);
            } catch (Exception) { }
        Lst<string> fl = new(flags ?? []);
        var r = t.run(text, on(fl) ? fl : rcfire.FLAGS, timeout: 600);
        if (!on(ev)) print(F("no event; compiler said: %s", (r.StrOr("out") ?? "").Cut(-300)));
        return ev;
    }

    static readonly Rx num = re.compile(@"[0-9a-f]+$");

    /// <summary>(first differing entry, or None; differing returns before it)</summary>
    // rcfork.py:111
    public static (long?, Lst<long>) fork(Lst<(string, long, string, string)> a, Lst<(string, long, string, string)> b) {
        Lst<long> outs = []; Dict<string, string> ab = new(), ba = new();
        foreach (var (i, (x, y)) in enumerate(zip(a, b))) {
            if (x.Item1 != y.Item1 || x.Item3 != y.Item3) return (i, outs);
            if (x.Item4 == y.Item4) continue;
            if (x.Item1 == "in") {
                if (x.Item4 == "p" || y.Item4 == "p") continue;                        // something else read as a tuple
                if (x.Item4.Contains('#') && y.Item4.Contains('#') && x.Item4.Cut(0, 5) == y.Item4.Cut(0, 5) &&
                    ab.SetDefault(x.Item4, y.Item4) == y.Item4 && ba.SetDefault(y.Item4, x.Item4) == x.Item4)
                    continue;                                                          // one symbol, seen under another number
                if (!(num.match(x.Item4) is not null && num.match(y.Item4) is not null)) return (i, outs);     // plain numbers: sizes and counts, shown, not decisive
                outs.Add(i);
            } else if ((x.Item4 is "0" or "al0") != (y.Item4 is "0" or "al0")) outs.Add(i);
        }
        return (a.Count == b.Count ? null : min(a.Count, b.Count), outs);
    }

    public static readonly Lst<string> STEPS = """
        GoptInitFunc GoptSimpleConstantFoldFunc GoptCanonicalize GoptReverseCopyProp GoptDeadStores
        GoptSingleUseCopyProp SsaOptimize SsaPrunePhis SsaPruneAliasedPhis SsaOptimizeEnd Vectorize WpaGlobOpt LurUnroll
        MscAvoidStoreForwardStalls GoptQuickConstantFoldCompare GoptRebuildFlowGraph HshBuildTable GdfInsertArtificialAssigns
        GdfInsertAssertions WpaRangeGlobopt GoptOptimizeBlock GdfRemoveArtificialAssigns GdfRemoveAssertions GoptRemoveAssumes
        GoptRebuildSdsu GoptRebuildHashTable GoptOptimizeLoop GoptLocalCopyPropagation GoptCleanUp
        """.Words();
    public static readonly Lst<string> LATER = "dop2_PreLowerGlobalOpts Lower Peeps Globregs NColor LoFinalLower LateGlobalOptimize Schedule".Words();

    /// <summary>every named routine the decompiled text of `routine` calls, in text order, as capture points (overloaded ones by
    /// address), and {point: readable name}</summary>
    // rcfork.py:141
    public static (Lst<string>, Dict<string, string>) callees(string routine) {
        string fn = rcpath.in_project("local/c2decomp");
        Dict<string, Lst<string>> by = new(); Set<string> own = [];
        foreach (var l in read(fn + "/functions.tsv").Lines().Cut(1)) {
            var c = l.SplitBy("\t");
            by.SetDefault(c[2], () => []).Add(c[0]);                                   // columns: va size name callers callees
            if (c[2] == routine)                                                       // a nameless piece right behind it is its own second half:
                own.Add(F("FUN_%08x", int64(c[0], 16) + int64(c[1])));                 // a hook there ends the record of all later steps
        }
        string src = read(next(Directory.EnumerateFiles(fn + "/fn", F("*_%s.c", routine))));
        Lst<string> @out = []; Dict<string, string> names = new();
        foreach (var n in once(re.findall(@"\b([A-Za-z_]\w*)\(", src))) {
            if (n == routine || own.Has(n) || !by.Has(n)) continue;
            foreach (var v in by[n]) {
                string q = by[n].Count == 1 ? n : "@" + v;
                @out.Add(q);
                names[q] = by[n].Count == 1 ? n : F("%s@%s", n, v);
            }
        }
        return (@out, names);
    }

    /// <summary>[(routine, list)]: the function's instruction list after every step of a stretch of the compiler</summary>
    // rcfork.py:163
    public static Lst<(string, rcil.Fun)> steps(string text, IEnumerable<string>? flags, string name, IEnumerable<string>? routines = null, (string, string)? span = null) {
        var (first, last) = span ?? ("GlobalOptimize", "GlobalOptimize");
        var t = new rctrace.Tracer(); Lst<string> use = [], asked = new(routines ?? []);
        foreach (var r in on(asked) ? asked : STEPS)
            try {
                if (r.At(0) == '@') t.addr(int64(r.Cut(1), 16)); else t.addr(r);
                use.Add(r);
            } catch (KeyError) { }                                                     // overloaded or absent: its callers' steps show the change
        Lst<string> fl = new(flags ?? []);
        var c = rcil0.capture(text, on(fl) ? fl : rcfire.FLAGS, seq: use.Select(r => r + ":leave"), span: (first, last, name), timeout: 600);
        return new(c.seq.Select(q => (q.Item1.EndsWith("leave") ? q.Item1.SplitBy(":")[0] : q.Item1, q.Item3)));
    }

    /// <summary>the first step after which the two lists are not the same program; prints it</summary>
    // rcfork.py:178
    public static long? firstlist(Lst<(string, rcil.Fun)> A, Lst<(string, rcil.Fun)> B, long n = 14) {
        string? prev = null;
        foreach (var (i, ((w, F_), (w2, G))) in enumerate(zip(A, B))) {
            if (w != w2) {
                print(F("step %d: %s | %s (after %s)", i, w, w2, prev));
                return i;
            }
            Lst<string> X = new rcprint.Canon(F_).lines, Y = new rcprint.Canon(G).lines;
            if (X != Y) {
                print(F("step %d of %d: lists differ after %s (equal after %s)", i, A.Count, w, prev));
                foreach (var z in new Lst<string>(difflib.unified_diff(X, Y, lineterm: "", n: 0).Where(z => !z.Cut(0, 2).In("--", "++", "@@"))).Cut(null, n)) print("     ", z.Cut(0, 200));
                return i;
            }
            prev = w;
        }
        print(F("lists equal after all %d / %d steps", A.Count, B.Count));
        return null;
    }

    /// <summary>call path of event i</summary>
    // rcfork.py:198
    public static string path(Lst<(string, long, string, string)> ev, long i) {
        Lst<string> @out = []; long d = ev[i].Item2 + 1;
        foreach (long k in range(i, -1, -1)) {
            var x = ev[k];
            if (x.Item1 == "in" && x.Item2 < d) {
                @out.Add(F("%s(%s)", x.Item3, x.Item4));
                d = x.Item2;
                if (d == 1) break;
            }
        }
        return " > ".Join(reversed(@out));
    }

    // rcfork.py:211
    public static string fmt((string, long, string, string) x) => F("%s%s %s %s", "  ".Times(min(x.Item2, 12)), x.Item1 == "in" ? ">" : "<", x.Item3, x.Item4);

    // rcfork.py:215
    public static void report(Lst<(string, long, string, string)> a, Lst<(string, long, string, string)> b, long n = 12, long outs_n = 6) {
        var (i_, outs) = fork(a, b);
        print(F("events %d / %d; first differing entry %s; differing returns / numbers before it %d", a.Count, b.Count, i_, outs.Count));
        foreach (long k in outs.Cut(null, 2) + (outs.Count > 2 ? outs.Cut(-outs_n) : []))
            print(F("  %d: %s: %s | %s     in %s", k, a[k].Item3, a[k].Item4, b[k].Item4, path(a, k).Cut(-200)));
        if (i_ is not long i) return;
        print(F("  path: %s", path(a, i - 1).Cut(-400)));
        foreach (long k in range(max(0, i - n), i)) print(F("     = %s", fmt(a[k])));
        foreach (long k in range(i, min(i + n, max(a.Count, b.Count))))
            print(F("     %-60s | %s", k < a.Count ? fmt(a[k]) : "", k < b.Count ? fmt(b[k]) : ""));
    }

    // rcfork.py:229
    public static void main(Lst<string> argv) {
        Dict<string, string> opt = new(); Lst<string> pos = [];
        long i = 0;
        while (i < argv.Count)
            if (argv[i].StartsWith("--")) {
                opt[argv[i].Cut(2)] = argv[i + 1];
                i += 2;
            } else {
                pos.Add(argv[i]);
                i += 1;
            }
        string start = opt.Get("start", "GlobalOptimize"); string? fam = opt.Get("fam"), skip = opt.Get("skip");
        long n = int64(opt.Get("n", "12"));
        if (on(pos) && pos[0].StartsWith("0x"))
            foreach (var a in pos) {
                var d = rcprint.truth_cap(a);
                if (d is null || d.F is null) {
                    print("no known source for this address (rctruth): name two source files instead");
                    throw new SystemExit(1);
                }
                string text = new rcil2c.Printer(d.F).text();
                print(F("== %s", a));
                if (opt.Has("lists")) {
                    var sp = opt["lists"] == "late" ? ("dop2_PreLowerGlobalOpts", "LoFinalRunAtEnd") : ("GlobalOptimize", "GlobalOptimize");
                    var rs = opt["lists"] == "late" ? LATER : null;
                    firstlist(steps(d.text, d.flags, d.name!, rs, sp), steps(text, d.flags, "rt_fn", rs, sp), n);
                    continue;
                }
                report(log(d.text, d.flags, d.name!, start, fam, skip), log(text, d.flags, "rt_fn", start, fam, skip), n);
            }
        else if (pos.Count == 2) {
            string x = read(pos[0]), y = read(pos[1]);
            string nm = "~" + opt["name"];
            var fl = on(opt.Get("flags")) ? opt["flags"].Words() : null;
            report(log(x, fl, nm, start, fam, skip), log(y, fl, on(opt.Get("name2")) ? "~" + opt["name2"] : nm, start, fam, skip), n);
        } else {
            print(DOC);
            throw new SystemExit(1);
        }
    }
}
