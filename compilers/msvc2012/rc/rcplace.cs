/// <summary>rcplace - where to put how many unused locals so that the operand lists come out as in the game.
///
/// The optimizer orders the operands of commutative operations by a key whose low part is a hash of SYMBOL NUMBERS
/// (rcchain). A symbol number is a pool slot handed out in allocation order (rcpool), and the compiler numbers a
/// function's locals in the order of their FIRST USE in the statement stream (measured 2026-12-22, runs/probe/
/// order.cpp: declared a, b, c and used c, b, a -> numbered c, b, a; parameters first). So an unused local placed
/// before a statement takes the next number there and moves every later one. Inside an inlined helper it is numbered
/// once per expansion, when that expansion is read.
///
/// rcnum handles one block at one place. This tool handles every statement of the draft as a place:
///   1. one compile with a named marker local before every statement gives the allocation event(s) of each place,
///   2. the pool replay gives the symbol numbers for any count at any place,
///   3. the sort model gives the operand lists that turn round (the expression optimizer's last sort: it alone decides
///      the emitted order, measured with the forced-order oracle on MovieImpl::Advance, 2026-12-22),
///   4. all settings (place x count) fall into a few thousand DISTINCT outcomes (Advance: 376,832 settings -> 1,737),
///   5. the outcomes are ranked with the oracle's sensitivity table (rcflip ADDR single -> runs/flip/ADDR.json:
///      the rows each list costs or repairs when forced alone; first-order sum) and compiled best first,
///   6. the best compiled plan becomes the base and one more block is searched on top of it (--depth).
///
///   rcplace ADDR [--src F] [--fn NAME] pos                       the places and their allocation events
///   rcplace ADDR [--src F] [--fn NAME] [--table JSON] solve [--nmax 2048] [--depth 2] [--budget 240] [--out F]
/// Without a sensitivity table the outcomes that turn the fewest lists are compiled first. Every compiled plan is
/// kept in runs/place/ADDR.json.</summary>
public static partial class rcplace {
    const string DOC = """
        rcplace - where to put how many unused locals so that the operand lists come out as in the game.

        The optimizer orders the operands of commutative operations by a key whose low part is a hash of SYMBOL NUMBERS
        (rcchain). A symbol number is a pool slot handed out in allocation order (rcpool), and the compiler numbers a
        function's locals in the order of their FIRST USE in the statement stream (measured 2026-12-22, runs/probe/
        order.cpp: declared a, b, c and used c, b, a -> numbered c, b, a; parameters first). So an unused local placed
        before a statement takes the next number there and moves every later one. Inside an inlined helper it is numbered
        once per expansion, when that expansion is read.

        rcnum handles one block at one place. This tool handles every statement of the draft as a place:
          1. one compile with a named marker local before every statement gives the allocation event(s) of each place,
          2. the pool replay gives the symbol numbers for any count at any place,
          3. the sort model gives the operand lists that turn round (the expression optimizer's last sort: it alone decides
             the emitted order, measured with the forced-order oracle on MovieImpl::Advance, 2026-12-22),
          4. all settings (place x count) fall into a few thousand DISTINCT outcomes (Advance: 376,832 settings -> 1,737),
          5. the outcomes are ranked with the oracle's sensitivity table (rcflip ADDR single -> runs/flip/ADDR.json:
             the rows each list costs or repairs when forced alone; first-order sum) and compiled best first,
          6. the best compiled plan becomes the base and one more block is searched on top of it (--depth).

          rcplace ADDR [--src F] [--fn NAME] pos                       the places and their allocation events
          rcplace ADDR [--src F] [--fn NAME] [--table JSON] solve [--nmax 2048] [--depth 2] [--budget 240] [--out F]
        Without a sensitivity table the outcomes that turn the fewest lists are compiled first. Every compiled plan is
        kept in runs/place/ADDR.json.

        """;
    public static readonly Rx PMARK = re.compile(@"^__kqp(\d+)$");
    public static readonly string FLIPS = rcpath.in_project("runs/flip");
    public static readonly string PLACE = rcpath.in_project("runs/place");
    public static readonly Lst<long> PROBES = [1, 31, 32, 33, 64, 1023, 1024, 1025];      // counts that tell two allocation points apart

    // rcplace.py:42
    public static string sha(string src) => sha1(src).Cut(0, 16);

    static string indent(string l) => l.Cut(0, l.Length - l.LStrip().Length);

    /// <summary>the source with one named marker local before each of the given (0-based) lines</summary>
    // rcplace.py:46
    public static string mark_lines(string src, IEnumerable<long> lines) {
        var L = src.SplitBy("\n");
        foreach (long i in sorted(new Set<long>(lines), reverse: true)) {
            string ind = indent(L[i]);
            L.Insert(i, F("%sint __kqp%d = 0; (void)__kqp%d;", ind, i, i));
        }
        return "\n".Join(L);
    }

    /// <summary>plan = {0-based line: count} -> the source with COUNT unused locals before each line (sortcheck's form)</summary>
    // rcplace.py:55
    public static string pads_at(string src, Dict<long, long> plan) {
        var L = src.SplitBy("\n");
        Lst<long> ids = new(re.findall(@"\b__kq(\d+)\b", src).Select(x => int64(x)));
        long q = on(ids) ? max(ids) + 1 : 0;
        foreach (long i in sorted(plan.Keys, reverse: true)) {
            long n = plan[i];
            if (n <= 0) continue;
            string ind = indent(L[i]);
            L.SetCut(i, i, new Lst<string>(range(n).Select(k => F("%sint __kq%d = 0; (void)__kq%d;", ind, q + k, q + k))));
            q += n;
        }
        return "\n".Join(L);
    }

    /// <summary>the recorded sorts of one kind (mode) as the model reads them: roots: the lists whose order can depend on symbol numbers, final: the last one of each unit, need: the records they are computed from,
    /// ids: the structure of every record (rcflip.structure), unit: structure -> its final list</summary>
    public sealed class Part {
        public string mode = ""; public Lst<rcchain.Rec> recs = []; public Lst<rcchain.Node> G = []; public Lst<long> mk0 = [], roots = [], final = [], need = [];
        public Lst<string> ids = []; public Dict<string, long> unit = new();
    }
    /// <summary>a compiled plan: rows that differ (null: it did not compile), {line: count}, the predicted change, number of lists turned</summary>
    public sealed class Tried { public long? rows; public Dict<long, long> plan = new(); public long pred, lists; }

    static Obj planobj(Dict<long, long> plan) => new(plan.Items.Select(q => (str(q.k), (Val)q.v)));

    // rcplace.py:70
    public partial class Model {
        public Action<string> say; public string addr, src; public Lst<string> flags; public string? fn, name;
        public Lst<(string k, long cls, long num, long ph, long n)> ev; public Lst<string?> nm;
        public rcpool.Layout L; public rcpool.Fast F;
        public Lst<Part> parts = []; public Lst<long> sids;
        public Dict<long, Lst<long>>? places; public bool? exact;
        public Lst<(Lst<long> es, long ln)>? _points;
        public Dict<(long, string, string), Dict<Set<(long pi, long i)>, (long d, long ln)>>? _outs;

        // rcplace.py:71
        public Model(string addr, string? src = null, Lst<string>? flags = null, string? fn = null, Lst<string>? modes = null, Action<string>? say = null) {
            modes ??= ["lw"];
            this.say = say ??= s => print(s);
            this.addr = Fmt.F("0x%x", int64(addr, 16));
            string? dsrc = null; Lst<string>? dfl = null;
            try {
                (dsrc, dfl) = rcwhy.draft_of(this.addr);
            } catch (Exception e) when (e is not SystemExit) {
            }
            this.src = on(src) ? src! : dsrc!;
            this.flags = new(on(flags) ? flags! : dfl!);
            if (fn is null)
                try {
                    fn = rcbase.target_name(this.addr, this.src);
                } catch (Exception e) when (e is not SystemExit) {
                    fn = null;
                }
            this.fn = fn;
            double t0 = time();
            (name, ev, nm, _) = rcalloc.records_named(this.src, this.flags, fn);
            if (!on(ev)) throw new ValueError(Fmt.F("no allocation record for %s", fn));
            L = new(ev);
            F = new(L);
            foreach (string mode in modes) {
                var (cname, recs, _) = rcchain.records(this.src, this.flags, name, false, mode);
                if (!on(recs)) continue;
                var (G, mk0, _) = rcchain.build(recs, mode);
                var roots = rcchain.movable(G, mk0);
                // units over the optimizer passes (same structure, rcflip.structure); the last instance of a unit is
                // its final order
                var ids = rcflip.structure(recs);
                Dict<string, long> last = new();
                foreach (long i in roots) {
                    var r = recs[i];
                    string u = ids[i];
                    if (!last.TryGet(u, out long j) || cmp((r.ps, i), (recs[j].ps, j)) >= 0) last[u] = i;
                }
                var final = sorted(new Set<long>(last.Values));
                parts.Add(new() { mode = mode, recs = recs, G = G, mk0 = mk0, roots = roots, final = final,
                    need = rcchain.closure(G, final), ids = ids, unit = new(final.Select(i => (ids[i], i))) });
            }
            sids = _sids(enumerate(parts).SelectMany(q => q.x.need.Select(i => (q.i, i))), closed: true);
            places = null;
            exact = null;
            say(Fmt.F("%s %s: %d allocation events; %s (%.0f s)",
                this.addr, (on(name) ? name! : "?").Cut(0, 50), ev.Count,
                ", ".Join(parts.Select(P => Fmt.F("%s %d lists (%d final)", P.mode, P.roots.Count, P.final.Count))),
                time() - t0));
        }

        // ---- helpers
        /// <summary>symbol numbers the records in items read (items = [(part, record)])</summary>
        // rcplace.py:129
        public Lst<long> _sids(IEnumerable<(long pi, long i)> items, bool closed = false) {
            Set<long> @out = [];
            foreach (var (pi, i) in items)
                foreach (var o in parts[pi].recs[i].ops)
                    foreach (var x in new[] { o, o.@base, o.index })
                        if (x is not null && x.sid is long s) @out.Add(s);
            return sorted(@out);
        }

        /// <summary>a cheap evaluator for some final lists only: roots = [(part, record)] -> f(inserts) = those that turn</summary>
        // rcplace.py:139
        public Func<Lst<(long cls, long count, long at)>, Set<(long pi, long i)>> subset(IEnumerable<(long pi, long i)> roots) {
            Dict<long, Lst<long>> by = new(() => []);
            foreach (var (pi, i) in roots) by[pi].Add(i);
            Dict<long, Lst<long>> need = new(by.Items.Select(q => (q.k, rcchain.closure(parts[q.k].G, q.v))));
            var sids = _sids(need.Items.SelectMany(q => q.v.Select(i => (q.k, i))));

            Set<(long pi, long i)> f(Lst<(long cls, long count, long at)> ins) {
                if (!on(ins)) return [];
                var @new = F.numbers(ins, want: sids);
                long ren(long s) => @new.Get(s, s);
                Set<(long pi, long i)> @out = [];
                foreach (var (pi, rs) in by.Items) {
                    var P = parts[pi];
                    var got = rcchain.whatif(P.G, P.mk0, need[pi], rs, ren);
                    @out.Update(got.Keys.Select(i => (pi, i)));
                }
                return @out;
            }
            return f;
        }

        /// <summary>every final list that a set of inserts [(class, count, event)] turns round -> {(part, record)}</summary>
        // rcplace.py:160
        public Set<(long pi, long i)> flips(Lst<(long cls, long count, long at)> ins) {
            if (!on(ins)) return [];
            var @new = F.numbers(ins, want: sids);
            long ren(long s) => @new.Get(s, s);
            Set<(long pi, long i)> @out = [];
            foreach (var (pi, P) in enumerate(parts)) {
                var got = rcchain.whatif(P.G, P.mk0, P.need, P.final, ren);
                @out.Update(got.Keys.Select(i => (pi, i)));
            }
            return @out;
        }

        // rcplace.py:172
        public string text(long pi, long i) {
            var P = parts[pi];
            return Fmt.F("%s %s", P.mode, rcchain.rtext(P.recs[i], P.G[i]));
        }

        // ---- the places
        static readonly Rx MARKNAME = re.compile(@"__kqp(\d+)"), ERRLINE = re.compile(@"\((\d+)\)\s*:\s*(?:fatal )?error");

        /// <summary>-> {0-based source line: (allocation events in the UNMARKED stream)}; one traced compile</summary>
        // rcplace.py:177
        public Dict<long, Lst<long>> find_places() {
            if (this.places is not null) return this.places;
            var L = src.SplitBy("\n");
            var cand = rcbase.code_lines(L);
            Lst<string> fl = [.. flags.Where(f => f != "/w"), "/w"];
            string? msrc = null; bool compiled = false;
            foreach (long _ in range(6)) {
                msrc = mark_lines(src, cand);
                var c = rccl.compile_text(msrc, fl);
                if (c.rc == 0) {
                    compiled = true;
                    break;
                }
                string @out = c.@out ?? "";
                Set<long> bad = new(MARKNAME.findall(@out).Select(x => int64(x)));
                if (!on(bad)) {
                    // error lines of the marked file -> the markers next to them
                    var order = sorted(cand);
                    Dict<long, long> at = new(enumerate(order).Select(q => (q.x + q.i, q.x)));          // marked line index -> candidate
                    foreach (var m in ERRLINE.finditer(@out)) {
                        long n = int64(m.g(1)) - 1;
                        foreach (long x in range(n - 2, n + 3))
                            if (at.Has(x)) bad.Add(at[x]);
                    }
                }
                if (!on(bad)) throw new ValueError(Fmt.F("the marked source does not compile: %s", @out.Cut(-300)));
                cand = new(cand.Where(i => !bad.Has(i)));
            }
            if (!compiled) throw new ValueError("the marked source does not compile after 6 rounds");
            var (name, ev, nm, _) = rcalloc.records_named(msrc!, flags, fn);
            if (!on(ev)) throw new ValueError("no allocation record for the marked source");
            Dict<long, Lst<long>> places = new(() => []);
            long k = 0; Set<long> live = []; Lst<(string, long, long, long)> rest = [];
            foreach (var (i, (e, n)) in enumerate(zip(ev, nm))) {
                var m = on(n) ? PMARK.match(n!) : null;
                if (e.k == "A" && m is not null) {
                    places[int64(m.g(1))].Add(i - k);
                    live.Add(e.num);
                    k += 1;
                } else if (e.k == "F" && live.Has(e.num)) {
                    live.Discard(e.num);
                    k += 1;
                } else {
                    if (e.k == "A" && live.Has(e.num)) live.Discard(e.num);                       // the number went to another symbol
                    rest.Add((e.k, e.cls, e.ph, e.n));
                }
            }
            Lst<(string, long, long, long)> @base = new(this.ev.Select(e => (e.k, e.cls, e.ph, e.n)));
            exact = rest == @base;
            if (exact == false) {
                long d = next(enumerate(zip(rest, @base)).Where(q => q.x.a != q.x.b).Select(q => q.i), min(rest.Count, @base.Count));
                say(Fmt.F("note: the marked stream differs from the draft's at event %d (%d against %d events): places "
                    + "are approximate after it", d, rest.Count, @base.Count));
            }
            this.places = new(places.Items.Select(q => (q.k, q.v)));
            return this.places;
        }

        // ---- the wanted lists
        /// <summary>the units rcflip found (single / gt) as final lists of both sorts -> ({(part, record)}, text)</summary>
        // rcplace.py:237
        public (Set<(long pi, long i)>, string) wanted(string? path = null) {
            string p = on(path) ? path! : FLIPS + "/" + addr + ".json", pname = Path.GetFileName(p);
            if (!File.Exists(p)) return ([], Fmt.F("no wanted lists (%s missing)", pname));
            var d = Json.obj(p);
            if (on(d.Get("src_sha")) && d["src_sha"] != sha(src)) return ([], Fmt.F("the wanted lists in %s are for another source", pname));
            Set<(long pi, long i)> @out = []; long miss = 0;
            Lst<Val> want = on(d.Get("want")) ? d.List("want") : [];
            foreach (var w in want) {
                string? unit = w.As<Obj>()!.StrOr("unit");
                Lst<(long, long)> hit = unit is null ? [] : new(enumerate(parts).Where(q => q.x.unit.Has(unit)).Select(q => (q.i, q.x.unit[unit])));
                if (on(hit)) @out.Update(hit);
                else miss += 1;
            }
            return (@out, Fmt.F("%d wanted lists from %s (%d of its %d units have no movable final list)",
                @out.Count, pname, miss, want.Count));
        }

        /// <summary>the forced-order sensitivity table (rcflip single) -> ({unit: rows forced alone - base rows}, text)</summary>
        // rcplace.py:255
        public (Dict<string, long>, string) gains(string? path = null) {
            string p = on(path) ? path! : FLIPS + "/" + addr + ".json", pname = Path.GetFileName(p);
            if (!File.Exists(p)) return (new(), Fmt.F("no sensitivity table (%s missing; rcflip %s single writes it)", pname, addr));
            var d = Json.obj(p);
            if (on(d.Get("src_sha")) && d["src_sha"] != sha(src)) return (new(), Fmt.F("the sensitivity table in %s is for another source", pname));
            Lst<Val> table = on(d.Get("table")) ? d.List("table") : [];
            Dict<string, long> g = new(table.Select(t => t.As<Obj>()!).Where(t => t.Opt("rows") is not null && on(t.StrOr("unit"))).Select(t => (t.Str("unit"), t.Long("rows") - d.Long("base_rows"))));
            return (g, Fmt.F("%d units in the sensitivity table %s; %d lower the rows when forced alone",
                g.Count, pname, count(g.Values, v => v < 0)));
        }

        /// <summary>first-order row change of a set of turned lists: the sum of their single effects; a list without a
        /// measurement counts +1</summary>
        // rcplace.py:268
        public long predict(Set<(long pi, long i)> S, Dict<string, long> gain) => sum(S.Select(q => gain.Get(parts[q.pi].ids[q.i], 1)));

        // ---- the search
        /// <summary>the distinct allocation points; of points that renumber the watched symbols alike (probe counts) only
        /// the first -> [(events, 0-based line)]</summary>
        // rcplace.py:274
        public Lst<(Lst<long> es, long ln)> points(Action<string>? say = null) {
            say ??= this.say;
            if (_points is null) {
                var places = find_places();
                Dict<string, (Lst<long> es, long ln)> byev = new();
                foreach (long ln in sorted(places.Keys)) byev.SetDefault(str(places[ln]), (places[ln], ln));
                Dict<string, (Lst<long> es, long ln)> sig = new();
                foreach (var (es, ln) in byev.Values) {
                    string k = "|".Join(PROBES.Select(d => " ".Join(sorted(F.numbers(es.Select(e => (4L, d, e)), want: sids).Items.Select(q => (q.k, q.v))).Select(q => $"{q.k}:{q.v}"))));
                    sig.SetDefault(k, (es, ln));
                }
                _points = new(sig.Values);
                say(Fmt.F("%d places, %d distinct allocation points, %d that renumber the watched symbols differently%s",
                    places.Count, byev.Count, _points.Count, exact == true ? "" : " (places approximate)"));
            }
            return _points;
        }

        /// <summary>every setting of ONE more block of unused locals (allocation point x count) -> the final lists it turns,
        /// grouped: {set of (part, record): (count, line)}, the smallest count of each set. A complete enumeration is
        /// kept for the next call with the same arguments.</summary>
        // rcplace.py:292
        public Dict<Set<(long pi, long i)>, (long d, long ln)> outcomes(long nmax = 2048, Lst<(long cls, long count, long at)>? base_ins = null, IEnumerable<long>? skip_ = null, Action<string>? say = null, double? deadline = null) {
            base_ins ??= [];
            Set<long> skip = new(skip_ ?? []);
            var memo = _outs ??= new();
            var key = (nmax, str(base_ins), str(sorted(skip)));
            if (memo.TryGet(key, out var known)) return known;
            var allfin = sorted(enumerate(parts).SelectMany(q => q.x.final.Select(i => (q.i, i))));
            var f = subset(allfin);
            Dict<Set<(long pi, long i)>, (long d, long ln)> @out = new(); bool cut = false;
            foreach (var (es, ln) in points(say)) {
                if (skip.Has(ln)) continue;
                if (deadline is double dl && dl != 0 && time() > dl) {
                    cut = true;
                    break;
                }
                foreach (long d in range(1, nmax + 1)) {
                    var S = f(base_ins + new Lst<(long cls, long count, long at)>(es.Select(e => (4L, d, e))));
                    if (on(S) && (!@out.TryGet(S, out var had) || d < had.d)) @out[S] = (d, ln);
                }
            }
            if (!cut) memo[key] = @out;
            return @out;
        }

        Lst<(Set<(long pi, long i)> S, (long d, long ln) at)> rank(Dict<Set<(long pi, long i)>, (long d, long ln)> outs, Dict<string, long> gain) =>
            sorted(outs.Items.Select(q => (q.k, q.v)), kv => (predict(kv.k, gain), (long)kv.k.Count, kv.v.d));

        /// <summary>equal-budget check of the ranking (2026-12-22): BUDGET outcomes best predicted first against BUDGET
        /// outcomes drawn at random, once per seed -> (draft rows, best rows ranked, [best rows per random draw])</summary>
        // rcplace.py:319
        public (long, long, Lst<long>) control(Dict<string, long> gain, long nmax = 2048, long budget = 55, Lst<long>? seeds = null, Action<string>? say = null) {
            seeds ??= [1, 2, 3];
            say ??= this.say;
            var r0 = rcblock.compile_rows(addr, src, flags).r!;
            var outs = outcomes(nmax, say: say);
            var ranked = rank(outs, gain);
            Dict<Set<(long pi, long i)>, long?> cache = new();

            long best_of(Lst<(Set<(long pi, long i)> S, (long d, long ln) at)> lst) {
                long best = r0.rows;
                foreach (var (S, (d, ln)) in lst) {
                    if (!cache.Has(S)) cache[S] = rcblock.compile_rows(addr, pads_at(src, new([(ln, d)])), flags).r?.rows;
                    if (cache[S] is long c && c < best) best = c;
                }
                return best;
            }
            long top = best_of(ranked.Cut(0, budget));
            Lst<long> rnd = [];
            foreach (long sd in seeds) {
                Lst<(Set<(long pi, long i)> S, (long d, long ln) at)> lst = new(outs.Items.Select(q => (q.k, q.v)));
                new Rand(sd).shuffle(lst);
                rnd.Add(best_of(lst.Cut(0, budget)));
            }
            return (r0.rows, top, rnd);
        }

        /// <summary>-> (draft rows, best rows, best plan {0-based line: count}, tried [{"rows", "plan", "pred", "lists"}])</summary>
        // rcplace.py:347
        public (long? r0, long? rows, Dict<long, long> plan, Lst<Tried> tried) solve(Dict<string, long>? gain = null, long nmax = 2048, long depth = 2, long budget = 240, Action<string>? say = null, double? deadline = null) {
            say ??= this.say;
            gain ??= new();
            var r0 = rcblock.compile_rows(addr, src, flags).r;
            if (r0 is null) return (null, null, new(), []);
            (long rows, Dict<long, long> plan) best = (r0.rows, new());
            Lst<(long cls, long count, long at)> base_ins = []; Lst<Tried> tried = []; Set<Set<(long pi, long i)>> seen = [new()];
            var places = find_places();
            bool late() => deadline is double dl && dl != 0 && time() > dl;
            foreach (long level in range(depth)) {
                double t0 = time();
                if (late()) break;
                var outs = outcomes(nmax, base_ins, skip_: best.plan.Keys, say: say,
                    deadline: deadline is double dl && dl != 0 ? t0 + 0.6 * (dl - t0) : null);
                var ranked = rank(outs, gain);
                say(Fmt.F("block %d: %d distinct outcomes of %d settings (%.0f s); compiling up to %d, best predicted first",
                    level + 1, outs.Count, points().Count * nmax, time() - t0, budget));
                t0 = time(); long n = 0; var cur = best;
                foreach (var (S, (d, ln)) in ranked) {
                    if (seen.Has(S)) continue;
                    seen.Add(S);
                    if (n >= budget || late()) break;
                    n += 1;
                    var plan = best.plan.Copy();
                    plan[ln] = d;
                    long? got = rcblock.compile_rows(addr, pads_at(src, plan), flags).r?.rows;
                    long pred = predict(S, gain);
                    tried.Add(new() { rows = got, plan = plan, pred = pred, lists = S.Count });
                    if (got is long g && g < cur.rows) {
                        cur = (g, plan);
                        say(Fmt.F("  %3d rows: %s (compile %d, predicted %+d, %d lists turned)",
                            g, ", ".Join(sorted(plan.Keys).Select(l => Fmt.F("%d before line %d", plan[l], l + 1))), n, pred, S.Count));
                        if (g == 0) break;
                    }
                }
                say(Fmt.F("block %d: %d compiles (%.0f s), %d -> %d rows", level + 1, n, time() - t0, best.rows, cur.rows));
                if (cur.rows >= best.rows) break;
                best = cur;
                base_ins = new(sorted(best.plan.Keys).SelectMany(l => places[l].Select(e => (4L, best.plan[l], e))));
                if (best.rows == 0) break;
            }
            Directory.CreateDirectory(PLACE);
            save(PLACE + "/" + addr + ".json", Json.dumps(
                new Obj([("addr", addr), ("src_sha", sha(src)), ("draft_rows", r0.rows), ("rows", best.rows),
                    ("plan", Val.Of(planobj(best.plan))),
                    ("tried", Val.Of(new Lst<Obj>(tried.Select(t => new Obj([("rows", t.rows), ("plan", Val.Of(planobj(t.plan))), ("pred", t.pred), ("lists", t.lists)])))))]), indent: 0));
            return (r0.rows, best.rows, best.plan, tried);
        }
    }

    /// <summary>the pipeline lane's step, inside SECS (2026-12-22):
    ///   1. the placement model enumerates every outcome of one block of unused locals (no compile),
    ///   2. only the lists some outcome turns are tested, and lists that always turn together as ONE bundle: each bundle
    ///      forced in the running compiler (rcflip), one light compile,
    ///   3. the outcomes are compiled best predicted first (Model.solve).
    /// Lists no placement can turn are not tested here; `rcflip ADDR single` tests all of them (a list that repairs
    /// rows there and is unreachable here names a lever the search lacks).
    /// -> {"units", "outcomes", "reachable", "bundles", "tested", "lower", "base_rows", "rows", "plan", "tried",
    ///     "text" (the best candidate, when it lowers the rows), "note"}</summary>
    // rcplace.py:401
    public static Obj lane_step(string addr, string? src = null, Lst<string>? flags = null, double secs = 600, Action<string>? say = null, long nmax = 2048) {
        say ??= _ => { };
        double t_end = time() + secs;
        rcflip.Flip F_ = new(addr, src, flags);
        var U = F_.units(true);
        Obj @out = new([("units", U.Count), ("lower", 0)]);
        if (!on(U)) {
            @out["note"] = "no operand list is decided by symbol numbers";
            return @out;
        }
        Model M = new(addr, F_.src, F_.flags, say: say);
        var outs = M.outcomes(nmax, deadline: time() + 0.35 * secs, say: say);
        Dict<string, Set<long>> member = new(() => []);                   // unit -> the outcomes that turn it
        foreach (var (n, S) in enumerate(outs.Keys))
            foreach (var (pi, i) in S) member[M.parts[pi].ids[i]].Add(n);
        Dict<string, Lst<string>> bundles = new(() => []);                 // lists that always turn together: one forced compile
        foreach (string u in sorted(member.Keys))
            if (U.Has(u)) bundles[str(sorted(member[u]))].Add(u);
        @out.Update([("outcomes", outs.Count), ("reachable", member.Count), ("bundles", bundles.Count)]);
        if (!on(bundles)) {
            @out["note"] = "no placement of unused locals turns a symbol-number-decided list";
            return @out;
        }
        var b = F_.run([]);
        if (b.rows is null) {
            @out["note"] = F("base compile failed: %s", F("%s", b.error).Cut(0, 120));
            return @out;
        }
        long @base = b.rows.Value; Dict<string, long> gain = new(); Lst<Obj> table = [];
        foreach (var us in sorted(bundles.Values, us => (-(long)us.Count, us))) {
            if (time() > t_end - 0.4 * secs) break;
            var x = F_.run(us.SelectMany(u => U[u]));
            if (x.rows is not long rows_) continue;
            gain[us[0]] = rows_ - @base;                      // the bundle's effect counts once in an outcome's sum
            foreach (string u in us.Cut(1)) gain[u] = 0;
            table.Add(new([("units", Val.Of(us)), ("rows", rows_)]));
        }
        long lower = count(gain.Values, v => v < 0);
        @out.Update([("base_rows", @base), ("tested", table.Count), ("lower", lower)]);
        Directory.CreateDirectory(FLIPS);
        save(FLIPS + "/" + addr + ".bundles.json", Json.dumps(
            new Obj([("addr", addr), ("src_sha", sha(F_.src)), ("base_rows", @base), ("bundles", Val.Of(table))])));
        if (lower == 0) {
            @out["note"] = F("no reachable bundle lowers the rows when forced (%d tested)", table.Count);
            return @out;
        }
        var (r0, rows, plan, tried) = M.solve(gain, nmax: nmax, deadline: t_end, say: say);
        @out.Update([("rows", rows), ("plan", Val.Of(planobj(plan))), ("tried", tried.Count)]);
        if (on(plan) && rows is not null && r0 is not null && rows < r0) @out["text"] = pads_at(M.src, plan);
        return @out;
    }

    // rcplace.py:463
    public static void main(Lst<string> argv) {
        if (argv.Count < 1) {
            print(DOC);
            throw new SystemExit(2);
        }
        var a = argv;
        string? opt(string k, string? d = null) => a.Contains(k) ? a[a.Index(k) + 1] : d;
        string? src = a.Contains("--src") ? read(opt("--src")!) : null;
        string cmd = next(a.Cut(1).Where(x => x is "pos" or "solve"), "pos");
        Model M = new(a[0], src, fn: opt("--fn"));
        if (cmd == "pos") {
            var pl = M.find_places();
            print(F("%d places; marked stream %s the draft's", pl.Count, M.exact == true ? "equals" : "DIFFERS from"));
            var L = M.src.SplitBy("\n");
            foreach (long ln in sorted(pl.Keys).Cut(0, int64(opt("--n", "60")!)))
                print(F("  line %5d  events %-28s %s", ln + 1, " ".Join(pl[ln].Cut(0, 5).Select(e => str(e))) + (pl[ln].Count > 5 ? F(" .. (%d)", pl[ln].Count) : ""), L[ln].Strip().Cut(0, 90)));
            return;
        }
        var (gain, note) = M.gains(opt("--table"));
        print(note);
        var (r0, rows, plan, tried) = M.solve(gain, int64(opt("--nmax", "2048")!), int64(opt("--depth", "2")!), int64(opt("--budget", "240")!));
        if (r0 is null) {
            print("the draft does not compile");
            throw new SystemExit(1);
        }
        print(F("draft %d rows -> best %d rows%s (%d plans compiled)",
            r0, rows, !on(plan) ? "" : " with " + ", ".Join(sorted(plan.Keys).Select(l => F("%d unused locals before line %d", plan[l], l + 1))), tried.Count));
        if (a.Contains("--out") && on(plan)) {
            save(opt("--out")!, pads_at(M.src, plan), crlf: false);
            print("written", opt("--out"));
        }
    }
}
