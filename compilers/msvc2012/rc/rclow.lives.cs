using static rclow;
/// <summary>Objects of different scopes in one cell range of the frame.  ComputeReachesAndAliases 101ca080 keeps a stack of sets: at the begin of a scope (0x598) its variables whose address was taken join the set of the
/// scope around it, at the end (0x599) the outer set is back, and a call reads and writes what the set on top holds.  So no call behind the scope uses the object, ComputeLocalLiveness 100d4540 ends its life at the last use
/// in front, ComputeLiveOnDef 100d3980 finds no overlap with an object born later, and colorElemental 10052ec0 gives that one the same cells.  The temporaries of an expanded function are such objects, one for every call.
/// AddStackElement 10091770 has the references of every object on its own in the sorted list: the place of a shared cell comes from the object with the most, not from the sum</summary>
public static partial class rclow {
    /// <summary>one access to the frame: block, place in the block, 'l' read, 'e' its address, 's' written, offset, width, tree node</summary>
    public sealed record Touch(long b, int p, char kind, long off, long n, N? node = null);

    /// <summary>the accesses A (block -> in order) to one range of bytes cut into lives.  A new one begins at a run of stores in one block, each cell once, the first cell among them, behind a read or a use of the
    /// address (or behind older stores to the same cells), when everything read later without the address going out in between was written by the run, and the run has two stores or one of 16 bytes (`single`: one is enough) and reaches the middle of the z bytes (one store sets a member, `buf[0] = 0` begins nothing)</summary>
    public static Lst<Lst<Touch>> lives(Lst<long> order, long z, Dict<long, Lst<Touch>> A, Func<long, IEnumerable<long>> succ, Func<long, IEnumerable<long>> pred, bool single = false) {
        var all = order.Where(A.Has).SelectMany(b => A[b]).ToLst();
        if (all.Count == 0) return [];
        long lo = all.Min(t => t.off);
        if (all.Count(t => t.kind == 's' && t.off == lo) < 2) return [all];
        static bool over(Touch a, Touch b) => a.off < b.off + b.n && b.off < a.off + a.n;
        Lst<Touch> at(long b) => A.Get(b, null!) ?? [];
        bool before(long b, Lst<Touch> W) {                                   // at the start of a block: what was done last on the ways to it
            var seen = new Set<long>(); var todo = new Lst<long>(pred(b)); bool any = false;
            while (todo.Count > 0) {
                long q = todo.Pop();
                if (seen.Has(q)) continue;
                seen.Add(q);
                if (at(q) is not { Count: > 0 } Q) { todo.Extend(pred(q)); continue; }
                if (Q[-1].kind == 's' && !W.Any(w => over(w, Q[-1]))) return false;      // one object, written in two blocks
                any = true;
            }
            return any;
        }
        bool used(long b, int from, Lst<Touch> W) {
            bool any = false; var seen = new Set<long>(); var todo = new Lst<(long, int, Lst<Touch>, Lst<Touch>)>([(b, from, W, W)]);
            while (todo.Count > 0) {
                var (q, p, w, own) = todo.Pop(); bool stop = false; (w, own) = ([.. w], [.. own]); var Q = at(q);       // written on this way; what still stands of the run
                for (; p < Q.Count && !stop; p++) {
                    var t = Q[p];
                    if (t.kind == 'e') any = stop = true;
                    else if (t.kind == 's') { w.Add(t); own = own.Where(v => !over(v, t)).ToLst(); stop = own.Count == 0; }
                    else if (w.Any(v => over(v, t))) any |= own.Any(v => over(v, t));
                    else return false;
                }
                if (!stop) foreach (long n in succ(q)) if (!seen.Has(n)) { seen.Add(n); todo.Add((n, 0, w, own)); }
            }
            return any;
        }
        var starts = new Dict<(long, int), long>();                           // (block, place in its list) -> number of the life
        foreach (long b in order) {
            var L = at(b);
            for (int y = L.Count - 1; y >= 0; y--) {
                if (L[y].kind != 's') continue;
                int x = y; while (x > 0 && L[x - 1].kind == 's') x--;
                int t = y; while (t > x && !range(t, y + 1).Any(j => over(L[(int)j], L[t - 1]))) t--;
                var W = L.Cut(t, y + 1).ToLst();
                if (W.Any(w => w.off == lo) && 2 * (W.Max(w => w.off + w.n) - lo) >= z && (single || W.Count > 1 || W[0].n == 16) && (t > 0 || before(b, W)) && used(b, y + 1, W)) starts[(b, t)] = starts.Count + 1;
                y = x;
            }
        }
        if (starts.Count == 0) return [all];
        var I = order.ToDict(b => b, b => new Set<long>()); var O = order.ToDict(b => b, b => new Set<long>());
        for (bool more = true; more;) {
            more = false;
            foreach (long b in order) {
                var i = new Set<long>(pred(b).Where(O.Has).SelectMany(p => O[p])); if (b == order[0]) i.Add(0);
                var o = i;
                for (int p = 0; p < at(b).Count; p++) if (starts.TryGet((b, p), out long g)) o = [g];
                if (i != I[b] || o != O[b]) (I[b], O[b], more) = (i, o, true);
            }
        }
        var up = new Dict<long, long>(); long root(long g) { while (up.TryGet(g, out long h) && h != g) g = h; return g; }
        var of = new Lst<(Touch, long)>();
        foreach (long b in order) {
            var now = I[b];
            for (int p = 0; p < at(b).Count; p++) {
                if (starts.TryGet((b, p), out long g)) now = [g];
                long f = now.Count > 0 ? root(now.First()) : 0;
                foreach (long h in now) if (root(h) != f) up[root(h)] = f;
                of.Add((at(b)[p], f));
            }
        }
        return of.GroupBy(t => root(t.Item2)).Select(g => g.Select(t => t.Item1).ToLst()).Where(g => g.Any(t => t.kind != 's')).ToLst();
    }

    public partial class Lift {
        /// <summary>the accesses of the statements to the bytes [e, e + z) of the frame</summary>
        public Lst<Lst<Touch>> lives(long e, long z, bool single = false) {
            var A = new Dict<long, Lst<Touch>>();
            bool hit(long o) => e <= o && o < e + z;
            foreach (long b in order) {
                var L = A[b] = [];
                void put(int p, N n, char kind) {
                    if (n.op == "sa" && hit(n.i)) L.Add(new(b, p, 'e', n.i, 0, n));
                    else if (n.op is "m" or "ea" && n.mem.so is long o && hit(o)) L.Add(new(b, p, n.op == "ea" || n.a[0] is not null || n.a[1] is not null ? 'e' : kind, o, n.T.n, n));
                }
                for (int p = 0; p < B[b].S.Count; p++) {
                    var s = B[b].S[p]; bool st = s.kind == "store";
                    foreach (var n in s.nodes()) if (!(st && ReferenceEquals(n, s.dn))) put(p, n, 'l');
                    if (st) put(p, s.dn, 's');
                }
            }
            return rclow.lives(order, z, A, goes, b => B[b].pred, single);
        }

        /// <summary>for the cells C of the local area (rcframe.cells): references of the life with the most in the cells i .. j, and the number of its last one</summary>
        public Func<long, long, (long, long)> most(Lst<rcframe.Cell> C) {
            var ways = fn.blocks.ToDict(b => b.idx, b => b); var line = sorted(fn.blocks, b => b.start).Select(b => b.idx).ToLst();
            return (i, j) => {
                long lo = C[i].off, hi = C[j].off + max(C[j].w, 1);
                var A = new Dict<long, Lst<Touch>>(touch.Items.Select(q => (q.k, q.v.Where(t => lo <= t.off && t.off < hi).ToLst())).ToLst());
                return rclow.lives(line, hi - lo, A, b => ways[b].succ.Where(ways.Has), b => ways[b].pred.Where(ways.Has)).Select(g => ((long)g.Count, (long)g.Max(t => t.p))).OrderByDescending(q => q.Item1).ThenBy(q => q.Item2).First();
            };
        }

        /// <summary>every life of an object becomes an object in a scope of its own (offsets from APART upwards, `lies` says where it lies).  One variable set anew gives the same stores and calls, so the bytes say it only
        /// where the order of the frame asks for it (rcframe.apart).  Option apart: "1" wherever there are several lives, "0" never</summary>
        void apart() {
            lies.Clear(); spans.Clear(); aparts = 0;
            string how = (string)opts.Get("apart", ""); bool turned = false;
            long at = APART;
            void move(N n, long e, long to) {
                if (n.op == "sa") { if (n.i < APART) n.x = n.i - e + to; }
                else if (n.mem.so is long o && o < APART) n.x = n.mem with { so = o - e + to };
            }
            foreach (var (b, s) in selfs) if (twin(b, s, out long e, out var T, out bool one)) {
                long z = objs[e], to = at; at += -fdiv(-z, 16) * 16 + 16;
                (objs[to], acc[to], lies[to]) = (z, acc.Get(e, []), e);
                foreach (long o in acc.Keys.Where(o => e < o && o < e + z).ToLst()) acc[o - e + to] = acc[o];
                if (algn.TryGet(e, out long al)) algn[to] = al;
                foreach (var n in T) move(n, e, to);
                if (one) spans.Add(to);                               // in a scope of its own: a call in front would use it otherwise (its address is handed on) and keep the two apart
                doubled += 1;
            }
            foreach (var (e, z) in objs.Items.ToLst()) {
                if (z < 8 || e >= 0 && (e < 8 + 8 * min(4, pweb.Count) || e >= 0x28)) continue;
                if (walks.Any(w => e <= w.lo && w.lo < e + z && arrend.Values.Contains(w.lo))) continue;      // the address behind the array names the array, not the life
                // lives of different widths are different variables, whatever begins them: no variable is stored with 8 bytes here and read with 4 there (a union would be)
                if (how != "0" && opts.Get("livw") != "0" && z == 8 && lives(e, z, true) is { Count: > 1 } X && X.Select(g => (g, w: wide(g, e))).ToLst() is var Y && Y.All(y => y.w > 0) && Y.Select(y => y.w).Distinct().Count() > 1) {
                    aparts += 1; sundry += 1;
                    foreach (var (g, w) in Y) {
                        // without its address going out it is a plain variable the allocator put there
                        if (g.All(t => t.kind != 'e' && t.off == e && t.node!.T.c != 5) && g.Any(t => t.kind == 's')) {
                            var one = g.Select(t => t.kind == 's' ? B[t.b].S[t.p].e! : t.node!).ToLst(); var T = one.FirstOrDefault(n => n.op != "c" && n.T.c != 0 && n.T.n == w)?.T ?? new Ty(1, w);
                            long v = @new((T.c, w)); foreach (var t in g) if (t.kind == 's') { var st = B[t.b].S[t.p]; (st.kind, st.d, st.x) = ("def", v, default); } else t.node!.set(new N("r", [], t.node.T, v)); turned = true;
                            continue;
                        }
                        long to = at; at += 32; (objs[to], acc[to], lies[to]) = (w, [w], e);
                        foreach (long o in acc.Keys.Where(o => e < o && o < e + w).ToLst()) acc[o - e + to] = acc[o];
                        if (algn.TryGet(e, out long al)) algn[to] = Math.Min(al, w);
                        spans.Add(to);
                        foreach (var t in g) move(t.node!, e, to);
                    }
                    continue;
                }
                if (e >= 0) continue;
                var V = lives(e, z);
                if (V.Count < 2) continue;
                aparts += 1;
                if (how == "0" || how != "1" && !split.Has(e)) continue;
                foreach (var g in V) {
                    long to = at; at += -fdiv(-z, 16) * 16 + 16;
                    (objs[to], acc[to], lies[to]) = (z, acc.Get(e, []), e);
                    foreach (long o in acc.Keys.Where(o => e < o && o < e + z).ToLst()) acc[o - e + to] = acc[o];
                    if (algn.TryGet(e, out long al)) algn[to] = al;
                    spans.Add(to);
                    foreach (var t in g) move(t.node!, e, to);
                }
            }
            if (turned) scan();
        }
        /// <summary>how many places in the frame held variables of different widths</summary>
        public long sundry;
        /// <summary>the bytes a life reads or writes from its first byte on, 1, 2, 4 or 8; 0: nothing says it</summary>
        static long wide(Lst<Touch> g, long e) { var L = g.Where(t => t.kind != 'e' && t.n > 0).ToLst(); if (L.Count == 0 || L.Min(t => t.off) != e) return 0; long w = L.Max(t => t.off + t.n) - e; return w is 1 or 2 or 4 or 8 && L.All(t => t.off != e || t.n == w) ? w : 0; }
        /// <summary>statement s of block b copies a struct onto its own place: two variables, `y = x`, whose lives only touch there, so colorElemental 10052ec0 gave them the same cells (nobody writes `x = x`, and the
        /// optimizer would have deleted it).  T: the accesses behind the copy with the target of the copy itself, all of the second variable; false when a way leads from there back in front of the copy.
        /// one: they all stand in block b, so a pair of braces can hold them</summary>
        bool twin(long b, St s, out long e, out Lst<N> T, out bool one) {
            (e, T, one) = (0, [], true);
            if (s.dn.mem.so is not long so || s.e!.mem.so != so || s.dn.a.Any(x => x is not null) || s.e.a.Any(x => x is not null) || atobj(so) is not long f || f != so || f >= 0 || objs[f] != 16) return false;
            e = f; long lo = f, hi = f + 16;
            bool hit(N n) => n.op == "sa" ? lo <= n.i && n.i < hi : n.op is "m" or "ea" && n.mem.so is long o && lo <= o && o < hi;
            long p0 = B[b].S.Index(s); var seen = new Set<long>(); var todo = new Lst<long>(goes(b));
            while (todo.Count > 0) { long q = todo.Pop(); if (seen.Has(q)) continue; seen.Add(q); if (q != b) todo.Extend(goes(q)); }
            if (seen.Has(b)) return false;
            T.Add(s.dn);
            foreach (long q in order)
                foreach (var (p, x) in enumerate(B[q].S))
                    if (!ReferenceEquals(x, s))
                        foreach (var n in x.nodes()) if (hit(n) && (seen.Has(q) || q == b && p > p0)) { T.Add(n); one &= q == b; }
            return T.Count > 1;
        }
        /// <summary>struct copies of a frame object onto itself (blockmoves), and how many second variables they gave</summary>
        public Lst<(long, St)> selfs = []; public long doubled;
        /// <summary>objects made by apart(): offset -> where the range lies in the frame</summary>
        public Dict<long, long> lies = new();
        public Lst<long> spans = [];
        /// <summary>frame objects whose place in the order fits only when several objects shared the cells; how many objects have several lives</summary>
        public Set<long> split = []; public long aparts;
        public const long APART = 1L << 28;
    }
}
