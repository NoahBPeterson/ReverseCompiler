/// <summary>rcpool - the compiler's symbol-number pools, replayed: what number every symbol gets, and what numbers
/// they would get if extra symbols were allocated at some point (a dead local, another inline expansion ...).
/// 
/// Read from the compiler (SymAllocPool / SymAlloc / SymFree / SymInit, see rc_passes.md section 8): a symbol number is
/// a slot of a pool of 32; a pool takes the next 32 numbers of a per-function counter when it is created; classes that
/// share a pool list take slots in request order; a freed record keeps its number and is handed out again.
/// So an operand-order tie (rcchain) is a statement about how many symbols were asked for before, per pool list.
/// 
///   rcpool ADDR|- [--src FILE] [--flags "..."] [--fn S] check          replay against the recorded numbers
///   rcpool ADDR ... groups                                             classes per pool list, pools in order
///   rcpool ADDR ... whatif CLASS COUNT EVENT                           numbers after COUNT extra symbols at EVENT</summary>
public static partial class rcpool {
    const string DOC = """
        rcpool - the compiler's symbol-number pools, replayed: what number every symbol gets, and what numbers
        they would get if extra symbols were allocated at some point (a dead local, another inline expansion ...).

        Read from the compiler (SymAllocPool / SymAlloc / SymFree / SymInit, see rc_passes.md section 8): a symbol number is
        a slot of a pool of 32; a pool takes the next 32 numbers of a per-function counter when it is created; classes that
        share a pool list take slots in request order; a freed record keeps its number and is handed out again.
        So an operand-order tie (rcchain) is a statement about how many symbols were asked for before, per pool list.

          rcpool ADDR|- [--src FILE] [--flags "..."] [--fn S] check          replay against the recorded numbers
          rcpool ADDR ... groups                                             classes per pool list, pools in order
          rcpool ADDR ... whatif CLASS COUNT EVENT                           numbers after COUNT extra symbols at EVENT

        """;
    public const long POOL = 32;
    public const long INIT = 4;                                                         // pools made by SymInit before any symbol is asked for

    /// <summary>Pool structure of one recorded compile (events = rcalloc.records()[1]).</summary>
    // rcpool.py:24
    public partial class Layout {
        public Lst<(string kind, long cls, long num, long ph, long n)> ev;
        /// <summary>number -> (event, class) of its first allocation</summary>
        public Dict<long, (long ev, long cls)> first = new();
        /// <summary>class -> its pool list (the name of a list is one of its classes)</summary>
        public Dict<long, long> group;
        /// <summary>list -> [(event, number)]</summary>
        public Dict<long, Lst<(long ev, long num)>> fresh = new(() => []);
        public Lst<long> pools;
        /// <summary>pool -> list</summary>
        public Dict<long, long> owner;

        // rcpool.py:27
        public Layout(Lst<(string kind, long cls, long num, long ph, long n)> ev) {
            this.ev = ev;
            foreach (var (i, e) in enumerate(ev))
                if (e.kind == "A" && !first.Has(e.num)) first[e.num] = (i, e.cls);
            // pool list of a class: classes seen in the same pool share one list
            Dict<long, long> par = new();

            long find(long x) {
                while (par.SetDefault(x, x) != x) {
                    par[x] = par[par[x]];
                    x = par[x];
                }
                return x;
            }
            Dict<long, Set<long>> bypool = new(() => new());
            foreach (var (n, (_, c)) in first.Items) bypool[fdiv(n, POOL)].Add(c);
            foreach (var cs0 in bypool.Values) {
                var cs = sorted(cs0);
                foreach (var c in cs.Cut(1)) {
                    long to = find(cs[0L]);
                    par[find(c)] = to;
                }
            }
            group = set(first.Values.Select(q => q.cls)).ToDict(c => c, find);
            // fresh slots of each list in event order, and the pools (list, ordinal) in the order they were created
            foreach (var (n, (i, c)) in sorted(first.Items, q => q.v.ev)) fresh[group[c]].Add((i, n));
            pools = sorted(set(first.Keys.Select(n => fdiv(n, POOL))));
            owner = bypool.ToDict(p => p, p => group[next(bypool[p])]);
        }

        /// <summary>-> (slots, slots whose number is not the next one of their list's current pool)</summary>
        // rcpool.py:57
        public (long tot, long bad) check() {
            long bad = 0, tot = 0;
            foreach (var fr in fresh.Values) {
                Dict<long, long> cur = new();                                             // pool -> next slot expected
                foreach (var (_, n) in fr) {
                    tot += 1;
                    var (p, s) = (fdiv(n, POOL), mod(n, POOL));
                    if (!cur.TryGet(p, out long exp)) {
                        // a pool is entered at its first unused slot: 0, unless slots were taken before the recording
                        cur[p] = s + 1;
                        continue;
                    }
                    if (s != exp) bad += 1;
                    cur[p] = s + 1;
                }
            }
            return (tot, bad);
        }

        /// <summary>inserts = [(class, count, event)]: COUNT extra symbols of CLASS asked for just before EVENT, never freed.
        /// -> {old number: new number} for every slot. Pools that exist before the recording starts (those entered
        /// at a slot > 0, or created by SymInit) keep their place; every later pool is created when its list needs
        /// it, in event order, and takes the next 32 numbers.</summary>
        // rcpool.py:75
        public Dict<long, long> renumber(IEnumerable<(long cls, long count, long at)> inserts) {
            Dict<long, Lst<(long at, long n)>> ins = new(() => []);
            foreach (var (c, n, at) in inserts) ins[group.Get(c, c)].Add((at, n));
            // per list: sequence of slot requests (event, old number or None for an inserted symbol)
            Dict<long, Lst<(long i, long pri, long? old)>> seqs = new();
            foreach (var g in set(fresh.Keys) | set(ins.Keys)) {
                Lst<(long i, long pri, long? old)> fr = new((fresh.Get(g) ?? []).Select(q => (q.ev, 1L, (long?)q.num)));
                foreach (var (at, n) in ins.Get(g) ?? [])
                    foreach (var _ in range(n)) fr.Add((at, 0, null));                        // 0: before the recorded event at the same index
                fr.Sort(t => (t.i, t.pri));
                seqs[g] = fr;
            }
            // SymInit makes the first INIT pools (one per start list); every later pool is made when its list needs
            // one, in event order, and takes the next 32 numbers
            Dict<long, Lst<long>> init = new(() => []);
            foreach (var p in sorted(owner.Keys))
                if (p < INIT) init[owner[p]].Add(p);
            Lst<(long i, long pri, long k, long g, long? old)> events = [];
            foreach (var (g, fr) in seqs.Items)
                foreach (var (k, (i, pri, old)) in enumerate(fr)) events.Add((i, pri, k, g, old));
            events.Sort(t => (t.i, t.pri, t.pri == 0 ? t.g : 0, t.k));   // inserted at one event: lower list first
            long counter = INIT;
            Dict<long, (long pool, long slot)> cur = new();                                                 // list -> (pool, next slot)
            Dict<long, long> @new = new();
            foreach (var (_, _, _, g, old) in events) {
                if (!cur.TryGet(g, out var st) || st.slot >= POOL) {
                    if (on(init[g])) st = (init[g].Pop(0), 0);
                    else {
                        st = (counter, 0);
                        counter += 1;
                    }
                }
                long num = st.pool * POOL + st.slot;
                st.slot += 1;
                cur[g] = st;
                if (old is not null) @new[old.Value] = num;
            }
            return @new;
        }
    }

    /// <summary>The same replay as Layout.renumber, but for chosen numbers only and without walking the events: per pool
    /// list the sorted events of its fresh slots; a pool's number is the count of pool requests before it.</summary>
    // rcpool.py:121
    public partial class Fast {
        public Layout L;
        public Dict<long, Lst<long>> F;
        /// <summary>number -> (list, index among its fresh slots)</summary>
        public Dict<long, (long g, long j)> where = new();
        public Dict<long, Lst<long>> initp = new(() => []);

        // rcpool.py:125
        public Fast(Layout L) {
            this.L = L;
            F = L.fresh.ToDict(g => g, g => new Lst<long>(L.fresh[g].Select(q => q.ev)));
            foreach (var (g, fr) in L.fresh.Items)
                foreach (var (j, (_, n)) in enumerate(fr)) where[n] = (g, j);
            foreach (var pl in sorted(L.owner.Keys))
                if (pl < INIT) initp[L.owner[pl]].Add(pl);
        }

        /// <summary>bisect.bisect_left(a, x, lo, hi)</summary>
        static long bisect_left(Lst<long> a, long x, long lo, long hi) {
            while (lo < hi) {
                long m = (lo + hi) / 2;
                if (a[m] < x) lo = m + 1; else hi = m;
            }
            return lo;
        }

        /// <summary>ins = sorted [(event, count)] of list g -> segments (first new index, kind, first base index or event,
        /// length); kind 1 = recorded slots, 0 = inserted</summary>
        // rcpool.py:139
        public Lst<(long @new, long kind, long x, long ln)> _segs(long g, Lst<(long at, long n)> ins) {
            var F = this.F.Get(g) ?? [];
            Lst<(long, long, long, long)> @out = [];
            long @new = 0, @base = 0;
            foreach (var (at, n) in ins) {
                long b = Py.bisect_left(F, at);
                if (n < 0) {                                            // a smaller block: the |n| slots just before the
                    long b2 = max(@base, b + n);                            // event are gone, later slots move down
                    if (b2 > @base) {
                        @out.Add((@new, 1, @base, b2 - @base));
                        @new += b2 - @base;
                    }
                    @base = b;
                    continue;
                }
                if (b > @base) {
                    @out.Add((@new, 1, @base, b - @base));
                    @new += b - @base;
                    @base = b;
                }
                if (n != 0) {
                    @out.Add((@new, 0, at, n));
                    @new += n;
                }
            }
            if (F.Count > @base) @out.Add((@new, 1, @base, F.Count - @base));
            return @out;
        }

        /// <summary>-> {old number: new number} for the numbers in want (default: all)</summary>
        // rcpool.py:163
        public Dict<long, long> numbers(IEnumerable<(long cls, long count, long at)> inserts, IEnumerable<long>? want = null) {
            Dict<long, Lst<(long at, long n)>> byg = new(() => []);
            foreach (var (c, n, at) in inserts) byg[L.group.Get(c, c)].Add((at, n));
            var segs = (set(F.Keys) | set(byg.Keys)).ToDict(g => g, g => _segs(g, sorted(byg.Get(g) ?? [])));
            var ninit = segs.ToDict(g => g, g => (long)(initp.Get(g)?.Count ?? 0));

            (long ev, long pri)? time_of(long g, long m) {                                       // (event, 0 inserted / 1 recorded) of new index m
                foreach (var (@new, kind, x, ln) in segs[g])
                    if (@new <= m && m < @new + ln) return kind != 0 ? (F[g][x + m - @new], 1) : (x, 0);
                return null;
            }

            long count_before(long g, (long ev, long pri) t) {                                  // slots of list g allocated before time t
                long tot = 0;
                foreach (var (_, kind, x, ln) in segs[g])
                    if (kind != 0) tot += bisect_left(F[g], t.ev, x, x + ln) - x;
                    else if (x < t.ev) tot += ln;
                return tot;
            }

            Dict<(long, long), long> cache = new();

            long pool_of(long g, long k) {
                if (k < ninit[g]) return initp[g][k];
                var key = (g, k);
                if (cache.TryGet(key, out long got)) return got;
                var t = time_of(g, POOL * k) ?? throw new TypeError("cannot unpack non-iterable NoneType object");
                long n = INIT + (k - ninit[g]);
                foreach (var g2 in segs) {
                    if (g2 == g) continue;
                    long c = count_before(g2, t);
                    if (t.pri == 0 && g2 < g)                         // inserted at the same event: lower list first
                        foreach (var (_, kind, x, ln) in segs[g2])
                            if (kind == 0 && x == t.ev) c += ln;
                    if (c > 0) n += max(0, fdiv(c - 1, POOL) - ninit[g2] + 1);
                }
                cache[key] = n;
                return n;
            }

            Dict<long, long> @out = new();
            foreach (var old in want ?? where.Keys) {
                if (!where.TryGet(old, out var w)) continue;
                long? m = null;
                foreach (var (@new, kind, x, ln) in segs[w.g])
                    if (kind != 0 && x <= w.j && w.j < x + ln) {
                        m = @new + w.j - x;
                        break;
                    }
                long at = m ?? throw new TypeError("unsupported operand type(s) for //: 'NoneType' and 'int'");
                @out[old] = pool_of(w.g, fdiv(at, POOL)) * POOL + mod(at, POOL);
            }
            return @out;
        }
    }

    // rcpool.py:229
    public static void main(Lst<string> argv) {
        if (argv.Count < 2) {
            print(DOC);
            throw new SystemExit(2);
        }
        string addr = argv[0L];
        string? src = null, fn = null;
        Lst<string>? flags = null;
        var a = argv.Cut(1);
        if (a.Contains("--src")) src = read(a[a.Index("--src") + 1]);
        if (a.Contains("--flags")) flags = a[a.Index("--flags") + 1].Words();
        if (a.Contains("--fn")) fn = a[a.Index("--fn") + 1];
        if (addr != "-") {
            var (s0, f0) = rcwhy.draft_of("0x" + x(int128(addr, 16)));
            src = on(src) ? src : s0;
            flags = on(flags) ? flags : f0;
        }
        var (name, ev, _) = rcalloc.records(src!, flags!, fn);
        Layout L = new(ev);
        string cmd = next(a.Where(q => q is "check" or "groups" or "whatif"), "check");
        if (cmd == "check") {
            var (tot, bad) = L.check();
            var same = L.renumber([]);
            Lst<(long, long)> diff = new(same.Items.Where(q => q.k != q.v).Select(q => (q.k, q.v)));
            print(F("%s: %d events, %d slots, %d not sequential in their list; replay without inserts changes %d numbers",
                name, ev.Count, tot, bad, diff.Count));
            if (on(diff)) print("  first changed:", sorted(diff).Cut(null, 12));
        } else if (cmd == "groups") {
            Dict<long, Lst<long>> gs = new(() => []);
            foreach (var (c, g) in L.group.Items) gs[g].Add(c);
            foreach (var g in sorted(gs.Keys)) {
                Lst<long> ps = new(sorted(L.owner.Keys).Where(p => L.owner[p] == g));
                print(F("list of classes %s: %d slots, %d pools: %s", sorted(gs[g]), L.fresh[g].Count, ps.Count,
                    " ".Join(ps.Cut(null, 40).Select(p => str(p)))));
            }
        } else {
            long i = a.Index("whatif");
            var (c, n, at) = (int64(a[i + 1]), int64(a[i + 2]), int64(a[i + 3]));
            var @new = L.renumber([(c, n, at)]);
            var ch = sorted(@new.Items.Where(q => q.k != q.v).Select(q => (q.k, q.v)));
            print(F("%d of %d numbers change; first: %s", ch.Count, @new.Count, ch.Cut(null, 10)));
        }
    }
}
