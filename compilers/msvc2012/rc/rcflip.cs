/// <summary>rcflip - the forced-order oracle: which operand lists must be the other way round for the game's code.
/// 
/// The optimizer sorts the operands of commutative operations by a key (rcchain), in two routines: the factoring
/// sort (FactCanonSort, an inline merge sort) and the expression optimizer's sort (OptLeftWeightTree, a merge sort
/// with a comparator). This tool runs the REAL compiler under the tracer and, for chosen lists only, relinks the
/// sorted list before the compiler stores it back into its node (rcchain.flip_run). Nothing else is touched:
/// the node's own key, common subexpressions and code selection then run on the forced order, so the object code
/// shows exactly what that order does. Used to
///   - prove that a draft's residue is operand order (all wanted lists forced together -> the rows that are left),
///   - find the wanted lists without reading the assembly by hand,
///   - hand them to the numbering inverse (rcplace / rcnum) as its target.
/// 
///   rcflip ADDR [--src F] [--fn NAME] lists [--all] [--n N]   the lists whose order symbol numbers decide
///   rcflip ADDR [--src F] [--fn NAME] flip MODE:ID[,MODE:ID...]   compile with these lists forced; differing rows
///   rcflip ADDR [--src F] [--fn NAME] single [--all] [--out F]   every unit forced alone (units + 1 compiles)
///   rcflip ADDR [--src F] [--fn NAME] gt [--all] [--rounds 3] [--out F]
///                                                                residue test (2 * sqrt(units) compiles a round)
/// MODE is fact or lw, ID the index of the list's sort among the target function's sorts of that routine ("mi";
/// stable for one source + flag set). A node is sorted in several optimizer passes: all lists with the same structure
/// (operation, operands down to symbols, order ignored) are ONE unit and are forced together.
/// Forced = every run of operands with equal rank and count reversed; only inside such runs can symbol numbers change
/// the order. The operands' keys stay with their positions, so the node's own key keeps its unforced value and the
/// lists above it sort as in the base compile.
/// Only the expression optimizer's sort is forced by default: on the known-answer function (MovieImpl::Advance
/// without its 1,025 unused locals, 69 rows) forcing the six true units there gives 0 rows, forcing them in the
/// factoring sort alone changes nothing (69 rows). --fact adds the factoring sort's lists.
/// 
/// single: the whole sensitivity table, one compile per unit: rows, base addresses repaired, addresses broken. Units
/// with a gain are then forced for good, best first, each kept only when the rows go down.
/// gt (residue test): unit k is forced in the run of k mod p and in the run of k mod q (p, q coprime, p*q >= units:
/// about sqrt(units) units per run). A differing game address repaired in exactly one run of each family names its
/// unit by the two residues. Owners are forced for good and the test repeats on what is left.
/// History: a first design inverted HALF of all lists per run (binary code, 2*log2 runs); on a 10 KB function that
/// broke 700-1,800 rows per run and hid every repair (1 of 85 addresses owned, 2026-12-22). Forcing a right list
/// breaks rows, so a run must force few lists. It also let a forced list change its node's key: the list above then
/// turned round on its own and "reverse it" put it back (the six true units of the known-answer function: 46 rows
/// instead of 0).</summary>
public static partial class rcflip {
    const string DOC = """
        rcflip - the forced-order oracle: which operand lists must be the other way round for the game's code.

        The optimizer sorts the operands of commutative operations by a key (rcchain), in two routines: the factoring
        sort (FactCanonSort, an inline merge sort) and the expression optimizer's sort (OptLeftWeightTree, a merge sort
        with a comparator). This tool runs the REAL compiler under the tracer and, for chosen lists only, relinks the
        sorted list before the compiler stores it back into its node (rcchain.flip_run). Nothing else is touched:
        the node's own key, common subexpressions and code selection then run on the forced order, so the object code
        shows exactly what that order does. Used to
          - prove that a draft's residue is operand order (all wanted lists forced together -> the rows that are left),
          - find the wanted lists without reading the assembly by hand,
          - hand them to the numbering inverse (rcplace / rcnum) as its target.

          rcflip ADDR [--src F] [--fn NAME] lists [--all] [--n N]   the lists whose order symbol numbers decide
          rcflip ADDR [--src F] [--fn NAME] flip MODE:ID[,MODE:ID...]   compile with these lists forced; differing rows
          rcflip ADDR [--src F] [--fn NAME] single [--all] [--out F]   every unit forced alone (units + 1 compiles)
          rcflip ADDR [--src F] [--fn NAME] gt [--all] [--rounds 3] [--out F]
                                                                       residue test (2 * sqrt(units) compiles a round)
        MODE is fact or lw, ID the index of the list's sort among the target function's sorts of that routine ("mi";
        stable for one source + flag set). A node is sorted in several optimizer passes: all lists with the same structure
        (operation, operands down to symbols, order ignored) are ONE unit and are forced together.
        Forced = every run of operands with equal rank and count reversed; only inside such runs can symbol numbers change
        the order. The operands' keys stay with their positions, so the node's own key keeps its unforced value and the
        lists above it sort as in the base compile.
        Only the expression optimizer's sort is forced by default: on the known-answer function (MovieImpl::Advance
        without its 1,025 unused locals, 69 rows) forcing the six true units there gives 0 rows, forcing them in the
        factoring sort alone changes nothing (69 rows). --fact adds the factoring sort's lists.

        single: the whole sensitivity table, one compile per unit: rows, base addresses repaired, addresses broken. Units
        with a gain are then forced for good, best first, each kept only when the rows go down.
        gt (residue test): unit k is forced in the run of k mod p and in the run of k mod q (p, q coprime, p*q >= units:
        about sqrt(units) units per run). A differing game address repaired in exactly one run of each family names its
        unit by the two residues. Owners are forced for good and the test repeats on what is left.
        History: a first design inverted HALF of all lists per run (binary code, 2*log2 runs); on a 10 KB function that
        broke 700-1,800 rows per run and hid every repair (1 of 85 addresses owned, 2026-12-22). Forcing a right list
        breaks rows, so a run must force few lists. It also let a forced list change its node's key: the list above then
        turned round on its own and "reverse it" put it back (the six true units of the known-answer function: 46 rows
        instead of 0).

        """;
    public static readonly string OUT = rcpath.in_project("runs/flip");
    public static readonly Lst<string> MODES = ["lw"];                   // the last sort decides the emitted order (measured 2026-12-22, see below)

    // rcflip.py:51
    public static string sha(string src) => sha1(src).Cut(0, 16);

    /// <summary>identity of an operand that is not an inner node, or None (ren: a renaming of symbol numbers)</summary>
    // rcflip.py:55
    public static string? _leaf_id(rcchain.Leaf o, Func<long, long>? ren = null) {
        long k = o.kind;
        if (o.sid is long sid) return F("s%d", ren is not null ? ren(sid) : sid);
        if (k == 7) return F("c%x", o.val ?? 0);
        if (k == 8) return "f" + (o.fb ?? "").Cut(0, 16);
        if (k is 5 or 6) {
            var (b, x) = (o.@base, o.index);
            string part(rcchain.Leaf? q) => q is null ? "" : _leaf_id(q, ren) is { Length: > 0 } s ? s : "?";
            return F("m[%s,%s,%s,%s]", part(b), part(x), o.scale, o.disp);
        }
        return null;
    }

    /// <summary>per record: the node's structure, order ignored: operation and the operands down to symbols and constants.
    /// An inner operand is resolved through the last record of the same node address before its parent.
    /// ordered: a list that receives, per record, the operands' structures in their sorted order.</summary>
    // rcflip.py:71
    public static Lst<string> structure(Lst<rcchain.Rec> recs, Func<long, long>? ren = null, Lst<Lst<string>>? ordered = null) {
        Dict<long, long> last = new(); Lst<string> @out = [];
        foreach (var (i, r) in enumerate(recs)) {
            Lst<string> ids = [];
            foreach (var o in r.ops) {
                string? t = _leaf_id(o, ren);
                if (t is null) t = last.TryGet(o.p, out long j) ? @out[j] : F("k%s:%x", o.kind, o.op ?? 0);
                ids.Add(t);
            }
            string s = F("(%x%s %s)", r.op, r.inum is not null ? F(".%d", r.inum) : "", " ".Join(sorted(ids)));
            if (s.Length > 96) s = F("(%x #%s)", r.op, sha1(s).Cut(0, 12));
            @out.Add(s);
            ordered?.Add(ids);
            last[r.node] = i;
        }
        return @out;
    }

    /// <summary>what a forced compile gives: error, or the comparison with the game's code (rows, gaddr, res) and the number of lists
    /// that were relinked and that were left alone</summary>
    public sealed class Forced { public string? error; public long? rows; public long flipped, unstable; public rccmp.Res? res; public Set<long> gaddr = []; }

    // rcflip.py:94
    public partial class Flip {
        public string addr, src; public Lst<string> flags;
        public string? fn; public long group, runs;
        public Dict<string, Lst<rcchain.Rec>> R = new();
        public Dict<string, Lst<rcchain.Node>> G = new();
        public Dict<string, Dict<long, long>> bymi = new();
        public Dict<string, Lst<string>> ids = new();

        // rcflip.py:95
        public Flip(string addr, string? src = null, Lst<string>? flags = null, string? fn = null, Lst<string>? modes = null) {
            this.addr = F("0x%x", int64(addr, 16));
            string? dsrc = null; Lst<string>? dfl = null;
            try {
                (dsrc, dfl) = rcwhy.draft_of(this.addr);
            } catch (Exception e) when (e is not SystemExit || on(src)) { dfl = rcbase.flags_for(this.addr); }
            this.src = (on(src) ? src : dsrc)!;
            this.flags = new((on(flags) ? flags : dfl) ?? throw new TypeError("'NoneType' object is not iterable"));
            if (fn is null)
                try {
                    fn = rcbase.target_name(this.addr, this.src);
                } catch (Exception) {
                    fn = null;
                }
            foreach (var m in modes ?? MODES) {
                var (name, recs, _) = rcchain.records(this.src, this.flags, fn, false, m);
                if (!on(recs)) continue;
                var q = name!.RSplitBy(" #", 1);
                string fnm = q[0], g = q[1];
                if (this.fn is null) (this.fn, group) = (fnm, int64(g));
                else if (int64(g) != group) throw new ValueError(F("the recordings disagree on the function's group: %s against %d", g, group));
                R[m] = recs;
                G[m] = rcchain.build(recs, m).G;
                bymi[m] = new(enumerate(recs).Where(e => e.x.mi is not null).Select(e => (e.x.mi!.Value, e.i)));
                ids[m] = structure(recs);
            }
            if (!on(R)) throw new ValueError(F("no sort records for %s", fn));
            runs = 0;
        }

        // ---- the candidate lists
        // rcflip.py:134
        public static bool tie(rcchain.Rec r) {
            Lst<long> ks = new(r.ops.Select(o => o.key ?? 0));
            return any(zip(ks, ks.Cut(1)), q => q.a >> 16 == q.b >> 16 && q.a != q.b);
        }

        /// <summary>lists of the target function the compiler sorted, two or more operands
        /// -> [(mode, mi, pass, record index, tie)]; tie = two neighbouring keys differ only in their hash part</summary>
        // rcflip.py:138
        public Lst<(string m, long mi, long ps, long i, bool tie)> lists(bool hash_only = true) {
            Lst<(string m, long mi, long ps, long i, bool tie)> @out = [];
            foreach (var (m, recs) in R.Items)
                foreach (var (i, r) in enumerate(recs)) {
                    if (r.ops.Count < 2 || r.mi is not long mi) continue;
                    bool tie = Flip.tie(r);
                    if (hash_only && !tie) continue;
                    @out.Add((m, mi, r.ps, i, tie));
                }
            return @out;
        }

        /// <summary>lists grouped by structure over both sorts and all passes -> {unit: [(mode, mi), ...]}</summary>
        // rcflip.py:152
        public Dict<string, Lst<(string m, long mi)>> units(bool hash_only = true) {
            Dict<string, Lst<(string m, long mi)>> u = new();
            foreach (var (m, mi, _, i, _) in lists(hash_only)) u.SetDefault(ids[m][i], () => []).Add((m, mi));
            return u;
        }

        // rcflip.py:159
        public string text(string m, long i) => F("%s %s", m, rcchain.rtext(R[m][i], i < G[m].Count ? G[m][i] : null));

        // ---- one forced compile
        /// <summary>compile with the lists `items` [(mode, mi)] forced</summary>
        // rcflip.py:163
        public Forced run(IEnumerable<(string m, long mi)> items) {
            long va = int64(addr, 16);
            Lst<string> fl = [.. flags.Where(f => f != "/w"), "/w"];
            Lst<(string m, long mi)> it = new(items);
            runs += 1;
            rcchain.FlipRun d;
            if (on(it)) {
                Dict<string, Dict<long, (Lst<long>? sig, Val perm)>> tg = new();
                foreach (var (m, mi) in it) {
                    var q = R[m][bymi[m][mi]];
                    tg.SetDefault(m, () => new())[mi] = (rcchain.lw_sig(q), tie(q) ? default(Val) : "rev");
                }
                d = rcchain.flip_run(src, fl, group, tg);
                if (d.flip_fn != fn) return new Forced { error = F("group %d is %s in this run, not the target", group, d.flip_fn) };
            } else {
                var c = rccl.compile_text(src, fl, want_obj: true);
                d = new rcchain.FlipRun { rc = c.rc, obj = c.obj, funcs = c.funcs, @out = c.@out, flipped = 0 };
            }
            if (d.rc != 0 || !on(d.obj)) return new Forced { error = F("compile failed: %s", (on(d.@out) ? d.@out! : d.err ?? "").Cut(-200)) };
            long size = rctruth.size(addr);
            var G = rccmp.game(va, size);
            string nm = rcwhy.pick_target(d.funcs!, G, va) ?? throw new KeyError("None");
            var obj = new rccoff.Obj(d.obj!);
            var O = rccmp.ours(d.funcs![nm], obj, nm, va);
            var r = rccmp.compare(G, O, obj);
            (r.G, r.O) = (G, O);
            return new Forced { rows = r.rows, flipped = d.flipped, unstable = d.unstable, res = r, gaddr = new(r.gaddr) };
        }

        // rcflip.py:197
        public Obj result(Dict<string, Lst<(string m, long mi)>> U, Lst<string> keys, Lst<long> applied, Dict<long, Lst<long>> owned, Forced b, long rows0, Obj? extra = null) {
            static Val pairs(IEnumerable<(string, long)> s) => Val.Of(new Lst<Val>(s.Select(x => Val.Of(new Lst<Val> { x.Item1, x.Item2 }))));
            Obj res = new([("addr", addr), ("src_sha", sha(src)), ("base_rows", rows0), ("rows", b.rows), ("units", keys.Count),
                ("runs", runs),
                ("want", Val.Of(new Lst<Val>(applied.Select(k => Val.Of(new Obj([("k", k), ("unit", keys[k]), ("lists", pairs(U[keys[k]])),
                    ("rec", pairs(U[keys[k]].Select(q => (q.m, bymi[q.m][q.mi])))),
                    ("rows_at", Val.Of(new Lst<string>((owned.Get(k) ?? []).Select(x => F("%x", x)))))])))))),
                ("left", Val.Of(sorted(b.gaddr.Select(x => F("%x", x)))))]);
            res.Update(extra ?? new Obj());
            return res;
        }
    }

    /// <summary>two coprime moduli p &lt; q = p + 1 with p * q >= n</summary>
    // rcflip.py:208
    public static (long, long) _moduli(long n) {
        long p = 2;
        while (p * (p + 1) < n) p += 1;
        return (p, p + 1);
    }

    // rcflip.py:216
    public static Obj _write(string? @out, Obj res) {
        if (on(@out)) {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(@out!))!);
            save(@out!, Json.dumps(res, indent: 1));
        }
        return res;
    }

    /// <summary>every unit forced alone; then the units with a gain forced for good, best first -> dict</summary>
    // rcflip.py:223
    public static Obj single_test(Flip F_, bool hash_only = true, Action<string>? say = null, string? @out = null) {
        say ??= s => print(s);
        var U = F_.units(hash_only);
        Lst<string> keys = new(U.Keys);
        long n = keys.Count;
        var b = F_.run([]);
        if (on(b.error)) return new([("error", b.error)]);
        long rows0 = b.rows!.Value; var D0 = b.gaddr.Copy();
        say(F("%s: %d rows at %d game addresses; %d units, one compile each", F_.addr, rows0, D0.Count, n));
        Lst<Obj> table = [];
        foreach (long k in range(n)) {
            var x = F_.run(U[keys[k]]);
            if (on(x.error)) {
                table.Add(new([("k", k), ("unit", keys[k]), ("error", x.error!.Cut(0, 120))]));
                continue;
            }
            var (rep, brk) = (D0 - x.gaddr, x.gaddr - D0);
            table.Add(new([("k", k), ("unit", keys[k]), ("rows", x.rows), ("rep", Val.Of(sorted(rep.Select(a => F("%x", a))))), ("brk", brk.Count),
                ("unstable", x.unstable), ("flipped", x.flipped)]));
            if (on(rep) || x.rows < rows0)
                say(F("  unit %3d %-44s %3d rows, repairs %d, breaks %d (%d lists%s)",
                    k, keys[k].Cut(0, 44), x.rows, rep.Count, brk.Count, x.flipped,
                    x.unstable != 0 ? F(", %d unstable", x.unstable) : ""));
        }
        long reps(Obj t) => t["rep"].As<Lst<string>>()!.Count;
        var good = sorted(table.Where(t => t.Has("rows") && (t.Long("rows") < rows0 || reps(t) != 0)), key: t => (t.Long("rows"), -reps(t)));
        Lst<long> applied = []; Dict<long, Lst<long>> owned = new();
        foreach (long rnd in range(3)) {                               // a unit that only helps after another one is in
            bool more = false;
            foreach (var t in good) {
                long k_ = t.Long("k");
                if (applied.Contains(k_)) continue;
                var y = F_.run((applied + new Lst<long> { k_ }).SelectMany(k => U[keys[k]]));
                if (!on(y.error) && y.rows < b.rows) {
                    owned[k_] = sorted(b.gaddr - y.gaddr);
                    applied.Add(k_);
                    (b, more) = (y, true);
                }
            }
            if (!more) break;
        }
        say(F("%d units repair an address alone; %d forced for good -> %d rows (base %d)", good.Count, applied.Count, b.rows, rows0));
        return _write(@out, F_.result(U, keys, applied, owned, b, rows0, new([("table", Val.Of(table))])));
    }

    /// <summary>the units that own differing rows (see the module text) -> dict (also written to `out`)</summary>
    // rcflip.py:265
    public static Obj residue_test(Flip F_, bool hash_only = true, Action<string>? say = null, string? @out = null, long rounds = 3) {
        say ??= s => print(s);
        var U = F_.units(hash_only);
        Lst<string> keys = new(U.Keys);
        long n = keys.Count;
        if (n == 0) return new([("addr", F_.addr), ("units", 0), ("want", Val.Of(new Lst<Val>())), ("left", Val.Of(new Lst<Val>())), ("error", "no list is decided by symbol numbers")]);
        var (p, q) = _moduli(n);
        IEnumerable<(string, long)> items(Lst<long> ks) => ks.SelectMany(k => U[keys[k]]);
        Lst<long> applied = []; Dict<long, Lst<long>> owned = new(); Obj amb = new();
        var b = F_.run([]);
        if (on(b.error)) return new([("error", b.error)]);
        long rows0 = b.rows!.Value;
        say(F("%s: %d rows at %d game addresses; %d units, %d + %d runs a round", F_.addr, rows0, b.gaddr.Count, n, p, q));
        foreach (long rnd in range(rounds)) {
            var D0 = b.gaddr.Copy();
            if (!on(D0)) break;
            Dict<long, Lst<Set<long>?>> rep = new([(p, []), (q, [])]);
            foreach (long m in new[] { p, q })
                foreach (long r_ in range(m)) {
                    Lst<long> us = new(range(n).Where(k => k % m == r_ && !applied.Contains(k)));
                    if (!on(us)) {
                        rep[m].Add([]);
                        continue;
                    }
                    var x_ = F_.run(items(applied + us));
                    if (on(x_.error)) {
                        say(F("  mod %d = %d: %s", m, r_, x_.error!.Cut(0, 120)));
                        rep[m].Add(null);
                        continue;
                    }
                    rep[m].Add(D0 - x_.gaddr);
                    say(F("  round %d mod %2d = %2d: %2d units forced, %4d rows, %2d addresses repaired%s",
                        rnd + 1, m, r_, us.Count, x_.rows, rep[m][-1]!.Count,
                        x_.unstable != 0 ? F(", %d unstable", x_.unstable) : ""));
                }
            Dict<long, Lst<long>> owner = new(() => []);
            amb = new();
            foreach (long a_ in sorted(D0)) {
                Lst<long> A = new(range(p).Where(r_ => rep[p][r_] is { } s && s.Has(a_)));
                Lst<long> B = new(range(q).Where(r_ => rep[q][r_] is { } s && s.Has(a_)));
                if (!on(A) && !on(B)) continue;
                Lst<long> cands = new(range(n).Where(k => A.Contains(k % p) && B.Contains(k % q) && !applied.Contains(k)));
                if (A.Count == 1 && B.Count == 1 && cands.Count == 1) owner[cands[0]].Add(a_);
                else amb[F("%x", a_)] = Val.Of(new Lst<Lst<long>> { A, B });
            }
            var @new = sorted(owner.Keys, key: k => -owner[k].Count);
            say(F("round %d: %d units own %d addresses; %d addresses repaired but not by one unit",
                rnd + 1, @new.Count, sum(owner.Values, v => v.Count), amb.Count));
            if (!on(@new)) break;
            var x = F_.run(items(applied + @new));
            if (!on(x.error) && x.rows < b.rows && !on(x.gaddr - D0)) {
                applied.Extend(@new);
                b = x;
            } else                                                     // one at a time, the unit with the most addresses first
                foreach (long k in @new) {
                    var y = F_.run(items(applied + new Lst<long> { k }));
                    if (!on(y.error) && y.rows < b.rows) {
                        applied.Add(k);
                        b = y;
                    }
                }
            foreach (long k in @new)
                if (applied.Contains(k)) owned[k] = owner[k];
            say(F("  forced for good: %d units -> %d rows", applied.Count, b.rows));
        }
        return _write(@out, F_.result(U, keys, applied, owned, b, rows0, new([("ambiguous", Val.Of(amb))])));
    }

    // rcflip.py:333
    public static void main(Lst<string> argv) {
        if (argv.Count < 1) {
            print(DOC);
            throw new SystemExit(2);
        }
        var a = argv;
        string? opt(string k, string? d = null) => a.Contains(k) ? a[a.Index(k) + 1] : d;
        string? src = a.Contains("--src") ? read(opt("--src")!) : null;
        string cmd = next(a.Cut(1).Where(x => x is "lists" or "flip" or "single" or "gt"), "lists");
        var F_ = new Flip(a[0], src, fn: opt("--fn"), modes: a.Contains("--fact") ? ["fact", "lw"] : MODES);
        bool hash_only = !a.Contains("--all");
        if (cmd == "lists") {
            var L = F_.lists(hash_only);
            var U = F_.units(hash_only);
            print(F("%s %s: %d sorted lists with 2+ operands%s (%s), %d units",
                F_.addr, F_.fn!.Cut(0, 60), L.Count, hash_only ? " decided by symbol numbers" : "",
                ", ".Join(F_.R.Keys.Select(m => F("%s %d", m, count(L, x => x.m == m)))), U.Count));
            foreach (var (m, mi, ps, i, tie) in L.Cut(null, int64(opt("--n", "400")!)))
                print(F("  %s:%-5d p%d %s %s", m, mi, ps, tie ? "tie" : "   ", F_.text(m, i).Cut(0, 170)));
            return;
        }
        if (cmd == "flip") {
            Lst<(string, long)> ids = new(a[a.Index("flip") + 1].SplitBy(",").Where(x => on(x)).Select(x => (x.SplitBy(":")[0], int64(x.SplitBy(":")[1]))));
            var b = F_.run([]);
            var r = F_.run(ids);
            bool bad = on(r.error);
            print(F("base %s rows; with %d lists forced (%s relinked, %s unstable): %s rows",
                b.rows, ids.Count, bad ? null : r.flipped, bad ? null : r.unstable, bad ? r.error : r.rows));
            return;
        }
        string path = opt("--out") is { Length: > 0 } o ? o : OUT + "/" + F_.addr + ".json";
        var res = cmd == "single" ? single_test(F_, hash_only, @out: path) : residue_test(F_, hash_only, @out: path, rounds: int64(opt("--rounds", "3")!));
        if (on(res.Get("error"))) {
            print(res["error"]);
            throw new SystemExit(1);
        }
        var want = res["want"].As<Lst<Val>>()!;
        foreach (var w_ in want) {
            var w = w_.As<Obj>()!;
            print(F("  unit %d %s lists %s rows at %s", w["k"], w.Str("unit").Cut(0, 60), " ".Join(w.List("lists").Select(x => F("%s:%d", x[0], x[1]))).Cut(0, 50),
                " ".Join(rcprint.texts(w["rows_at"])).Cut(0, 80)));
        }
        print(F("%d rows -> %d with %d units forced (%d compiles); left: %s",
            res["base_rows"], res["rows"], want.Count, res["runs"], " ".Join(rcprint.texts(res["left"])).Cut(0, 300)));
    }
}
