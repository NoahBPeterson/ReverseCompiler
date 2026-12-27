/// <summary>rcalloc - the compiler's symbol-number timeline for one function: every SymAlloc / SymFree of the running
/// compiler with the pass that asked for it.
///
/// Why: the optimizer orders the operands of commutative operations (scalar chains and SSE intrinsics) by a key whose
/// tie-break is a hash of SYMBOL NUMBERS (rcchain, rc_passes.md section 8). A number is a slot in a pool of 32 that
/// its class took when the pool was created, and freed register-class temporaries are handed out again, so a number
/// says how many symbols of which class were asked for before - by the reader, by each inline expansion, by each
/// optimizer pass. This tool records that history, so an operand-order difference can be traced to the allocation
/// that would have to move.
///
///   rcalloc ADDR|- [--src FILE] [--flags "..."] [--fn S] sum            events per pass and class, pools
///   rcalloc ADDR ... who N [N ...]                                       who asked for these symbol numbers, when
///   rcalloc ADDR ... range LO HI                                         the allocations of a number range
/// Records are cached in runs/alloc/ (key: flags + source).</summary>
public static partial class rcalloc {
    const string DOC = """
        rcalloc - the compiler's symbol-number timeline for one function: every SymAlloc / SymFree of the running
        compiler with the pass that asked for it.

        Why: the optimizer orders the operands of commutative operations (scalar chains and SSE intrinsics) by a key whose
        tie-break is a hash of SYMBOL NUMBERS (rcchain, rc_passes.md section 8). A number is a slot in a pool of 32 that
        its class took when the pool was created, and freed register-class temporaries are handed out again, so a number
        says how many symbols of which class were asked for before - by the reader, by each inline expansion, by each
        optimizer pass. This tool records that history, so an operand-order difference can be traced to the allocation
        that would have to move.

          rcalloc ADDR|- [--src FILE] [--flags "..."] [--fn S] sum            events per pass and class, pools
          rcalloc ADDR ... who N [N ...]                                       who asked for these symbol numbers, when
          rcalloc ADDR ... range LO HI                                         the allocations of a number range
        Records are cached in runs/alloc/ (key: flags + source).

        """;
    public static readonly string CACHE = rcpath.in_project("runs/alloc");
    /// <summary>passes whose entry and exit bracket the allocations (innermost wins); 0x.. = names that are not unique</summary>
    public static readonly Lst<string> PASSES = ["ReadFunction", "InlineInlinee", "GlobalOptimize", "0x10065b40", "0x1008b970", "OptFuncExpr",
        "GoptSingleUseCopyProp", "GoptReverseCopyProp", "GoptCanonicalize", "HshBuildTable", "GoptRebuildSdsu",
        "GoptDeadStores", "GoptLocalCopyPropagation", "Vectorize_Finish", "Lower", "Peeps", "NColor", "Schedule",
        "LateGlobalOptimize", "dop2_PreLowerGlobalOpts", "dop2_InitialOptsAndSetup"];
    public static readonly Dict<string, string> ALIAS = new([("0x10065b40", "SsaOptimize"), ("0x1008b970", "SsaOptimize2")]);

    /// <summary>one recorded compile: events (group, "A" SymAlloc or "F" SymFree, class, number, pass, inline ordinal), the function name of a group, the symbol name of an event</summary>
    public sealed class Recording {
        public long rc; public Lst<(long g, string k, long cls, long num, long ph, long n)> ev = [];
        public Dict<string, string> names = new(), nm = new(); public string err = "";
        public Obj json() => new([("rc", rc), ("ev", Val.Of(new Lst<Val>(ev.Select(e => (Val)new Tup(e.g, e.k, e.cls, e.num, e.ph, e.n))))),
            ("names", Val.Of(new Obj(names.Items.Select(q => (q.k, (Val)q.v))))), ("nm", Val.Of(new Obj(nm.Items.Select(q => (q.k, (Val)q.v))))), ("err", err)]);
        public static Recording of(Obj d) => new() {
            rc = d.Long("rc", 0), ev = new(d.List("ev").Select(e => ((long)e[0], (string)e[1], (long)e[2], (long)e[3], (long)e[4], (long)e[5]))),
            names = new(d.Sub("names").Items.Select(q => (q.k, (string)q.v))), nm = d.Has("nm") ? new(d.Sub("nm").Items.Select(q => (q.k, (string)q.v))) : new(), err = d.StrOr("err") ?? "" };
    }

    // rcalloc.py:33
    public static Recording record(string src, Lst<string> flags, long timeout = 1800) {
        var t = new rctrace.Tracer();
        Lst<(long, string, long, long, long, long)> ev = []; Dict<long, string> names = new();
        Dict<long, Lst<(long, long)>> stack = new(); Dict<long, long> group = new(); long seq = 0; Dict<long, long> inl = new();
        Dict<long, Lst<(long, long)>> pend = new(); Dict<long, string> symname = new();     // symbols whose name is read when their pass ends; event index -> name

        void flush(long tid) {
            foreach (var (i, sp) in pend.Pop(tid, []))
                try {
                    long fe = t.u32(sp + 4);
                    if (fe != 0) {
                        string x = t.cstr(t.u32(fe + 4), 120);
                        if (on(x) && x.All(ch => 32 < ch && ch < 127)) symname[i] = x;
                    }
                } catch (MemoryError) {
                }
        }

        string fname() {
            try {
                long f = t.u32(t.tls() + 0xdccc);
                return t.cstr(t.u32(t.u32(f) + 4), 300);
            } catch (Exception) {
                return "?";
            }
        }

        (Func<rctrace.Tracer, rctrace.Ctx, Val>, Action<rctrace.Tracer, rctrace.Ctx, Val>) mk(string name, long idx) {
            Val enter(rctrace.Tracer t_, rctrace.Ctx c) {
                var st = stack.SetDefault(t.tid, () => []);
                if (name == "ReadFunction" && !st.Any(x => x.Item1 == 0)) {
                    seq += 1;
                    group[t.tid] = seq;
                    inl[t.tid] = 0;
                }
                long n = 0;
                if (name == "InlineInlinee") {
                    inl[t.tid] = inl.Get(t.tid, 0) + 1;
                    n = inl[t.tid];
                }
                st.Add((idx, n));
                return st.Count;
            }

            void leave(rctrace.Tracer t_, rctrace.Ctx c, Val saved) {
                var st = stack.Get(t.tid) ?? [];
                while (st.Count >= (on(saved) ? (long)saved : 1)) st.Pop();
                if (pend.Has(t.tid)) flush(t.tid);
                if (name == "ReadFunction" && !st.Any(x => x.Item1 == 0)) names[group.Get(t.tid, 0)] = fname();
            }
            return (enter, leave);
        }

        foreach (var (i, nm) in enumerate(PASSES))
            try {
                var (e, l) = mk(nm, i);
                if (nm.StartsWith("0x")) t.on(int64(nm, 16), enter: e, leave: l);
                else t.on(nm, enter: e, leave: l);
            } catch (Exception x) when (x is not SystemExit) {    // a name this build does not have
                warn(F("no hook %s: %s", nm, x.Message));
            }

        Val a_enter(rctrace.Tracer t_, rctrace.Ctx c) => c.ecx & 0xff;

        void a_leave(rctrace.Tracer t_, rctrace.Ctx c, Val saved) {
            long cls = (long)saved, num;
            try {
                num = t.u32(c.eax + 0x20);
            } catch (MemoryError) {
                return;
            }
            var st = stack.Get(t.tid) ?? [];
            long ph = on(st) ? st[-1].Item1 : -1;
            long n = 0;
            foreach (var (idx, k) in reversed(st))
                if (k != 0) {
                    n = k;
                    break;
                }
            if (on(st) && cls is 4 or 5 or 7)            // named symbols (locals, parameters, globals): name read at pass end
                pend.SetDefault(t.tid, () => []).Add((ev.Count, c.eax));
            ev.Add((group.Get(t.tid, 0), "A", cls, num, ph, n));
        }

        Val f_enter(rctrace.Tracer t_, rctrace.Ctx c) {
            Bytes b;
            try {
                b = t.mem(c.ecx, 0x24);
            } catch (MemoryError) {
                return default;
            }
            var st = stack.Get(t.tid) ?? [];
            ev.Add((group.Get(t.tid, 0), "F", b[8], b.U32(0x20), on(st) ? st[-1].Item1 : -1, 0));
            return default;
        }

        t.on("SymAlloc", enter: a_enter, leave: a_leave);
        t.on("SymFree", enter: f_enter);
        var r = t.run(src, flags, timeout: timeout);
        foreach (long tid in list(pend)) flush(tid);
        long rc = r.Long("rc", 0);
        return new() { rc = rc, ev = ev, names = new(names.Items.Select(q => (str(q.k), q.v))),
            nm = new(symname.Items.Select(q => (str(q.k), q.v))),
            err = rc != 0 ? (r.StrOr("err") ?? r.StrOr("out") ?? "").Cut(-400) : "" };
    }

    /// <summary>-> (name, events of that function [(kind, class, number, pass, inline ordinal)], whole record)</summary>
    // rcalloc.py:127
    public static (string? name, Lst<(string k, long cls, long num, long ph, long n)> ev, Recording d) records(string src, Lst<string> flags, string? fn = null, bool fresh = false) {
        Directory.CreateDirectory(CACHE);
        string h = sha1("a3 " + " ".Join(flags) + "\0" + src).Cut(null, 16);
        string f = path(CACHE, h + ".json");
        Recording d;
        if (File.Exists(f) && !fresh) d = Recording.of(Json.obj(f));
        else {
            d = record(src, flags);
            save(f, Json.dumps(d.json()));
        }
        Dict<long, Lst<(string k, long cls, long num, long ph, long n)>> by = new();
        foreach (var (g_, k, cls, num, ph, n) in d.ev) by.SetDefault(g_, () => []).Add((k, cls, num, ph, n));
        if (!on(by)) return (null, [], d);
        long? g;
        if (on(fn)) {
            Lst<long> gs = new(by.Where(x => d.names.Get(str(x), "").Contains(fn)));
            g = on(gs) ? max(gs, key: x => (long)by[x].Count) : null;
        } else g = max(by, key: x => (long)by[x].Count);
        return g is long q ? (d.names.Get(str(q), "?"), by[q], d) : (null, [], d);
    }

    /// <summary>records() plus the names of the reader's / inliner's symbols -> (name, events, [name or None per event], d)</summary>
    // rcalloc.py:150
    public static (string? name, Lst<(string k, long cls, long num, long ph, long n)> ev, Lst<string?> nm, Recording d) records_named(string src, Lst<string> flags, string? fn = null, bool fresh = false) {
        var (name, ev, d) = records(src, flags, fn, fresh);
        if (name is null) return (null, [], [], d);
        long? g0 = null;
        foreach (var (g, v) in d.names.Items)
            if (v == name && count(d.ev, e => e.g == int64(g)) == ev.Count) {
                g0 = int64(g);
                break;
            }
        Lst<string?> @out = new(enumerate(d.ev).Where(q => q.x.g == g0).Select(q => d.nm.Get(str(q.i))));
        return (name, ev, @out, d);
    }

    // rcalloc.py:162
    public static string pname(long i) {
        if (i < 0) return "-";
        return ALIAS.Get(PASSES[i], PASSES[i]);
    }

    /// <summary>{number: (event index, class, pass, inline ordinal)} of the FIRST allocation of each number</summary>
    // rcalloc.py:168
    public static Dict<long, (long i, long cls, long ph, long n)> first_alloc(Lst<(string k, long cls, long num, long ph, long n)> ev) {
        Dict<long, (long, long, long, long)> @out = new();
        foreach (var (i, (k, cls, num, ph, n)) in enumerate(ev))
            if (k == "A" && !@out.Has(num)) @out[num] = (i, cls, ph, n);
        return @out;
    }

    // rcalloc.py:177
    public static void summary(Lst<(string k, long cls, long num, long ph, long n)> ev) {
        Dict<(string, long), long> cnt = new(), re_ = new(); Dict<long, Lst<long>> pools = new();
        Set<long> seen = [];
        foreach (var (k, cls, num, ph, n) in ev) {
            if (k != "A") continue;
            var key = (pname(ph), cls);
            if (seen.Has(num)) re_[key] = re_.Get(key, 0) + 1;
            else {
                cnt[key] = cnt.Get(key, 0) + 1;
                seen.Add(num);
                pools.SetDefault(cls, () => []).Add(num & ~31L);
            }
        }
        print(F("  %-26s %5s %9s %9s", "pass", "class", "new", "reused"));
        foreach (var key in sorted(set(cnt) | set(re_))) print(F("  %-26s %5d %9d %9d", key.Item1, key.Item2, cnt.Get(key, 0), re_.Get(key, 0)));
        foreach (long cls in sorted(pools)) {
            Lst<long> b = [];
            foreach (long x in pools[cls])
                if (!on(b) || b[-1] != x) b.Add(x);
            print(F("  class %d: %d pools, numbers %d..%d", cls, b.Count, min(b), max(b) + 31));
        }
    }

    // rcalloc.py:201
    public static void main(Lst<string> argv) {
        if (argv.Count < 2) {
            print(DOC);
            throw new SystemExit(2);
        }
        string addr = argv[0]; string? src = null; Lst<string>? flags = null; string? fn = null; bool fresh = false;
        Lst<string> rest = []; long i = 1;
        while (i < argv.Count) {
            string a = argv[i];
            if (a == "--src") {
                src = read(argv[i + 1]); i += 1;
            } else if (a == "--flags") {
                flags = argv[i + 1].Words(); i += 1;
            } else if (a == "--fn") {
                fn = argv[i + 1]; i += 1;
            } else if (a == "--fresh") fresh = true;
            else rest.Add(a);
            i += 1;
        }
        if (addr != "-") {
            var (dsrc, dfl) = rcwhy.draft_of("0x" + x(int64(addr, 16)));
            (src, flags) = (on(src) ? src : dsrc, on(flags) ? flags : dfl);
        }
        flags = on(flags) ? flags : ["/O2"];
        var (name, ev, d) = records(src!, flags!, fn, fresh);
        if (d.rc != 0) print("compile failed:", d.err);
        print(F("function %s: %d events (%d in the whole file)", (on(name) ? name! : "?").Cut(null, 90), ev.Count, d.ev.Count));
        string cmd = on(rest) ? rest[0] : "sum";
        if (cmd == "sum") summary(ev);
        else if (cmd == "who") {
            foreach (string s in rest.Cut(1)) {
                long n = int64(s);
                var hits = enumerate(ev).Where(q => q.x.num == n).ToLst();
                string text = "; ".Join(hits.Cut(null, 6).Select(q => F("#%d %s cls %d %s%s", q.i, q.x.k, q.x.cls, pname(q.x.ph), q.x.n != 0 ? F(" inline %d", q.x.n) : "")));
                print(F("  %d: %s", n, on(text) ? text : "never"));
            }
        } else if (cmd == "range") {
            long lo = int64(rest[1]), hi = int64(rest[2]);
            var fa = first_alloc(ev);
            foreach (long n in range(lo, hi + 1))
                if (fa.TryGet(n, out var q)) print(F("  %d: #%d cls %d %s%s", n, q.i, q.cls, pname(q.ph), q.n != 0 ? F(" inline %d", q.n) : ""));
        }
    }
}
