/// <summary>rcstack - the compiler's frame-slot decision (StackPack) recorded from the running compiler, an exact model of
/// it, and the inverse: what a source must change so that two locals swap their places in the frame.
/// 
/// The rule, read from the compiler's own code (rc_passes.md section 9), in short:
///   1. every local that lives in memory is a stack element; the list is kept sorted by SIZE ascending, inside one size
///      by REFERENCE COUNT descending (count = operand references in the instruction stream at that moment; an element
///      moves in front of another one only when its count gets strictly larger)
///   2. elements are coloured in list order: an element joins the LAST created colour it fits (size &lt;= 2 * the colour's
///      size, lifetimes do not overlap), else it opens a new colour
///   3. if the locals need more than 128 bytes the colours are sorted by DENSITY = count * 1000 / size (integer),
///      descending, with the compiler's own quicksort (not stable: ties depend on the whole array)
///   4. frame space is handed out in that order, lowest offset first, each colour aligned
/// 
///   rcstack ADDR|- [--src FILE] [--flags "..."] [--fn S] show            elements, colours, offsets
///   rcstack ADDR ... check                                              model against the compiler
///   rcstack ADDR ... swap NAME1 NAME2 [--max K]                          smallest count changes that swap the two
/// Records are cached in runs/stack/.</summary>
public static partial class rcstack {
    const string DOC = """
        rcstack - the compiler's frame-slot decision (StackPack) recorded from the running compiler, an exact model of
        it, and the inverse: what a source must change so that two locals swap their places in the frame.

        The rule, read from the compiler's own code (rc_passes.md section 9), in short:
          1. every local that lives in memory is a stack element; the list is kept sorted by SIZE ascending, inside one size
             by REFERENCE COUNT descending (count = operand references in the instruction stream at that moment; an element
             moves in front of another one only when its count gets strictly larger)
          2. elements are coloured in list order: an element joins the LAST created colour it fits (size <= 2 * the colour's
             size, lifetimes do not overlap), else it opens a new colour
          3. if the locals need more than 128 bytes the colours are sorted by DENSITY = count * 1000 / size (integer),
             descending, with the compiler's own quicksort (not stable: ties depend on the whole array)
          4. frame space is handed out in that order, lowest offset first, each colour aligned

          rcstack ADDR|- [--src FILE] [--flags "..."] [--fn S] show            elements, colours, offsets
          rcstack ADDR ... check                                              model against the compiler
          rcstack ADDR ... swap NAME1 NAME2 [--max K]                          smallest count changes that swap the two
        Records are cached in runs/stack/.

        """;
    public static readonly string CACHE = rcpath.in_project("runs/stack");

    static Val L(IEnumerable<long> s) => Val.Of(new Lst<Val>(s.Select(x => (Val)x)));
    static Lst<Obj> objs(Obj rec, string k) => new((rec.Get(k).As<Lst<Val>>() ?? []).Select(v => v.As<Obj>()!));
    static Lst<Val> members(Obj c) => c.List("members");

    /// <summary>{"rc", "recs", "err"}; a record per function: fn, pack, nparam, elements [{cls, f9, f10, size, count, idx, name, id, f44, inter}], presort and final (colours
    /// [{members, size, count, pre, align, gs}]), sort [lo, hi, direction], offs {element: offset}.  The compiler works in several threads: every thread has its own function and depth</summary>
    // rcstack.py:30
    public static Obj record(string src, Lst<string> flags, double timeout = 900) {
        var t = new rctrace.Tracer();
        var il = new rcil.IL(t);
        var @out = new Lst<Obj>(); var own = new Dict<long, Obj>();
        var depth = new Dict<long, long>();

        // sparse bit vector -> sorted list of set bit numbers
        Lst<long> bv(long p) {
            var res = new Lst<long>();
            if (p == 0) return res;
            try {
                long n = t.u32(p);
                long guard = 0;
                while (n != 0 && guard < 4096) {
                    long @base = t.u32(n), lo = t.u32(n + 4), hi = t.u32(n + 8), nxt = t.u32(n + 0xc);
                    foreach (long k in range(64)) if (((k < 32 ? lo >> (int)k : hi >> (int)k - 32) & 1) != 0) res.Add(@base + k);
                    n = nxt;
                    guard += 1;
                }
            } catch (MemoryError) {
            }
            return sorted(res);
        }

        string fname() {
            try {
                long f = t.u32(t.tls() + 0xdccc);
                return t.cstr(t.u32(t.u32(f) + 4), 300);
            } catch (Exception) {
                return "?";
            }
        }

        Lst<Obj> elements(long self) {
            var els = new Lst<Obj>();
            long p = t.u32(self + 0x1c);
            long inter = t.u32(self + 0xc);
            long guard = 0;
            while (p != 0 && guard < 20000) {
                var b = t.mem(p, 0x48);
                long cls = b[8];
                var d = il.sym(p);
                long idx = b.I32(0x40);
                var e = new Obj([("p", p), ("cls", cls), ("f9", b[9]), ("f10", b[10]), ("size", b.U32(0x24)),
                    ("count", b.U32(0x3c)), ("idx", idx),
                    ("name", on(d.name) ? d.name : $"t{d.id}"), ("id", d.id), ("fe", b.U32(4)),
                    ("f44", b[0x44])]);
                if (inter != 0 && idx >= 0)
                    try {
                        e["inter"] = L(bv(t.u32(inter + idx * 4)));
                    } catch (MemoryError) {
                        e["inter"] = L([]);
                    }
                els.Add(e);
                p = b.U32(0x34);
                guard += 1;
            }
            return els;
        }

        Lst<Obj> colors(long self) {
            long n = t.u32(self + 0x28);
            long @base = t.u32(self + 4);
            var res = new Lst<Obj>();
            foreach (long i in range(n)) {
                var b = t.mem(@base + i * 0x1c, 0x1c);
                res.Add(new Obj([("members", L(bv(b.U32(0)))), ("size", b.I32(8)), ("count", b.I32(12)), ("pre", b.I32(16)), ("align", b.I32(20)),
                    ("gs", b[0x18])]));
            }
            return res;
        }
        static Val list(Lst<Obj> s) => Val.Of(new Lst<Val>(s.Select(o => Val.Of(o))));

        Val c_enter(rctrace.Tracer _, rctrace.Ctx c) {
            long self = c.ecx;
            var rec = new Obj([("fn", fname()), ("pack", t.u8(self + 0x14)), ("nparam", default)]);
            try {
                rec["elements"] = list(elements(self));
            } catch (MemoryError) {
                rec["elements"] = list([]);
            }
            @out.Add(rec);
            own[t.tid] = rec;
            depth[t.tid] = 0;
            return self;
        }

        void c_leave(rctrace.Tracer _, rctrace.Ctx c, Val saved) {
            long self = (long)saved;
            if (!own.TryGet(t.tid, out var rec)) return;
            try {
                rec["nparam"] = t.u32(self + 0x2c);
                rec["final"] = list(colors(self));
                var offs = new Obj();
                foreach (var e in objs(rec, "elements")) offs[str(e.Long("idx"))] = e.Long("cls") == 4 && e.Long("fe") != 0 ? t.i32(e.Long("fe") + 0x18) : t.i32(e.Long("p") + 0x2c);
                rec["offs"] = Val.Of(offs);
            } catch (MemoryError) {
            }
        }

        Val q_enter(rctrace.Tracer _, rctrace.Ctx c) {
            long d = depth.Get(t.tid, 0);
            depth[t.tid] = d + 1;
            if (d == 0 && own.TryGet(t.tid, out var rec))
                try {
                    rec["presort"] = list(colors(c.ecx));
                    rec["sort"] = L([t.i32(c.esp + 4), t.i32(c.esp + 8), t.i32(c.esp + 12)]);
                } catch (MemoryError) {
                }
            return d;
        }

        void q_leave(rctrace.Tracer _, rctrace.Ctx c, Val d) => depth[t.tid] = (long)d;

        t.on("StackPack::ColorStackElements", enter: c_enter, leave: c_leave);
        t.on("StackPack::QSortColors", enter: q_enter, leave: q_leave);
        var r = t.run(src, flags, timeout: timeout);
        foreach (var rec in @out)
            foreach (var e in objs(rec, "elements")) {
                e.Pop("p", default);
                e.Pop("fe", default);
            }
        return new Obj([("rc", r["rc"]), ("recs", list(@out)), ("err", r["rc"].Truth ? r.Str("out").Cut(-400) : "")]);
    }

    /// <summary>-> (the record with the most elements, null: none; all there is about the text)</summary>
    // rcstack.py:154
    public static (Obj?, Obj) records(string src, Lst<string> flags, string? fn = null, bool fresh = false) {
        Directory.CreateDirectory(CACHE);
        string h = sha1("s1 " + " ".Join(flags) + "\0" + src).Cut(0, 16);
        string f = CACHE + "/" + h + ".json";
        Obj d;
        if (File.Exists(f) && !fresh) d = Json.obj(f);
        else {
            d = record(src, flags);
            save(f, Json.dumps(d));
        }
        var recs = objs(d, "recs");
        if (on(fn)) recs = new(recs.Where(r => r.Str("fn").Contains(fn)));
        if (recs.Count == 0) return (null, d);
        return (max(recs, r => (long)objs(r, "elements").Count), d);
    }

    // ---------------------------------------------------------------- the model
    /// <summary>the compiler's own quicksort over colour records (dicts with size / count / gs), in place</summary>
    // rcstack.py:172
    public static void qsort(Lst<Obj> cols, long lo, long hi, long direction = 1) {
        while (lo < hi) {
            long mid = (hi + lo) / 2;                                     // rounded towards 0
            (cols[lo], cols[mid]) = (cols[mid], cols[lo]);
            long last = lo;
            foreach (long i in range(lo + 1, hi + 1)) {
                var (piv, cand) = (cols[lo], cols[i]);
                bool move;
                long gp = piv.Long("gs"), gc = cand.Long("gs");
                if (gp == gc) {
                    long dc = _div(cand.Long("count") * 1000, cand.Long("size"));
                    long dp = _div(piv.Long("count") * 1000, piv.Long("size"));
                    move = dp != dc && dp < dc;
                } else if (gp < gc) move = direction == 0;
                else move = direction != 0;
                if (move) {
                    last += 1;
                    (cols[last], cols[i]) = (cols[i], cols[last]);
                }
            }
            (cols[lo], cols[last]) = (cols[last], cols[lo]);
            qsort(cols, lo, last - 1, direction);
            lo = last + 1;
        }
    }
    public static void qsort(Val cols, long lo, long hi, long direction = 1) => qsort(cols.As<Lst<Obj>>()!, lo, hi, direction);

    /// <summary>C integer division (truncating)</summary>
    // rcstack.py:197
    public static long _div(long a, long b) => b == 0 ? 0 : a / b;

    // rcstack.py:205
    public static long density(Obj c) => _div(c.Long("count") * 1000, c.Long("size"));

    /// <summary>the colour order after the sort, from the recorded pre-sort colours; counts = {colour number: new count}
    /// -> list of pre-sort colour numbers in final order</summary>
    // rcstack.py:209
    public static Lst<long>? sort_model(Obj rec, Dict<long, long>? counts = null) {
        if (rec.Get("presort").IsNone) return null;
        Lst<Obj> cols = new(enumerate(objs(rec, "presort")).Select(q => new Obj([.. q.x.Items, ("n", q.i)])));
        foreach (var (i, v) in (counts ?? new()).Items) cols[i]["count"] = v;
        var s = rec.List("sort");
        qsort(cols, (long)s[0], (long)s[1], (long)s[2]);
        return new(cols.Select(c => c.Long("n")));
    }

    /// <summary>map the recorded final colours onto the pre-sort ones by their member sets</summary>
    // rcstack.py:223
    public static Lst<long?> order_of(Lst<Obj> cols_pre, Lst<Obj> cols_final) {
        var key = new Dict<string, long>();
        foreach (var (i, c) in enumerate(cols_pre)) key[repr(members(c))] = i;
        return new(cols_final.Select(c => key.TryGet(repr(members(c)), out long i) ? i : (long?)null));
    }

    /// <summary>pre-sort colour number that holds the element called `name` (substring match on the element name)</summary>
    // rcstack.py:231
    public static (long?, Obj?) color_of(Obj rec, string name) {
        Lst<Obj> els = new(objs(rec, "elements").Where(e => e.Str("name").Contains(name)));
        if (els.Count == 0) return (null, null);
        var e = min(els, x => (long)x.Str("name").Length);
        var src = objs(rec, "presort");
        if (src.Count == 0) src = objs(rec, "final");
        foreach (var (i, c) in enumerate(src)) if (members(c).Contains(e["idx"])) return (i, e);
        return (null, e);
    }

    static Dict<long, long> offsets(Obj rec) => dict((rec.Get("offs").As<Obj>() ?? new()).Items.Select(q => (int64(q.k), (long)q.v)));

    // rcstack.py:244
    public static void show(Obj rec, long limit = 400) {
        var els = objs(rec, "elements");
        var by = els.ToDict(e => e.Long("idx"), e => e);
        print(F("function %s: %d stack elements, packing %s, %d parameter slots",
            rec.Str("fn").Cut(0, 80), els.Count, !rec.Get("pack").Truth ? "on" : "off (no lifetime sharing)", rec.Long("nparam", 0)));
        var offs = offsets(rec);
        var fin = objs(rec, "final");
        print("  sorted: " + (!rec.Get("presort").IsNone ? $"yes, range {str(rec.Get("sort"))}" : "no (locals <= 128 bytes)"));
        foreach (var (n, c) in enumerate(fin.Cut(0, limit))) {
            var M = members(c);
            Lst<Obj> ms = new(M.Where(m => by.Has((long)m)).Select(m => by[(long)m]));
            long? o = M.Count > 0 && offs.TryGet((long)M[0], out long at) ? at : null;
            print(F("  colour %3d off %6s size %5d align %2d count %4d density %6d%s : %s",
                n, o is null ? "None" : o >= 0 ? F("%#x", o) : str(o), c.Long("size"), c.Long("align"), c.Long("count"), density(c),
                c["gs"].Truth ? $" gs {c.Long("gs")}" : "",
                ", ".Join(ms.Select(m => $"{m.Str("name").Cut(0, 28)}({m.Long("size")} B x{m.Long("count")})")).Cut(0, 150)));
        }
    }

    // rcstack.py:262
    public static bool check(Obj rec) {
        bool ok = true;
        var els = objs(rec, "elements");
        // 1. list order: size ascending, inside a size count descending
        long bad = 0;
        foreach (var (a, b) in zip(els, els.Cut(1)))
            if (a.Long("size") > b.Long("size") || (a.Long("size") == b.Long("size") && a.Long("count") < b.Long("count"))) bad += 1;
        print(F("  element list sorted by size, then count: %s (%d of %d neighbours out of order)",
            bad == 0 ? "yes" : "NO", bad, max(0, els.Count - 1)));
        ok &= bad == 0;
        // 2. quicksort
        if (!rec.Get("presort").IsNone) {
            if (!rec.Has("final")) throw new KeyError("'final'");
            var want = order_of(objs(rec, "presort"), objs(rec, "final"));
            Lst<long?> got = new(sort_model(rec)!.Select(x => (long?)x));
            bool same = want == got;
            print(F("  colour order after the sort, model = compiler: %s (%d colours)", same ? "yes" : "NO", got.Count));
            if (!same)
                foreach (var (i, (w, g)) in enumerate(zip(want, got)))
                    if (w != g) {
                        print(F("    first difference at position %d: compiler %s, model %s", i, w is null ? "None" : str(w), g));
                        break;
                    }
            ok &= same;
        }
        // 3. offsets ascending in colour order
        var offs = offsets(rec);
        Lst<long?> seq = new(objs(rec, "final").Cut(rec.Long("nparam", 0)).Where(c => members(c).Count > 0).Select(c => offs.TryGet((long)members(c)[0], out long at) ? at : (long?)null));
        bool mono = all(zip(seq, seq.Cut(1)), q => q.a is not null && q.b is not null && q.a < q.b);
        print("  offsets rise in colour order: " + (mono ? "yes" : "NO"));
        ok &= mono;
        return ok;
    }

    /// <summary>smallest changes of the two colours' counts that put them in the other order: [(sum of the changes, colour positions that change, change of the first, of the second)]</summary>
    // rcstack.py:294
    public static Lst<(long, long, long, long)> swap(Obj rec, string n1, string n2, long kmax = 6) {
        var (q1, e1) = color_of(rec, n1);
        var (q2, e2) = color_of(rec, n2);
        if (q1 is not long c1 || q2 is not long c2) {
            print("  not found:", q1 is null ? n1 : n2);
            return [];
        }
        if (rec.Get("presort").IsNone) {
            print("  no sort in this function (locals <= 128 bytes): the order is the colour creation order");
            return [];
        }
        var pre = objs(rec, "presort");
        var @base = sort_model(rec)!;
        bool first = @base.Index(c1) < @base.Index(c2);
        string s1 = e1!.Str("name"), s2 = e2!.Str("name");
        print(F("  %s: colour %d (count %d, size %d, density %d), %s: colour %d (count %d, size %d, density %d); now %s first",
            s1.Cut(0, 30), c1, pre[c1]["count"], pre[c1]["size"], density(pre[c1]),
            s2.Cut(0, 30), c2, pre[c2]["count"], pre[c2]["size"], density(pre[c2]),
            first ? s1.Cut(0, 30) : s2.Cut(0, 30)));
        var res = new Lst<(long, long, long, long)>();
        foreach (long d1 in range(-kmax, kmax + 1))
            foreach (long d2 in range(-kmax, kmax + 1)) {
                if (d1 == 0 && d2 == 0) continue;
                long a = pre[c1].Long("count") + d1, b = pre[c2].Long("count") + d2;
                if (a < 1 || b < 1) continue;
                var o = sort_model(rec, new([(c1, a), (c2, b)]))!;
                if (o.Index(c1) < o.Index(c2) != first) {
                    long moved = count(zip(o, @base), q => q.a != q.b);
                    res.Add((abs(d1) + abs(d2), moved, d1, d2));
                }
            }
        res.Sort();
        foreach (var (_, moved, d1, d2) in res.Cut(0, 12))
            print(F("    count %+d on %s, %+d on %s -> swapped; %d colour positions change in all",
                d1, s1.Cut(0, 24), d2, s2.Cut(0, 24), moved));
        if (res.Count == 0) print($"    no count change up to +-{kmax} swaps them");
        return res;
    }

    // rcstack.py:332
    public static void main(Lst<string> argv) {
        if (argv.Count < 1) {
            print(DOC);
            throw new SystemExit(2);
        }
        string addr = argv[0]; string? src = null, fn = null; Lst<string>? flags = null; bool fresh = false;
        var rest = new Lst<string>(); long i = 1;
        long kmax = 6;
        while (i < argv.Count) {
            string a = argv[i];
            if (a == "--src") {
                src = read(argv[i + 1]); i += 1;
            } else if (a == "--flags") {
                flags = argv[i + 1].Words(); i += 1;
            } else if (a == "--fn") {
                fn = argv[i + 1]; i += 1;
            } else if (a == "--max") {
                kmax = int64(argv[i + 1]); i += 1;
            } else if (a == "--fresh") {
                fresh = true;
            } else {
                rest.Add(a);
            }
            i += 1;
        }
        if (addr != "-") {
            var (dsrc, dfl) = rcwhy.draft_of(F("0x%x", int64(addr, 16)));
            if (!on(src)) src = dsrc;
            if (!on(flags)) flags = dfl;
        }
        if (!on(flags)) flags = ["/O2"];
        var (rec, d) = records(src ?? throw new TypeError("no source: name one with --src"), flags, fn, fresh);
        if (d["rc"].Truth) print("compile failed:", d["err"]);
        if (rec is null) {
            print(F("no stack packing recorded (%d functions)", objs(d, "recs").Count));
            throw new SystemExit(1);
        }
        string cmd = rest.Count > 0 ? rest[0] : "show";
        if (cmd == "show") {
            show(rec);
        } else if (cmd == "check") {
            print("function " + rec.Str("fn").Cut(0, 90));
            if (!check(rec)) throw new SystemExit(1);
        } else if (cmd == "swap") {
            swap(rec, rest[1], rest[2], kmax);
        }
    }
}
