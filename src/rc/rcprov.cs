/// <summary>rcprov: the provenance record.  For every emitted instruction of a compiled source: which routines of the real
/// compiler created its tuple and rewrote it, in order.  This is the forward walk of the compiler's decision tree for
/// one source; collected over many sources it is the backward index  emitted form &lt;- derivation chains.
///
/// How (own tracer, no third-party code):
///   - enter / leave hooks on the optimizer, lowering and peephole routines (rcfire.names) keep a routine stack per
///     thread; a routine that got an instruction tuple in ecx or edx is checked at its return: opcode changed ->
///     event "op" by that routine (inner routines report first, so the innermost holder of the tuple gets it);
///   - enter hooks on the list primitives (Tuple::InsertBefore, Remove, ReplaceSrc, AppendSrc, SwapSrcs ...) give an
///     event with the innermost active routine;
///   - the instruction list is read (rcil) at pass boundaries: a tuple first seen there, or an opcode change no
///     routine reported, is charged to the pass ("in:PASS");
///   - the list at EncEmitFunc:enter is the emitted function; each of its tuples gets its chain.
///
///     var rec = record(text, flags)  ->  rec.funcs[decorated name].final: (line text, chain items) per instruction
///     chain item: "first GlobalOptimize:enter op_52d" | "BuildAddr 52d>114" | "AppendSrc@BuildAddr" | "in:Peeps 29e>114"
///
/// CLI:  rcprov FILE.cpp [--flags "..."] [--name SUBSTR] [--prims] [--stack N] [--json OUT]
///       rcprov batch SAMPLE [--limit N] [--part K/N]   true sources of a sample -> runs/prov/&lt;addr>.json
///       rcprov agg OUT.json [OUT2.json ...]      emitted form &lt;- chains, with counts
///       rcprov diff ADDR --bench NAME            true source against the reader's best candidate of a benchmark
///                                                run (runs/rcbench_NAME.jsonl): which routine went the other way
///       rcprov census SAMPLE --bench NAME [--limit N]   the same for every non-exact function -> runs/provdiff
///       rcprov table NAME                        the census as a table: routines on one side only, derivations</summary>
public static partial class rcprov {
    const string DOC = """
        rcprov: the provenance record.  For every emitted instruction of a compiled source: which routines of the real
        compiler created its tuple and rewrote it, in order.  This is the forward walk of the compiler's decision tree for
        one source; collected over many sources it is the backward index  emitted form <- derivation chains.

        How (own tracer, no third-party code):
          - enter / leave hooks on the optimizer, lowering and peephole routines (rcfire.names) keep a routine stack per
            thread; a routine that got an instruction tuple in ecx or edx is checked at its return: opcode changed ->
            event "op" by that routine (inner routines report first, so the innermost holder of the tuple gets it);
          - enter hooks on the list primitives (Tuple::InsertBefore, Remove, ReplaceSrc, AppendSrc, SwapSrcs ...) give an
            event with the innermost active routine;
          - the instruction list is read (rcil) at pass boundaries: a tuple first seen there, or an opcode change no
            routine reported, is charged to the pass ("in:PASS");
          - the list at EncEmitFunc:enter is the emitted function; each of its tuples gets its chain.

            rec = record(text, flags)  ->  {"rc", "funcs": {decorated name: {"final": [(line text, [chain items])], ...}}}
            chain item: "first GlobalOptimize:enter op_52d" | "BuildAddr 52d>114" | "AppendSrc@BuildAddr" | "in:Peeps 29e>114"

        CLI:  rcprov FILE.cpp [--flags "..."] [--name SUBSTR] [--prims] [--stack N] [--json OUT]
              rcprov batch SAMPLE [--limit N] [--part K/N]   true sources of a sample -> runs/prov/<addr>.json
              rcprov agg OUT.json [OUT2.json ...]      emitted form <- chains, with counts
              rcprov diff ADDR --bench NAME            true source against the reader's best candidate of a benchmark
                                                          run (runs/rcbench_NAME.jsonl): which routine went the other way
              rcprov census SAMPLE --bench NAME [--limit N]   the same for every non-exact function -> runs/provdiff
              rcprov table NAME                        the census as a table: routines on one side only, derivations
        (Git Bash: prefix MSYS_NO_PATHCONV=1 when --flags is given.)

        """;
    public static readonly Lst<string> PASSES = ["GlobalOptimize", "AddrModes", "Lower", "Peeps", "Globregs", "NColor", "LoFinalLower",
        "LateGlobalOptimize", "Schedule", "LoFinalRunAtEnd"];
    public static readonly Lst<string> MUT = ["Free", "FreeList", "Unlink", "InsertBefore", "InsertAfter", "Remove", "RemoveEx", "Replace", "MoveAfter", "MoveBefore", "ReplaceSrc",
        "ReplaceDst", "ReplaceSrcMemOpt", "ReplaceDstMemOpt", "ReplaceAndUnlinkSrc", "ReplaceAndUnlinkDst", "SwapSrcs",
        "AppendSrc", "AppendDst", "PrependSrc", "PrependDst", "InsertSrc1", "InsertSrc2", "RemoveSrc", "RemoveDst",
        "InvertCBranch", "ReverseCBranch", "ChangeMbOpToOp", "ChangeToCall", "TransferSrcs", "TransferDsts"];
    public static readonly Set<long> INSTR = [0xc, 0xe, 0xf, 0x10, 0x11, 0x12, 0x13];
    public static readonly Lst<string> FLAGS = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"];
    /// <summary>> 0: a rewriting routine is shown with that many of its callers (--stack N)</summary>
    public static long STACK = 0;

    /// <summary>the record of a function: its emitted lines, each with its chain, the number of events, how often each event occurred (missing in old files)</summary>
    public sealed class Fr {
        public Lst<(string line, Lst<string> chain)> final = []; public long events; public Dict<string, long>? profile;
        public Obj json() => new([("final", Val.Of(final)), ("events", events), ("profile", Val.Of(profile))]);
        /// <summary>the same out of a file</summary>
        public static Fr of(Val v) {
            var d = v.As<Obj>()!;
            return new() {
                final = new(d.List("final").Select(q => ((string)q[0], rcprint.texts(q[1])))), events = d.Long("events", 0),
                profile = d.Get("profile").As<Obj>() is { } p ? new(p.Items.Select(q => (q.k, (long)q.v))) : null
            };
        }
    }
    /// <summary>what record gives: the compiler's return code and output, number of armed routines and of hits, the functions by decorated name</summary>
    public sealed class Rec {
        public Val rc, @out; public long armed, hits; public Dict<string, Fr> funcs = new();
        public Obj json() => new([("rc", rc), ("out", @out), ("armed", armed), ("hits", hits), ("funcs", Val.Of(new Obj(funcs.Items.Select(q => (q.k, Val.Of(q.v.json()))))))]);
    }
    /// <summary>an event of a tuple p: kind "op": opcode from -> to, by who; kind "mut": list primitive what, called by who</summary>
    readonly record struct Ev(long seq, string kind, long p, long from, long to, string what, string who) {
        public string text => kind == "op" ? F("%s %03x>%03x", who, from, to) : $"{what}@{who}";
    }
    /// <summary>what is kept of a function while it is compiled</summary>
    sealed class State {
        public Lst<Ev> ev = []; public Dict<long, long> cur = new(), gs = new(); public Dict<long, Lst<(long, string, long)>> first = new();
        public Lst<rcil.Row>? final; public Lst<string>? lines; public Set<long> removed = [], prev = []; public long prev_seq;
    }

    static (Lst<long>, Lst<(long va, long size, string name)>)? _FN;

    /// <summary>name of the compiler routine whose code contains image address va (decompile index); hex when unknown</summary>
    // rcprov.py:53
    public static string caller(long va) {
        if (_FN is null) {
            Lst<(long va, long size, string name)> rows = [];
            foreach (var ln in lines(rcpath.in_project("local/c2decomp/functions.tsv")).Skip(1)) {
                var q = ln.SplitBy("\t");
                try {
                    rows.Add((int64(q[0], 16), int64(q[1]), q[2]));
                } catch (Exception e) when (e is ValueError or IndexError) { }
            }
            rows.Sort();
            _FN = (new(rows.Select(r => r.va)), rows);
        }
        var (at, R) = _FN.Value;
        long i = bisect_right(at, va) - 1;
        if (i >= 0 && va < R[i].va + R[i].size) return R[i].name;
        return x(va);
    }

    // rcprov.py:72
    public static Rec record(string text, Lst<string>? flags = null, string? fam = null, long max_hits = 6000, bool prims = true) {
        var t = new rctrace.Tracer();
        var il = new rcil.IL(t);
        Dict<long, Lst<string>> S = new(); Dict<string, State> @out = new(); long seq = 0; Dict<long, (long, string)> last = new();

        (long, string) fname() {
            try {
                long f = t.u32(t.tls() + 0xdccc);
                return (f, t.cstr(t.u32(t.u32(f) + 4), 400));
            } catch (MemoryError) {
                return (0, "");
            }
        }

        State rec() {
            var (_, nm) = fname();
            return @out.SetDefault(nm, () => new());
        }

        long? op_of(long a) {
            if (a < 0x10000) return null;
            Bytes b;
            try {
                b = t.mem(a + 8, 6);
            } catch (MemoryError) {
                return null;
            }
            long op = b.U32(0);
            return (b[5] & 1) != 0 && INSTR.Has(b[4]) && op < 0x1000 ? op : null;
        }

        void ev(State r, string kind, long p, long from, long to, string what, string who) {
            seq += 1;
            r.ev.Add(new(seq, kind, p, from, to, what, who));
        }

        Counter<string> hits = new();
        Set<string> acted = [];

        (Func<rctrace.Tracer, rctrace.Ctx, Val>, Action<rctrace.Tracer, rctrace.Ctx, Val>) mk(string n) {
            Val enter(rctrace.Tracer t_, rctrace.Ctx c) {
                var stk = S.SetDefault(t.tid, () => []);
                hits[n] += 1;
                if (hits[n] > max_hits && !acted.Has(n))
                    try {
                        t.disarm(n);
                    } catch (Exception) { }
                Lst<long> held = [];
                foreach (var p in new[] { c.ecx, c.edx })
                    if (op_of(p) is long o) {
                        var r = rec();
                        if (r.cur.Has(p) && r.cur[p] != o)              // changed while nobody held it
                            ev(r, "op", p, r.cur[p], o, "", "?" + (on(stk) ? " < ".Join(stk.Step(null, null, -1).Cut(null, max(1, STACK))) : ""));
                        r.cur[p] = o;
                        held.Add(p);
                    }
                stk.Add(n);
                return Val.Of(held);
            }

            void leave(rctrace.Tracer t_, rctrace.Ctx c, Val held) {
                var stk = S.SetDefault(t.tid, () => []);
                while (on(stk))
                    if (stk.Pop() == n) break;
                foreach (var p in held.As<Lst<long>>() ?? []) {
                    if (op_of(p) is not long now) continue;
                    var r = rec();
                    if (r.cur.Get(p, now) != now) {
                        string who = STACK == 0 ? n : " < ".Join((Lst<string>)[n] + stk.Step(null, null, -1).Cut(null, STACK));
                        ev(r, "op", p, r.cur[p], now, "", who);
                        acted.Add(n);
                    }
                    r.cur[p] = now;
                }
            }
            return (enter, leave);
        }

        Action<rctrace.Tracer, rctrace.Ctx> mkmut(string @short) => (t_, c) => {
            var stk = S.Get(t.tid) ?? [];
            var r = rec();
            long p = c.ecx;
            if (@short is "Free" or "FreeList") {                 // the address may come back as another tuple
                r.cur.Pop(p, 0);
                r.removed.Discard(p);
                r.gs[p] = seq + 1;
                return;
            }
            if (@short is "Remove" or "RemoveEx" or "Unlink") r.removed.Add(p);
            else if (@short is "InsertBefore" or "InsertAfter") {
                if (r.removed.Has(p)) r.removed.Discard(p);       // a move: same tuple
                else if (!r.prev.Has(p)) {
                    r.cur.Pop(p, 0);                              // enters the list: a new tuple starts here
                    r.gs[p] = seq + 1;
                }
            }
            string who;
            if (on(stk)) who = stk[-1];
            else                                                  // no armed routine on the stack: the primitive's caller
                try {                                             // by its return address ("~" marks this kind of name)
                    who = "~" + caller(t.u32(c.esp) - t.delta);
                } catch (Exception) {
                    who = "";
                }
            ev(r, "mut", p, 0, 0, @short, who);
            if (on(stk)) acted.Add(stk[-1]);
        };

        Action<rctrace.Tracer, rctrace.Ctx, Val> snap(string point, bool final = false) => (t_, c, saved) => {
            var (f, nm) = fname();
            if (!last.TryGet(t.tid, out var l) || l != (f, nm)) {
                last[t.tid] = (f, nm);
                il.reset();
            }
            Lst<rcil.Row> rows;
            try {
                rows = il.read(f);
            } catch (MemoryError) {
                return;
            }
            var r = rec();
            Set<long> now = [];
            foreach (var row in rows) {
                if ((row.fl & 1) == 0) continue;
                var (p, o) = (row.p!.Value, row.op);
                now.Add(p);
                if (!r.prev.Has(p) && r.gs.Get(p, -1) <= r.prev_seq) {
                    r.gs[p] = r.prev_seq + 1;                     // appeared in this pass, no insert seen
                    r.cur.Pop(p, 0);
                }
                seq += 1;
                r.first.SetDefault(p, () => []).Add((seq, point, o));
                if (r.cur.Has(p) && r.cur[p] != o) ev(r, "op", p, r.cur[p], o, "", "in:" + point.SplitBy(":")[0]);
                r.cur[p] = o;
            }
            (r.prev, r.prev_seq) = (now, seq);
            if (final) {
                r.final = rows;
                r.lines = il.text(rows);
            }
        };

        long armed = 0;
        foreach (var n in rcfire.names(fam)) {
            if (PASSES.Contains(n) || n == "EncEmitFunc") continue;
            try {
                var (e, lv) = mk(n);
                t.on(n, enter: e, leave: lv);
                armed += 1;
            } catch (Exception) { }
        }
        if (prims)
            foreach (var m in MUT)
                try {
                    t.on("Tuple::" + m, enter: mkmut(m));
                } catch (Exception) { }
        Action<rctrace.Tracer, rctrace.Ctx> first(Action<rctrace.Tracer, rctrace.Ctx, Val> h) => (t_, c) => h(t_, c, default);
        t.on("GlobalOptimize", enter: first(snap("GlobalOptimize:enter")), leave: snap("GlobalOptimize:leave"));
        foreach (var pn in PASSES.Cut(1)) {
            var (e, lv) = mk(pn);
            t.on(pn, enter: e, leave: lv);
            t.on(pn, enter: (t_, c) => 1, leave: snap(pn + ":leave"));
        }
        t.on("EncEmitFunc", enter: first(snap("EncEmitFunc:enter", final: true)));
        var res = t.run(text, on(flags) ? flags! : FLAGS);
        Dict<string, Fr> funcs = new();
        foreach (var (nm, r) in @out.Items) {
            if (!on(r.final)) continue;
            Dict<long, Lst<Ev>> by_p = new(() => []);
            foreach (var e in r.ev) by_p[e.p].Add(e);
            Lst<string> ilines = new(r.lines!.Where(ln => ln.StartsWith("  ") && !ln.StartsWith("  -- ")));
            Lst<rcil.Row> irows = new(r.final!.Where(row => (row.fl & 1) != 0));
            Lst<(string, Lst<string>)> fin = [];
            foreach (var (row, ln) in zip(irows, ilines)) {
                long p = row.p!.Value;
                long g0 = r.gs.Get(p, 0);
                Lst<(long seq, string item)> chain = []; (long seq, long op)? f0 = null;
                foreach (var (s0, point, o) in r.first.Get(p) ?? [])
                    if (s0 >= g0) {
                        f0 = (s0, o);
                        chain.Add((s0, F("first %s op_%03x", point, o)));
                        break;
                    }
                // opcode changes before the first sighting count only while they lead to the opcode seen there
                // (a tuple address is reused: an older tuple's changes must not be charged to this one)
                var evs = by_p.Get(p) ?? [];
                var pre = sorted(evs.Where(e => e.kind == "op" && e.seq >= g0 && f0 is not null && e.seq < f0.Value.seq), e => e.seq, reverse: true);
                var (want, cut) = (f0?.op, g0);
                foreach (var e in pre) {
                    if (e.to != want) {
                        cut = e.seq + 1;
                        break;
                    }
                    want = e.from;
                }
                foreach (var e in evs) {
                    if (e.seq < cut) continue;
                    chain.Add((e.seq, e.text));
                }
                chain.Sort();
                fin.Add((ln.Strip(), new(chain.Select(c => c.item))));
            }
            Counter<string> prof = new();
            foreach (var e in r.ev) prof[e.text] += 1;
            funcs[nm] = new() { final = fin, events = r.ev.Count, profile = prof };
        }
        return new() { rc = res.Get("rc"), @out = res.Get("out"), armed = armed, hits = sum(hits.Values), funcs = funcs };
    }

    static readonly Rx NUM = re.compile(@"-?\d+");
    /// <summary>emitted form of an rcil text line: opcode + operand shapes (register r, memory m, constant sign)</summary>
    // rcprov.py:277
    public static string form(string line) {
        string ln = line.SplitBy("    ; line")[0];
        var (op, _, rest) = ln.Partition(" ");

        static string shape(string x) {
            x = x.Strip();
            if (!on(x)) return "";
            if (x.StartsWith('#')) {
                string v = x.Cut(1);
                return v == "0" ? "#0" : v.StartsWith('-') ? "#-" : "#+";
            }
            if (x.StartsWith("lea[")) {
                string inner = x.Cut(4, x.Index("]"));
                return "lea[" + "+".Join(inner.SplitBy("+").Where(q => on(q)).Select(q => NUM.fullmatch(q) is not null ? "C" : q.Contains('*') ? "r*" : "r")) + "]";
            }
            if (x.StartsWith('[')) return "m";
            if (x.StartsWith('@')) return "@";
            return "r";
        }
        var (d, _, s) = rest.Partition("<-");
        return F("%s %s <- %s", op, ",".Join(d.SplitBy(", ").Where(q => on(q.Strip())).Select(shape)), ",".Join(s.SplitBy(", ").Where(q => on(q.Strip())).Select(shape)));
    }

    // rcprov.py:303
    public static Lst<string> brief(Lst<string> chain, bool prims = false) {
        Lst<string> @out = [];
        foreach (var c0 in chain) {
            string c = c0;
            if (c.Contains('@') && !prims) continue;
            if (c.StartsWith("first ")) c = "first:" + c.Words()[1].SplitBy(":")[0] + " " + c.Words()[2];
            if (!on(@out) || @out[-1] != c) @out.Add(c);
        }
        return @out;
    }

    static Lst<string> nowarn(Lst<string> flags) => [.. flags.Where(x => x != "/w"), "/w"];
    static void keep(string p, string addr, string name, Rec r) =>
        save(p, Json.dumps(new Obj([("addr", addr), ("name", name), ("hits", r.hits), ("funcs", Val.Of(new Obj([(name, Val.Of(r.funcs[name].json()))])))])));

    /// <summary>provenance of the TRUE sources of a sample (compiler input only; nothing of the reader is involved):
    /// runs/prov/&lt;addr>.json, one per function with a verified text</summary>
    // rcprov.py:315
    public static long batch(string sample, long? limit = null, (long k, long n)? part = null) {
        string @out = rcpath.in_project("runs/prov");
        Directory.CreateDirectory(@out);
        var addrs = rcbench.sample(sample);
        if (part is not null) addrs = addrs.Step(part.Value.k, null, part.Value.n);
        long done = 0;
        foreach (var a in addrs) {
            string f = $"{@out}/{a}.json";
            if (File.Exists(f)) continue;
            if (limit is not null && done >= limit) break;
            double t0 = time();
            var v = Val.Of(rctruth.verified(a)).As<Obj>();
            if (!on(v)) {
                print(a, "no verified text");
                flush();
                continue;
            }
            Rec r;
            try {
                r = record(v!.Str("text"), nowarn(rcprint.texts(v["flags"])));
            } catch (Exception e) {
                print(a, "error", str(e).Cut(0, 120));
                flush();
                continue;
            }
            var fr = r.funcs.Get(v.Str("name"));
            if (fr is null) {
                print(a, F("target not in the record (rc %s)", r.rc));
                flush();
                continue;
            }
            keep(f, a, v.Str("name"), r);
            done += 1;
            print(a, F("%d instructions, %d hits, %.1f s", fr.final.Count, r.hits, time() - t0));
            flush();
        }
        return done;
    }

    static readonly Rx PHYS = re.compile(@"[^\s,\[\]+*]+=([a-z0-9]+)"), AT = re.compile(@"@[0-9a-f]+"), WS = re.compile(@"\s+");
    /// <summary>an rcil line as assembler-like text: physical registers, no symbol names, no build addresses</summary>
    // rcprov.py:354
    public static string asm_key(string line) {
        string ln = line.SplitBy("    ; line")[0];
        ln = PHYS.sub(@"\1", ln);
        ln = AT.sub("@", ln);
        return WS.sub(" ", ln).Strip();
    }

    /// <summary>a chain without the in-place opcodes: where the tuple came from and who touched it</summary>
    // rcprov.py:362
    public static string sig(Lst<string> chain) {
        Lst<string> @out = [];
        foreach (var c in brief(chain)) {
            var w = c.Words();
            string x = w[0] + (w[0].StartsWith("first:") ? " " + w[1] : "");
            if (!on(@out) || @out[-1] != x) @out.Add(x);
        }
        return " | ".Join(@out);
    }

    /// <summary>the reader's best candidate of a benchmark run: (text, flags, rows)</summary>
    // rcprov.py:373
    public static Tup? candidate(string addr, string bench) {
        Obj? row = null;
        foreach (var ln in lines(rcpath.in_project($"runs/rcbench_{bench}.jsonl")))
            if (on(ln.Strip()) && Json.loads(ln).As<Obj>() is { } q && q.Str("addr") == addr) row = q;
        if (row is null || row.Get("status") != "ok") return null;
        var best = row["best_opts"];
        Obj opts = new((best.IsStr ? Json.loads((string)best) : best).As<Obj>()!.Items);
        if (opts.Has("flip")) opts["flip"] = Val.Of(new Lst<Val>(opts.List("flip").Select(f => (Val)new Tup([.. f.As<Lst<Val>>()!]))));
        var (text, _) = rcdec.decompile(addr, opts);
        return new Tup(text, Val.Of(row.Str("flags").Words()), row.Get("best_rows"));
    }

    /// <summary>true source against the reader's candidate, per emitted instruction: the same form with another register
    /// (the allocator's choice), or another derivation (which routine went the other way)</summary>
    // rcprov.py:390
    public static Obj diff(string addr, string bench) {
        Obj err(string s) => new([("addr", addr), ("err", s)]);
        string tf = rcpath.in_project($"runs/prov/{addr}.json");
        Fr? frt = null;
        if (File.Exists(tf)) frt = Fr.of(Json.obj(tf).Sub("funcs").Values.First());
        if (frt?.profile is null) {
            var v = Val.Of(rctruth.verified(addr)).As<Obj>();
            if (!on(v)) return err("no verified text");
            string name = v!.Str("name");
            var r0 = record(v.Str("text"), nowarn(rcprint.texts(v["flags"])));
            if (!r0.funcs.Has(name)) return err("truth: target not recorded");
            frt = r0.funcs[name];
            Directory.CreateDirectory(Path.GetDirectoryName(tf)!);
            keep(tf, addr, name, r0);
        }
        var cand = candidate(addr, bench);
        if (cand is null) return err("no candidate");
        var r = record((string)cand[0], nowarn(rcprint.texts(cand[1])));
        if (!on(r.funcs)) return err(F("candidate: nothing recorded (rc %s)", r.rc));
        var frc = max(r.funcs.Values, fr => fr.final.Count);
        var (T, TP, C, CP) = (frt.final, frt.profile!, frc.final, frc.profile!);
        Lst<string> fT = new(T.Select(q => form(q.line))), fC = new(C.Select(q => form(q.line)));
        long same = 0; Lst<Tup> reg = [], deriv = [], @struct = [];
        var prof = sorted((set(TP.Keys) | set(CP.Keys)).Where(k => TP.Get(k, 0) != CP.Get(k, 0)).Select(k => (k, TP.Get(k, 0), CP.Get(k, 0))));
        foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(fT, fC, autojunk: false).get_opcodes()) {
            if (tag == "equal")
                foreach (var (i, j) in zip(range(i1, i2), range(j1, j2))) {
                    var (kt, kc) = (asm_key(T[i].line), asm_key(C[j].line));
                    var (st, sc) = (sig(T[i].chain), sig(C[j].chain));
                    if (st != sc) deriv.Add(new(kt, st, kc, sc));
                    else if (kt != kc) reg.Add(new(kt, kc, st));
                    else same += 1;
                }
            else {
                static Val rows(Lst<(string line, Lst<string> chain)> L, long a, long b) => Val.Of(new Lst<Tup>(L.Cut(a, b).Select(q => new Tup(asm_key(q.line), sig(q.chain)))));
                @struct.Add(new(rows(T, i1, i2), rows(C, j1, j2)));
            }
        }
        return new([("addr", addr), ("rows", cand[2]), ("nT", T.Count), ("nC", C.Count), ("same", same), ("reg", Val.Of(reg)), ("deriv", Val.Of(deriv)), ("struct", Val.Of(@struct)),
            ("prof", Val.Of(prof))]);
    }

    // rcprov.py:439
    public static void census(string sample, string bench, long? limit = null) {
        string @out = rcpath.in_project("runs/provdiff");
        Directory.CreateDirectory(@out);
        Dict<string, Obj> res = new();
        foreach (var ln in lines(rcpath.in_project($"runs/rcbench_{bench}.jsonl")))
            if (on(ln.Strip())) {
                var r = Json.loads(ln).As<Obj>()!;
                res[r.Str("addr")] = r;
            }
        long done = 0;
        foreach (var a in rcbench.sample(sample)) {
            var r = res.Get(a);
            if (!on(r) || r!.Get("status") != "ok" || !on(r.Get("best_rows"))) continue;
            string f = $"{@out}/{a}_{bench}.json";
            if (File.Exists(f)) continue;
            if (limit is not null && done >= limit) break;
            double t0 = time();
            Obj d;
            try {
                d = diff(a, bench);
            } catch (Exception e) {
                d = new([("addr", a), ("err", str(e).Cut(0, 200))]);
            }
            save(f, Json.dumps(d));
            done += 1;
            print(a, on(d.Get("err")) ? d.Str("err") : F("rows %s: same %d, register %d, derivation %d, structural %d", d["rows"], d["same"], count(d["reg"]), count(d["deriv"]), count(d["struct"])),
                F("%.0f s", time() - t0));
            flush();
        }
    }
    static long count(Val v) => v.As<Lst<Tup>>()!.Count;

    // rcprov.py:471
    public static void census_table(string bench, long top = 40) {
        string dir = rcpath.in_project("runs/provdiff");
        Lst<string> files = new((Directory.Exists(dir) ? listdir(dir) : []).Where(f => f.EndsWith($"_{bench}.json")).Select(f => $"{dir}/{f}"));
        long n = 0, same = 0;
        Counter<string> reg = new(), rout = new(); Counter<(string, string, string)> deriv = new(); Counter<(long, long, string, string)> @struct = new();
        foreach (var f in files) {
            var d = Json.obj(f);
            if (on(d.Get("err"))) continue;
            n += 1;
            same += d.Long("same");
            foreach (var q in d.List("reg")) reg[(string)q[2]] += 1;
            foreach (var q in d.List("deriv")) {
                var (kt, st, sc) = ((string)q[0], (string)q[1], (string)q[3]);
                deriv[(form_of_key(kt), st, sc)] += 1;
                foreach (var x in set(st.SplitBy(" | ")) ^ set(sc.SplitBy(" | "))) rout[x] += 1;
            }
            foreach (var q in d.List("struct")) {
                Lst<string> tt = new(q[0].As<Lst<Val>>()!.Select(k => (string)k[1])), cc = new(q[1].As<Lst<Val>>()!.Select(k => (string)k[1]));
                string st = " ; ".Join(sorted(set(tt)));
                string sc = " ; ".Join(sorted(set(cc)));
                @struct[(tt.Count, cc.Count, st.Cut(0, 150), sc.Cut(0, 150))] += 1;
                foreach (var x in set(tt.SelectMany(s => s.SplitBy(" | "))) ^ set(cc.SelectMany(s => s.SplitBy(" | ")))) rout[x] += 1;
            }
        }
        print(F("%d functions; rows the same %d; register only %d; other derivation %d; structural blocks %d", n, same, sum(reg.Values), sum(deriv.Values), sum(@struct.Values)));
        Counter<string> more = new(), less = new(), tot = new();
        foreach (var f in files) {
            var d = Json.obj(f);
            foreach (var q in d.Get("prof").As<Lst<Val>>() ?? []) {
                var (k, a, b) = ((string)q[0], (long)q[1], (long)q[2]);
                (a > b ? more : less)[k] += 1;
                tot[k] += abs(a - b);
            }
        }
        if (on(tot)) {
            print("== events of the whole function (also on deleted tuples): functions where the TRUE source has more / fewer, and the summed difference");
            foreach (var (k, c) in sorted(tot.Items, kv => -(more[kv.k] + less[kv.k])).Cut(0, top)) print(F("  %3d more %3d fewer  %5d  %s", more[k], less[k], c, k));
        }
        print("== routines on one side only (true source xor candidate), by rows / blocks");
        foreach (var (x, c) in rout.MostCommon(top)) print(F("  %5d  %s", c, x));
        print("== same form, other derivation (form | true | candidate)");
        foreach (var ((fm, st, sc), c) in deriv.MostCommon(top)) print(F("  %4d  %s\n          true: %s\n          ours: %s", c, fm, st, sc));
        print("== register only, by derivation");
        foreach (var (st, c) in reg.MostCommon(15)) print(F("  %5d  %s", c, st));
        print("== structural blocks (true rows, our rows)");
        foreach (var ((a, b, st, sc), c) in @struct.MostCommon(top)) print(F("  %4d  %d vs %d\n          true: %s\n          ours: %s", c, a, b, st, sc));
    }

    // rcprov.py:520
    public static string form_of_key(string k) => k.SplitBy(" ")[0];

    // rcprov.py:524
    public static void main(Lst<string> argv) {
        if (!on(argv) || argv[0] is "-h" or "--help") {
            print(DOC);
            return;
        }
        string arg(string k) => argv[argv.Index(k) + 1];
        if (argv[0] == "diff") {
            var d = diff(argv[1], arg("--bench"));
            print(Json.dumps(d, indent: 1).Cut(0, 6000));
            return;
        }
        if (argv[0] == "census") {
            long? lim = argv.Contains("--limit") ? int64(arg("--limit")) : null;
            census(argv[1], arg("--bench"), lim);
            return;
        }
        if (argv[0] == "table") {
            census_table(argv[1]);
            return;
        }
        if (argv[0] == "batch") {
            long? lim = argv.Contains("--limit") ? int64(arg("--limit")) : null;
            (long, long)? part = argv.Contains("--part") ? (int64(arg("--part").SplitBy("/")[0]), int64(arg("--part").SplitBy("/")[1])) : null;
            batch(argv[1], lim, part);
            return;
        }
        if (argv[0] == "agg") {
            Dict<string, Counter<string>> tab = new(() => new());
            foreach (var p in argv.Cut(1))
                foreach (var v in Json.obj(p).Sub("funcs").Values)
                    foreach (var (ln, chain) in Fr.of(v).final) tab[form(ln)][" | ".Join(brief(chain))] += 1;
            foreach (var (fm, cs) in sorted(tab.Items, kv => -sum(kv.v.Values))) {
                print(F("%5d  %s", sum(cs.Values), fm));
                foreach (var (ch, n) in cs.MostCommon(6)) print(F("        %4d  %s", n, ch));
            }
            return;
        }
        string f = argv[0]; Lst<string>? flags = null; string? name = null, js = null; bool prims = false;
        long i = 1;
        while (i < argv.Count) {
            string a = argv[i];
            if (a == "--flags") {
                flags = argv[i + 1].Words();
                i += 1;
            } else if (a == "--name") {
                name = argv[i + 1];
                i += 1;
            } else if (a == "--json") {
                js = argv[i + 1];
                i += 1;
            } else if (a == "--prims") prims = true;
            else if (a == "--stack") {
                STACK = int64(argv[i + 1]);
                i += 1;
            }
            i += 1;
        }
        var r = record(read(f), flags);
        print(F("rc %s, %d routines armed, %d hook hits, %d functions", r.rc, r.armed, r.hits, r.funcs.Count));
        if (on(js)) save(js!, Json.dumps(r.json()));
        foreach (var (nm, fr) in r.funcs.Items) {
            if (on(name) && !nm.Contains(name!)) continue;
            print(F("== %s (%d events)", nm, fr.events));
            foreach (var (ln, chain) in fr.final) {
                print(F("  %s", ln.SplitBy("    ; line")[0]));
                print(F("        <= %s", " | ".Join(brief(chain, prims))));
            }
        }
    }
}
