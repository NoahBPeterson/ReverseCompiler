/// <summary>rcun: stage B of the reverse compiler: the optimizer's instruction list back to a list the front end could have made.
/// 
///     undo(F) -> F'      F = snapshot of rcil0.capture at GlobalOptimize:leave; F' can be printed by rcil2c
/// 
/// Every inverse names the routine it undoes; the fixed-point test (rcfix) decides whether it is right: F', printed and
/// compiled, has to come back to F.
/// 
///   cse      GoptOptimizeBlock / HshEnterAssign / GoptOptimizeLoop: a value needed more than once is kept in a compiler
///            temporary (symbol kind 3 without a front-end record) that the operation writes directly; a local of the text
///            gets its value through a copy (0x510).  Undone by repeating the expression at every use.  Behind a store that
///            changes the expression's own operands the value was read back from where it had been stored
///            (store-to-load forwarding).
///   param    GoptSimpleConstantFoldFunc merges (x + c1) + c2 before anything else runs: where such a pair is left, x + c1 was
///            a variable then, and one without a name now (GoptCanCopyValue puts the shared value only into nameless ones):
///            the parameter of an inlined function.</summary>
public static partial class rcun {
    /// <summary>not repeatable: calls, volatile, copies, phi</summary>
    public static readonly Set<long> SIDE = [0x545, 0x511, 0x525, 0x527, 0x577, 0x579, 0x581, 0x529, 0x552];
    public const long MAXTREE = 60, MAXROWS = 6000;

    /// <summary>a read of a variable: (row position, leaf)</summary>
    public readonly record struct Use(long m, rcil.Leaf o);
    /// <summary>what a read gets in place of the variable: value / place / own, the row, the leaf of the place</summary>
    public readonly record struct Step(long m, rcil.Leaf o, string what, long w, rcil.Leaf? q);
    /// <summary>a memory place that holds a variable: rows that make it so, one of them, its leaf, variables and loads the address depends on</summary>
    public sealed record Place(Set<long> gen, long w, rcil.Leaf o, Set<long> V, Lst<string> M);

    // rcun.py:24
    public partial class Un {
        /// <summary>variables that stay (rcfix.lost)</summary>
        public Set<Val> keep;
        public rcil.Fun F;
        public Dict<long, rcil.Sym> syms;
        /// <summary>addresses of invented rows, leaves and symbols</summary>
        public long @new;
        public Lst<Val> log = [];
        public Lst<rcil.Row> rows = [];
        public Dict<long, Lst<long>> tuse = new(), vdef = new();
        public Dict<long, long> tdef = new();
        public Dict<long, long?> one = new();
        public Lst<long> open = [];
        /// <summary>basic blocks: (first, end) row positions</summary>
        public Lst<(long, long)> blk = [];
        /// <summary>block of each row position</summary>
        public Lst<long> of = [];
        public Lst<Lst<long>> succ = [], pred = [];

        // rcun.py:25
        public Un(rcil.Fun F) {
            keep = F.keep ?? [];
            this.F = F.deepcopy();
            syms = this.F.syms;
            @new = 1L << 40;
        }

        // ---- helpers
        // rcun.py:33
        public long fresh() => ++@new;

        // rcun.py:37
        public long key(long s) => syms.Get(s)?.@base is long b && b != 0 ? b : s;

        // rcun.py:41
        public bool istemp(rcil.Leaf o) {
            var d = o.sym is long s ? syms.Get(s) : null;
            return o.k == 1 && d is not null && !on(d.phys) && !on(d.name);
        }

        // rcun.py:46
        public static Set<long> inner(rcil.Row r) {
            var a = new Set<long>();
            foreach (var o in both(r))
                if (o.k is 5 or 6) {
                    if (o.@base is long b && b != 0) a.Add(b);
                    if (o.index is long x && x != 0) a.Add(x);
                }
            return a;
        }
        /// <summary>r["src"] + r["dst"]</summary>
        static Lst<rcil.Leaf> both(rcil.Row r) => r.src! + r.dst!;

        /// <summary>definitions of temporaries and variables, by row position</summary>
        // rcun.py:49
        public void index() {
            rows = F.rows.Copy();
            (tdef, vdef, one, open) = (new(), new(), new(), []);
            tuse = new();
            foreach (var (n, r) in enumerate(rows)) {
                if ((r.fl & 1) == 0) continue;
                var inn = inner(r);
                foreach (var o in r.src!.Concat(r.dst!.Where(o => inn.Has(P(o)))))
                    if (istemp(o)) tuse.SetDefault(key(o.sym!.Value), []).Add(n);
                foreach (var o in r.dst!) {
                    if (inn.Has(P(o))) continue;
                    if (istemp(o)) tdef[key(o.sym!.Value)] = n;
                    else if (o.k == 2) vdef.SetDefault(key(o.sym!.Value), []).Add(n);
                }
            }
            flow();
        }
        /// <summary>o["p"]</summary>
        static long P(rcil.Leaf o) => o.p!.Value;

        /// <summary>basic blocks over row positions: self.blk = [(first, end)], self.succ, self.pred, self.of[position]</summary>
        // rcun.py:70
        public void flow() {
            var R = rows;
            var at = new Dict<long, long>();
            foreach (var (n, r) in enumerate(R)) if (r.kind == 0x1a) at[F.labels[r.p!.Value]] = n;
            var lead = new Set<long> { 0 }; var tgt = new Dict<long, Lst<long>>();
            foreach (var (n, r) in enumerate(R))
                if (r.kind == 0x1a) lead.Add(n);
                else if ((r.fl & 1) != 0 && r.kind is 0x11 or 0x13) {
                    var t = new Lst<long>();
                    foreach (var o in r.src!) if (o.k == 4 && o.label is long l && at.TryGet(l, out long to)) t.Add(to);
                    foreach (var c in r.cases ?? []) if (c.Item3 is long l && at.TryGet(l, out long to)) t.Add(to);
                    if (r.@default is long e && at.TryGet(e, out long d)) t.Add(d);
                    tgt[n] = t;
                    lead.Add(n + 1);
                }
            var L = sorted(lead.Where(x => x < R.Count));
            blk = new(zip(L, L.Cut(1).Append(R.Count)));
            var num = new Dict<long, long>();
            foreach (var (i, (a, _)) in enumerate(blk)) num[a] = i;
            succ = new(blk.Select(_ => new Lst<long>())); pred = new(blk.Select(_ => new Lst<long>()));
            of = new(R.Select(_ => 0L));
            foreach (var (i, (a, b)) in enumerate(blk)) {
                for (long n = a; n < b; n++) of[n] = i;
                var r = R[b - 1];
                var S = new Lst<long>((tgt.Get(b - 1) ?? []).Select(x => num[x]));
                if (!((r.fl & 1) != 0 && (r.kind == 0x13 || r.kind == 0x11 && r.op != 0x546)) && i + 1 < blk.Count) S.Add(i + 1);
                succ[i] = sorted(set(S));
                foreach (long j in succ[i]) pred[j].Add(i);
            }
        }

        /// <summary>positions at whose start the value set by the rows gen is still right on every path (rows kill end it)</summary>
        // rcun.py:101
        public Set<long> holds(Set<long> gen, Set<long> kill) {
            var ev = new bool?[blk.Count];                                           // last event of each block
            foreach (var (i, (a, b)) in enumerate(blk))
                for (long n = b - 1; n >= a; n--)
                    if (gen.Has(n) || kill.Has(n)) { ev[i] = gen.Has(n); break; }
            var o = ev.Select(e => e ?? true).ToArray();
            var inn = blk.Select(_ => true).ToArray();
            inn[0] = false;
            var todo = new Lst<long>(range(blk.Count));
            while (todo.Count > 0) {
                long i = todo.Pop();
                bool v = i != 0 && pred[i].All(j => o[j]);                           // nothing jumps to it: dead, no objection
                inn[i] = v;
                bool x = ev[i] ?? v;
                if (x != o[i]) {
                    o[i] = x;
                    todo.AddRange(succ[i]);
                }
            }
            var ok = new Set<long>();
            foreach (var (i, (a, b)) in enumerate(blk)) {
                bool v = inn[i];
                for (long n = a; n < b; n++) {
                    if (v) ok.Add(n);
                    if (gen.Has(n)) v = true;
                    else if (kill.Has(n)) v = false;
                }
            }
            return ok;
        }

        /// <summary>positions of the rows that compute row n's value: its own and those of its temporaries</summary>
        // rcun.py:133
        public Lst<long> tree(long n) {
            var a = new Set<long> { n }; var st = new Lst<long> { n };
            while (st.Count > 0 && a.Count <= MAXTREE)
                foreach (var o in rows[st.Pop()].src!)
                    if (istemp(o) && tdef.TryGet(key(o.sym!.Value), out long m) && !a.Has(m)) {
                        a.Add(m);
                        st.Add(m);
                    }
            return sorted(a);
        }

        /// <summary>the statement whose tree row m belongs to (row m itself when it is no temporary with one reader)</summary>
        // rcun.py:145
        public long root(long m) {
            for (int k = 0; k < 200; k++) {
                var inn = inner(rows[m]);
                var t = rows[m].dst!.FirstOrDefault(o => istemp(o) && !inn.Has(P(o)));
                var u = t is not null ? tuse.Get(key(t.sym!.Value)) : null;
                if (u is null || u.Count != 1) break;
                m = u[0];
            }
            return m;
        }

        /// <summary>an operand in words, compiler temporaries with one definition written out: equal text = equal value as long as
        /// nothing it names changes</summary>
        // rcun.py:155
        public string text(rcil.Leaf o, rcil.Row r, long depth = 0) {
            long k = o.k;
            if (k == 7) return "#" + o.val!.Value;
            if (k == 8) return "#f" + o.fbytes;
            if (k is 1 or 2) {
                long y = o.sym!.Value, s = key(y);
                long? n = istemp(o) ? (tdef.TryGet(s, out long a) ? a : null) : k == 2 ? single(s) : null;
                if (n is long d && depth < 30 && !open.Contains(s)) {
                    open.Add(s);
                    string v = value(d, depth + 1);
                    open.Pop();
                    return v;
                }
                return $"v{s:x}+{(s != y ? syms.Get(y)?.off ?? 0 : 0)}";
            }
            if (k == 3) return $"&v{key(o.sym!.Value):x}+{syms.Get(o.sym.Value)?.off ?? 0}";
            if (k is 5 or 6) {
                var a = new Lst<string>();
                if (o.@base is long b && leaf(r, b) is { } lb) a.Add(text(lb, r, depth + 1));
                if (o.index is long i && leaf(r, i) is { } li) a.Add(text(li, r, depth + 1) + "*" + (1L << (int)o.scale!.Value));
                if (on(o.msym)) a.Add($"&v{key(o.msym!.Value):x}");
                string x = $"({"+".Join(a)}+{o.disp!.Value})";
                return k == 5 ? x : $"[{x}]:{o.size}";
            }
            return $"?{P(o):x}";
        }
        /// <summary>{q["p"]: q for q in r["src"] + r["dst"]}.get(p): the last one with this number</summary>
        static rcil.Leaf? leaf(rcil.Row r, long p) => r.dst!.LastOrDefault(q => q.p == p) ?? r.src!.LastOrDefault(q => q.p == p);

        // rcun.py:186
        public string value(long n, long depth = 0) {
            var r = rows[n];
            var inn = inner(r);
            var a = new Lst<string>(r.src!.Where(o => !inn.Has(P(o)) && o.k is not (0xa or 0xb)).Select(o => text(o, r, depth)));
            if (r.op is 0x510 or 0x50d or 0x512 && a.Count == 1) return a[0];
            if (r.op == 0x52c && a.Count == 2 && a[1] == "#0") return a[0];
            if (r.op == 0x52c && a.Count == 2) return $"({a[0]}+{a[1].Replace("#", "")})";      // address form: [t] with t = x + c is [x+c]
            return $"{r.op:x}.{r.ty & 0x1ffff:x}({",".Join(a)})";
        }

        /// <summary>first definition of a compiler-made variable all of whose definitions compute one value, else None</summary>
        // rcun.py:198
        public long? single(long s) {
            if (one.TryGet(s, out var got)) return got;
            var d = syms.Get(s);
            var v = vdef.Get(s) ?? [];
            one[s] = null;
            if (d?.kind != 3 || v.Count == 0 || on(d.name) || front(d) != "00000000") return null;
            foreach (long n in v) {
                var r = rows[n];
                var o = next(r.dst!.Where(o => o.k == 2 && key(o.sym!.Value) == s));
                if (o.sym != s || SIDE.Has(r.op)) return null;
            }
            if (v.Count > 1) {
                open.Add(s);
                var t = new Set<string>(v.Select(n => value(n)));
                open.Pop();
                if (t.Count > 1 || t.First().Contains($"v{s:x}+", StringComparison.Ordinal)) return null;
            }
            one[s] = v[0];
            return v[0];
        }
        /// <summary>(d.get("hex") or "0" * 16)[8:16]: the front end's record of a symbol</summary>
        static string front(rcil.Sym d) => (on(d.hex) ? d.hex! : "0000000000000000").Cut(8, 16);

        // ---- the inverse of the common-subexpression step
        /// <summary>what the value of row n depends on: (variables, [address text of its loads])</summary>
        // rcun.py:222
        public (Set<long>, Lst<string>) names(long n) {
            var V = new Set<long>(); var M = new Lst<string>();
            foreach (long m in tree(n)) {
                var r = rows[m];
                foreach (var o in r.src!)
                    if (o.k == 2) V.Add(key(o.sym!.Value));
                    else if (o.k == 6) M.Add(text(o, r));
            }
            return (V, M);
        }

        /// <summary>rows after which a value that depends on the variables V and the loads M may be another one</summary>
        // rcun.py:234
        public Set<long> kills(Set<long> V, Lst<string> M) {
            var K = new Set<long>();
            foreach (var (m, r) in enumerate(rows)) {
                if ((r.fl & 1) == 0) continue;
                foreach (var o in r.dst!)
                    if (o.k == 2 && V.Has(key(o.sym!.Value)) || o.k == 6 && M.Count > 0 && M.Contains(text(o, r))) K.Add(m);
            }
            return K;
        }

        /// <summary>a variable the compiler invented, always written and read as a whole</summary>
        // rcun.py:245
        public bool made(long s) {
            var d = syms.Get(s);
            if (d?.kind != 3 || on(d.name) || front(d) != "00000000") return false;
            return vdef[s].All(n => rows[n].dst!.All(o => !(o.k == 2 && key(o.sym!.Value) == s) || o.sym == s));
        }

        /// <summary>[(row position, leaf)] of the reads of variable s, None if part of it or its address is used</summary>
        // rcun.py:253
        public Lst<Use>? uses(long s) {
            var a = new Lst<Use>();
            foreach (var (m, r) in enumerate(rows)) {
                if ((r.fl & 1) == 0) continue;
                foreach (bool q in (bool[])[true, false])
                    foreach (var o in q ? r.src! : r.dst!) {
                        if (o.k == 3 && key(o.sym!.Value) == s || on(o.msym) && key(o.msym!.Value) == s) return null;
                        if (o.k == 2 && q && key(o.sym!.Value) == s) {
                            if (o.sym != s) return null;
                            a.Add(new(m, o));
                        }
                    }
            }
            return a;
        }

        /// <summary>one compiler-made variable at a time, in the order of their definitions</summary>
        // rcun.py:269
        public void cse() {
            var done = new Set<long>();
            while (F.rows.Count < MAXROWS) {
                index();
                var todo = new Lst<(long, long)>();
                foreach (var (y, v) in vdef.Items) if (!done.Has(y) && made(y) && !keep.Has(y)) todo.Add((v[0], y));
                if (todo.Count == 0) break;
                long s = min(todo).Item2;
                done.Add(s);
                var use = uses(s);
                if (on(use)) share(s, vdef[s], use!);
            }
        }

        /// <summary>every read of s gets one of: the value of its definition computed again, the memory place that holds it, the
        /// definition itself (its only reader)</summary>
        // rcun.py:283
        public void share(long s, Lst<long> D, Lst<Use> use) {
            long? one = single(s);
            if (one is long n && nests(n, use)) {
                param(n, s);
                log.Add(new Tup("param", value(n).Cut(0, 80), use.Count));
                return;
            }
            var own = new Dict<long, Lst<long>>();
            foreach (long d in D) own[d] = tree(d);
            var rep = new Lst<long>((one is long z1 ? [z1] : D).Where(d => own[d].Count <= MAXTREE && !own[d].Any(m => SIDE.Has(rows[m].op))));
            var all = set(D);
            var opts = new Lst<(Set<long> ok, string k, long w, rcil.Leaf? q)>();        // (positions where it equals s, what, row, leaf)
            foreach (long d in rep) {
                var (V, M) = names(d);
                if (!V.Has(s)) {
                    var G = one is not null ? set(D) : new Set<long> { d };
                    opts.Add((holds(G, kills(V, M) | (all - G)), "value", d, null));
                }
            }
            foreach (var p in places(s, D).Values)
                opts.Add((holds(p.gen, kills(p.V, p.M) | (all - p.gen)), "place", p.w, p.o));
            var plan = new Lst<Step>(); var seen = new Set<long>(); var taken = new Set<long>();
            var todo = new Lst<Use>(use.Where(x => !own.Values.Any(t => t.Contains(x.m))));
            while (todo.Count > 0) {
                var (m, o) = todo.Pop(0);
                if (seen.Has(P(o))) continue;
                seen.Add(P(o));
                string? at = rows[m].dst!.FirstOrDefault(q => q.k == 6) is { } store ? text(store, rows[m]) : null;
                long z = root(m);                                                    // its value is read there as well, unless s changes on the way
                z = D.Any(d => m < d && d <= z) ? m : z;
                (string k, long w, rcil.Leaf? q)? hit = null;
                foreach (long x in (long[])[m, z]) {
                    foreach (var (ok, k, w, q) in opts)
                        if (ok.Has(x) && !(k == "place" && text(q!, rows[w]) == at)) { hit = (k, w, q); break; }
                    if (hit is not null) break;
                }
                if (hit is null) {
                    var before = D.Where(d => d < m).ToLst();
                    if (before.Count == 0) return;
                    long d = max(before);
                    if (taken.Has(d) || !next_to(d, z) || !holds([d], all - new Set<long> { d }).Has(m)) return;
                    taken.Add(d);
                    hit = ("own", d, null);
                    todo.AddRange(use.Where(x => own[d].Contains(x.m)));
                }
                plan.Add(new(m, o, hit.Value.k, hit.Value.w, hit.Value.q));
            }
            if (plan.Count > 0) {
                repeat(s, D, own, plan, taken);
                log.Add(new Tup("cse", value(D[0]).Cut(0, 80), plan.Count, string.Concat(plan.Select(x => x.what[0]))));
            }
        }

        /// <summary>nothing but the operands of row m is computed between rows d and m</summary>
        // rcun.py:325
        public bool next_to(long d, long m) {
            var T = set(tree(m)) | set(tree(d));
            for (long n = d + 1; n < m; n++) {
                var r = rows[n];
                if (!T.Has(n) && (r.kind == 0x1a || (r.fl & 1) != 0 && (SIDE.Has(r.op) || !r.dst!.Any(istemp)))) return false;      // temporaries of later statements do not count
            }
            return true;
        }

        /// <summary>memory places that hold s for a while: {text: (rows that make it so, one of them, its leaf, variables and
        /// loads the address depends on)}; the place itself is among the loads</summary>
        // rcun.py:335
        public Dict<string, Place> places(long s, Lst<long> D) {
            var a = new Dict<string, Place>();
            foreach (var (w, r) in enumerate(rows)) {
                if ((r.fl & 1) == 0 || r.op != 0x510) continue;
                var inn = inner(r);
                var src = r.src!.Where(o => !inn.Has(P(o))).ToLst(); var dst = r.dst!.Where(o => !inn.Has(P(o))).ToLst();
                if (src.Count != 1 || dst.Count != 1) continue;
                rcil.Leaf x = src[0], y = dst[0], o;
                if (x.k == 2 && x.sym == s && y.k == 6 && x.size == y.size) o = y;
                else if (y.k == 2 && y.sym == s && x.k == 6 && x.size == y.size) o = x;
                else continue;
                string T = text(o, r);
                if (!a.Has(T)) {
                    var V = new Set<long>(); var M = new Lst<string> { T };
                    foreach (var q in both(r))
                        if (inn.Has(P(q))) {
                            if (q.k == 2) V.Add(key(q.sym!.Value));
                            else if (istemp(q) && tdef.TryGet(key(q.sym!.Value), out long t)) {
                                var (v2, m2) = names(t);
                                foreach (long v in v2) V.Add(v);
                                M.AddRange(m2);
                            }
                        }
                    if (V.Has(s)) continue;
                    a[T] = new([], w, o, V, M);
                }
                a[T].gen.Add(w);
            }
            var all = set(D);
            return new(a.Items.Where(q => (q.v.gen - all).Count > 0));                // loads only: that is the value itself
        }

        /// <summary>the constant c of x + c / x - c, None for anything else</summary>
        // rcun.py:370
        public Int? const2(rcil.Row r) {
            if (r.op is not (0x52c or 0x52d)) return null;
            var inn = inner(r);
            var a = r.src!.Where(o => !inn.Has(P(o))).ToLst();
            return a.Count == 2 && a[1].k == 7 ? a[1].val : null;
        }

        /// <summary>repeating row n's sum x + c1 in one of its uses would make the pair (x + c1) + c2 the folder merges</summary>
        // rcun.py:378
        public bool nests(long n, Lst<Use> use) => on(const2(rows[n])) && use.Any(u => on(const2(rows[u.m])) && next(rows[u.m].src!).p == u.o.p);

        /// <summary>variable s as the parameter of an inlined function: a local without a name, bound by a copy</summary>
        // rcun.py:388
        public void param(long n, long s) {
            var d = syms[s];
            var h = Convert.FromHexString(d.hex!);
            (h[8], h[9]) = (4, (byte)(h[9] | 1));
            (d.kind, d.f9, d.hex) = (4, h[9], Convert.ToHexString(h).ToLowerInvariant());
            var r = rows[n];
            if (r.op == 0x510) return;
            long t = temp();
            var o = next(r.dst!.Where(o => o.k == 2));
            typed(t, o);
            var c = r.deepcopy();
            (c.p, c.op, c.cc) = (fresh(), 0x510, 0);
            rcil.Leaf x = o.copy(), y = o.copy();
            (x.k, x.sym, x.p) = (1, t, fresh());
            y.p = fresh();
            (c.src, c.dst, c.kind) = ([x], [y], 0xc);
            (o.k, o.sym) = (1, t);
            long k = F.rows.FindIndex(q => ReferenceEquals(q, r));
            F.rows.Insert(k + 1, c);
        }
        /// <summary>self.syms[t].update(cls=.., tsize=.., type=..) from a leaf</summary>
        void typed(long t, rcil.Leaf d) { var y = syms[t]; (y.cls, y.tsize, y.type) = (d.cls, d.size, d.cls << 12 | d.size); }

        /// <summary>a copy of the rows that compute row n, ending in a fresh temporary -> (rows, symbol)</summary>
        // rcun.py:410
        public (Lst<rcil.Row>, Dict<long, long>) clone(long n) {
            var a = new Lst<rcil.Row>(); var sm = new Dict<long, long>();
            foreach (long m in tree(n)) {
                var r = rows[m].deepcopy();
                var ren = new Dict<long, long>();
                foreach (var o in both(r)) ren[P(o)] = fresh();
                r.p = fresh();
                foreach (var o in both(r)) {
                    o.p = ren[P(o)];
                    if (o.@base is long b && ren.TryGet(b, out long b2)) o.@base = b2;
                    if (o.index is long i && ren.TryGet(i, out long i2)) o.index = i2;
                    if (istemp(o)) {
                        long k = key(o.sym!.Value);
                        if (!sm.Has(k)) sm[k] = temp(o.sym);
                        o.sym = sm[k];
                    }
                }
                a.Add(r);
            }
            return (a, sm);
        }

        // rcun.py:432
        public long temp(long? like = null) {
            long s = fresh();
            var d = like is long l ? syms.Get(l)?.copy() ?? new() : new();
            (d.name, d.kind, d.@base, d.off, d.id, d.phys) = (null, 2, s, 0, 100000 + (s & 0xfffff), 0);
            syms[s] = d;
            return s;
        }

        /// <summary>carry out share()'s plan and drop the definitions nobody reads any more</summary>
        // rcun.py:439
        public void repeat(long s, Lst<long> D, Dict<long, Lst<long>> own, Lst<Step> plan, Set<long> taken) {
            var put = new Dict<long, Lst<Lst<rcil.Row>>>();
            foreach (var (m, o, what, w, q) in plan) {
                long t = temp();
                Lst<rcil.Row> L; rcil.Leaf d;
                if (what == "value") {
                    (L, _) = clone(w);
                    var inn = inner(L[-1]);
                    d = next(L[-1].dst!.Where(x => x.k is 1 or 2 && !inn.Has(P(x))));
                }
                else if (what == "place") {
                    L = reload(rows[w], q!);
                    d = L[-1].dst![0];
                }
                else {
                    L = [];
                    d = next(rows[w].dst!.Where(x => x.k == 2 && x.sym == s));
                }
                (d.k, d.sym) = (1, t);
                typed(t, d);
                (o.k, o.sym) = (1, t);
                put.SetDefault(m, []).Add(L);
            }
            var R = new Lst<rcil.Row>(); var gone = new Set<long>(D.Where(d => !taken.Has(d)).SelectMany(d => own[d]));      // its temporaries have no other use
            foreach (var (m, r) in enumerate(rows)) {
                foreach (var L in put.Get(m) ?? []) R.AddRange(L);
                if (!gone.Has(m)) R.Add(r);
            }
            F.rows = R;
        }

        /// <summary>rows that read the memory place `leaf` of row r into a temporary</summary>
        // rcun.py:465
        public Lst<rcil.Row> reload(rcil.Row r, rcil.Leaf at) {
            var L = new Lst<rcil.Row>(); var src = new Lst<rcil.Leaf>();
            var q = at.copy();
            q.p = fresh();
            foreach (bool first in (bool[])[true, false]) {
                if ((first ? at.@base : at.index) is not long x || leaf(r, x) is not { } o) continue;
                var o2 = o.copy();
                o2.p = fresh();
                if (istemp(o) && tdef.TryGet(key(o.sym!.Value), out long t)) {
                    var (R, sm) = clone(t);
                    L.AddRange(R);
                    o2.sym = sm[key(o.sym.Value)];
                }
                if (first) q.@base = o2.p; else q.index = o2.p;
                src.Add(o2);
            }
            var c = r.deepcopy();
            (c.p, c.op) = (fresh(), 0x510);
            var d = new rcil.Leaf { p = fresh(), k = 1, next = 0, size = q.size, cls = q.cls, sym = 0, def = 0, lfl = 0x40 };
            (c.src, c.dst) = ([q, .. src], [d]);
            L.Add(c);
            return L;
        }

        /// <summary>the 64 bits of a constant as a signed number (an unsigned one of 8 bytes is stored as it is)</summary>
        static long signed(System.Numerics.BigInteger v) => (long)(((v + (System.Numerics.BigInteger.One << 63)) & ulong.MaxValue) - (System.Numerics.BigInteger.One << 63));
        /// <summary>what OptPushCstMask 1016fa40 leaves of the constant c of a sum of which only the low bits m are used</summary>
        static long pushed(long c, long m, long size) {
            long all = size == 8 ? -1 : (1L << (int)(8 * size)) - 1, low = c & m, high = m & ~c;
            return ((ulong)high < (ulong)low ? c | ~m : low) & all;
        }

        /// <summary>`(x + C) &amp; M`, M = 2^k - 1, with a C the compiler would have changed: OptPushCstMask 1016fa40 hands M down the tree under an `&amp;`, so there was none when it ran. It came later, out of
        /// `v ^ (v &amp; ~M)` (the common factor v, Factoring 100ae870), v = x + C read twice.  Any other way to write the remainder ends in `x + C'` (probe: 13 forms)</summary>
        public void masked() {
            index();
            var behind = new Dict<long, rcil.Row>(); var front = new Dict<long, rcil.Row>();
            foreach (var (n, r) in enumerate(rows)) {
                if ((r.fl & 1) == 0 || r.op != 0x531 || r.src!.Count != 2 || !istemp(r.src[0]) || r.src[1].k != 7 || r.dst!.Count != 1) continue;
                var (o, k) = (r.src[0], r.src[1]);
                if (k.val!.Value > long.MaxValue) continue;                          // an unsigned mask with the top bit is none of low bits
                long m = (long)k.val!.Value, t = key(o.sym!.Value);
                if (m <= 0 || (m & unchecked(m + 1)) != 0 || o.size is not (4 or 8) || !tdef.TryGet(t, out long d) || tuse[t].Count != 1 || const2(rows[d]) is not { } c0) continue;
                long c = signed(rows[d].op == 0x52d ? -c0 : c0), all = o.size == 8 ? -1 : 0xffffffff;
                if ((c & all) == pushed(c & all, m, o.size)) continue;
                long v = temp(o.sym), t2 = temp(o.sym);
                var y = syms[v];
                (y.kind, y.f9, y.hex) = (4, 1, "00000000010000000401" + "00".Times(0x5a));
                typed(v, o); typed(t2, o);
                var set = rows[d].deepcopy();                                        // v = the sum
                rcil.Leaf x = o.copy(), w = o.copy();
                (x.p, w.p, w.k, w.sym) = (fresh(), fresh(), 2, v);
                (set.p, set.op, set.cc, set.kind, set.src, set.dst) = (fresh(), 0x510, 0, 0xc, [x], [w]);
                if (rcil2c.on_("wrap")) {                                            // `v = x + C; i = v % N; __assume(i < N);`: rcil2c.wrapped
                    rcil.Leaf v0 = w.copy();
                    (v0.p, r.src) = (fresh(), [v0, k]);
                    behind[d] = set; (F.wraps ??= []).Add(r.p!.Value);
                    continue;
                }
                var and = r.deepcopy();                                              // v & ~M
                rcil.Leaf v1 = w.copy(), v2 = w.copy(), nm = k.copy(), z = o.copy(), z2 = o.copy();
                (v1.p, v2.p, nm.p, nm.val, z.p, z.sym, z2.p, z2.sym) = (fresh(), fresh(), fresh(), ~m & all, fresh(), t2, fresh(), t2);
                (and.p, and.src, and.dst) = (fresh(), [v1, nm], [z]);
                (r.op, r.src) = (0x533, [v2, z2]);
                (behind[d], front[n]) = (set, and);
            }
            if (behind.Count == 0) return;
            var R = new Lst<rcil.Row>();
            foreach (var (n, r) in enumerate(rows)) {
                if (front.TryGet(n, out var f)) R.Add(f);
                R.Add(r);
                if (behind.TryGet(n, out var b)) R.Add(b);
            }
            F.rows = R;
        }

        // rcun.py:489
        public rcil.Fun run(bool mask = true) {
            F.opt = true;                                                            // an optimizer's list: index 0 has been folded away
            cse();
            if (mask) masked();
            foreach (var (i, r) in enumerate(F.rows)) r.i = i;
            return F;
        }
    }
    // rcun.py:497
    public static rcil.Fun undo(rcil.Fun F, bool mask = true) => new Un(F).run(mask);
}
