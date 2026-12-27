/// <summary>rcncol: what the real register allocator (NColor) saw and decided, read out of the running compiler.
/// 
/// Built on rctrace (own tracer).  Record offsets are the ones read in the decompile (docs/compiler/rc_passes.md 6):
///   thread data: +0xf640 lifetime array (0x5c each), +0xf650 block number by tuple number, +0xf654 tuple by number,
///                +0xf674 loop depth by tuple number
///   tuple:       +4 next, +8 opcode, +0xc kind, +0xd flags (bit 0: instruction), +0x20 line (16 bit),
///                +0x30 source operands, +0x34 destination operands; operand: +4 next, +0xc kind (1 register,
///                2 symbol/memory), +0x24 symbol, +0x28 physical register once assigned
///   symbol:      +0 type word, +0xc base symbol, +0x20 id (register number for a physical register), +0x24 size,
///                +0x28 offset, +0x38 lifetime index
///   lifetime:    +4 symbol, +0x10 ranges (next, prev, start, end), +0x14 definitions (next, tuple number),
///                +0x18 uses, +0x38 partner register, +0x40 start, +0x44 end, +0x48 priority, +0x4c flags
/// 
///     trace(text, flags) -> {"rc", "funcs", "ncol": [one record per function, in compile order]}
///     record: {"n": tuple count, "tuples": [...], "order": [lifetime records in processing order, each with the
///              registers offered first ("pref"), the register taken ("reg"), "full" coverage flag]}
/// 
/// CLI:  rcncol FILE.cpp [--flags "/O2 ..."] [--tuples] [--raw]</summary>
public static partial class rcncol {
    const string DOC = """
        rcncol: what the real register allocator (NColor) saw and decided, read out of the running compiler.

        Built on rctrace (own tracer).  Record offsets are the ones read in the decompile (docs/compiler/rc_passes.md 6):
          thread data: +0xf640 lifetime array (0x5c each), +0xf650 block number by tuple number, +0xf654 tuple by number,
                       +0xf674 loop depth by tuple number
          tuple:       +4 next, +8 opcode, +0xc kind, +0xd flags (bit 0: instruction), +0x20 line (16 bit),
                       +0x30 source operands, +0x34 destination operands; operand: +4 next, +0xc kind (1 register,
                       2 symbol/memory), +0x24 symbol, +0x28 physical register once assigned
          symbol:      +0 type word, +0xc base symbol, +0x20 id (register number for a physical register), +0x24 size,
                       +0x28 offset, +0x38 lifetime index
          lifetime:    +4 symbol, +0x10 ranges (next, prev, start, end), +0x14 definitions (next, tuple number),
                       +0x18 uses, +0x38 partner register, +0x40 start, +0x44 end, +0x48 priority, +0x4c flags

            trace(text, flags) -> {"rc", "funcs", "ncol": [one record per function, in compile order]}
            record: {"n": tuple count, "tuples": [...], "order": [lifetime records in processing order, each with the
                     registers offered first ("pref"), the register taken ("reg"), "full" coverage flag]}

        CLI:  rcncol FILE.cpp [--flags "/O2 ..."] [--tuples] [--raw]

        """;
    public static readonly Dict<long, string> REG = new([(0, "-"), (1, "rax"), (2, "rcx"), (3, "rdx"), (4, "rbx"), (5, "rsp"), (6, "rbp"), (7, "rsi"), (8, "rdi"), (9, "r8"), (10, "r9"),
        (11, "r10"), (12, "r11"), (13, "r12"), (14, "r13"), (15, "r14"), (16, "r15")]);

    // rcncol.py:31
    public static string regname(long i) => REG.TryGet(i, out var n) ? n : $"reg{i}";

    // the records (dictionaries in Python: a key that can be missing is a field that can be null).  All are partial: rcwhy, rcfold add fields of their own in their files
    /// <summary>an operand of a tuple (NCol.oprs): kind, and of a register or symbol its number, address, size, whether it is a physical register, its name; phys: the register assigned to it</summary>
    public sealed partial class Opr { public long k; public long? sym, symp, size, phys; public bool? isphys; public string? name, raw; }
    /// <summary>a tuple as the allocator numbers them (NCol.tuples); src and dst are missing where fl &amp; 1 is 0</summary>
    public sealed partial class Row { public long i, p, blk, depth, kind, fl, op, line; public Lst<Opr>? src, dst; }
    /// <summary>a search for a register (NColDeterminePhysregAvail): the stretch start..end, the registers offered first, the register taken (0: none), full: free all over it, cov: how far;
    /// walk (rcreg.Rec): per register of the fixed order its free stretches and preference windows</summary>
    public sealed partial class Try {
        public long start, end; public Lst<long> pref = []; public long? p7, p8; public long reg, full, cov;
        public Lst<(long reg, Lst<(long lo, long hi)> free, Lst<(long lo, long hi)> win)>? walk;
    }
    /// <summary>a lifetime (NCol.lifetime) in the order the allocator takes them; tries: the searches for a register, best: number of calls of NColBestCoverage</summary>
    public sealed partial class Life {
        public long p, idx, start, end, prio, flags, tclass; public rcil.Sym? sym;
        public Lst<(long a, long e)> ranges = []; public Lst<long> defs = [], uses = [], apps = [];
        public long? partner, flags_after, best; public string? raw;
        public Lst<Try> tries = [];
    }
    /// <summary>block data the priority computation reads (NCol._prio): C highest pressure + 4, loops: the function has some, cost pressure per block, depth loop depth per block,
    /// K base of a lifetime inside one block</summary>
    public sealed partial class Blocks { public long C, loops, K, count, speed; public Lst<long> cost = [], depth = []; }
    /// <summary>what the allocator did with a function: n tuples, the tuples before and after it, the lifetimes in processing order.
    /// name, ops, lts, final, at, trying, walk, num, fit: of rcreg.Rec and rcreg.assign</summary>
    public sealed partial class Rec {
        public long n; public Lst<Row>? tuples, after; public Lst<Life> order = []; public Blocks? blocks;
        public string? name;
        /// <summary>{tuple pointer: ([(lifetime, physical register, name)] destinations, sources, opcode, line)} in front of the allocator (ops) and behind it (final)</summary>
        public Dict<long, (Lst<(long lt, long ph, string? name)> D, Lst<(long lt, long ph, string? name)> S, long op, long line)>? ops, final;
        /// <summary>symbol -> (its lifetime, 0: none; the symbol)</summary>
        public Dict<long, (long lt, rcil.Sym y)>? lts;
        /// <summary>(tuple, encoded size) of every emitted instruction</summary>
        public Lst<(long p, long z)>? at;
        public (long, long)? trying; public Lst<(long reg, Lst<(long lo, long hi)> free, Lst<(long lo, long hi)> win)>? walk;
        /// <summary>tuple -> number of the emitted instruction</summary>
        public Dict<long, long>? num; public (long, long)? fit;
        /// <summary>block of a tuple by its number, made by prio_model</summary>
        [Skip] public Dict<long, long>? _tb;
    }

    // rcncol.py:35
    public class NCol {
        public readonly rctrace.Tracer t;
        /// <summary>per-thread state: c2 compiles functions on several threads at once</summary>
        public sealed class State { public Rec? cur; public Dict<long, rcil.Sym> syms = new(); public long pb; }
        public readonly Dict<long, State> _st = new();
        public readonly bool raw;
        public Lst<Rec> funcs = [];

        // rcncol.py:36
        public NCol(string? patch = null, bool raw = false) {
            t = new rctrace.Tracer(patch: patch);
            this.raw = raw;
            cur = null;
            t.on("NColDoLiveness", enter: (t, c) => { _liveness(t, c); });
            t.on("NColPrioritizeCandidates", enter: (t, c) => { _prio(t, c); });
            t.on("NColProcessCandidate", enter: (t, c) => Val.Of(_cand(t, c)), leave: (t, c, d) => _cand_done(t, c, d.As<Life>()));
            t.on("NColDeterminePhysregAvail", enter: (t, c) => Val.Of(_avail_in(t, c)), leave: (t, c, s) => _avail_out(t, c, s.As<Try>()));
            t.on("NColBestCoverage", enter: (t, c) => { _best(t, c); });
            t.on("NColor", leave: (t, c, s) => _done(t, c, s));
        }

        // rcncol.py:51
        public State _S() => _st.SetDefault(t.tid, () => new());

        public Rec? cur { get => _S().cur; set => _S().cur = value; }
        public Dict<long, rcil.Sym> _syms { get => _S().syms; set => _S().syms = value; }
        public long _pb { get => _S().pb; set => _S().pb = value; }

        // ---- readers
        /// <summary>symbol record (100 bytes).  A physical register lives in the table at thread data +0x113f4 (0x16c
        /// entries, indexed by register number); a user variable has a front-end record at +4 holding its name.
        /// None for address 0; with raw its bytes are in the field hex</summary>
        // rcncol.py:59
        public virtual rcil.Sym? sym(long s) {
            if (s == 0) return null;
            if (_syms.TryGet(s, out var known)) return known;
            var b = t.mem(s, 0x48);
            long fe = b.U32(4);
            bool phys = _pb <= s && s < _pb + 0x16c * 100;
            var d = new rcil.Sym { p = s, id = b.U32(0x20), type = b.U32(0), fl = b.U32(8), @base = b.U32(0xc), size = b.U32(0x24), off = b.U32(0x28), lt = b.U32(0x38),
                phys = phys ? 1 : 0, name = null };
            if (fe != 0 && !phys)
                try {
                    string nm = t.cstr(t.u32(fe + 4), 80);
                    if (rcil.visible(nm)) d.name = nm;
                } catch (MemoryError) {
                }
            if (raw) d.hex = b.Hex();
            _syms[s] = d;
            return d;
        }

        // rcncol.py:84
        public virtual Lst<Opr> oprs(long p) {
            var @out = new Lst<Opr>();
            long guard = 0;
            while (p != 0 && guard < 64) {
                var b = t.mem(p, 0x30);
                long kind = b[0xc];
                var (nxt, s, phys) = (b.U32(4), b.U32(0x24), b.U32(0x28));
                var o = new Opr { k = kind };
                if (kind is 1 or 2 && s != 0) {
                    var sy = sym(s)!;
                    o.sym = sy.id;
                    o.symp = s;
                    o.size = sy.size;
                    o.isphys = on(sy.phys);
                    o.name = sy.name;
                    if (kind == 1 && phys != 0)
                        try {
                            o.phys = t.u32(phys + 0x20);
                        } catch (MemoryError) {
                        }
                }
                if (raw) o.raw = b.Hex();
                @out.Add(o);
                p = nxt;
                guard += 1;
            }
            return @out;
        }

        // rcncol.py:111
        public virtual Lst<Row> tuples() {
            long tls = t.tls(); var @out = new Lst<Row>();
            long n = cur!.n;
            if (n == 0) return @out;
            var tp = t.mem(t.u32(tls + 0xf654), 4 * (n + 1));
            var bl = t.mem(t.u32(tls + 0xf650), 4 * (n + 1));
            var dp = t.mem(t.u32(tls + 0xf674), 4 * (n + 1));
            foreach (long i in range(1, n + 1)) {
                long p = tp.U32(4 * i);
                var b = t.mem(p, 0x38);
                long kind = b[0xc], fl = b[0xd];
                long op = b.U32(8);
                long line = b.U16(0x20);
                var r = new Row { i = i, p = p, blk = bl.U32(4 * i), depth = dp.U32(4 * i), kind = kind, fl = fl, op = op & 0xffff,
                    line = line };
                if ((fl & 1) != 0) {
                    r.src = oprs(b.U32(0x30));
                    r.dst = oprs(b.U32(0x34));
                }
                @out.Add(r);
            }
            return @out;
        }

        // rcncol.py:133
        public virtual Life lifetime(long lt) {
            long tls = t.tls();
            var b = t.mem(lt, 0x5c);
            long g(long o) => b.U32(o);
            var d = new Life { p = lt, idx = fdiv(lt - t.u32(tls + 0xf640), 0x5c), sym = sym(g(4)), start = g(0x40),
                end = g(0x44), prio = b.I32(0x48), flags = g(0x4c),
                tclass = g(4) != 0 ? t.u32(g(4)) >> 12 & 0x1f : 0 };
            long p = g(0x10);
            while (p != 0) {
                var m = t.mem(p, 16);
                d.ranges.Add((m.U32(8), m.U32(12)));
                p = m.U32(0);
            }
            foreach (var (L, o) in new[] { (d.defs, 0x14), (d.uses, 0x18), (d.apps, 0x1c) }) {
                p = g(o);
                while (p != 0) {
                    var m = t.mem(p, 8);
                    L.Add(m.U32(4));
                    p = m.U32(0);
                }
            }
            if (g(0x38) != 0) d.partner = t.u32(g(0x38) + 0x20);
            if (raw) d.raw = b.Hex();
            return d;
        }

        // ---- hooks
        // rcncol.py:158
        public virtual void _liveness(rctrace.Tracer t, rctrace.Ctx c) {
            _syms = new();
            _pb = t.u32(t.tls() + 0x113f4);
            cur = new Rec { n = t.arg(c, 0), tuples = null, order = [], after = null };
            funcs.Add(cur);
        }

        /// <summary>block data the priority computation reads: pressure per block (thread data +0xf69c), loop depth per block
        /// (block info +0xf648, 0x34 bytes each, depth at +0x2c), C = highest pressure + 4, K = one-block base</summary>
        // rcncol.py:164
        public virtual void _prio(rctrace.Tracer t, rctrace.Ctx c) {
            var cur = this.cur;
            if (cur is null) return;
            long tls = t.tls();
            cur.tuples ??= tuples();
            long nb = maxOr(cur.tuples.Select(r => r.blk), 0);
            var cb = t.mem(t.u32(tls + 0xf69c), 4 * (nb + 1));
            Lst<long> cost = new(range(nb + 1).Select(b => cb.U32(4 * b)));
            long info = t.u32(tls + 0xf648);
            var raw = t.mem(info, 0x34 * (nb + 1));
            Lst<long> depth = new(range(nb + 1).Select(b => raw.U32(b * 0x34 + 0x2c)));
            cur.blocks = new Blocks { C = t.i32(tls + 0xf698) + 4, loops = t.u32(tls + 0xdd08), cost = cost,
                depth = depth, K = c.edx, count = c.ecx, speed = t.u32(tls + 0xdcf4) };
        }

        // rcncol.py:181
        public virtual Life? _cand(rctrace.Tracer t, rctrace.Ctx c) {
            var cur = this.cur;
            if (cur is null) return null;
            cur.tuples ??= tuples();
            var d = lifetime(c.ecx);
            d.tries = [];
            cur.order.Add(d);
            return d;
        }

        // rcncol.py:191
        public virtual void _cand_done(rctrace.Tracer t, rctrace.Ctx c, Life? d) {
            if (d is not null) d.flags_after = t.u32(d.p + 0x4c);
        }

        // rcncol.py:195
        public virtual Try? _avail_in(rctrace.Tracer t, rctrace.Ctx c) {
            if (cur is null || cur.order.Count == 0) return null;
            var pref = new Lst<long>(); long p = t.arg(c, 3), guard = 0;
            while (p != 0 && guard < 40) {
                pref.Add(t.u32(p + 0x20));
                p = t.u32(p + 0x34);
                guard += 1;
            }
            return new Try { start = t.arg(c, 1), end = t.arg(c, 2), pref = pref, p7 = t.arg(c, 4), p8 = t.arg(c, 5) };
        }

        // rcncol.py:205
        public virtual void _avail_out(rctrace.Tracer t, rctrace.Ctx c, Try? s) {
            if (s is null) return;
            s.reg = c.eax != 0 ? t.u32(c.eax + 0x20) : 0;
            long q = s.p7!.Value; s.p7 = null;
            s.full = t.u32(q);
            q = s.p8!.Value; s.p8 = null;
            s.cov = t.i32(q);
            cur!.order[-1].tries.Add(s);
        }

        // rcncol.py:213
        public virtual void _best(rctrace.Tracer t, rctrace.Ctx c) {
            if (cur is not null && cur.order.Count > 0) cur.order[-1].best = (cur.order[-1].best ?? 0) + 1;
        }

        // rcncol.py:217
        public virtual void _done(rctrace.Tracer t, rctrace.Ctx c, Val s) {
            if (cur is not null)
                try {
                    cur.after = tuples();
                } catch (MemoryError) {
                    cur.after = null;
                }
            cur = null;
        }

        /// <summary>-> what the run gave (rctrace.Tracer.run) with the records of the functions in compile order under "ncol" (Lst&lt;Rec>); they are in the field funcs too</summary>
        // rcncol.py:225
        public Obj trace(string text, IEnumerable<string> flags) {
            funcs = [];
            var r = t.run(text, flags);
            r["ncol"] = Val.Of(funcs);
            return r;
        }
    }

    /// <summary>the priority NColPrioritizeCandidates gives lifetime record d (rc_passes.md 6.3), from the recorded block data.
    /// apps / ranges may be replaced for a what-if.  -> (priority, one_block)</summary>
    // rcncol.py:232
    public static (long, bool) prio_model(Rec rec, Life d, Lst<long>? apps = null, Lst<(long a, long e)>? ranges = null) {
        var B = rec.blocks!;
        var tb = rec._tb ??= dict(rec.tuples!.Select(r => (r.i, r.blk)));
        apps ??= d.apps;
        ranges ??= d.ranges;
        long start = ranges.Count > 0 ? min(ranges.Select(q => q.a)) : d.start;
        long end = ranges.Count > 0 ? max(ranges.Select(q => q.e)) : d.end;
        if (tb[start] == tb[end]) return (start - end + B.K, true);
        long k = 0, total = 0;
        foreach (var (a, e) in ranges) {
            long b = tb[a], last = tb[e];
            while (true) {
                long sh = B.loops != 0 ? 2 * B.depth[b] & 0x1f : 0;
                if (k < apps.Count && tb[apps[k]] == b) {
                    long n = 0;
                    while (k < apps.Count && tb[apps[k]] == b) {
                        n += 1;
                        k += 1;
                    }
                    total += (long)shl((B.C - B.cost[b]) * n * 8, sh);
                } else {
                    total -= (long)shl(B.cost[b], sh);
                }
                if (b == last) break;
                b += 1;
            }
        }
        return (total, false);
    }

    /// <summary>per block of the lifetime's ranges: (block, loop depth, pressure, appearances, term)</summary>
    // rcncol.py:264
    public static Lst<(long b, long depth, long cost, long n, long term)> prio_terms(Rec rec, Life d) {
        var B = rec.blocks!;
        var tb = on(rec._tb) ? rec._tb : dict(rec.tuples!.Select(r => (r.i, r.blk)));
        var @out = new Lst<(long, long, long, long, long)>(); long k = 0; var apps = d.apps;
        foreach (var (a, e) in d.ranges) {
            long b = tb[a], last = tb[e];
            while (true) {
                long sh = B.loops != 0 ? 2 * B.depth[b] & 0x1f : 0;
                long n = 0;
                while (k < apps.Count && tb[apps[k]] == b) {
                    n += 1;
                    k += 1;
                }
                long term = n != 0 ? (long)shl((B.C - B.cost[b]) * n * 8, sh) : -(long)shl(B.cost[b], sh);
                @out.Add((b, B.depth[b], B.cost[b], n, term));
                if (b == last) break;
                b += 1;
            }
        }
        return @out;
    }

    // rcncol.py:285
    public static Obj trace(string text, IEnumerable<string>? flags = null, string? patch = null, bool raw = false) => new NCol(patch: patch, raw: raw).trace(text, flags ?? ["/O2"]);

    // rcncol.py:289
    public static string symname(long sid, bool isphys, string? name) {
        if (isphys) return regname(sid);
        return on(name) ? name : $"t{sid}";
    }
    public static string symname(rcil.Sym s) => symname(s.id!.Value, on(s.phys), s.name);

    // rcncol.py:295
    public static string fmt_opr(Opr o) {
        if (o.k is 1 or 2 && o.sym is long id) {
            string s = symname(id, on(o.isphys), o.name);
            if (o.k == 2) return "[" + s + "]";
            if (on(o.phys) && !on(o.isphys)) s += "=" + regname(o.phys!.Value);
            return s;
        }
        return $"k{o.k}";
    }

    // rcncol.py:306
    public static string fmt_tuple(Row r) {
        if ((r.fl & 1) == 0) return F("%4d b%-2d   (kind %#x)", r.i, r.blk, r.kind);
        string or(string a) => a != "" ? a : "-";
        return F("%4d b%-2d op %#05x line %-4d %s <- %s",
            r.i, r.blk, r.op, r.line, or(", ".Join(r.dst!.Select(fmt_opr))),
            or(", ".Join(r.src!.Select(fmt_opr))));
    }

    // rcncol.py:314
    public static void main(Lst<string> argv) {
        if (argv.Count == 0) {
            print(DOC);
            throw new SystemExit(2);
        }
        Lst<string> flags = ["/O2"]; bool show_t = false, raw = false;
        long i = 1;
        while (i < argv.Count) {
            if (argv[i] == "--flags") {
                flags = argv[i + 1].Words();
                i += 1;
            } else if (argv[i] == "--tuples") {
                show_t = true;
            } else if (argv[i] == "--raw") {
                raw = true;
            }
            i += 1;
        }
        var r = trace(read(argv[0]), flags, raw: raw);
        var ncol = r["ncol"].As<Lst<Rec>>()!;
        print("rc", r["rc"], "functions traced", ncol.Count);
        if (r["rc"].Truth) print(r.Str("out").Cut(0, 500));
        foreach (var (k, f) in enumerate(ncol)) {
            print(F("== function %d: %d tuples, %d lifetimes processed", k, f.n, f.order.Count));
            if (show_t && on(f.tuples)) foreach (var tr in f.tuples!) print("  " + fmt_tuple(tr));
            foreach (var (j, d) in enumerate(f.order)) {
                var s = d.sym!;
                print(F("  #%-2d lt%-3d %-10s size %d type %#x  [%d..%d] prio %d flags %#x->%#x defs %s uses %s%s",
                    j, d.idx, symname(s), s.size, s.type, d.start, d.end,
                    d.prio, d.flags,
                    d.flags_after ?? 0, d.defs, d.uses,
                    d.partner is long pa ? " partner " + regname(pa) : ""));
                foreach (var x in d.tries)
                    print(F("        avail [%d..%d] offered first %s -> %s%s cov %d",
                        x.start, x.end, new Lst<string>(x.pref.Select(regname)), regname(x.reg),
                        x.full != 0 ? "" : " (partial)", x.cov));
                if (raw) print("        sym", s.hex);
            }
            if (show_t && on(f.after)) {
                print("  -- after NColor");
                foreach (var tr in f.after!) print("  " + fmt_tuple(tr));
            }
        }
    }
}
