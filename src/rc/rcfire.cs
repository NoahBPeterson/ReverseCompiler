/// <summary>rcfire: the firing record.  Which routines of the real compiler act on a piece of source.
/// 
/// Purpose: pin a compiler decision BEFORE reading its code.  The source is compiled by the real compiler under
/// rctrace with a breakpoint at the entry and the return of every optimizer / lowering / peephole routine (names from
/// local/c2decomp/functions.tsv).  Per routine the record holds
///     calls      how often it was entered
///     nz         how often it returned non-zero (routines that report "changed"; predicates return non-zero too)
///     op         opcode of the tuple handed over in ecx at entry -> at return, when it changed (a rewrite in place)
/// Routines that are entered very often without one opcode change are disarmed on the way (--max-hits).
/// 
///     rec = fire(text, flags, fam=None, max_hits=4000)   -> {"rc", "funcs", "order": [name...], "stat": {name: {...}}}
///     diff(rec_a, rec_b)                                 -> rows of routines whose record differs
/// 
/// CLI:  rcfire FILE.cpp [--flags "/O2 /GS- /MD /EHsc /GR"] [--fam REGEX] [--max-hits N] [--all]
///       rcfire A.cpp --vs B.cpp [...]      the routines whose record differs between two sources
/// (Git Bash: prefix MSYS_NO_PATHCONV=1 when --flags is given.)</summary>
public static partial class rcfire {
    const string DOC = """
        rcfire: the firing record.  Which routines of the real compiler act on a piece of source.

        Purpose: pin a compiler decision BEFORE reading its code.  The source is compiled by the real compiler under
        rctrace with a breakpoint at the entry and the return of every optimizer / lowering / peephole routine (names from
        local/c2decomp/functions.tsv).  Per routine the record holds
            calls      how often it was entered
            nz         how often it returned non-zero (routines that report "changed"; predicates return non-zero too)
            op         opcode of the tuple handed over in ecx at entry -> at return, when it changed (a rewrite in place)
        Routines that are entered very often without one opcode change are disarmed on the way (--max-hits).

            rec = fire(text, flags, fam=None, max_hits=4000)   -> {"rc", "funcs", "order": [name...], "stat": {name: {...}}}
            diff(rec_a, rec_b)                                 -> rows of routines whose record differs

        CLI:  rcfire FILE.cpp [--flags "/O2 /GS- /MD /EHsc /GR"] [--fam REGEX] [--max-hits N] [--all]
              rcfire A.cpp --vs B.cpp [...]      the routines whose record differs between two sources
        (Git Bash: prefix MSYS_NO_PATHCONV=1 when --flags is given.)

        """;
    public static readonly Lst<string> FLAGS = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"];
    public const string FAM = "^(PpSsa|Pp[A-Z]|Peeps|Gopt|Opt[A-Z]|Opeq|Fg[A-Z]|Lopt|Lur|Lg[A-Z]|Lgo|LoFinal|Lo[A-Z]|Msc[A-Z]|Ssa[A-Z]|" +
        "Hsh[A-Z]|Gdf|Mul2Shift|AddrModes|Inl[A-Z]|Cgi|CC[A-Z])";
    public static readonly Rx PRED = re.compile(@"(Is|Can|Has|Query|Get|Find|Cmp|Check|Legal|Ok|Worth|Valid|Need|Should|Count|Lookup)");
    static readonly Rx PLAIN = re.compile(@"[A-Za-z0-9_]+");

    /// <summary>the record of one routine</summary>
    public sealed class Stat { public long calls, nz; public Dict<string, long> op = new(); public bool disarmed; }
    /// <summary>the record of one compile: stat = the routines that were entered, order = those that changed an opcode, by time</summary>
    public sealed class Rec {
        public long rc, armed;
        public string? @out;
        public Dict<string, rccl.Func> funcs = new();
        public Lst<string> order = [];
        public Dict<string, Stat> stat = new();
    }

    /// <summary>plain routine names of the decompile index that match the family expression</summary>
    // rcfire.py:32
    public static Lst<string> names(string? fam = null) {
        var rx = re.compile(on(fam) ? fam : FAM);
        Set<string> seen = []; Lst<string> @out = [];
        foreach (var ln in read(rcpath.in_project("local/c2decomp/functions.tsv")).Lines().Cut(1)) {
            var p = ln.SplitBy("\t");
            if (p.Count < 3) continue;
            string n = p[2];
            if (PLAIN.fullmatch(n) is not null && rx.search(n) is not null) {
                if (seen.Has(n)) seen.Add("!" + n);
                seen.Add(n);
                @out.Add(n);
            }
        }
        return new(@out.Where(n => !seen.Has("!" + n)));
    }

    // rcfire.py:49
    public static Rec fire(string text, Lst<string>? flags = null, string? fam = null, long max_hits = 4000) {
        var t = new rctrace.Tracer();
        Dict<string, Stat> stat = new(); Lst<string> order = [];

        long? op_of(long a) {
            try {
                return a != 0 && a > 0x10000 ? t.u32(a + 8) : null;
            } catch (Exception) {
                return null;
            }
        }

        (Func<rctrace.Tracer, rctrace.Ctx, Val>, Action<rctrace.Tracer, rctrace.Ctx, Val>) mk(string n) {
            var s = stat[n] = new Stat();

            Val enter(rctrace.Tracer t_, rctrace.Ctx c) {
                s.calls += 1;
                if (s.calls > max_hits && !on(s.op))
                    try {
                        t.disarm(n);
                        s.disarmed = true;
                    } catch (Exception) { }
                return new Tup(c.ecx, op_of(c.ecx));
            }

            void leave(rctrace.Tracer t_, rctrace.Ctx c, Val saved) {
                if (c.eax != 0) s.nz += 1;
                if (on(saved) && !saved[1].IsNone) {
                    long a = (long)saved[1];
                    if (op_of((long)saved[0]) is long b && b != a && b < 0x1000 && a < 0x1000) {
                        string k = F("%#x->%#x", a, b);
                        s.op[k] = s.op.Get(k, 0) + 1;
                        if (!order.Contains(n)) order.Add(n);
                    }
                }
            }
            return (enter, leave);
        }

        long armed = 0;
        foreach (var n in names(fam))
            try {
                var (e, lv) = mk(n);
                t.on(n, enter: e, leave: lv);
                armed += 1;
            } catch (Exception) {
                stat.Pop(n, null!);
            }
        var res = t.run(text, on(flags) ? flags : FLAGS);
        return new Rec {
            rc = res.Long("rc"), @out = res.StrOr("out"), funcs = res["funcs"].As<Dict<string, rccl.Func>>() ?? new(), armed = armed,
            order = order, stat = new(stat.Items.Where(q => q.v.calls != 0))
        };
    }

    // rcfire.py:97
    public static Lst<(string, Stat)> rows(Rec rec, bool all_ = false) {
        Lst<(long, long, string, Stat)> @out = [];
        foreach (var (n, s) in rec.stat.Items)
            if (on(s.op) || all_ || s.nz != 0 && PRED.search(n) is null)
                @out.Add((on(s.op) ? 0 : 1, rec.order.Contains(n) ? rec.order.Index(n) : 1000000, n, s));
        return new(sorted(@out, key: r => (r.Item1, r.Item2, r.Item3)).Select(r => (r.Item3, r.Item4)));
    }

    // rcfire.py:105
    public static void show(Rec rec, bool all_ = false) {
        print(F("rc %s, %d routines armed, %d entered", rec.rc, rec.armed, rec.stat.Count));
        foreach (var (n, s) in rows(rec, all_)) {
            string ops = " ".Join(sorted(s.op.Items).Select(kv => F("%s x%d", kv.k, kv.v)));
            print(F("  %-38s calls %5d  nz %5d  %s%s", n, s.calls, s.nz, ops, s.disarmed ? "  (disarmed)" : ""));
        }
    }

    // rcfire.py:112
    public static Lst<(string, Stat, Stat)> diff(Rec a, Rec b) {
        Lst<(string, Stat, Stat)> @out = [];
        foreach (var n in sorted(set(a.stat.Keys) | set(b.stat.Keys))) {
            var x = a.stat.Get(n) ?? new Stat();
            var y = b.stat.Get(n) ?? new Stat();
            if (x.disarmed || y.disarmed) continue;
            if (x.calls != y.calls || x.nz != y.nz || x.op != y.op) @out.Add((n, x, y));
        }
        return @out;
    }

    /// <summary>sorted (va, size, name) of every decompiled routine: return address -> routine</summary>
    // rcfire.py:124
    public static Lst<(long va, long size, string name)> _index() {
        Lst<(long va, long size, string name)> @out = [];
        foreach (var ln in read(rcpath.in_project("local/c2decomp/functions.tsv")).Lines().Cut(1)) {
            var p = ln.SplitBy("\t");
            if (p.Count >= 3)
                try {
                    @out.Add((int64(p[0], 16), int64(p[1]), p[2]));
                } catch (Exception e) when (isValue(e)) { }
        }
        @out.Sort();
        return @out;
    }

    /// <summary>who calls a primitive (e.g. Tuple::MakeEa): {prim: {"A &lt; B &lt; C": count}} from the return addresses on the
    /// stack at its entry (the first `depth` stack words that point into a known routine)</summary>
    // rcfire.py:138
    public static (long rc, Dict<string, Dict<string, long>> prims) callers(string text, Lst<string> prims, Lst<string>? flags = null, long depth = 3) {
        var idx = _index();
        Lst<long> vas = new(idx.Select(r => r.va));
        var t = new rctrace.Tracer();
        Dict<string, Dict<string, long>> @out = new(prims.Select(p => (p, new Dict<string, long>())));

        string? who(long a) {
            long pref = a - (t.va(rctrace.PREF_BASE) - rctrace.PREF_BASE);
            long i = bisect_right(vas, pref) - 1;
            if (i >= 0 && idx[i].va <= pref && pref < idx[i].va + idx[i].size) return idx[i].name;
            return null;
        }

        Action<rctrace.Tracer, rctrace.Ctx> mk(string p) => (t_, c) => {
            Lst<string> chain = [];
            try {
                foreach (long k in range(0, 96)) {
                    string? n = who(t.u32(c.esp + 4 * k));
                    if (on(n) && (!on(chain) || chain[-1] != n)) {
                        chain.Add(n!);
                        if (chain.Count >= depth) break;
                    }
                }
            } catch (Exception) { }
            string key = " < ".Join(chain) is { Length: > 0 } s ? s : "?";
            @out[p][key] = @out[p].Get(key, 0) + 1;
        };

        foreach (var p in prims) t.on(p, mk(p));
        var res = t.run(text, on(flags) ? flags : FLAGS);
        return (res.Long("rc"), @out);
    }

    // rcfire.py:176
    public static void main(Lst<string> argv) {
        if (!on(argv) || argv[0] is "-h" or "--help") {
            print(DOC);
            return;
        }
        string f = argv[0]; Lst<string>? flags = null; string? fam = null, vs = null; long mh = 4000; bool all_ = false;
        if (argv.Contains("--prim")) {
            long k = argv.Index("--prim");
            var fl = argv.Contains("--flags") ? argv[argv.Index("--flags") + 1].Words() : null;
            var r = callers(read(f), argv[k + 1].SplitBy(","), fl);
            print("rc", r.rc);
            foreach (var (p, d) in r.prims.Items) {
                print(" ", p, sum(d.Values), "calls");
                foreach (var (key, n) in sorted(d.Items, key: kv => -kv.v)) print(F("     %4d  %s", n, key));
            }
            return;
        }
        long i = 1;
        while (i < argv.Count) {
            string a = argv[i];
            if (a == "--flags") {
                flags = argv[i + 1].Words();
                i += 2;
            } else if (a == "--fam") {
                fam = argv[i + 1];
                i += 2;
            } else if (a == "--max-hits") {
                mh = int64(argv[i + 1]);
                i += 2;
            } else if (a == "--vs") {
                vs = argv[i + 1];
                i += 2;
            } else if (a == "--all") {
                all_ = true;
                i += 1;
            } else throw new SystemExit(1, "unknown argument " + a);
        }
        var ra = fire(read(f), flags, fam, mh);
        if (!on(vs)) {
            show(ra, all_);
            return;
        }
        var rb = fire(read(vs!), flags, fam, mh);
        print(F("A = %s (rc %s), B = %s (rc %s)", f, ra.rc, vs, rb.rc));
        foreach (var (n, x, y) in diff(ra, rb)) {
            string fx = " ".Join(sorted(x.op.Items).Select(kv => F("%s x%d", kv.k, kv.v)));
            string fy = " ".Join(sorted(y.op.Items).Select(kv => F("%s x%d", kv.k, kv.v)));
            print(F("  %-38s A calls %4d nz %4d %-22s | B calls %4d nz %4d %s", n, x.calls, x.nz, fx, y.calls, y.nz, fy));
        }
    }
}
