using System.Diagnostics;
using System.Runtime.CompilerServices;

public static partial class rclow {
    public partial class Lift {
        /// <summary>what a comparison can find: all of it, equal, not equal</summary>
        static readonly Set<char> ALL = ['<', '=', '>'], EQ = ['='], NE = ['<', '>'];
        /// <summary>the operands of e as texts</summary>
        static Lst<string> texts(N e) => new(e.a.Select(x => repr(x)));
        static Set<Id> ids(IEnumerable<St> s) => new(s.Select(x => new Id(x)));
        /// <summary>what the reads in e read</summary>
        static Set<Val> seenby(IEnumerable<N?> e) => new(e.SelectMany(x => x!.walk()).Where(n => n.op == "r").Select(n => n.x));
        /// <summary>x of a switch (targets, block of the rest ..) with q in place of the block t</summary>
        static Val turned(Val x, long t, long q) {
            var a = (Tup)x;
            return new Tup([Val.Of(new Lst<Val>(cases(a[0]).Select(y => y == t ? q : y))), a[1] == t ? q : a[1], .. a.Cut(2)]);
        }

        /// <summary>outcome of the comparison e on the way p -> t as GoptConstantFoldCompareBlk sees it: the comparison p itself ends
        /// with has the same operands and the same or the reverse condition, or both operands are known constants</summary>
        // rclow.py:6127
        public bool? settled(long p, long t, N e, Dict<long, Lst<long>> pred) {
            var want = e.copy();
            Lst<N> eq = [];
            Set<long> seen = [];
            long old = 0;
            bool first = true;
            Set<char> W = new(REL[want.i]);

            bool? @const() {
                var (a, b) = (want.a[0]!, want.a[1]!);
                if (a.op == b.op && b.op == "c") {
                    var (x, y) = ((Int)a.x, (Int)b.x);
                    if (want.T.c == 2) {
                        var m = Py.mask(8 * want.T.n);
                        (x, y) = (x & m, y & m);
                    }
                    return W.Has(x < y ? '<' : x > y ? '>' : '=');
                }
                var k = texts(want);
                return any(eq, f => texts(f) == k) ? W.Has('=') : null;
            }
            foreach (var n in want.walk())
                if (n.op == "r") {
                    var c = valued(n.i, p);
                    if (c is not null && c.e!.op == "c" && c.e.T.n == n.T.n) n.set(c.e.copy());
                }
            var r = @const();
            if (r is not null) return r;
            while (!seen.Has(p)) {
                seen.Add(p);
                var b = B[p];
                var s = b.S.Count > 0 ? b.S[-1] : null;
                if (s is not null && s.kind == "br" && s.x != b.next && s.e!.op == "cmp" && s.e.T.c != 5) {
                    Set<char> F = new(REL[s.e.i]);
                    F = s.x == t ? F : ALL - F;
                    if (first && texts(s.e) == texts(want) && (s.e.T == want.T || want.i < 3))
                        if (F == W || F == ALL - W) return F == W;
                    if (F == EQ && s.e.a[1]!.op == "c") eq.Add(s.e.copy());
                    r = @const();
                    if (r is not null) return r;
                }
                foreach (var d in reversed(b.S)) {
                    if (d.kind != "def") continue;
                    var v = d.e!;
                    while (v.op == "cv" && v.T.n == v.a[0]!.T.n) v = v.a[0]!;
                    old += 1;
                    foreach (var n in flat(new[] { want }.Concat(eq).Select(x => x.walk())))
                        if (n.op == "r" && n.x == d.d) {
                            if (v.op is "r" or "c" && v.T.n == n.T.n) n.set(v.copy());
                            else n.x = "old" + old;
                        }
                    r = @const();
                    if (r is not null) return r;
                }
                var P = pred.Get(p, []);
                if (P.Count != 1) return null;
                (first, t, p) = (false, p, P[0]);
            }
            return null;
        }

        /// <summary>[(block, branch)] of the tests a block begins with that a way with a known outcome still goes through: the
        /// optimizer would have led that way past the test, so the block began with something else in the source</summary>
        // rclow.py:6188
        public Lst<(long, St)> kept() {
            var succ = order.ToDict(i => i, i => goes(i));
            var pred = order.ToDict(i => i, i => order.Where(p => succ[p].Contains(i)).ToLst());
            var (LP, dom) = loops(succ);
            Lst<(long, St)> @out = [];
            foreach (long q in order) {
                var b = B[q];
                var s = b.S.Count > 0 ? b.S[0] : null;
                if (s is null || s.kind != "br" || s.e!.op != "cmp" || b.next is null || s.x == b.next || s.e.T.c == 5 ||
                        @var(s.e.a[0]!) is null || any(s.e.walk(), n => n.op is "m" or "call")) continue;
                foreach (long p in pred[q])
                    if (!dom[p].Has(q) && !any(LP.Values, L => L.Has(q) && !L.Has(p)) && settled(p, q, s.e, pred) is not null) {
                        @out.Add((q, s));
                        break;
                    }
            }
            return @out;
        }

        /// <summary>the test of block q compares two variables that are set behind ONE test in the bytes, constants on one way: in the
        /// source each of them has a test of its own (begin and end of an array: size ? data : 0, size ? data + size : 0); the
        /// way from one to the other was led past the second test (GoptConstantFoldCompareBlk) after the test in q had been
        /// looked at, so the known outcome in q stayed</summary>
        // rclow.py:6208
        public bool twins(long q, St s, bool @do) {
            long? v_ = @var(s.e!.a[0]!), u_ = @var(s.e.a[1]!);
            var succ = order.ToDict(i => i, i => goes(i));
            var pred = order.ToDict(i => i, i => order.Where(p => succ[p].Contains(i)).ToLst());
            if (v_ is not long v || u_ is not long u || v == u || pred[q].Count != 2) return false;
            var (x, y) = (pred[q][0], pred[q][1]);
            long? d_ = pred[y] == [x] ? x : pred[x] == [y] ? y : pred[x].Count == 1 && pred[x] == pred[y] ? pred[x][0] : null;
            var D = d_ is long at ? B.Get(at) : null;
            var t = D is not null && D.S.Count > 0 ? D.S[-1] : null;
            if (d_ is not long d || t is null || t.kind != "br" || t.e!.op != "cmp" || D!.next is not long dnext || effect(t.e) || any(succ[d], z => z != x && z != y && z != q)) return false;
            Lst<(long, Dict<long, N>)> W = [];
            foreach (long z in new[] { (long)t.x, dnext }) {   // what the two ways set
                var A = z == q ? [] : B[z].S;
                Dict<long, N> E = new();
                foreach (var r in A) {
                    if (r.kind != "def" || r.d != v && r.d != u || E.Has(r.dw) || effect(r.e!)) return false;
                    E[r.dw] = r.e!;
                }
                foreach (long w in new[] { v, u })
                    if (!E.Has(w)) {
                        var r = valued(w, d);
                        if (r is null || r.e!.op != "c") return false;
                        E[w] = r.e;
                    }
                if (seenby([E[u]]).Has(v)) {
                    var i = A.Select(r => r.dw).ToLst();
                    if (i.Index(v) > i.Index(u)) return false;
                    var e = E[u].copy();
                    foreach (var n in list(e.walk()))
                        if (n.op == "r" && n.x == v) n.set(E[v].copy());
                    E[u] = e;
                }
                if (seenby([E[v]]).Has(u)) return false;
                W.Add((z, E));
            }
            var c = W.Select(w => all(w.Item2.Values, e => e.op == "c")).ToLst();
            if (sum(c) != 1) return false;
            if (!@do) return true;
            long k = t.k;
            var (zero, some) = (W[c.Index(true)].Item2, W[c.Index(false)].Item2);
            long rel = c[0] ? t.e.i : INV[t.e.i];             // the relation under which both are constant
            Set<Id> old = new(new[] { valued(v, d), valued(u, d) }.Where(r => r is not null).Select(r => new Id(r)));
            D.S.Remove(t);
            long num = max(B.Keys) + 1;
            Lst<long> made = [];
            var top = D;
            foreach (var (j, w) in enumerate(new[] { v, u })) {
                var (Z, A) = (new Blk(num), new Blk(num + 1));
                var J = j == 0 ? new Blk(num + 2) : B[q];
                num += 3;
                var e = t.e.copy();
                e.x = INV[rel];
                top.S.Add(new St("br", default, e, k, A.id));
                (top.next, top.term) = (Z.id, "br");
                foreach (var (X, E) in new[] { (Z, zero), (A, some) }) {
                    (X.S, X.next, X.term) = ([new St("def", w, E[w].copy(), k)], J.id, "fall");
                    B[X.id] = X;
                    made.Add(X.id);
                }
                if (j == 0) {
                    B[J.id] = J;
                    made.Add(J.id);
                }
                top = J;
            }
            Set<long> gone = new(W.Where(w => w.Item1 != q).Select(w => w.Item1));
            order = new(order.Where(i => !gone.Has(i)));
            foreach (long z in gone) B.Del(z);
            long i0 = order.Index(d) + 1;
            order.SetCut(i0, i0, made);
            foreach (long i in order) B[i].succ = goes(i);
            foreach (long i in order) B[i].pred = new(order.Where(z => B[z].succ.Contains(i)));
            scan();
            foreach (long w in new[] { v, u }) {              // the constants set in front of the test
                foreach (var (i, _, r) in dfn.Get(w, []).Copy())
                    if (old.Has(new(r))) {
                        var reach = reached(w, r, ids(dfn[w].Select(o => o.Item3).Where(o => o != r)));
                        if (!any(use.Get(w, []), o => reach.Has((o.Item1, o.Item2)))) B[i].S.Remove(r);
                    }
                scan();
            }
            if (@var(t.e.a[0]!) is long w0) anew(w0, d, B[d].S[-1], true);
            return true;
        }

        /// <summary>the statement whose value v has at the end of block p on every way, or None</summary>
        // rclow.py:6302
        public St? valued(long v, long p) {
            var D = dfn.Get(v, []);
            if (pweb.Contains(v) && !any(D, x => x.Item1 == p)) return null;
            var S = B[p].S;
            long e = S.Count > 0 && S[-1].kind is "br" or "sw" or "ret" ? S.Count - 1 : S.Count;
            foreach (var (_, _, r) in D) {
                if (r.kind != "def") continue;
                var ok = holds([new(r)], ids(D.Select(x => x.Item3).Where(x => x != r)), ends: true);
                if (ok.Has((p, e))) return r;
            }
            return null;
        }

        /// <summary>the test at the start of block q and the readers behind it read a copy of v made there</summary>
        // rclow.py:6317
        public bool copied(long v, long q, St s, bool @do) {
            var T = s.e!.a[0]!.T;
            if (T.n != size[v]) return false;
            long w = @new(T);
            var c = new St("def", w, new N("r", [], T, v), s.k);
            var S = B[q].S;
            S.Insert(0, c);
            var ok = holds([new(c)], ids(dfn.Get(v, []).Select(x => x.Item3)));
            Lst<N> R = [];
            foreach (long i in order)
                foreach (var (j, x) in enumerate(B[i].S))
                    if (ok.Has((i, j)) && x != c) R.Extend(x.nodes().Where(n => n.op == "r" && n.x == v && n.T.n == T.n));
            if (R.Count < 2 || !@do) {                        // the copy of a single reader is folded
                S.Remove(c);
                size.Del(w);
                cls.Del(w);
                W.Del(w);
                return R.Count > 1;
            }
            foreach (var n in R) n.x = w;
            scan();
            return true;
        }

        /// <summary>`if (!v) X;  if (v) ..`: behind X the variable is known to be 0 and the second test would be gone.  It is still in the
        /// bytes: v came out of an inlined function that tested and returned a variable of its own (two copies, the folding looks
        /// over one).  Written with the first test as `v &lt;= 0` unsigned: the same code, and no equality is known</summary>
        // rclow.py:6339
        public bool below(long v, long q, St s, bool @do) {
            if (s.e!.a[1]!.op != "c" || Py.on(s.e.a[1]!.x) || s.e.T.n is not (4 or 8) || s.e.T.c == 5) return false;
            var succ = order.ToDict(i => i, i => goes(i));
            var pred = order.ToDict(i => i, i => order.Where(p => succ[p].Contains(i)).ToLst());
            long i = q;
            Set<long> seen = [];
            while (!seen.Has(i) && pred[i].Count == 1 && !any(B[i].S, x => x.kind == "def" && x.d == v)) {
                seen.Add(i);
                long d = pred[i][0];
                var t = B[d].S.Count > 0 ? B[d].S[-1] : null;
                if (t is not null && t.kind == "br" && t.x != B[d].next && t.e!.op == "cmp" && t.e.i is 1 or 2 &&
                        @var(t.e.a[0]!) == v && t.e.a[1]!.op == "c" && t.e.a[1]!.x == 0 && t.e.T.n == s.e.T.n &&
                        (t.e.i == 1 ? t.x : B[d].next) == i) {
                    if (@do) t.e = new N("cmp", [t.e.a[0], C(0, t.e.T.n)], (2, t.e.T.n), t.e.i == 2 ? 4 : 5);
                    return true;
                }
                i = d;
            }
            return false;
        }

        /// <summary>the readers of v compute its value again where nothing has changed it</summary>
        // rclow.py:6361
        public bool anew(long v, long q, St s, bool @do) {
            long p = B[q].S.Index(s);
            foreach (var (_, _, d) in dfn.Get(v, [])) {
                if (d.kind != "def" || effect(d.e!) || PLAIN.Contains(d.e!.op) || d.e.op == "r") continue;
                var rd = seenby([d.e]);
                var ms = d.e.walk().Where(n => n.op == "m").ToLst();
                if (rd.Has(v)) continue;
                var kill = ids(order.SelectMany(i => B[i].S).Where(x => x != d && (
                    x.kind == "def" && (x.d == v || rd.Has(x.d)) || x.kind == "store" && any(ms, m => alias(x.dn, m)) ||
                    ms.Count > 0 && x.e is not null && effect(x.e))));
                var ok = holds([new(d)], kill);
                if (!ok.Has((q, p))) continue;
                if (@do) {
                    var others = ids(dfn[v].Select(x => x.Item3).Where(x => x != d));
                    var reach = reached(v, d, others);
                    long left = 0;
                    foreach (var (i, j, _, n) in use.Get(v, []))
                        if (ok.Has((i, j)) && n.op == "r" && n.x == v && n.T.n == d.e.T.n) {
                            long c = n.T.c == 2 || cls.Get(v, 0) == 2 ? 2 : n.T.c;
                            n.set(d.e.copy());
                            if (n.op == "m" && c == 2 && n.T.c is 0 or 1) n.T = (2, n.T.n);
                        } else if (reach.Has((i, j))) left += 1;
                    if (left == 0)
                        foreach (long i in order) B[i].S = new(B[i].S.Where(x => x != d));
                    scan();
                }
                return true;
            }
            return false;
        }

        /// <summary>the place v was loaded from was read a second time behind the first test, in front of the first statement that could
        /// change it, and what is tested and used from the second test on is that second reading (the object pointer of an expanded
        /// member function: `if (*p) { T *o = *p; decrement; if (o) ..`).  The two readings are one register since the shared
        /// loads, the assertion of the first test is about the first one (GdfInsertAssertion 100bf0f0)</summary>
        // rclow.py:6396
        public bool again(long v, long q, St s, bool @do) =>
            any(dfn.Get(v, []).Copy(), t => t.Item3.kind == "def" && t.Item3.e is not null && again1(v, q, s, @do, t.Item1, t.Item2, t.Item3));

        /// <summary>`again` for the definition d of v, statement p0 of block i0</summary>
        // rclow.py:6403
        public bool again1(long v, long q, St s, bool @do, long i0, long p0, St d) {
            var (e, T) = (d.e!, s.e!.a[0]!.T);
            if (e.op != "m" || T.n != size[v] || e.T.n != T.n || s.e.a[0]!.op != "r") return false;
            var f = e.a[0] is { op: "call" } && e.a[1] is null ? e.a[0] : null;
            if (f is null && any(e.walk(), n => n.op is "call" or "vol" or "in") ||
                    any(e.walk(), n => n.op == "r" && n.x == v)) return false;
            var rd = f is not null ? [] : seenby([e]);
            var ms = f is null ? e.walk().Where(n => n.op == "m").ToLst() : [e];
            var kill = ids(order.SelectMany(i => B[i].S).Where(x => x != d && (
                x.kind == "def" && (x.d == v || rd.Has(x.d)) || x.kind == "store" && any(ms, m => alias(x.dn, m)) ||
                x.e is not null && effect(x.e))));
            var ok = holds([new(d)], kill);
            var succ = order.ToDict(i => i, i => goes(i));
            var (LP, dom) = loops(succ);
            long ps = B[q].S.Index(s);
            var K = ok.Where(t => kill.Has(new(B[t.Item1].S[t.Item2])) && (t.Item1 == q && t.Item2 < ps || t.Item1 != q && dom[q].Has(t.Item1))).ToLst();
            if (K.Count != 1 || any(K, t => any(LP.Values, L => L.Has(t.Item1) != L.Has(q)))) return false;
            var (i, p) = K[0];
            var x = B[i].S[p];
            if (x.kind == "def" && x.d == v) return false;
            if (!@do) return true;
            St c;
            if (f is not null) {                              // what the place was got from gets a variable
                long t = @new(f.T);
                c = new St("def", t, f.copy(), d.k);
                f.set(new N("r", [], f.T, t));
                B[i0].S.Insert(p0, c);
                if (i == i0) p += 1;
            }
            long w = @new(T);
            c = new St("def", w, e.copy(), x.k);
            if (T.c == 2 && c.e!.T.c is 0 or 1) c.e.T = (2, c.e.T.n);
            B[i].S.Insert(p, c);
            scan();
            ok = holds([new(c)], ids(dfn.Get(v, []).Select(y => y.Item3)));
            ps = B[q].S.Index(s);
            foreach (long j in order)
                if (j == q || dom[j].Has(q))
                    foreach (var (y, r) in enumerate(B[j].S))
                        if (ok.Has((j, y)) && (j != q || y >= ps))
                            foreach (var n in r.nodes())
                                if (n.op == "r" && n.x == v && n.T.n == T.n) n.x = w;
            agains += 1;
            scan();
            return true;
        }

        /// <summary>the first test asked the place itself and the variable was loaded behind it (`if (p->m) { w = p->m; .. if (w) ..`):
        /// two loads until GlobalOptimize makes one of them, the second test is looked at before that.  Where the place cannot be
        /// read again at the second test (a call or an interlocked operation in between)</summary>
        // rclow.py:6458
        public bool twoload(long v, long q, St s, bool @do) {
            foreach (var (i, p, d) in dfn.Get(v, [])) {
                if (d.kind != "def" || d.e!.op != "m" || d.e.T.n != size[v]) continue;
                var D = B[i];
                var t = D.S[-1];
                var F = d.e.a.Where(n => n is not null).SelectMany(n => n!.walk()).Where(n => n.op == "call").ToLst();
                if (t.kind != "br" || t.x == D.next || D.next is not long dnext || t.e!.op != "cmp" || @var(t.e.a[0]!) != v || t.e.a[1]!.op != "c" ||
                        any(D.S.Cut(p + 1, -1), x => x.kind != "def" || effect(x.e!) || any(x.nodes(), n => n.op == "r" && n.x == v)) ||
                        F.Count > 1 || F.Count > 0 && d.e.a[0] != F[0] || F.Count == 0 && effect(d.e)) continue;
                var ok = holds([new(d)], ids(dfn[v].Select(x => x.Item3).Where(x => x != d)));
                if (!ok.Has((q, B[q].S.Index(s)))) continue;
                var A = new[] { (long)t.x, dnext }.Where(z => liveinto(v, z)).ToLst();
                if (A.Count != 1 || !ok.Has((A[0], 0)) || order.Where(x => goes(x).Contains(A[0])).ToLst() != [i]) continue;
                if (!@do) return true;
                if (F.Count > 0) {                            // the place hangs on the result of a call: that stays in front
                    long w = @new((1, 8));
                    D.S.Insert(D.S.Count - 1, new St("def", w, F[0].copy(), d.k));
                    d.e.a[0] = new N("r", [], (1, 8), w);
                }
                t.e.a[0] = d.e.copy();
                D.S = new(D.S.Where(x => x != d));
                B[A[0]].S.Insert(0, d);
                scan();
                return true;
            }
            return false;
        }

        /// <summary>is the second test `v != 0` the test `0 &lt; v` of a loop that counts up from 0 (`if (n) { for (i = 0; i &lt; n; ..) ..`)?  The two
        /// are different conditions (unsigned less against not equal) as long as known outcomes are looked for, `ja` against 0
        /// becomes `jne` only later</summary>
        // rclow.py:6491
        public bool loopguard(long v, long q, St s) {
            var c = s.e!.a[1]!;
            if (c.op != "c" || Py.on(c.x) || s.e.T.c == 5 || s.e.T.n is not (4 or 8)) return false;
            long? z = s.e.i == 2 ? (long)s.x : B[q].next;
            var succ = order.ToDict(i => i, i => goes(i));
            var (LP, _) = loops(succ);
            Set<long> seen = [];
            while (z is long y && !LP.Has(y) && !seen.Has(y) && succ[y].Count == 1 &&
                    all(B[y].S, x => x.kind == "def" && !effect(x.e!))) {
                seen.Add(y);
                z = succ[y][0];
            }
            if (z is not long h || !LP.Has(h)) return false;
            var D = dfn.Get(v, []).Where(d => d.Item3.kind == "def").Select(d => d.Item3.e).ToLst();
            foreach (long i in LP[h]) {
                var t = B[i].S.Count > 0 ? B[i].S[-1] : null;
                if (t is null || t.kind != "br" || t.x != h && B[i].next != h || t.e!.op != "cmp" || t.e.T.c != 2 || t.e.i < 3 ||
                        t.e.T.n != s.e.T.n) continue;
                if (any(t.e.a, a => @var(a!) == v || any(D, e => alike(a!, e!)))) return true;
            }
            return false;
        }

        /// <summary>is the variable read behind the start of block z before it is set again?</summary>
        // rclow.py:6518
        public bool liveinto(long v, long z) {
            Lst<long> todo = [z];
            Set<long> done = [z];
            while (todo.Count > 0) {
                long i = todo.Pop();
                bool set = false;
                foreach (var s in B[i].S) {
                    if (any(s.nodes(), n => n.op == "r" && n.x == v)) return true;
                    if (s.kind == "def" && s.d == v) {
                        set = true;
                        break;
                    }
                }
                if (!set)
                    foreach (long t in goes(i))
                        if (!done.Has(t)) {
                            done.Add(t);
                            todo.Add(t);
                        }
            }
            return false;
        }

        /// <summary>(block, position) pairs the definition d of v may reach</summary>
        // rclow.py:6535
        public Set<(long, long)> reached(long v, St d, Set<Id> others) {
            Set<(long, long)> @out = [];
            Lst<(long, long)> todo = [];
            foreach (long i in order)
                if (any(B[i].S, x => x == d)) todo.Add((i, next(enumerate(B[i].S).Where(x => x.x == d)).i + 1));
            Set<long> done = [];
            while (todo.Count > 0) {
                var (i, j) = todo.Pop();
                var S = B[i].S;
                bool stop = false;
                for (; j < S.Count; j++) {
                    @out.Add((i, j));
                    if (others.Has(new(S[j]))) {
                        stop = true;
                        break;
                    }
                }
                if (!stop)
                    foreach (long t in goes(i))
                        if (!done.Has(t)) {
                            done.Add(t);
                            todo.Add((t, 0));
                        }
            }
            return @out;
        }

        /// <summary>the variable tested by s at the end of block q is a copy of a result variable with several sources</summary>
        // rclow.py:6556
        public bool found(long v, long q, St s, bool @do) {
            var (T, K) = (s.e!.a[0]!.T, s.e.a[1]!);
            if (T.n != size[v]) return false;
            var b = B[q];
            long? to = s.e.i == 1 ? (long)s.x : b.next;
            if (to is not long X || s.x == b.next) return false;
            var succ = order.ToDict(i => i, i => goes(i));
            var pred = order.ToDict(i => i, i => order.Where(p => succ[p].Contains(i)).ToLst());
            var (LP, dom) = loops(succ);
            Set<long> seen = [];
            Lst<long> todo = [q];
            while (todo.Count > 0) {                          // what stands behind the test
                long i = todo.Pop();
                if (!seen.Has(i)) {
                    seen.Add(i);
                    todo.Extend(succ[i].Where(t => !dom[i].Has(t)));
                }
            }
            var P = pred[X].Where(p => !seen.Has(p) && !any(LP.Items, h => h.v.Has(q) && !h.v.Has(p) && q != h.k)).ToLst();
            var want = new N("cmp", [s.e.a[0], K], s.e.T, 1);
            if (P.Where(p => truth(p, X, want, pred) == true).ToLst() is { Count: > 0 } P1) P = P1;
            if (P.Count == 0 || dom[q].Has(X)) return false;
            if (!@do) return true;
            long r = @new(T), w = @new(T);
            long top = max(B.Keys) + 1;
            Blk J;
            if (b.S.Count > 1) {
                J = new Blk(top);
                (J.S, J.next, J.term) = ([b.S.Pop()], b.next, b.term);
                (b.next, b.term) = (J.id, "fall");
                b.S.Add(new St("def", r, new N("r", [], T, v), s.k));
                order.Insert(order.Index(q) + 1, J.id);
            } else {
                J = b;
                var E = new Blk(top);
                (E.S, E.next, E.term) = ([new St("def", r, new N("r", [], T, v), s.k)], q, "fall");
                foreach (long p in pred[q]) lead(p, q, E.id);
                B[E.id] = E;
                order.Insert(order.Index(q), E.id);
            }
            B[J.id] = J;
            var Z = new Blk(top + 1);
            (Z.S, Z.next, Z.term) = ([new St("def", r, K.copy(), s.k)], J.id, "fall");
            B[Z.id] = Z;
            order.Insert(order.Index(J.id), Z.id);
            foreach (long p in P) lead(p, X, Z.id);
            J.S.Insert(0, new St("def", w, new N("r", [], T, r), s.k));
            s.e.a = [new N("r", [], T, w), K];
            foreach (long i in order) B[i].succ = goes(i);
            foreach (long i in order) B[i].pred = new(order.Where(x => B[x].succ.Contains(i)));
            var ok = holds([new(J.S[0])], ids(dfn.Get(v, []).Select(x => x.Item3)));
            foreach (long i in order)
                foreach (var (p, x) in enumerate(B[i].S))
                    if (ok.Has((i, p)) && x != J.S[0])
                        foreach (var n in x.nodes())
                            if (n.op == "r" && n.x == v && n.T.n == T.n) n.x = w;
            scan();
            return true;
        }

        /// <summary>the way from block p to block t goes to block q</summary>
        // rclow.py:6619
        public void lead(long p, long t, long q) {
            var b = B[p];
            if (b.next == t) b.next = q;
            foreach (var s in b.S)
                if (s.kind == "br" && s.x == t) s.x = q;
                else if (s.kind == "sw") s.x = turned(s.x, t, q);
        }

        /// <summary>is the outcome of the test that ends block q known from an earlier one on every way that is left to it?  Such a test
        /// was taken out (HshEnterAssertion, GoptQuickConstantFoldCompare) while the blocks were gone through in order, unless a way
        /// on which the first test had the other outcome still led to it: that way goes round it only since then</summary>
        // rclow.py:6630
        public bool still(long q, Dict<long, Lst<long>> succ, Dict<long, Lst<long>> pred, Dict<long, Set<long>> dom) {
            var e = B[q].S[-1].e!;
            var (k, T) = (texts(e), e.T);

            Set<(Val, Val)> who(N e) => new(e.a.SelectMany(x => x!.walk()).Where(n => n.op == "r").Select(n =>
                (n.x, n.d is not null ? Val.Of(new Set<Id>(n.d.Select(d => new Id(d)))) : !n.isi || dfn.Get(n.i, []).Count < 2 ? n.x : Val.Of(new Id(n)))));
            var V = who(e);
            bool mem = any(e.a, x => any(x!.walk(), n => n.op == "m"));
            Set<char> W = new(REL[e.i]);
            foreach (long d in dom[q].Where(x => x != q)) {
                var s = B[d].S.Count > 0 ? B[d].S[-1] : null;
                if (s is null || s.kind != "br" || s.x == B[d].next || s.e!.op != "cmp" || s.e.T.c == 5 || s.e.T != T && s.e.i > 2) continue;
                if (texts(s.e) != k || V != who(s.e)) continue;
                foreach (var (c_, F) in new[] { ((long?)(long)s.x, new Set<char>(REL[s.e.i])), (B[d].next, ALL - new Set<char>(REL[s.e.i])) })
                    if (c_ is long c && dom[q].Has(c) && pred.Get(c) == [d] && (F <= W || (F & W).Count == 0)) {
                        if (mem) {
                            Set<long> seen = [];
                            Lst<long> todo = [q];
                            while (todo.Count > 0) {
                                long x = todo.Pop();
                                if (!seen.Has(x)) {
                                    seen.Add(x);
                                    todo.Extend(pred.Get(x, []).Where(y => dom[y].Has(c)));
                                }
                            }
                            if (any(seen, x => any(B[x].S, t => t.kind == "store" || t.e is not null && effect(t.e)))) continue;
                        }
                        return true;
                    }
            }
            return false;
        }

        /// <summary>ways that go round a test because its outcome is known on them lead to the test again: the inverse of the
        /// folding of known compares (GoptConstantFoldCompareBlk).  -> number of such ways.  do: True all of them; "kept" only
        /// those to a test that is left although its outcome is known now (`still`), and those that pass a join of the source
        /// (`meets`): the test `v == c` is all its block does and two more ways meet there, so a statement ended in front of it</summary>
        // rclow.py:6665
        public long unthread(Val @do) {
            long n = 0;
            bool only = @do == "kept";
            foreach (long _ in range(20)) {
                var succ = order.ToDict(i => i, i => goes(i));
                var pred = order.ToDict(i => i, i => order.Where(p => succ[p].Contains(i)).ToLst());
                var (LP, dom) = loops(succ);
                (long q, long t, long p, bool every)? hit = null;
                foreach (long q in order) {
                    var b = B[q];
                    var s = b.S.Count > 0 ? b.S[-1] : null;
                    if (s is null || s.kind != "br" || s.e!.op != "cmp" || s.x == b.next || b.next is not long bnext || effect(s.e)) continue;
                    bool every = !only || !any(LP.Values, L => L.Has(q)) && (left.Has(q) || still(q, succ, pred, dom));
                    Set<long> back = [];                      // a way that comes from behind the test would make a loop nobody entered
                    Lst<long> todo = [q];
                    while (todo.Count > 0 && opts.Get("cyc") != "0") {                                      // at the test: such a one was led past a later test
                        long y = todo.Pop();
                        foreach (long x in succ[y])
                            if (!back.Has(x) && !dom[y].Has(x)) {
                                back.Add(x);
                                todo.Add(x);
                            }
                    }
                    foreach (var (t, want) in new[] { ((long)s.x, true), (bnext, false) }) {
                        bool last = dom[q].Has(t);            // the last test of a loop
                        if (last && opts.Get("cont") == "0") continue;
                        foreach (long p in pred.Get(t, [])) {
                            if (p == q || dom[p].Has(q) || back.Has(p) || dom[q].Has(p) && pred[q] == [p] && b.S.Count == 1 ||
                                    any(LP.Items, h => h.v.Has(q) && !h.v.Has(p) && q != h.k)) continue;
                            if (last && (!dom[p].Has(t) || !dom[q].Has(p) || !goon(p, q, t, succ, pred)))
                                continue;                     // `continue` in front of the test at the end: a statement ended there
                            if (!every && !last && !(dom[q].Has(p) && meets(p, q, t, s, pred))) continue;
                            if (truth(p, t, s.e, pred) == want) {
                                hit = (q, t, p, every);
                                break;
                            }
                        }
                        if (hit is not null) break;
                    }
                    if (hit is not null) break;
                }
                if (hit is not { } z) {
                    if (only) {
                        rejoined = n;
                        if (n == 0) return unthread(false);
                    }
                    return n;
                }
                n += 1;
                if (!Py.on(@do)) return n;
                if (z.every) left.Add(z.q);
                var bq = B[z.q];
                long q2 = z.q;
                if (bq.S.Count > 1) {                         // the test gets a block of its own
                    var T = new Blk(max(B.Keys) + 1);
                    (T.S, T.next, T.term) = ([bq.S.Pop()], bq.next, bq.term);
                    B[T.id] = T;
                    bq.next = q2 = T.id;
                    order.Insert(order.Index(z.q) + 1, q2);
                }
                var P = B[z.p];
                if (P.next == z.t) P.next = q2;
                foreach (var s in P.S)
                    if (s.kind == "br" && s.x == z.t) s.x = q2;
                foreach (long i in order) B[i].succ = goes(i);
                foreach (long i in order) B[i].pred = new(order.Where(x => B[x].succ.Contains(i)));
                scan();
            }
            return n;
        }

        /// <summary>a loop ends `if (c) goto head; X; if (c) goto head;` with one c: X was the arm of an if in front of the last test
        /// (`do { ..  if (!c) X;  } while (c)`), the way round it was led past the test, its outcome is known there</summary>
        // rclow.py:6743
        public bool goon(long p, long q, long t, Dict<long, Lst<long>> succ, Dict<long, Lst<long>> pred) {
            var z = B[p].S[-1];
            var e = B[q].S[-1].e!;
            if (z.kind != "br" || z.e!.op != "cmp" || texts(z.e) != texts(e)) return false;
            long i = q;
            Set<long> seen = [];
            while (i != p) {                                  // one way from p to q, nothing else comes in
                if (seen.Has(i) || pred[i].Count != 1) return false;
                seen.Add(i);
                i = pred[i][0];
            }
            var V = seenby(e.a);
            return !any(seen, j => any(B[j].S, x => x.kind == "def" && V.Has(x.d)));
        }

        /// <summary>the test in q repeats the one at the end of p, and nothing sets its variable in between.  Nested under the first
        /// test it would be known on every way and gone; it is still in the bytes, so it stands behind the join: the two are
        /// separate statements, `if (v) ..  if (v) ..`</summary>
        // rclow.py:6759
        public bool meets(long p, long q, long t, St s, Dict<long, Lst<long>> pred) {
            var P = B[p];
            var z = P.S.Count > 0 ? P.S[-1] : null;
            if (B[q].S.Count != 1 || new Set<char>(REL[s.e!.i]) != EQ || order.Index(p) > order.Index(q) ||
                    z is null || z.kind != "br" || z.e!.op != "cmp" || texts(z.e) != texts(s.e) ||
                    pred[q].Count < 2) return false;
            var V = seenby(s.e.a);
            Set<long> after = [];
            Lst<long> todo = new(goes(p).Where(x => x != t));
            while (todo.Count > 0) {
                long i = todo.Pop();
                if (!after.Has(i) && i != p) {
                    after.Add(i);
                    if (i != q) todo.Extend(goes(i));
                }
            }
            Set<long> seen = [p];
            todo = [q];
            while (todo.Count > 0) {
                long i = todo.Pop();
                if (!seen.Has(i) && after.Has(i)) {
                    seen.Add(i);
                    if (any(B[i].S, x => x.kind == "def" && V.Has(x.d))) return false;
                    todo.Extend(pred.Get(i, []));
                }
            }
            return true;
        }

        /// <summary>outcome of the comparison e on the way p -> t: True, False or None = not known there.  Of the comparisons further
        /// back only an equality counts (the routine sees the last comparison of p itself and known constants)</summary>
        // rclow.py:6786
        public bool? truth(long p, long t, N e, Dict<long, Lst<long>> pred) {
            var want = e.copy();
            Lst<(N, Set<char>)> facts = [];
            long first = p, old = 0;

            bool? answer() {
                Set<char> W = new(REL[want.i]);
                var k = texts(want);
                if (want.a[0]!.op == want.a[1]!.op && want.a[1]!.op == "c") {
                    var (x, y) = ((Int)want.a[0]!.x, (Int)want.a[1]!.x);
                    if (want.T.c == 2) {
                        var m = Py.mask(8 * want.T.n);
                        (x, y) = (x & m, y & m);
                    }
                    return W.Has(x < y ? '<' : x > y ? '>' : '=');
                }
                foreach (var (f, F) in facts)
                    if (texts(f) == k && (f.T == want.T || want.i < 3)) {
                        if (F <= W) return true;
                        if ((F & W).Count == 0) return false;
                    }
                return null;
            }
            Set<long> seen = [];
            while (!seen.Has(p)) {
                seen.Add(p);
                var b = B[p];
                var s = b.S.Count > 0 ? b.S[-1] : null;
                if (s is not null && s.kind == "br" && s.x != b.next && s.e!.op == "cmp" && s.e.T.c != 5) {
                    Set<char> F = new(REL[s.e.i]);
                    F = s.x == t ? F : ALL - F;
                    if (p == first || F == EQ) facts.Add((s.e.copy(), F));
                    var r = answer();
                    if (r is not null) return r;
                }
                foreach (var d in reversed(b.S)) {
                    if (d.kind == "def") {
                        var v = d.e!;
                        while (v.op == "cv" && v.T.n == v.a[0]!.T.n) v = v.a[0]!;
                        old += 1;
                        foreach (var x in facts.Select(f => f.Item1).Prepend(want))
                            foreach (var n in list(x.walk()))
                                if (n.op == "r" && n.x == d.d) {
                                    if (v.op is "r" or "c" && v.T.n == n.T.n) n.set(v.copy());
                                    else n.x = "old" + old;
                                }
                        var r = answer();
                        if (r is not null) return r;
                    }
                    if (d.kind is not ("def" or "br") || effect(d.e!)) {
                        old += 1;
                        foreach (var x in facts.Select(f => f.Item1).Prepend(want))
                            foreach (var n in x.walk())
                                if (n.op == "m") n.set(new N("r", [], n.T, "old" + old));
                    }
                }
                var P = pred.Get(p, []);
                if (P.Count != 1) return null;
                (t, p) = (p, P[0]);
            }
            return null;
        }

        /// <summary>a loop whose way out does not stand behind it gets an empty block there that goes on to it</summary>
        // rclow.py:6850
        public Lst<long> landings(Lst<long> R, Dict<long, Set<long>> LP, Dict<long, long> main) {
            foreach (long h in sorted(main.Keys, x => LP[x].Count)) {
                long F = main[h];
                var p = enumerate(R).Where(t => LP[h].Has(t.x)).Select(t => t.i).ToLst();
                if (p.Count == 0 || p[-1] - p[0] + 1 != p.Count) continue;
                long z = p[-1] + 1;
                if (z < R.Count && R[z] == F || R.Cut(0, p[0]).Contains(F)) continue;
                var q = new Blk(max(B.Keys) + 1);
                (q.next, q.succ) = (F, [F]);
                B[q.id] = q;
                var G = p[0] != 0 ? B[R[p[0] - 1]] : null;    // the test in front of the loop goes the same way
                Lst<long> g = G is not null && G.next == R[p[0]] && G.S.Count > 0 && G.S[-1].kind == "br" && G.S[-1].x == F ? [R[p[0] - 1]] : [];
                foreach (long i in list(LP[h]) + g) {
                    var b = B[i];
                    if (b.next == F) b.next = q.id;
                    foreach (var s in b.S)
                        if (s.kind == "br" && s.x == F) s.x = q.id;
                        else if (s.kind == "sw") s.x = turned(s.x, F, q.id);
                }
                foreach (long k in LP)
                    if (h != k && LP[h] <= LP[k] && LP[k].Has(F)) LP[k] = LP[k] | new Set<long> { q.id };
                R = R.Cut(null, z) + [q.id] + R.Cut(z);
            }
            return R;
        }

        /// <summary>what the source says at the ends: exit= (nothing) a return per way / keep as in the bytes / same one statement
        /// for ways that end with the same constant / one a single return of a variable.  The block in front of the exit was
        /// copied to the ways when it was short (FgEarlyTailDup)</summary>
        // rclow.py:6880
        public void exits() {
            scan();
            ends_own = new(own_ends);
            if (opts.Get("exb") != "0" && opts.Get("exit") != "keep") jumpback(false);
            var R = order.SelectMany(i => B[i].S).Where(s => s.kind == "ret" && s.e is not null).ToLst();
            nret = R.Count;
            Counter<string> t = new(R.Where(s => PLAIN.Contains(s.e!.op)).Select(s => show(s, new())));
            twice = any(t.Values, n => n > 1);
            Counter<(string, Set<string>)> g = new(R.Select(s => leave(s)));
            copies = any(g.Values, n => n > 1) || sole(R);
            shared = any(order, i => B[i].S.Count == 1 && B[i].S[0].kind == "ret" && B[i].pred.Count > 1);
            Val how = opts.Get("exit", "");
            if ((how == "" || how == "tail") && carried(R)) how = "one";
            if (how == "same" || how == "one") join((string)how);
            else if (how != "keep") {
                returns();
                if (how == "tail") join((string)how);
            }
        }

        /// <summary>(value, instructions that restore the registers) of a return: equal ends that stand several times in the
        /// code are copies of one statement (FgEarlyTailDup); separate statements would have been merged</summary>
        // rclow.py:6907
        public (string, Set<string>) leave(St s) {
            long k = s.k;
            Lst<string> T = [];
            var b = B0[blk[k]];
            for (long j = min(k, b.end - 1); j > b.start - 1; j--) {
                var x = ins[j];
                if (x.mn == "pop" || x.mn is "add" or "lea" && x.ops[0].k == "r" && x.ops[0].reg == "rsp" ||
                        x.mn.StartsWith("mov") && x.ops[0].k == "r" && CALLEE.Has(x.ops[0].reg!) && x.ops[1].k == "m" &&
                        x.ops[1].@base is "rsp" or "r11" or "rbp" or "rax") T.Add(x.text);
            }
            return (show(s, new()), set(T));
        }

        /// <summary>one return statement behind several ways</summary>
        // rclow.py:6920
        public void join(string how) {
            Dict<(string, Set<string>), Lst<long>> G = new();
            foreach (long i in order) {
                var b = B[i];
                if (ends_own.Has(i) && how != "one") continue;
                if (b.S.Count > 0 && b.S[-1].kind == "ret" && b.S[-1].e is not null && (how is "one" or "tail" || PLAIN.Contains(b.S[-1].e!.op))) {
                    var key = how == "tail" ? leave(b.S[-1]) : (how == "one" ? "" : show(b.S[-1], new()), new Set<string>());
                    G.SetDefault(key, () => []).Add(i);
                }
            }
            if (how == "tail") G = alikes(G);
            foreach (var g in G.Values) {
                if (g.Count < 2) continue;
                var E = g.Select(i => B[i].S[-1]).ToLst();
                long J = max(B.Keys) + 1;
                var q = new Blk(J);
                bool alike = set(E.Select(s => show(s, new()))).Count == 1;
                N e;
                long w = 0;
                if (alike) e = E[0].e!.copy();
                else {
                    Ty T = ret is (long, long) r0 ? (Ty)r0 : next(E.Where(s => s.e!.op != "c").Select(s => s.e!.T), E[0].e!.T);
                    w = @new((T.c, T.n));
                    e = new N("r", [], T, w);
                }
                (q.S, q.pred, q.term) = ([new St("ret", default, e, E[-1].k)], list(g), "ret");
                foreach (long i in g) {
                    var b = B[i];
                    var r = b.S.Pop();
                    if (!alike) b.S.Add(new St("def", w, r.e, r.k));
                    (b.succ, b.term, b.next) = ([J], "jmp", J);
                }
                B[J] = q;
                order.Add(J);
            }
            scan();
        }

        /// <summary>is web w a constant on every way that reaches the start of block i?</summary>
        // rclow.py:6955
        public bool constat(long i, long w) {
            Set<long> seen = [];
            Lst<long> todo = list(B[i].pred);
            long n = 0;
            if (i == order[0]) return false;
            while (todo.Count > 0) {
                i = todo.Pop();
                if (seen.Has(i)) continue;
                seen.Add(i);
                var D = B[i].S.Where(s => s.kind == "def" && s.d == w).ToLst();
                if (D.Count > 0) {
                    if (D[-1].e!.op != "c") return false;
                    n += 1;
                } else if (i == order[0] || B[i].pred.Count == 0) return false;
                else todo.Extend(B[i].pred);
            }
            return n > 0;
        }

        /// <summary>a return whose variable can only be a constant there, handed over from another register (`mov eax, ebx`): a return
        /// of its own would build the constant in place (`xor eax, eax`).  So the ends are copies of one statement, unless another
        /// end does build its constant in place</summary>
        // rclow.py:6976
        public bool carried(Lst<St> R) {
            if (opts.Get("exn") == "0" || !(1 < R.Count && R.Count <= 8) || any(R, s => s.e!.op == "c" && handover(s).Item2 is null)) return false;
            foreach (long i in order) {
                var b = B[i];
                if (b.S.Count == 1 && b.S[0].kind == "ret" && b.S[0].e is { op: "r" } e &&
                        handover(b.S[0]).Item2 is not null && constat(i, e.i)) {
                    exn = true;
                    return true;
                }
            }
            return false;
        }

        /// <summary>does a way into the return block E end with a definition of the register X that `mov rax, X` in E hands over?  With
        /// a return of its own the value would have gone to rax at once: the ways meet in a variable, one statement returns it</summary>
        // rclow.py:6990
        public bool merged(Blk E, St r) {
            var (j, X) = handover(r);
            if (j is null || dfn.Get(r.e!.i, []).Count < 2) return false;
            foreach (long p in E.pred) {
                var v = lastdef(B[p], r.e);
                if (v is null || B[p].next != E.id) continue;
                var x = ins[v.k];
                if (!(x.ops.Count > 0 && x.ops[0].k == "r" && x.ops[0].reg == X)) continue;
                return true;
            }
            return false;
        }

        /// <summary>does the test at the end of block p make variable r a known constant on the way to block e?  A return of its own
        /// would hold that constant there (an instruction, so an epilogue of its own as well): the shared epilogue means one
        /// statement that returns the variable</summary>
        // rclow.py:7006
        public bool settles(long p, long e, N r) {
            var P = B[p];
            var s = P.S.Count > 0 ? P.S[-1] : null;
            if (s is null || s.kind != "br" || s.e!.op != "cmp" || s.x == P.next) return false;
            Set<char> F = new(REL[s.e.i]);
            if (F != EQ && F != NE) return false;
            var (a, b) = (s.e.a[0]!, s.e.a[1]!);
            return a.op == "r" && a.x == r.x && b.op == "c" && (s.x == e) == (F == EQ);
        }

        /// <summary>a conditional jump BACK to a block that only returns: the layout is a reverse post-order, one shared statement
        /// would stand behind all its ways.  So the way had a return of its own, a whole block that FgDoCommonTailMerge
        /// 100b4e10 joined with the earlier copy.  Not when a loop leads there: its way out is laid out behind the loop</summary>
        // rclow.py:7017
        public void jumpback(bool more) {
            var LP = loops(order.ToDict(i => i, i => goes(i))).Item1;
            foreach (long e in order.Where(i => B[i].S.Count > 0 && B[i].S[-1].kind == "ret" && (more ? B[i].S.Count > 1 && B[i].S.Cut(null, -1).All(t => t.kind is "store" or "def" or "call" && t.alt.IsNone) : B[i].S.Count == 1)).ToLst()) {
                var r = B[e].S[-1];
                if (r.e is not null && r.e.op != "r" && !PLAIN.Contains(r.e.op) || any(B[e].pred, p => any(LP.Values, L => L.Has(p)))) continue;
                foreach (long p in list(B[e].pred)) {
                    var P = B[p];
                    var b = P.S.Count > 0 ? P.S[-1] : null;
                    if (b is null || b.kind != "br" || b.x != e || P.next == e || b.k <= r.k || B[e].pred.Count < 2) continue;
                    var q = new Blk(max(B.Keys) + 1);
                    (q.S, q.pred, q.term) = ([.. twin(e), new St("ret", default, r.e?.copy(), r.k)], [p], "ret"); if (q.S.Count > 1) { again_ends += 1; own_ends.Add(q.id); own_ends.Add(e); }
                    B[q.id] = q;
                    b.x = q.id;
                    P.succ = new(P.succ.Select(x => x == e ? q.id : x));
                    B[e].pred.Remove(p);
                    order.Insert(order.Index(p) + 1, q.id);
                    if (!more) ends_own.Add(q.id);
                    if (more && b.e is { op: "cmp" } c && c.a[0]!.T.c != 5 && P.next is long on) (c.x, b.x, P.next) = (INV[c.i], on, q.id);       // `if (C) { ending }`: the ending is the arm, the jump leads around it
                }
            }
            scan();
        }

        /// <summary>endings with statements that jumpback() wrote a second time</summary>
        public long again_ends;
        /// <summary>these endings and their copies: whole blocks that FgDoCommonTailMerge 100b4e10 joined, so no other way shares them in the source</summary>
        public Set<long> own_ends = [];
        /// <summary>the statements of block e in front of its return, for a second copy; a value that lives only in the block gets a variable of its own there</summary>
        Lst<St> twin(long e) {
            var S = B[e].S.Cut(null, -1); var name = new Dict<long, long>(); var Z = new Lst<St>();
            bool own(long w) => order.All(i => i == e || !B[i].S.Any(t => t.kind == "def" && t.dw == w || t.nodes().Any(n => n.op == "r" && n.i == w)));
            foreach (var t in S) if (t.kind is "def" or "call" && t.d.IsInt && own(t.dw) && !name.Has(t.dw)) { long w = @new((cls[t.dw], size[t.dw])); name[t.dw] = w; }
            foreach (var t in S) {
                var c = new St(t.kind, t.kind == "store" ? Val.Of(t.dn.copy()) : t.d.IsInt && name.Has(t.dw) ? (Val)name[t.dw] : t.d, t.e?.copy(), t.k, t.x);
                foreach (var n in c.nodes()) if (n.op == "r" && name.Has(n.i)) n.x = name[n.i]; Z.Add(c);
            }
            return Z;
        }
        /// <summary>is the block of return s nothing but the epilogue, right behind another return?  A jump to the next
        /// block is gone before FgCodeMotion 10048d90 copies epilogues, so such a copy held an instruction of its own then:
        /// the constant the test in front makes known (`xor eax, eax`, dropped by MscClean behind `test rax, rax`)</summary>
        // rclow.py:7041
        public bool bare(St s) {
            var b = B0[blk[s.k]];
            if (b.start == 0 || !ins[b.start - 1].mn.EndsWith("ret") && !knownhere(b.start, b.end)) return false;
            foreach (long j in range(b.start, b.end)) {
                var x = ins[j];
                if (!(x.mn == "pop" || x.mn.EndsWith("ret") || x.mn is "add" or "lea" && x.ops[0].k == "r" && x.ops[0].reg == "rsp" ||
                        x.mn.StartsWith("mov") && x.ops[0].k == "r" && CALLEE.Has(x.ops[0].reg!) && x.ops[1].k == "m" &&
                        x.ops[1].@base is "rsp" or "r11" or "rbp" or "rax")) return false;
            }
            return true;
        }

        /// <summary>exj: do the instructions a..b-1 lie between `cmp rax, C; jne L` and L?  FgFixInvertedBranches 100b4140 (called by FgCodeMotion) turns
        /// `jne L; jmp exit; L:` into `je exit`, so something stood in front of the jump then.  MscClean 1013fa90 drops there only what loads a value
        /// the register is known to hold: behind `cmp r, C`, `test r, r` or arithmetic with r as result, followed by `jne`, r is C (0) on the way that
        /// falls through (MdmGetLoadedImmed 101410b0; every operand size, but the load goes only when it is not wider than what was compared: MdmRemoveOrModifyDef 101414d0).  In rax
        /// this was the value of a return statement.  A label empties what MscClean knows, and it is no jump that stands behind the branch then: no other way may lead to a (probe ex1)</summary>
        public bool knownhere(long a, long b) {
            if (opts.Get("exj") == "0" || a < 2 || ins[a - 1].mn != "jne" || ins[a - 1].ops[0].k != "i" || fn.blocks.FirstOrDefault(q => q.start == a) is { pred.Count: > 1 }) return false;
            while (b < ins.Count && ins[b].mn == "nop") b += 1;
            var x = ins[a - 2];
            if (b >= ins.Count || ins[a - 1].ops[0].val != ins[b].addr || x.ops.Count == 0 || x.ops[0].k != "r" || x.ops[0].reg != "rax" || x.ops[0].hi) return false;
            return x.mn == "cmp" ? x.ops[1].k == "i" : x.mn == "test" ? x.ops[1].k == "r" && x.ops[1].reg == "rax" : x.mn is "add" or "sub" or "and" or "or" or "xor" or "dec" or "inc";
        }

        /// <summary>(index, register) of the instruction `mov rax, X` in front of return s that hands the value over, (None, None)</summary>
        // rclow.py:7056
        public (long?, string?) handover(St s) {
            var b = B0[blk[s.k]];
            for (long j = b.end - 1; j > b.start - 1; j--) {
                var x = ins[j];
                if (x.ops.Count > 0 && x.ops[0].k == "r" && x.ops[0].reg is "rax" or "xmm0") {
                    if (x.mn.StartsWith("mov") && x.ops[1].k == "r" && x.ops[1].reg != x.ops[0].reg) return (j, x.ops[1].reg);
                    break;
                }
                if (x.mn == "call") break;
            }
            return (null, null);
        }

        /// <summary>are the returns Q, which restore different registers, copies of the only return statement?  (exr below)</summary>
        // rclow.py:7069
        public bool sole(Lst<St> Q) {
            var R = order.SelectMany(i => B[i].S).Where(s => s.kind == "ret" && s.e is not null).ToLst();
            if (opts.Get("exr") == "0" || Q.Count != R.Count || !(1 < R.Count && R.Count <= 8) || set(R.Select(s => show(s, new()))).Count > 1) return false;
            Counter<(string, Set<string>)> n = new();
            foreach (long i in order)                         // ways, not copies: a jump each to a block that only returns
                foreach (var s in B[i].S)
                    if (s.kind == "ret" && s.e is not null) n[leave(s)] += B[i].S.Count == 1 ? max(1, B[i].pred.Count) : 1;
            return n.Count > 1 && (max(n.Values) > 1 || set(R.Select(s => handover(s).Item2)).Count > 1);
        }

        /// <summary>groups of equal ends (value, restored registers) -> groups that are one statement.
        /// exk: a copy that is a bare epilogue is a return of its own.
        /// exr: ends of one value that restore different registers, the only value the function returns: the register is saved on
        /// some ways only and two or more of them leave (one way alone would have been merged with the others unless it takes
        /// the value from another register): one statement for all, copied per way when ways * instructions &lt;= 8 and nothing
        /// else jumps to the exit (FgEarlyTailDup 1016b3f0)</summary>
        // rclow.py:7081
        public Dict<(string, Set<string>), Lst<long>> alikes(Dict<(string, Set<string>), Lst<long>> G) {
            if (opts.Get("exk") != "0")
                foreach (var (k, g) in list(G.Items))
                    if (g.Count > 1) {
                        var R = g.Where(i => B[i].S[-1].e!.op == "r" && bare(B[i].S[-1])).ToLst();
                        if (R.Count > 0 && R.Count < g.Count) {
                            G[k] = new(g.Where(i => !R.Contains(i)));
                            exk = true;
                        }
                    }
            if (G.Count > 1 && sole(new(G.Values.SelectMany(g => g.Select(i => B[i].S[-1]))))) {
                G = new() { [next(G.Keys)] = sorted(flat(G.Values), i => order.Index(i)) };
                exr = true;
            }
            return G;
        }

        /// <summary>ways to a block that only returns get the return themselves</summary>
        // rclow.py:7100
        public void returns() {
            foreach (long e in order.Where(i => B[i].S.Count == 1 && B[i].S[0].kind == "ret").ToLst()) {
                var E = B[e];
                var r = E.S[0];
                if (r.e is null || r.e.op != "r" && !PLAIN.Contains(r.e.op)) continue;
                if (opts.Get("exo") != "0" && r.e.op == "r" && E.pred.Count > 1 && any(E.pred, p => settles(p, e, r.e))) {
                    exo = true;
                    continue;
                }
                if (opts.Get("exm") != "0" && r.e.op == "r" && E.pred.Count > 1 && merged(E, r)) {
                    exm = true;
                    continue;
                }
                foreach (long p in list(E.pred)) {
                    var P = B[p];
                    if (P.next == e && !(P.S.Count > 0 && P.S[-1].kind == "br" && P.S[-1].x == e)) {
                        var v = lastdef(P, r.e);
                        if (v is null && r.e.op == "r") continue;
                        var x = new St("ret", default, r.e.copy(), r.k);
                        if (v is not null && dfn[r.e.i].Count > 1 &&
                                (opts.Get("exw") == "0" || !any(P.succ.Where(q => q != e), q => wanted(q, r.e.i)))) {
                            // its own web from here on, unless the other way out of P reads the same value
                            long w = @new((cls[r.e.i], size[r.e.i]));
                            v.d = w;
                            x.e!.x = w;
                        }
                        P.succ = new(P.succ.Where(s => s != e));
                        P.next = null;
                        if (P.S.Count > 0 && P.S[-1].kind == "br") {                                        // behind a test: a block of its own
                            var q = new Blk(max(B.Keys) + 1);
                            (q.S, q.pred, q.term) = ([x], [p], "ret");
                            B[q.id] = q;
                            P.next = q.id;
                            P.succ.Add(q.id);
                            order.Insert(order.Index(p) + 1, q.id);
                        } else P.S.Add(x);
                        E.pred.Remove(p);
                    }
                }
                if (E.pred.Count == 0 && e != order[0]) {
                    order.Remove(e);
                    B.Del(e);
                }
                scan();
            }
        }

        /// <summary>does a way from the start of block i read web w before it is set again?</summary>
        // rclow.py:7143
        public bool wanted(long i, long w) {
            Set<long> seen = [];
            Lst<long> todo = [i];
            while (todo.Count > 0) {
                i = todo.Pop();
                if (seen.Has(i) || !B.Has(i)) continue;
                seen.Add(i);
                bool set = false;
                foreach (var s in B[i].S) {
                    if (any(s.nodes(), n => n.op == "r" && n.x == w)) return true;
                    if (s.kind == "def" && s.d == w) {
                        set = true;
                        break;
                    }
                }
                if (!set) todo.Extend(B[i].succ);
            }
            return false;
        }

        /// <summary>the statement of block P whose value reaches its end in the web of read n and nowhere else</summary>
        // rclow.py:7160
        public St? lastdef(Blk P, N n) {
            if (n.op != "r") return null;
            foreach (var s in reversed(P.S))
                if (s.kind == "def" && s.d == n.x)
                    return !any(P.S.Cut(P.S.Index(s) + 1), q => any(q.nodes(), m => m.op == "r" && m.x == n.x)) ? s : null;
            return null;
        }

        // ---- types

        /// <summary>does every way from the entry to an exit go through block b?</summary>
        // rclow.py:7170
        public bool everyway(long b) {
            Set<long> seen = [b];
            Lst<long> todo = [order[0]];
            while (todo.Count > 0) {
                long i = todo.Pop();
                if (!seen.Has(i)) {
                    seen.Add(i);
                    var g = goes(i);
                    if (g.Count == 0) return false;
                    todo.Extend(g);
                }
            }
            return true;
        }

        /// <summary>does an instruction made for this tree have variable w among its sources (MdmFlagUnsafeForStackPackParams 10072750: a source operand of kind 2 of any tuple but the argument tuples 0x50d and 0x524)?
        /// The registers of a memory operand stand among the sources of its tuple as well (Tuple::AppendSrc 100bebc0, Tuple::AppendDst 100bfc70, both through AppendSrcMemRefRegs 10141aa0), so `*(T*)p` reads p, on either side of
        /// an assignment; only what stands in the argument tuple itself does not count (arg): `f(p)`, `f(*(T*)p)`, a narrower `f((s4)p)`, the operands of an intrinsic.  An address with an offset or an index and a widening
        /// conversion are operations of their own.  The callee of a call through a pointer is a source of the call.  The arms of `c ? A : B` count when they are leaves: then it is one operation, else there are ways round each of
        /// them (RdrQuestionOp 10112720).  Option rdplain: "1" = `*(T*)p` counts nowhere, "0" = no memory access counts</summary>
        bool reads(N t, long w, bool arg = false) {
            string how = (string)opts.Get("rdplain", "");
            if (how is "0" or "1") return readsold(t, w, how == "1");
            bool any_(bool a) => any(t.a.Where(x => x is not null), x => reads(x!, w, a));
            switch (t.op) {
                case "r": return !arg && t.x == w;
                case "call": return enumerate(t.a).Any(q => q.x is not null && reads(q.x, w, !(q.i == 0 && t.call.t is null)));
                case "in": return any_(true);
                case "bits" or "unbits": return any_(arg);
                case "cv": return any_(arg && t.T.c != 5 && t.a[0]!.T.c != 5 && t.T.n <= t.a[0]!.T.n);
                case "m": return any_((arg || t.T.any) && t.mem.d == 0 && t.a[1] is null && !Py.on(t.mem.va) && t.mem.so is null);
                case "sel": return reads(t.a[0]!, w) || t.a.Cut(1).All(x => x!.op is "r" or "c" or "f" || x.op == "m" && x.a[0] is null && x.a[1] is null) && t.a.Cut(1).Any(x => reads(x!, w));
                default: return any_(false);
            }
        }
        bool readsold(N t, long w, bool memory, bool top = true) {
            if (t.op == "r") return top && t.x == w;
            if (t.op == "m" && memory && (t.mem.d != 0 || t.a[1] is not null) && t.a.Any(a => a is not null && a.op == "r" && a.x == w)) return true;
            return any(t.a.Where(a => a is not null), a => readsold(a!, w, memory, t.op is not ("m" or "call")));
        }
        /// <summary>is a parameter a plain operand in a block on every way, so that its home cell is free for a local?</summary>
        public bool plainly(long w) => any(use.Get(w, []), u => any(u.Item3.trees(), t => reads(t, w) && everyway(u.Item1)));
        /// <summary>a local of at most 8 bytes gets the home cell of the first parameter that an instruction reads (reads) in a block on every way (MdmFlagUnsafeForStackPackParams 10072750), not of one that is only handed on.
        /// A local in the cell of such a parameter: the parameter was copied first, like the `this` of an expanded member</summary>
        // rclow.py:7183
        public void plain() {
            scan();
            plains = 0;
            long first = order[0];

            foreach (var (i, w) in enumerate(pweb.Cut(null, 4))) {
                long o = 8 + 8 * i;
                var U = use.Get(w, []);
                if (homed.Has(o) || saves.Has(o) || !slots.Has(o) && inobj(o) is null || dfn.Has(w) || U.Count == 0 ||
                        plainly(w) ||
                        any(order, j => goes(j).Contains(first))) continue;
                long v = @new((cls[w], size[w]));
                foreach (var u in U) u.Item4.x = v;
                B[first].S.Insert(0, new St("def", v, new N("r", [], (cls[w], size[w]), w), 0));
                plains += 1;
            }
        }

        /// <summary>sizes of the objects in home cells that follow from WHICH cell each one lies in (option hsize).  ColorStackElements 100e1b40 takes the locals by size, inside a size by reference count (AddStackElement
        /// 10091770), and gives each the first home cell it fits into; the cells stand in the same order, those of small parameters first.  So of two objects in home cells the one in the earlier cell is smaller, or as large with
        /// at least as many references, when the later one would have fitted there; and what lies in the cell of a wide parameter although that of a narrow one is free has more than 4 bytes.
        /// Where the accesses leave the size open it is set so that this holds.  The homes stand in the same list as the objects, so among homes of one size the reference counts of the PARAMETERS come before their position
        /// (AddStackElement 10091770); but every parameter that stays in a register has the count 1, and one with more references has them in its cell, is `homed` here and left out: (size, position) is the whole order</summary>
        public void homesizes() {
            hsz = new();
            if (opts.Get("hsize") == "0") return;
            var J = new Lst<long>((set(objs.Keys) | slots).Where(e => 8 <= e && e < 0x28 && e % 8 == 0 && !saves.Has(e) && !homed.Has(e)));
            if (J.Count == 0) return;
            var refs = new Dict<long, long>();
            foreach (var (k, x) in enumerate(ins))
                foreach (var o in x.ops)
                    if (o.k == "m" && fr.Get(k) is not null && soff(o, k) is long at && 8 <= at && at < 0x28) refs[fdiv(at, 8) * 8] = refs.Get(fdiv(at, 8) * 8, 0) + 1;
            long np = min(4, pweb.Count);
            long width(long i) => i < np ? size.Get(pweb[i], 8) : 8;
            var H = sorted(range(4), i => (width(i), i));
            Dict<long, long> z = new(), lb = new(); Dict<long, bool> open = new();
            foreach (var e in J) {
                var inside = new Lst<long>(acc.Keys.Where(o => e <= o && o < e + 8));
                long ext = inside.Count > 0 ? max(inside.Select(o => o + max(acc[o]) - e)) : 1;
                bool one = !inside.Any(o => o > e);
                z[e] = said.Get(e, 0) is long k and not 0 ? k : slots.Has(e) ? ext : one && inside.Count == 0 ? narrow(e) ? min(4, objs[e]) : objs[e] : one ? ext : objs[e];
                lb[e] = ext;
                open[e] = !slots.Has(e) && !said.Has(e);
            }
            foreach (long _ in range(4)) {
                bool ch = false;
                foreach (var (a, i) in enumerate(H)) {
                    long X = 8 + 8 * i;
                    foreach (var j in H.Cut(a + 1)) {
                        long Y = 8 + 8 * j;
                        if (!z.Has(Y) || z[Y] > (fdiv(width(i) + 3, 4) * 4)) continue;
                        if (!z.Has(X)) {                      // a free cell the later one would have fitted into
                            if (width(i) > 4 || i >= np || saves.Has(X) || homed.Has(X) || !plainly(pweb[i]) || !open[Y] || width(j) < 8) continue;
                            z[Y] = 8;
                            ch = true;
                            continue;
                        }
                        long n = refs.Get(X, 0), m = refs.Get(Y, 0);
                        if (z[X] < z[Y] || z[X] == z[Y] && n >= m) continue;
                        long to = n >= m ? z[Y] : z[Y] > 4 ? 4 : 1;
                        if (open[X] && lb[X] <= to && to < z[X]) (z[X], ch) = (to, true);
                        else if (open[Y] && z[Y] <= 4 && width(j) == 8 && (z[X] < 8 || n >= m)) (z[Y], ch) = (8, true);
                    }
                }
                if (!ch) break;
            }
            foreach (var e in J)
                if (open[e] && z[e] != (said.Get(e, 0) is long k and not 0 ? k : acc.Keys.Any(o => e < o && o < e + 8) ? objs[e] : acc.Has(e) ? lb[e] : narrow(e) ? min(4, objs[e]) : objs[e])) hsz[e] = z[e];
        }
        /// <summary>`p != &obj` where obj lies in a home cell (option cmpa).  DetectCantPack 10185320 (first setup phase, before any copy is propagated) marks every frame object whose address is an operand of a compare: it shares
        /// its cell with nobody, and a home cell belongs to its parameter already (a made-up one too).  So the address went through a variable: the reference parameter of an expanded `operator=` with its self test</summary>
        public void selftest() {
            cmpas = 0;
            if (opts.Get("cmpa") == "0") return;
            foreach (long i in order)
                foreach (var s in B[i].S.ToLst())
                    foreach (var n in s.nodes().ToLst())
                        if (n.op == "cmp")
                            foreach (long j in range(n.a.Count))
                                if (n.a[j] is { op: "sa" } a && atobj(a.i) is long e && 8 <= e && e < 0x28 && !homed.Has(e)) {
                                    long v = @new(new(1, 8));
                                    ptr.Add(v);
                                    B[i].S.Insert(B[i].S.Index(s), new St("def", v, a, s.k));
                                    n.a[j] = new N("r", null, new(1, 8), v);
                                    cmpas += 1;
                                }
            if (cmpas != 0) scan();
        }
        /// <summary>how many compares selftest has changed</summary>
        public long cmpas;
        /// <summary>the alignment a frame object has by its size or by its place (algn)</summary>
        long aligned(long e) => algn.TryGet(e, out long a) ? a : rcil2c.Printer.bysize(objs.Get(e, 0));
        /// <summary>constants the game stores one by one although they fill 16 bytes of an object aligned to 16 (option vecu).  RdrConstantVectorInitToIntrin 1004f200, asked by dop2_PreLowerGlobalOpts
        /// 1004ef00 for each assignment behind GlobalOptimize, joins constant stores that follow one another, from a multiple of 16 of the object upwards without a gap, all of ONE type: signed integers
        /// (pointers too) or floats.  So constants kept apart were of an unsigned type, lay in an object of less alignment, or had another tuple between them that is gone now (a mark "object dead here" 0x577, a store
        /// removed later): the bytes do not say which, and all three leave the same code.  Written as the first for integers and as the second for floats</summary>
        public void vinit() {
            vinits = 0;
            if (opts.Get("vecu") == "0") return;
            bool one(St s, out long e, out long o, out Ty T) {
                (e, o, T) = (0, 0, default);
                if (s.kind != "store" || s.dn is not { op: "m" } m || m.mem.so is not long so || m.a[0] is not null || m.a[1] is not null || s.e is not { op: "c" or "f" } || s.x == "vol") return false;
                if (s.k < 0 || s.k >= ins.Count || ins[s.k].mn is not ("mov" or "movss" or "movsd") || atobj(so) is not long b || b >= 0 || aligned(b) < 16) return false;
                (e, o, T) = (b, so, m.T.c != 0 ? m.T : new Ty(s.e.op == "f" ? 5 : 1, m.T.n));
                return T.c is 1 or 5;
            }
            foreach (long i in order) {
                var S = B[i].S;
                for (int k = 0; k < S.Count; k++) {
                    if (!one(S[k], out long e, out long o, out Ty T) || mod(o - e, 16) != 0) continue;
                    long z = o; int j = k;
                    while (z < o + 16 && j < S.Count && one(S[j], out long e2, out long o2, out Ty T2) && e2 == e && o2 == z && T2 == T) { z += T.n; j++; }
                    if (z != o + 16) continue;
                    vinits += 1;
                    if (T.c == 5) algn[e] = 8;
                    else foreach (var s in S.Cut(k, j)) s.d = Val.Of(new N("m", s.dn.a, new Ty(2, T.n), s.dn.x));
                }
            }
        }
        /// <summary>the moves into and out of the own structs of byv as copies of a struct: load and store are one statement, at the load for a copy into the struct, at the store for one out of it</summary>
        public void bycopy() {
            if (byv.Count == 0) return;
            bool own(N? n) => n is { op: "m" } && n.T.n == 16 && n.a[0] is null && n.a[1] is null && n.mem.so is long so && byv.Has(so);
            N mb(N n) => new("m", n.a, new Ty(6, 16), n.x) { d = n.d };
            scan();
            foreach (long i in order) {
                var S = B[i].S;
                foreach (var s in S.ToLst()) {
                    if (s.kind != "store" || s.dn.op != "m" || s.dn.T.n != 16) continue;
                    if (s.e is { op: "m" } && s.e.T.n == 16 && (own(s.dn) || own(s.e))) { (s.d, s.e) = (Val.Of(mb(s.dn)), mb(s.e)); continue; }
                    if (s.e is not { op: "r" } r || dfn.Get(r.i, []) is not { Count: 1 } D || use.Get(r.i, []).Count != 1 || D[0].Item1 != i || D[0].Item3.e is not { op: "m" } src || src.T.n != 16) continue;
                    if (own(s.dn)) { D[0].Item3.kind = "store"; D[0].Item3.d = Val.Of(mb(s.dn)); D[0].Item3.e = mb(src); S.Remove(s); }
                    else if (own(src)) { s.d = Val.Of(mb(s.dn)); s.e = mb(src); S.Remove(D[0].Item3); }
                }
            }
            scan();
        }
        /// <summary>a load through a parameter that stands BEHIND the store of this parameter into an own object whose address is handed on: the source reads the member (option mread).  ComputeReachesAndAliases
        /// 101ca080: a parameter never points into the function's own objects, so nothing keeps such a load behind the store and the scheduler takes it first; a pointer loaded from memory may point
        /// to every own object whose address leaves the function anywhere, also later, so the load through the member waits for the store.  The register is used all the same, the member's value is known.
        /// No proof (the scheduler may leave a load behind a store for its own reasons), but never a contradiction: the member only adds the order "behind the store" the bytes show</summary>
        public void backread() {
            mreads = 0;
            if (opts.Get("mread") == "0") return;
            Set<long> let = new();
            foreach (long i in order)
                foreach (var s in B[i].S)
                    foreach (var n in s.nodes())
                        if (n.op == "sa" && atobj(n.i) is long e) let.Add(e);
            if (let.Count == 0) return;
            foreach (long i in order) {
                var S = B[i].S;
                foreach (var (p, s) in enumerate(S.ToLst())) {
                    if (s.kind != "store" || s.dn is not { op: "m" } m || m.a[0] is not null || m.a[1] is not null || m.T.n != 8 || m.mem.so is not long so || s.e is not { op: "r" } r) continue;
                    if (!pweb.Contains(r.i) || dfn.Has(r.i) || atobj(so) is not long e || !let.Has(e) || s.k < 0 || s.k >= ins.Count) continue;
                    var x = ins[s.k];
                    if (x.mn != "mov" || x.ops[0].k != "m" || x.ops[1].k != "r" || soff(x.ops[0], s.k) != so) continue;
                    string reg = x.ops[1].reg!;
                    bool through(int k) => ins[k].ops.Any(o => o.k == "m" && o.@base == reg);
                    bool ahead = false;
                    for (int k = (int)s.k - 1; k >= 0 && !ins[k].mn.StartsWith('j') && ins[k].mn != "call" && !ahead; k--) ahead = through(k);
                    if (ahead) continue;                                          // a load the scheduler did take first
                    Set<long> D = new();
                    for (int k = (int)s.k + 1; k < ins.Count && !ins[k].mn.StartsWith('j') && ins[k].mn is not ("call" or "ret"); k++) {
                        foreach (var (j, o) in enumerate(ins[k].ops))                 // loads only: a store behind a store stands there without a reason
                            if (o.k == "m" && o.@base == reg && o.index is null && (j > 0 || ins[k].mn is "cmp" or "test")) D.Add(o.disp);
                        if (written(ins[k]).Contains(reg)) break;
                        if (ins[k].ops.Count > 0 && ins[k].ops[0].k == "m" && ins[k].mn is not ("cmp" or "test") && soff(ins[k].ops[0], k) is null) break;   // behind a store the parameter may reach a load waits anyway
                    }
                    foreach (var t in S.Cut(p + 1)) {
                        foreach (var n in t.nodes().ToLst())
                            if (n.op == "m" && !(t.kind == "store" && ReferenceEquals(n, t.dn)) && n.a[0] is { op: "r" } b && b.i == r.i && n.a[1] is null && D.Has(n.mem.d)) { n.a[0] = new N("m", m.a, new Ty(1, 8), m.x); mreads += 1; }
                        if (t.nodes().Any(n => n.op == "call") || t.kind == "store" && t.dn.op == "m" && t.dn.mem.so == so) break;
                    }
                }
            }
            if (mreads != 0) scan();
        }
        /// <summary>how many loads backread has turned</summary>
        public long mreads;
        /// <summary>how many runs of constants vinit has found</summary>
        public long vinits;
        /// <summary>frame offset -> size, set by homesizes</summary>
        public Dict<long, long> hsz = new();

        /// <summary>was there a way out of the function in front of everything that was folded away later?  A local of at most 8 bytes gets the
        /// home cell of the first parameter an instruction reads as a plain operand in a block on every way (MdmFlagUnsafeForStackPackParams
        /// 10072750, bit vector +0x9c of the blocks); that is settled in the first setup phase, before `if (inline_false()) return;` is
        /// folded.  A local in the first cell BEHIND the homes of all parameters although such a parameter exists and nothing lies in its
        /// home: no block with a read was on every way then</summary>
        // rclow.py:7206
        public long vanished() {
            long n = @params.Count;
            var O = set(objs.Keys) | slots;
            if (opts.Get("fold0") == "0" || n > 3 || fn.eh is not null || !O.Has(8 + 8 * n) || homed.Has(8 + 8 * n) || saves.Has(8 + 8 * n)) return 0;
            scan();

            foreach (var (i, w) in enumerate(pweb.Cut(null, n))) {
                if (O.Has(8 + 8 * i) && !saves.Has(8 + 8 * i) || homed.Has(8 + 8 * i)) return 0;            // another object has the home
                if (!saves.Has(8 + 8 * i) && any(saves, o => 8 + 8 * i < o && o < 0x28))
                    return 0;                                 // so has a cell the register saves pass over (MdmUsesOneParamHomeLocation
                                                              // 1008fc00): a result that is stored and never read lies there
                if (plainly(w)) return i + 1;
            }
            return 0;
        }

        // rclow.py:7232
        public void types() {
            ptr = [];
            foreach (long i in order)
                foreach (var s in B[i].S)
                    foreach (var n in s.nodes())
                        if (n.op is "m" or "ea" && n.a[0] is not null && n.a[0]!.op == "r") ptr.Add(n.a[0]!.i);
                        else if (n.op == "b" && n.i == ADD && n.T.n == 8 && n.a[0]!.op == "r" && n.a[1]!.op == "c") ptr.Add(n.a[0]!.i);
            Dict<long, long[]> vote = new();
            foreach (long i in order)
                foreach (var s in B[i].S)
                    foreach (var n in s.nodes())
                        foreach (var (c, x) in n.a.Where(x => n.op == "cmp" && x is not null).Select(x => (n.T.c, x!)).Prepend((n.T.c, n)))
                            if (x.op == "r" && c is 1 or 2) vote.SetDefault(x.i, () => [0, 0, 0])[c] += 1;
            foreach (long w in size)
                if (cls.Get(w, 0) == 0) {
                    var v = vote.Get(w, [0, 0, 0]);
                    cls[w] = v[2] > v[1] ? 2 : 1;
                }
            foreach (var (w, (_, T_)) in zip(pweb, @params))
                if (T_ is (long, long) T && T.Item1 is 1 or 2 && T.Item2 == size[w]) {
                    var v = vote.Get(w, [0, 0, 0]);
                    cls[w] = T.Item2 < 4 && v[1] != 0 && v[2] == 0 && this.on("bsign") ? 1 : T.Item1;
                }
            foreach (long _ in range(3))
                foreach (long i in order)
                    foreach (var s in B[i].S)
                        if (s.kind == "def" && klass(s.e!) == 2 && !ptr.Has(s.dw) && cls[s.dw] == 1) cls[s.dw] = 2;
            if (opts.Get("vain", "") == "")
                foreach (var s in flip) s.e!.T = (3 - klass(s.e.a[0]!), s.e.T.n);
        }

        /// <summary>signedness of a value: 1 or 2 (other classes as they are)</summary>
        // rclow.py:7264
        public long klass(N n) {
            if (n.T.c != 0) return n.T.c;
            if (n.op == "r") {
                long k = n.isi ? cls.Get(n.i, 0) : 0;
                return k != 0 ? k : 1;
            }
            if (n.op == "b") {
                var c = n.a.Where(x => x!.op != "c").Select(x => klass(x!)).ToLst();
                return c.Contains(2) && n.i != SHL ? 2 : 1;
            }
            if (n.op == "sel") return n.a.Cut(1).Where(x => x!.op != "c").Select(x => klass(x!)).ToLst().Contains(2) ? 2 : 1;
            if (n.op is "u" or "cv" or "vol" && n.a.Count > 0) return klass(n.a[0]!);
            return 1;
        }

        // ---- the list

        // rclow.py:7280
        public rcil.Fun F() => new Rows(this).F;

        // rclow.py:7283
        public string dump() {
            Lst<string> @out = [];
            foreach (long i in order) {
                var b = B[i];
                @out.Add(Fmt.F("B%d  succ %s next %s", i, b.succ, b.next));
                @out.Extend(b.S.Select(s => "   " + repr(s)));
            }
            return "\n".Join(@out);
        }
    }

    /// <summary>the targets of a switch</summary>
    static IEnumerable<Val> cases(Val x) => x.As<Lst<Val>>() is { } v ? v : x.As<Lst<long>>()!.Select(t => (Val)t);

    /// <summary>packed instructions and their intrinsics (rcvec make)</summary>
    // rclow.py:7298
    public static Dict<string, Lst<Obj>> vecops() {
        if (_VEC.Count == 0)
            foreach (var (k, v) in Json.obj(rcpath.in_compiler("data/vecops.json")).Sub("one").Items) _VEC[k] = new(v.As<Lst<Val>>()!.Select(d => d.As<Obj>()!));
        return _VEC;
    }

    /// <summary>number of an intrinsic by its name</summary>
    // rclow.py:7308
    public static Dict<string, long> intrinsics() {
        if (_INTR.Count == 0)
            foreach (var (k, v) in Json.obj(rcpath.in_compiler("data/intrin.json")).Items)
                foreach (var d in v.As<Lst<Val>>()!) _INTR.SetDefault(d.As<Obj>()!.Str("name"), int64(k));
        return _INTR;
    }

    /// <summary>statements -> the list format of rcil0.capture</summary>
    // rclow.py:7317
    public partial class Rows {
        public Set<long>? _reals;
        public Lift L;
        public long n, ndef, nid, vkind;
        public Lst<rcil.Leaf> formals;
        /// <summary>(switch, value) -> (target, label of its own)</summary>
        public Dict<(Id, Int), (long, long)> own;
        public rcil.Fun F = null!;
        public Lst<rcil.Row> rows;
        public Dict<long, rcil.Sym> syms;
        public Dict<long, long> labels;
        public Set<long> tls;
        /// <summary>address of data -> its symbol</summary>
        public Dict<long, long> gsym;
        /// <summary>frame object, (object, offset, type) or ("fld", number of a struct) -> symbol</summary>
        public Dict<Val, long> osym;
        /// <summary>web -> symbol</summary>
        public Dict<long, long> wsym;
        /// <summary>web of a parameter that is a struct by value -> its home cell</summary>
        public Dict<long, long> bysym = new();

        // rclow.py:7320
        public Rows(Lift L) {
            _reals = null;
            this.L = L;
            n = 1L << 32;
            (rows, syms, labels, tls) = ([], new(), new(), []);
            ndef = 0;
            (gsym, osym, wsym) = (new(), new(), new());
            nid = 0;
            long kind = L.opts.Get("vars") == "cse" ? 3 : 4;
            formals = [];
            foreach (var (i, w) in enumerate(L.pweb)) {
                bool by = L.byst.TryGet(i, out long bn);      // a struct by value: its own type, the uses are members
                long s = by ? sym(new(6, bn), 5) : sym((L.cls[w], L.size[w]), 5, ptr: L.ptr.Has(w));
                wsym[w] = s;
                if (by) bysym[w] = 8 + 8 * i;
                formals.Add(new rcil.Leaf { sym = s, k = 2, size = by ? bn : L.size[w], cls = by ? 6 : L.cls[w] });
            }
            vkind = kind;
            row(0x592, kind: 0x17, fl: 0);
            var order = L.order;
            Set<long> tgt = new(order.SelectMany(i => L.B[i].S).Where(s => s.kind == "br").Select(s => (long)s.x));
            own = new();                                      // SwTidyCases: a case of a compare chain that leads to the
            foreach (long i in order)                         // rest, or to the place of the value before it, had a label
                foreach (var s in L.B[i].S)                   // (statements) of its own
                    if (s.kind == "sw") {
                        var x = (Tup)s.x;
                        tgt.Update(cases(x[0]).Select(t => (long)t));
                        if (!x[1].IsNone) tgt.Add((long)x[1]);
                        (Int, Val)? old = null;
                        if (x.Count > 2)
                            foreach (var (v, t) in zip(cases(x[2]), cases(x[0]))) {
                                if (t == x[1] || old == ((Int)v - 1, t)) own[(new(s), (Int)v)] = ((long)t, (1 << 21) + own.Count);
                                old = ((Int)v, t);
                            }
                    }
            foreach (var (a, i) in enumerate(order)) {
                var b = L.B[i];
                if (b.next is long q && (a + 1 >= order.Count || order[a + 1] != q)) tgt.Add(q);
            }
            long ex = 1 << 20;
            var mark = L.opts.Get("pred") != "0" ? straight() : [];
            foreach (var (a, i) in enumerate(order)) {
                var b = L.B[i];
                row(0x591, kind: 0x19, fl: 0);
                if (tgt.Has(i)) {
                    labels[row(0x594, kind: 0x1a, fl: 0).p!.Value] = i;
                    foreach (var (t, num) in own.Values)
                        if (t == i) labels[row(0x594, kind: 0x1a, fl: 0).p!.Value] = num;
                }
                bool done = false;
                if (mark.Has(i)) row(0x577, kind: 0x14, src: [lf(7, (1, 4), val: TOP)]);
                St? last = null;
                foreach (var s in b.S) {
                    stmt(s, ex, a, i);
                    done = s.kind is "ret" or "sw";
                    last = s;
                }
                if (done && last!.kind == "sw") { }
                else if (done && a + 1 < order.Count || !done && b.next is null && b.term == "ret" && a + 1 < order.Count) @goto(ex);
                else if (!done && b.term == "stop") row(0x54e, kind: 0x11, src: [], ty: 0);
                else if (!done && b.next is long q && (a + 1 >= order.Count || order[a + 1] != q)) @goto(q, (rows[-1].fl & 0x80) != 0 ? 0x103 : 0x547);
            }
            labels[row(0x594, kind: 0x1a, fl: 0).p!.Value] = ex;
            row(0x593, kind: 0x18, fl: 0);
            F = new rcil.Fun {
                name = Fmt.F("FUN_%x", L.va), rows = rows, syms = syms, formals = formals, labels = labels, scopes = L.spans.Where(e => osym.Has(e)).Select(e => new rcil.Scope { syms = [osym[e]] }).ToLst(), cfg = [], tls = sorted(tls), low = 1,
                frame = dict(osym.Items.Where(e => !e.k.IsTup).Select(e => (e.v, L.lies.Get((long)e.k, (long)e.k))))
            };
            Set<Val> A = new(L.args.Values.SelectMany(V => V).Where(t => t.Item1.IsTup).Select(t => t.Item1[1]));
            if (any(L.flagged, k => !L.taken.Has(k) && !A.Has(L.soff(L.ins[k].ops[0], k)))) F.result = 1;    // an object returned by value (rcobj)
            if (L.byref.Count > 0) F.byref = new(L.byref.Where(w => wsym.Has(w)).Select(w => wsym[w]));
        }

        // rclow.py:7385
        public long fresh() {
            n += 16;
            return n;
        }

        // rclow.py:7389
        public long sym(Ty T, long kind, string? name = null, bool ptr = false, long? @base = null, long? off = null) {
            long s = fresh();
            nid += 1;
            var h = new byte[0x64];
            h[8] = (byte)kind;
            h[0xb] = (byte)(ptr ? 0x20 : 0);
            if (kind == 4) h[4] = 1;
            syms[s] = new rcil.Sym {
                p = s, id = nid, type = T.c << 12 | T.n, fl = 0, @base = @base ?? s, size = T.n, off = off ?? 0, lt = 0, phys = 0, name = name, kind = kind, f9 = h[9], f31 = 0, deflink = 0, cls = T.c,
                tsize = T.n, hex = new Bytes(h).Hex()
            };
            return s;
        }
        public long sym(Ty T, long kind, string? name, bool ptr, Obj kw) => sym(T, kind, name, ptr, kw.Opt("base"), kw.Opt("off"));

        // rclow.py:7403
        public rcil.Row row(long op, long kind = 0xc, Lst<rcil.Leaf>? src = null, Lst<rcil.Leaf>? dst = null, long ty = 0, long cc = 0, long fl = 1, long rel = 0) {
            var r = new rcil.Row { i = rows.Count, p = fresh(), kind = kind, fl = fl, op = op, line = 0, ty = ty, cc = cc, e = 1, sz = 0 };
            if ((fl & 1) != 0) {
                (r.src, r.dst) = (src ?? [], dst ?? []);
                r.hex = "00".Times(0x3c) + U32(rel).Hex();
            }
            rows.Add(r);
            return r;
        }

        // rclow.py:7412
        public void @goto(long lab, long op = 0x547) => row(op, kind: 0x11, src: [lf(4, (0, 0), label: lab)]);

        /// <summary>{block behind the tests at the top of a loop that is closed by a plain jump}: LgZtripTest1 100496c0 copies the test of
        /// every loop whose first block leaves it by a taken branch; a test at the top without a copy did not leave the loop then: the
        /// condition went through a variable (`while (it.valid())`, an inlined function `if (..) return true; return false;`)</summary>
        // rclow.py:7415
        public Set<long> straight() {
            var L = this.L;
            Set<long> @out = [];
            Dict<long, Set<long>> P = new();
            foreach (long i in L.order)
                foreach (long j in L.goes(i)) P.SetDefault(j, () => []).Add(i);
            var at = dict(enumerate(L.order).Select(t => (t.x, t.i)));
            foreach (long i in L.order) {
                var b = L.B[i];
                if (b.term != "jmp" || b.next is not long h || L.goes(i) != [h] || at.Get(h, 1 << 30) > at[i]) continue;
                Set<long> body = [h, i];
                Lst<long> todo = [i];
                while (todo.Count > 0) {
                    long y = todo.Pop();
                    if (y != h)
                        foreach (long q in P.Get(y, []))
                            if (!body.Has(q)) {
                                body.Add(q);
                                todo.Add(q);
                            }
                }
                if (any(P.Get(h, []), q => q != i && body.Has(q)) || body.Has(L.order[0]) && L.order[0] != h)
                    continue;                                 // (a second way back; a join further up, no loop)
                long n = 0, x = h;
                while (L.goes(x).Count == 2 && L.B[x].S.Count > 0 && L.B[x].S[-1].kind == "br" && (x == h || P[x].Count == 1)) {
                    var y = L.goes(x).Where(q => body.Has(q)).ToLst();
                    if (y.Count != 1 || x != h && any(L.B[x].S, t => t.e is not null && t.kind != "br" && Lift.effect(t.e))) break;
                    (n, x) = (n + 1, y[0]);
                }
                if (n != 0 && x != h && !L.barred(body)) @out.Add(x);
            }
            return @out;
        }

        /// <summary>the jump back s ends a loop whose test was put in front of it as well (LgZtripTest1)</summary>
        // rclow.py:7449
        public bool rotated(long i, St s) {
            var L = this.L;
            long a = L.order.Index((long)s.x);
            var P_ = a != 0 ? L.B[L.order[a - 1]] : null;
            if (P_ is null || P_.next != s.x || P_.S.Count == 0 || P_.S[-1].kind != "br" || P_.S[-1].x != L.B[i].next) return false;
            var (g, c) = (P_.S[-1].e!, s.e!);
            return g.op == c.op && c.op == "cmp" && INV[g.i] == c.i && g.T == c.T && g.a.Select(x => repr(x)).ToLst() == c.a.Select(x => repr(x)).ToLst();
        }

        // rclow.py:7459
        public rcil.Leaf lf(long k, Ty T, long? sym = null, Int? val = null, string? hex = null, string? fbytes = null, string? callee = null, long? label = null,
                long? @base = null, long? index = null, long? scale = null, long? disp = null, long? msym = null) => new() {
            p = fresh(), k = k, next = 0, size = T.n, cls = T.c, def = 0, lfl = 0x40, sym = sym, val = val, hex = hex, fbytes = fbytes, callee = callee, label = label,
            @base = @base, index = index, scale = scale, disp = disp, msym = msym
        };
        public rcil.Leaf lf(long k, Ty T, Obj kw) => lf(k, T, kw.Opt("sym"), kw.Get("val") is { IsNone: false } v ? (Int)v : null, kw.StrOr("hex"), kw.StrOr("fbytes"), kw.StrOr("callee"), kw.Opt("label"),
            kw.Opt("base"), kw.Opt("index"), kw.Opt("scale"), kw.Opt("disp"), kw.Opt("msym"));

        // rclow.py:7464
        public Ty T(N n) => new(L.klass(n), n.T.n);

        // rclow.py:7467
        public rcil.Leaf temp(Ty T) => lf(1, T, sym: sym(T, 2));

        // rclow.py:7470
        public long glob(long va, Ty T = default) {
            if (!gsym.Has(va)) {
                bool imp = iat(va);
                gsym[va] = sym((T.c != 0 ? T.c : 1, T.n), imp ? 10 : 7, name: Fmt.F(imp ? "__imp_FUN_%x" : "DAT_%x", va));
                if (rclow.tls()["lo"] <= va && va < rclow.tls()["hi"]) tls.Add(gsym[va]);
            }
            var d = syms[gsym[va]];
            if (d.tsize < T.n) (d.cls, d.tsize, d.size) = (T.c != 0 ? T.c : 1, T.n, T.n);
            return gsym[va];
        }

        /// <summary>frame objects of one size that are only read and written as float: `float x; f(&amp;x);`.  A constant goes into such an
        /// object through a register (`xorps` / `movss r,[literal]`), into an int as an immediate; and a read of the variable itself
        /// is a symbol to the global optimizer, one through a cast pointer is not</summary>
        // rclow.py:7481
        public Set<long> reals() {
            if (_reals is null) {
                Dict<long, Set<long>> C_ = new();
                foreach (long i in L.order)
                    foreach (var s in L.B[i].S)
                        foreach (var n in s.nodes())
                            if (n.op == "m" && n.mem.so is long so) C_.SetDefault(so, () => []).Add(n.T.c);
                _reals = L.opts.Get("fobj") != "0" ? new(C_.Items.Where(t => t.v == [5]).Select(t => t.k)) : [];
            }
            return _reals;
        }

        /// <summary>symbol of a place in a frame object</summary>
        // rclow.py:7495
        public long obj(long off, Ty? T = null) {
            var (L, t) = (this.L, T ?? new Ty(6, 0));
            long? e_ = L.atobj(off);
            if (e_ is not long e) throw new rcfn.Unsupported("frame address outside every object");
            long b;
            if (L.homed.Has(e) && fdiv(e - 8, 8) < L.pweb.Count) b = wsym[L.pweb[fdiv(e - 8, 8)]];
            else {                                            // also a local that StackPack put in a parameter's home slot
                if (!osym.Has(e)) {
                    long num = L.objs[e];
                    var a = L.acc.Get(e, []);
                    if (e is >= 8 and < Lift.APART && !any(L.acc.Keys, o => e < o && o < e + 8)) {
                        num = L.said.Get(e, 0) is long k and not 0 ? k : a.Count > 0 ? max(a) : L.objs[e];
                        if (num > 4 && a.Count == 0 && !L.said.Has(e) && L.narrow(e)) num = 4;
                        a = [num];
                    }
                    if (L.hsz.TryGet(e, out long hz)) {
                        num = hz;
                        a = L.acc.Get(e, [num]);
                    }
                    bool one = num is 1 or 2 or 4 or 8 && a == [num];
                    osym[e] = sym(new(one ? reals().Has(e) ? 5 : 1 : 6, num), 4);
                    if (L.algn.TryGet(e, out long al)) {        // the record says it as the compiler's own: +0x30 = log2 + 1
                        string h = syms[osym[e]].hex!;
                        syms[osym[e]] = syms[osym[e]] with { hex = h.Cut(0, 0x60) + F("%02x", System.Numerics.BitOperations.Log2((ulong)al) + 1) + h.Cut(0x62) };
                    }
                }
                b = osym[e];
            }
            var d = syms[b];
            if (off == e && (t.n == 0 || t.n == d.tsize) && !(t.n != 0 && t.c != 6 && bysym.Count > 0 && bysym.Items.Any(q => q.v == e && wsym[q.k] == b))) return b;
            Tup key = new(e, off, new Tup(t.c, t.n));
            if (!osym.Has(key)) osym[key] = sym(t.n != 0 ? t : new Ty(6, 0), 4, @base: b, off: off - e);
            return osym[key];
        }

        // rclow.py:7521
        public long var(long w) {
            if (bysym.TryGet(w, out long home)) return obj(home, new Ty(L.cls[w], L.size[w]));
            if (!wsym.Has(w)) {
                if (L.fld.TryGet(w, out var g)) {             // a member of a local struct
                    Tup key = new("fld", g.Item1);
                    if (!osym.Has(key)) osym[key] = sym((6, g.Item3), 4);
                    wsym[w] = sym((L.cls[w], L.size[w]), 4, @base: osym[key], off: g.Item2);
                } else wsym[w] = sym((L.cls[w], L.size[w]), vkind, ptr: L.ptr.Has(w));
            }
            return wsym[w];
        }

        /// <summary>operand records of a node; its operations are written before</summary>
        // rclow.py:7532
        public Lst<rcil.Leaf> leaf(N n) {
            var (op, T) = (n.op, this.T(n));
            if (op == "r") {
                long c = L.cls[n.i];
                return [lf(2, new(n.T.c is 1 or 2 && c is 1 or 2 ? n.T.c : c, L.size[n.i]), sym: this.var(n.i))];
            }
            if (op == "c") return [lf(7, T, val: T.c == 2 && T.n != 0 ? (Int)n.x & mask(8 * T.n) : (Int)n.x)];
            if (op == "f") return [lf(8, new(5, n.T.n != 0 ? n.T.n : 4), fbytes: U64(bitsD((double)n.x)).Hex())];
            if (op == "ga") return [lf(3, (1, 8), sym: glob(n.i))];
            if (op == "fn") return [lf(4, (1, 8), callee: Fmt.F("FUN_%x", n.i))];
            if (op == "sa") return [lf(3, (1, 8), sym: obj(n.i))];
            if (op == "m" && n.T.any) return [oper(new N("in", [rclow.address(new N("ea", n.a, (0, 8), n.x))], n.T, LOADU[n.T.c]), T)!];
            if (op is "m" or "ea") return address(n, T);
            if (op is "bits" or "unbits") return leaf(n.a[0]!);                                             // a load keeps the parts of its address
            return [oper(n, T)!];
        }

        // rclow.py:7556
        public Lst<rcil.Leaf> address(N n, Ty T) {
            var (s, d, va, so) = n.mem;
            var (b, i) = (n.a[0], n.a[1]);
            if (n.op == "m" && b is null && i is null) {
                if (on(va)) return [lf(2, T, sym: glob(va!.Value, T))];
                if (so is long at) return [lf(2, T, sym: obj(at, T))];
            }
            Lst<rcil.Leaf> @out = [];
            var o = lf(n.op == "m" ? 6 : 5, n.op == "m" ? T : new Ty(1, 8), @base: 0, index: 0, scale: s, disp: d, msym: 0);
            if (on(va)) o.msym = glob(va!.Value);
            else if (so is long at) {
                long? e_ = L.atobj(at);
                if (e_ is not long e) throw new rcfn.Unsupported("frame address outside every object");
                (o.msym, o.disp) = (obj(e), d + at - e);
            }
            foreach (var (w, x) in new[] { ("base", b), ("index", i) })
                if (x is not null) {
                    var q = leaf(x);
                    if (q[0].k is 5 or 6) {                   // an address in an address: through a temporary
                        var t = temp((q[0].cls, q[0].size));
                        row(0x510, src: q, dst: [t], ty: q[0].cls << 12 | q[0].size);
                        q = [t with { p = fresh() }];
                    }
                    if (w == "base") o.@base = q[0].p;
                    else o.index = q[0].p;
                    @out.Extend(q);
                }
            return new Lst<rcil.Leaf> { o } + @out;
        }

        /// <summary>operand records of all nodes of a, one behind the other</summary>
        Lst<rcil.Leaf> leaves(IEnumerable<N?> a) => flat(a.Select(x => leaf(x!)));

        /// <summary>rows of an operation -> the leaf that holds its value</summary>
        // rclow.py:7584
        public rcil.Leaf? oper(N n, Ty T, Val dst = default) {
            Lst<rcil.Leaf> src;
            rcil.Leaf t;
            long ty = T.c << 12 | T.n;
            if (n.op == "cmp" && n.a.Count > 2) {             // ranges(): the variable, the lowest and the highest value; with a fourth operand one test per value
                src = leaves(n.a.Cut(0, 2));
                t = temp((9, 0));
                Int lo = (Int)n.a[1]!.x, hi = (Int)n.a[2]!.x;
                row(0x53d, src: src, dst: [t], ty: ty).cases = n.a.Count == 3 ? [(lo, hi, null)] : [.. range((long)(hi - lo) + 1).Select(j => (lo + j, lo + j, (long?)null))];
                return t with { p = fresh() };
            }
            if (n.op == "cmp") {
                long C_ = any(n.a, x => x!.op != "c") ? n.T.c != 0 ? n.T.c : max(n.a.Where(x => x!.op != "c").Select(x => L.klass(x!))) : 1;
                src = leaves(n.a);
                t = temp((9, 0));
                row(0x53d, src: src, dst: [t], ty: C_ << 12 | n.T.n);
                return t with { p = fresh() };
            }
            if (n.op is "bool" or "sel") {
                var c = n.a[0]!;
                if (c.op != "cmp") throw new rcfn.Unsupported("choice on " + c.op);
                var q = oper(c, c.T)!;
                Lst<N?> v = n.op == "sel" ? n.a.Cut(1) : [new N("c", [], T, 1), new N("c", [], T, 0)];
                src = new Lst<rcil.Leaf> { q } + leaves(v);
                t = temp(T);
                row(0x552, kind: 0x10, src: src, dst: [t], ty: ty, rel: c.i);
                return t with { p = fresh() };
            }
            if (n.op == "call") {
                var a = n.a.Copy();
                if (n.call.t is long at) src = [lf(4, (1, 8), callee: Fmt.F("FUN_%x", at))];
                else src = leaf(a.Pop(0)!);
                foreach (var (x, y) in zip(a, n.call.ts)) {
                    var q = leaf(x!);
                    Ty k = new(y.c is 1 or 2 or 5 ? y.c : q[0].cls, y.n != 0 ? y.n : q[0].size);
                    if (q[0].k == 7) (q[0].cls, q[0].size) = (k.c, k.n);
                    var p = temp(k);
                    row(0x50d, src: q, dst: [p], ty: k.c << 12 | k.n);
                    src.Add(p with { p = fresh() });
                }
                Lst<rcil.Leaf> d = [];
                if (T.c != 8) d = [temp(T)];
                var r = row(0x545, kind: 0xe, src: src, dst: d, ty: ty);
                if (n.call.var is not null) r.var = n.call.var;
                if (on(n.call.tags)) r.tags = n.call.tags;
                return d.Count > 0 ? d[0] with { p = fresh() } : null;
            }
            if (n.op == "in") {
                long d = n.x == "sat" ? 0xbb6 : intrinsics().TryGet(n.s, out long k) ? k : throw new rcfn.Unsupported("operation " + n.s);
                src = leaves(n.a);
                Lst<rcil.Leaf> r = T.c != 8 ? [temp(T)] : [];
                row(0x553, kind: 0x12, src: src, dst: r, ty: ty).intr = d;
                return r.Count > 0 ? r[0] with { p = fresh() } : null;
            }
            if (n.op == "vol") {
                bool k = n.x == "k" && T.n is 4 or 8;
                t = temp(k ? new Ty(6, T.n) : T);
                src = leaf(n.a[0]!);
                if (k) src[0].cls = 6;
                row(k ? 0x527 : 0x511, src: src, dst: [t], ty: k ? 6 << 12 | T.n : ty);
                return t with { p = fresh() };
            }
            if (n.op is "bits" or "unbits") return leaf(n.a[0]!)[0];
            var op = n.op == "cv" ? 0x514 : n.op is "b" or "u" ? n.x : default;
            if (op.IsNone) throw new rcfn.Unsupported(Fmt.F("node %s %s", n.op, on(n.x) ? n.x : ""));
            src = leaves(n.a);
            if (n.op == "cv" && n.x == "signed" && src[0].cls == 2 && src[0].size == 4 && src[0].k != 7) {
                t = temp((1, 4));                             // cvtdq2ps / cvtsi2ss r32 convert a signed number
                row((long)op, src: src, dst: [t], ty: 1 << 12 | 4);
                src = [t with { p = fresh() }];
            }
            if (n.op == "b" && T.c == 2 && T.n != 0 && n.i != SHR)
                foreach (var o in src)                        // a constant has the class of its operation
                    if (o.k == 7) (o.cls, o.val) = (2, o.val!.Value & mask(8 * (o.size != 0 ? o.size : T.n)));
            t = temp(T);
            row((long)op, src: src, dst: [t], ty: ty);
            return t with { p = fresh() };
        }

        // rclow.py:7660
        public void stmt(St s, long ex, long a, long i) {
            if (s.kind == "eff") {
                var q = oper(s.e!, s.e!.op == "call" ? new Ty(8, 0) : this.T(s.e));
                if (s.e.op == "vol") row(0x577, kind: 0x14, src: [q!]);                                     // a read for nothing
            } else if (s.kind == "def") {
                Ty T = new(L.cls[s.dw], L.size[s.dw]);
                var q = leaf(s.e!);
                ndef += 1;
                row(0x510, src: q, dst: [lf(2, T, sym: this.var(s.dw), hex: "00".Times(0x18) + U32(ndef).Hex() + "00".Times(0x28))], ty: T.c << 12 | T.n);
            } else if (s.kind == "sw") {
                var x = (Tup)s.x;
                var (T, d) = (cases(x[0]).ToLst(), x[1]);
                var (e, off) = (s.e!, (Int)0);
                var V = x.Count > 2 ? cases(x[2]) : range(T.Count).Select(v => (Val)v);
                if (x.Count == 2 && e.op == "b" && e.i is ADD or SUB && e.a[1]!.op == "c")
                    (e, off) = (e.a[0]!, e.i == ADD ? -(Int)e.a[1]!.x : (Int)e.a[1]!.x);
                var q = leaf(e);
                Lst<(Int, Int, long?)> C_ = [];
                foreach (var (v_, t_) in zip(V, T)) {
                    var v = (Int)v_ + off;
                    Val t = own.TryGet((new(s), (Int)v_), out var w) ? w.Item2 : t_;
                    if (t == d) continue;
                    if (C_.Count > 0 && C_[-1].Item3 == t && C_[-1].Item2 == v - 1) C_[-1] = (C_[-1].Item1, v, (long)t);
                    else C_.Add((v, v, (long)t));
                }
                var r = row(0x550, kind: 0x13, src: q, ty: q[0].cls << 12 | q[0].size);
                (r.cases, r.@default, r.table) = (C_, d.IsNone ? null : (long)d, 1);
            } else if (s.kind == "store" && s.dn.op == "m" && s.dn.T.any)
                oper(new N("in", [rclow.address(new N("ea", s.dn.a, (0, 8), s.dn.x)), s.e], (8, 0), STOREU[s.dn.T.c]), (8, 0));
            else if (s.kind == "store") {
                var q = leaf(s.e!);
                var D = s.dn;
                Ty T = new(q[0].size == D.T.n && D.T.c == 0 ? q[0].cls : D.T.c != 0 ? D.T.c : 1, D.T.n);
                var m = new N(D.op, D.a, T, D.x);
                row(D.op == "m" && (D.mem.so is long so && L.wonly.Has(so) || s.x == "vol") ? 0x511 : 0x510, src: q, dst: leaf(m),
                    ty: T.c << 12 | T.n);
            } else if (s.kind == "br") {
                var c = s.e!;
                if (c.op != "cmp") throw new rcfn.Unsupported("jump on " + c.op);
                var q = oper(c, c.T)!;
                bool back = L.order.Cut(null, a + 1).Contains((long)s.x);
                bool neg = back;
                if (c.T.c == 5 && c.i > 2 && L.opts.Get("fcmp") != "0")
                    if (L.bycmov(s)) neg = !L.upright(INV[c.i], c.a[0]!, c.a[1]!);
                    else if (!L.fast) neg = c.i is 4 or 6;    // ja, jae: a jump an unordered result does not take
                var r = row(0x546, kind: 0x11, src: [lf(4, (0, 0), label: (long)s.x), q], cc: c.i | (neg ? 0x20L : 0));
                if (back && rotated(i, s)) r.fl |= 0x80;
            } else if (s.kind == "ret") {
                if (s.e is not null) {
                    var q = leaf(s.e);
                    row(0x528, kind: 0xf, src: q, ty: q[0].cls << 12 | q[0].size);
                }
            } else throw new rcfn.Unsupported("statement " + s.kind);
        }
    }

    // rclow.py:7716
    public static rcil.Fun lift(string addr, Obj? opts = null) => new Lift(addr, opts).F();

    static readonly Rx VNUM = re.compile(@"\bv(\d+)\b");
    static readonly Rx BITS = re.compile(@"^(    (v\d+)\.)(m(\d+)_\d_(\d)\.f|o(\d+)) = (?:\([su]\d\))?\2\.(m(\d+)_\d_(\d)\.f|o(\d+)) & (-?\d+)\w* \| (-?\d+)\w*;$");

    /// <summary>`(x &amp; A) | B` with common bits in A and B is folded to one constant when both operations stand in one statement or
    /// are joined as single-use values.  Left as a pair in the bytes: two writes of an own object through a pointer to it (two
    /// bit fields set by an inlined member function; the address takes the pointer's place behind that round)</summary>
    // rclow.py:7720
    public static string bits(string t) {
        var L = t.SplitBy("\n");
        long? n = null;
        for (long i = L.Count - 1; i >= 0; i--) {
            var m = BITS.match(L[i]);
            if (m is null || (on(m[4]) ? m[4] : m[6]) != (on(m[8]) ? m[8] : m[10]) || !(on(m[5]) && m[5] == m[9])) continue;
            long z = int64(m.g(5));
            Int a = int128(m.g(11)) & mask(8 * z), b = int128(m.g(12)) & mask(8 * z);
            if ((a & b) == 0) continue;
            n ??= maxOr(VNUM.findall(t).Select(x => int64(x)), 0);
            n += 1;
            long k = int64(m.g(4));
            string w = F("*(u%d*)%s", z, k != 0 ? F("((s8)v%d + %di64)", n, k) : F("(s8)v%d", n));
            string c = z == 4 ? "u" : z == 8 ? "ui64" : "";
            string q = z < 4 ? F("(u%d)(%%s)", z) : "%s";
            L.SetCut(i, i + 1, [F("    v%d = (P)(s8)&%s;", n, m.g(2)), F("    %s = %s;", w, F(q, F("%s & %d%s", w, a, c))),
                F("    %s = %s;", w, F(q, F("%s | %d%s", w, b, c)))]);
            long j = max(range(i).Where(y => L[y] == "{"));
            L.Insert(j + 1, F("    P v%d;", n));
        }
        return "\n".Join(L);
    }

    /// <summary>values the compiler did not leave in a variable when it read the last text (rcfix.lost: GoptSingleUseCopyProp 1010c770 moved them to their only use); the next text keeps them apart</summary>
    [ThreadStatic] public static Set<Val>? KEEP;

    /// <summary>C++ of the lifted function, with the optimizer's changes undone</summary>
    // rclow.py:7748
    public static string text(string addr, Obj? opts = null, Lift? L = null) {
        var o = opts is null ? new Obj() : new Obj(opts.Items);
        L ??= new Lift(addr, o);
        var F = L.F();
        if (KEEP is { Count: > 0 } kept) F = F with { rows = new(F.rows.Select(r => kept.Has(new Tup("row", r.i)) ? r with { keep = 1 } : r)), keep = kept };
        if (o.Get("undo", "1") == "1") F = rcun.undo(F, o.Get("mask", "1") == "1");
        if (KEEP is { Count: > 0 }) F = F with { keep = KEEP };
        var P = new rcil2c.Printer(F, form: (string)o.Get("form", "")) { opts = o, ques = (string)o.Get("ques", "0") is var q0 && q0 != "" ? int64(q0) : 0 };
        string t = byvalue(predicate(bits(P.text())), L.stays());
        if (o.Get("str") != "0") t = strings(t);
        var how = o.Get("lock", "");
        t = how == "0" || !on(how) && L.lone() == false ? nameless(t) : t;
        return wayout(slot(t, L), L);
    }
    [OverloadResolutionPriority(-1)]
    public static string text(string addr, Dict<string, string> opts, Lift? L = null) => text(addr, new Obj(opts.Items.Select(t => (t.k, (Val)t.v))), L);

    static readonly Rx DECL = re.compile(@"^    (?:__declspec\(align\(\d+\)\) )*[^=(]*\b[av]\d+(\[[^\]]*\])?;$"), VOID = re.compile(@"\bvoid rt_fn\(");

    /// <summary>the way out in front of everything whose condition an inline function answers with a constant (Lift.vanished)</summary>
    // rclow.py:7765
    public static string wayout(string t, Lift L) {
        if (L.vanish == 0) return t;
        var B = t.SplitBy("\n");
        long i = next(enumerate(B).Where(x => x.x.Contains(" rt_fn(") && !x.x.EndsWith(";"))).i;
        long j = i + 2;
        while (DECL.match(B[j]) is not null && !B[j].Strip().StartsWith("return")) j += 1;
        string ret = VOID.search(B[i]) is not null ? "return;" : "return 0;";
        return "\n".Join(B.Cut(null, i) + ["static __forceinline bool hf() { return false; }"] + B.Cut(i, j) + ["    if (hf()) {", "    " + ret, "    }"] + B.Cut(j));
    }

    /// <summary>the parameter that is the place for the returned object (Lift.slotof) as a pointer nothing else reaches: `PR`, a `__restrict` pointer</summary>
    // rclow.py:7778
    public static string slot(string t, Lift L) {
        if (L.udt is not long u || !L.pweb.Contains(u)) return t;
        long k = L.pweb.Index(u);
        return re.sub($@"(\brt_fn\([^\n]*)\bP (a{k}\b[^\n]*\)$)", @"\1PR \2", t, count: 1, flags: re.M);
    }

    static readonly Rx MARK = re.compile($@"^\s*{TOP}\w*;$"), WHILE = re.compile(@"^(\s*)while \((.*)\)( \{)?$");

    /// <summary>`while (A &amp;&amp; B) {` with the mark behind it: the condition goes through a variable</summary>
    // rclow.py:7789
    public static string predicate(string t) {
        if (!t.Contains(str(TOP))) return t;
        var L = t.SplitBy("\n");
        long n = maxOr(VNUM.findall(t).Select(x => int64(x)), 0);
        Lst<string> @new = [];
        for (long i = L.Count - 1; i >= 0; i--) {
            if (MARK.match(L[i]) is null) continue;
            long q = i - 1;
            while (q > 0 && L[q].Strip() == "") q -= 1;
            var m = WHILE.match(L[q].Strip() != "{" ? L[q] : L[q - 1]);
            L.Del(i);
            if (m is not null) {
                n += 1;
                var (z, k) = (m.g(1), L[q].Strip() != "{" ? q : q - 1);
                Lst<string> C = [F("if (%s) {", m.g(2)), F("    v%d = 1;", n), "} else {", F("    v%d = 0;", n), "}", F("if (!v%d) break;", n)];
                L.SetCut(k, q + 1, new Lst<string> { z + "while (1)" + m[3] } + (on(m[3]) ? [] : [z + "{"]) + C.Select(c => z + "    " + c).ToLst());
                @new.Add(F("    bool v%d;", n));
            }
        }
        long j = max(range(L.Count).Where(k => L[k] == "{"));
        L.SetCut(j + 1, j + 1, reversed(@new));
        return "\n".Join(L);
    }

    static readonly Dict<string, Lst<Val>> PIECES = new();

    /// <summary>is the function a cleanup or catch piece of another one?  EhMakeFunclet 100457c0 marks it (+0xe4, 0x80000), and
    /// LoFinalTryCallRetToJmp 1016cba0 makes no jump in a piece whose last block writes rdx, in which the parent's frame arrives:
    /// a call with one argument is a jump, one with two is not (fun3.cpp)</summary>
    // rclow.py:7817
    public static bool piece(string addr, Dict<string, Lst<Val>>? _P = null) {
        if (rcpe.EXT is not null) return rceh.parent(int64(addr, 16)) is not null;
        _P ??= PIECES;
        if (_P.Count == 0) {
            string p = rcpath.in_project("data/ehparent.json");
            if (File.Exists(p))
                foreach (var (k, v) in Json.obj(p).Items) _P[k] = v.As<Lst<Val>>()!;
            else _P[""] = null!;
        }
        return _P.Has(addr);
    }

    static readonly Rx VNAME = re.compile(@"\bv\d+\b"), PARTED = re.compile(@"\(\w+ = |&&|\|\|");

    /// <summary>results of interlocked operations that are only compared, written inside the test: a named one leaves a dead store
    /// behind (`mov [v], eax`, CgiInterlocked) and with it a cell of the frame, a home cell when one is free</summary>
    // rclow.py:7831
    public static string nameless(string t) {
        var B = t.SplitBy("\n");
        Counter<string> n = new(B.SelectMany(ln => VNAME.findall(ln)));
        long i = 0;
        while (i + 1 < B.Count) {
            var m = LOCKED.match(B[i]);
            string q = B[i + 1];
            if (m is not null && n[m.g(1)] == 3 && re.findall($@"\b{m[1]}\b", q).Count == 1 && q.LStrip().StartsWith("if (", "return ", "} while (") &&
                    PARTED.search(q.Cut(0, q.Index(m.g(1)))) is null) {
                B[i + 1] = re.sub($@"\b{m[1]}\b", _ => m.g(2), q);
                B.Del(i);
                B = new(B.Where(x => re.match($@"^\s*[\w ]+\b{m[1]};$", x) is null));
                i -= 1;
            }
            i += 1;
        }
        return "\n".Join(B);
    }

    static readonly Rx COUNTS = re.compile(@"(\w+) = (?:\(P\)\(\(s8\))?\1\)? \+ 1u?i64\)?;$"), LINE = re.compile(@"\s*[^{}]*;$");
    static readonly Rx ENDS = re.compile(@"\} while \(\*\(s([12])\*\)\((.+) \+ (?:\(s8\))?(\w+)(?: \* 2i64)?\) != \(s[12]\)0\);$");
    static readonly Rx LOADS = re.compile(@"(\w+) = \*\([us]1\*\)(?:\(s8\))?(\w+);$"), OWNV = re.compile(@"^    [\w ]+?\b(v\d+);$", re.M);

    /// <summary>the loops the compiler writes for strlen, wcslen and strcpy.  The counter of strlen starts at -1 and is the SECOND part
    /// of the address (a loop somebody wrote has it first); strcpy keeps the distance of the two strings in one register</summary>
    // rclow.py:7853
    public static string strings(string t) {
        var (B, used) = (t.SplitBy("\n"), false);
        long i = 0;
        while (i < B.Count) {
            if (B[i].Strip() is not ("do {" or "do")) {
                i += 1;
                continue;
            }
            long h = i + (B[i].Strip() == "do" ? 1 : 0);      // line of the brace
            string z = B[i].Cut(0, B[i].Length - B[i].LStrip().Length);
            string c = h + 2 < B.Count ? B[h + 1].Strip() : "";
            var m = COUNTS.match(c);
            var q = m is not null ? ENDS.match(B[h + 2].Strip()) : null;
            if (q is not null && q[3] == m![1] && re.search($@"\b{m[1]}\b", q.g(2)) is null && (q[1] == "2") == B[h + 2].Contains("* 2i64)")) {
                var (x, j) = (m.g(1), i - 1);
                while (j >= 0 && LINE.match(B[j]) is not null && re.search($@"\b{x}\b|\bgoto\b|\breturn\b", B[j]) is null) j -= 1;
                var n = j >= 0 ? re.match($@"\s*{x} = (\(\w+\))?-1i64;$", B[j]) : null;
                if (n is not null) {
                    var (f, ty) = q[1] == "1" ? ("strlen", "char") : ("wcslen", "wchar_t");
                    B.SetCut(i, h + 3, [F("%s%s = %s%s((const %s*)(%s));", z, x, n[1] ?? "", f, ty, q.g(2))]);
                    B.Del(j);
                    used = true;
                    continue;
                }
            }
            var k = B.Cut(h + 1, h + 5);
            m = k.Count == 4 ? LOADS.match(k[0].Strip()) : null;
            if (m is not null && i != 0) {
                var (v, x) = (m.g(1), m.g(2));
                var d = re.match($@"\s*(\w+) = (?:\(P\))?\((.+) - (?:\(s8\))?{x}\);$", B[i - 1]);
                if (d is not null && re.match($@"{x} = (?:\(P\)\(\(s8\))?{x} \+ 1u?i64\)?;$", k[1].Strip()) is not null &&
                        re.match($@"\*\([us]1\*\)\((?:\(s8\))?{d[1]} \+ (?:\(s8\))?{x} \+ -1i64\) = {v};$", k[2].Strip()) is not null &&
                        re.match($@"\}} while \({v} != (?:\([us]1\))*0\);$", k[3].Strip()) is not null &&
                        re.findall($@"\b{v}\b", t).Count == 4 && re.findall($@"\b{d[1]}\b", t).Count == 3) {
                    var rest = re.search($@"^.*\b{x}\b.*$", "\n".Join(B.Cut(h + 5)), re.M);
                    if (rest is null || re.match($@"\s*{x} = (?!.*\b{x}\b)", rest.g(0)) is not null) {
                        B.SetCut(i - 1, h + 5, [F("%sstrcpy((char*)(%s), (const char*)%s);", z, d.g(2), x)]);
                        used = true;
                        i -= 1;
                        continue;
                    }
                }
            }
            i += 1;
        }
        if (!used) return t;
        t = "\n".Join(B);
        foreach (string v in set(OWNV.findall(t)))            // variables of the loops
            if (re.findall($@"\b{v}\b", t).Count == 1) t = re.sub($@"^    [\w ]+?\b{v};\n", "", t, flags: re.M);
        return "#include <string.h>\n" + t;
    }

    static readonly Rx HEAD = re.compile(@"^(extern ""C"" )?(\w+) rt_fn\((.*?)\)\n\{\n", re.M);

    /// <summary>the parameter i made a struct passed by value (behind the last: one more that nobody reads)</summary>
    // rclow.py:7903
    public static string byvalue(string t, long? i) {
        var m = i is not null ? HEAD.search(t) : null;
        if (m is null) return t;
        long k = i!.Value;
        var P = m.g(3).Strip() is not ("" or "void") ? m.g(3).SplitBy(",").Select(p => p.Strip()).ToLst() : [];
        string T, n, body;
        if (k < P.Count) {
            (T, _, n) = P[k].RPartition(" ");
            body = re.sub($@"\b{n}\b", n + ".v", t.Cut(m.end()));
        } else {
            (T, n, body) = ("s4", F("a%d", P.Count), t.Cut(m.end()));
            P.Add("");
            k = P.Count - 1;
        }
        P[k] = F("Zv%d %s", k, n);
        return F("%sstruct Zv%d { %s v; };\n%s%s rt_fn(%s)\n{\n%s", t.Cut(0, m.start()), k, T, m[1] ?? "", m.g(2), ", ".Join(P), body);
    }

    // rclow.py:7920
    public static rccmp.Res check(string addr, string src, Lst<string> flags) => rccmp.compile_and_compare(src, flags, int64(addr, 16), rctruth.size_of(addr)!.Value, "rt_fn");

    // rclow.py:7926
    public static (Lst<string>, Obj) args(Lst<string> a) {
        Obj o = new(a.Where(x => x.Contains('=')).Select(x => x.SplitBy("=", 1)).Select(x => (x[0], (Val)x[1])));
        return (new(a.Where(x => !x.Contains('='))), o);
    }

    /// <summary>flag sets without /TC: the text is C++, the code the same</summary>
    // rclow.py:7938
    public static Lst<Lst<string>> cpp(Lst<Lst<string>> F) =>
        new(once(F.Select(x => new Tup([.. x.Where(f => f.ToUpperInvariant() is not ("/TC" or "-TC")).Select(f => (Val)f)]))).Select(x => new Lst<string>(x.Select(f => (string)f))));

    /// <summary>number of diamonds a ?: of the source can have left (rcil2c.diamond)</summary>
    static long quests(Lift L) {
        try {
            var P = new rcil2c.Printer(rcun.undo(L.F()));
            P.text();
            return P.quests;
        } catch (rcil2c.Unsupported) {
            return 0;
        }
    }

    /// <summary>the choices the bytes of this function leave open</summary>
    // rclow.py:7943
    public static Dict<string, Lst<string>> axes(Lift L) {
        Dict<string, Lst<string>> A = new(AXES);
        if (L.nret < 2 && !L.shared) A.Del("exit");
        else if (L.copies) A["exit"] = ["tail", "one", "same", "", "keep"];                                 // copies of one exit: one statement
        else if (L.twice) A["exit"] = ["one", "same", "", "keep"];                                          // two returns of one constant would share their exit
        if (L.dec.own_ret != new Tup("?") || L.sure) A.Del("ret");
        foreach (var (k, v) in new[] {
                ("rep", L.promos != 0), ("thr", L.known != 0), ("vain", L.vains != 0), ("place", L.placed), ("cond", L.arms != 0), ("tail", L.tailed), ("res", L.sides != 0), ("dep", L.deps != 0), ("back", L.backs != 0), ("vt", L.vtest != 0), ("split", L.wide8 != 0),
                ("edge", L.edged != 0), ("part", L.parts != 0) })
            if (!v) A.Del(k);
        if (!any(L.ins, x => x.@lock && x.mn != "inc" || x.mn == "xchg")) A.Del("lock");
        else if (L.lone() == false) A["lock"] = ["", "1"];
        if (A.Has("thr") && L.rejoined == 0) A["thr"] = ["", "1"];
        if (A.Has("vain") && L.flip.Count == 0) A["vain"] = ["", "res", "0", "two", "again"];
        foreach (var (k, v) in new[] { ("plain", L.plains != 0), ("prior", L.priors != 0), ("byte", L.bytes1 != 0), ("vol", L.volst != 0), ("rank", L.ranks != 0), ("early", L.early() is not null), ("zero", L.zeros != 0), ("aft", L.afts != 0), ("sext", L.sexts != 0), ("idxv", L.idxs != 0), ("unr", L.fn.unrolls != 0), ("pun", L.punned != 0), ("callto", L.calltos != 0),
                ("range", L.ranged != 0), ("rmwk", L.rmwd != 0), ("btv", L.bitv != 0), ("nar", L.narrows != 0), ("ret4", L.wide4s != 0),
                ("own", L.owns != 0), ("link", L.links != 0), ("onpl", L.places != 0), ("twin", L.pairs != 0) })
            if (v) A[k] = ["", "0"];                          // rules that are right nearly always
        // option "ques" = 1 writes ?: for two arms that set a variable only the next statement reads (RdrQuestionOp 10112720, see quests). It is no axis of the
        // search: on 16 functions that have the choice it made none exact that was not exact before (2026-12-24, agents/rdr/notes.md)
        if (L.msks != 0) A["msk"] = ["", "0", "hold"];        // a masked value with a variable of its own: which form the home cells do not always show
        if (L.vanish != 0) A["fold0"] = ["", "0"];
        if (L.aparts > 0) A["apart"] = L.spans.Count > 0 ? ["", "0", "1"] : ["", "1"];      // one variable set anew, or an object of its own in every scope
        if (L.byref.Count > 0) A["aref"] = ["", "0"];         // a relation kept for its test: the variable's address was taken, or it had a second reader (twice)
        if (L.udtax.Count > 0) A["slot"] = L.udtax;           // the pointer handed back: an object returned by value?
        if (L.dec.xlefts != 0) A["xleft"] = ["", "1", "0"];   // floats that lie in argument registers with a reader of their own
        if (L.splits != 0 || L.splits2 != 0)                  // a value computed on both sides of a conditional move
            A["split"] = [.. new Lst<string> { "" }, .. new Lst<string> { "1" } * (L.splits > 0 ? 1 : 0), .. new Lst<string> { "2" } * (L.splits2 > 0 ? 1 : 0)];
        if (L.vecs != 0 || L.vecs1 != 0) {                    // the operators of points and vectors, each with a result object
            Lst<string> V = [.. new Lst<string> { "-" }, .. new Lst<string> { "1" } * (L.vecs > 0 ? 1 : 0), .. new Lst<string> { "2", "3" } * (L.vecs1 > 0 ? 1 : 0)];
            A["vec"] = ["", .. V.Where(v => v != L.vauto)];
        }
        if (L.rv is not null) A["rv"] = ["", "0"];            // an object returned by value, or a pointer that comes back
        else if (L.result(true) is not null) A["rv"] = ["", "1"];
        if (any(L.ins, x => x.mn == "movaps"))
            if (rcagg.reused(L.ins)) A["mm"] = ["", "0"];     // neighbouring 16-byte copies through one register: intrinsics, or members after all
        if (L.sinks != 0) A["sink"] = ["", "1", "0"];
        if (L.fronts != 0 || L.frontq) A["front"] = L.frontq ? ["", "1", "0"] : ["", "0"];            // values in front of the first test (MdmEarlyExits)
        if (L.retbytes) A["rb"] = ["", "0"];
        if (L.crossings.Count > 0) A["cross"] = L.crossbacks != 0 ? ["", "back", "0"] : ["", "0"];          // `r = X; if (C) r = Y;` instead of two arms (FgCrossJumpRemove)
        if (L.outs != 0) A["out"] = ["", "0"];                // fifth and later arguments no prototype shows
        if (L.bycells != 0) A["bycell"] = ["", .. new Lst<string> { "1" } * (L.bycells > 1 ? 1 : 0), .. new Lst<string> { "0" } * ((L.bycells & 1) != 0 ? 1 : 0)];     // a parameter read from its home cell: a struct by value or a spill
        if (L.stays() is long i)                              // which parameter is the struct passed by value
            A["byval"] = ["", .. enumerate(L.@params.Cut(null, 4)).Where(t => t.i != i && any(rcfn.ARG_G, r => t.x.Item1 == r)).Select(t => F("p%d", t.i)), "0"];
        if (on(rckeep.empty(L.fn))) A["van"] = ["", "17", "33", "64", "0"];                                     // extent of the member objects that have a pointer
        if (L.under != 0) A["under"] = new Lst<string> { "", "1", "2" }.Cut(null, L.under + 1);
        if (L.fits != 0) A["fit"] = new Lst<string> { "", "1", "2", "3", "4" }.Cut(null, L.fits) + ["old"];  // partitions of the frame that fit the layout, and the one by addresses
        if (L.flagged.Count > 0) A["hid"] = ["", "1"];
        var np = sorted(L.handed()).Select(n => str(n)).ToLst() + L.np;
        if (np.Count > 0) A["np"] = once(np + [""]);
        foreach (var (k, (sure, poss)) in L.extra.Items)      // arguments of a call without a known prototype
            A[F("a%d", k)] = sorted(range(sure, poss + 1).Select(j => str(j)), v => v != str(L.first_[k]));
        return A;
    }

    /// <summary>a number out of the options: from the command line a text</summary>
    static long number(Val v) => v.IsStr ? int64((string)v) : (long)v;

    /// <summary>one function: the choices are tried one after the other, each with the best of the others</summary>
    // rclow.py:8014
    public static Obj one(Val q) {
        var (addr, o) = ((string)q[0], q[1].As<Obj>()!);
        Obj r = new() { ["addr"] = addr, ["size"] = rctruth.size_of(addr) };
        double t0 = time();
        try {
            var G = rccmp.game(int64(addr, 16), r.Long("size"));
            var fls = cpp(rcbench.flag_sets_of(addr, G));
            var L0 = new Lift(addr, o);
            var A = dict(axes(L0).Items.Where(t => !o.Has(t.k)));
            Dict<Tup, Lift> lifts = new();
            Dict<string, (long, string, string)> seen = new();
            long n = 0;
            Dict<string, string> cur = new(A.Items.Select(t => (t.k, t.v[0]))), dflt = cur.Copy();
            if (cur.Has("exit")) dflt["exit"] = "";

            // (rows, flags, text) of the best flag set
            (long, string, string) run(Dict<string, string> cur) {
                Obj p = new(o.Items);
                foreach (var (k, v) in cur.Items) p[k] = v;
                Tup key = new([.. sorted(cur.Items.Where(t => !PRINT.Contains(t.k) && t.v != dflt[t.k])).Select(t => (Val)new Tup(t.k, t.v))]);
                if (!lifts.Has(key)) lifts[key] = key.Count > 0 ? new Lift(addr, p, L0.dec) : L0;
                var L = lifts[key];
                L.opts["vars"] = p.Get("vars", "named");
                string t = text(addr, p, L);
                if (!seen.Has(t)) {
                    var best = (1L << 30, "", t);
                    foreach (var fl in fls) {
                        var c = check(addr, t, fl);
                        n += 1;
                        if (c.ok == true) best = min([best, (c.rows, " ".Join(fl), t)]);
                        else r.SetDefault("err", (c.err ?? "").Cut(-300));
                        if (best.Item1 == 0) break;
                    }
                    seen[t] = best;
                }
                return seen[t];
            }
            var best = run(cur);
            foreach (long _ in range(number(o.Get("sweeps", 2)))) {
                bool ch = false;
                foreach (var (k, vals) in A.Items)
                    foreach (string v in vals) {
                        if (best.Item1 == 0 || v == cur[k]) continue;
                        var now = cur.Copy();
                        now[k] = v;
                        (long, string, string) b;
                        try {
                            b = run(now);
                        } catch (Exception e) {
                            r.SetDefault("alt", F("%s=%s %s: %s", k, v, errname(e), e.Message.Cut(0, 80)));
                            continue;
                        }
                        if (b.Item1 < best.Item1) (best, cur, ch) = (b, now, true);
                    }
                if (!ch || best.Item1 == 0) break;
            }
            r["n"] = n;
            r["text"] = best.Item3;
            if (best.Item1 < 1 << 30) {
                r["rows"] = best.Item1;
                r["flags"] = best.Item2;
                r["how"] = Val.Of(new Obj(cur.Items.Where(t => t.v != dflt[t.k]).Select(t => (t.k, (Val)t.v))));
                r.Pop("err", default);
            }
        } catch (rcfn.Unsupported e) {
            r["unsup"] = e.Message;
        } catch (Exception e) {
            var f = new StackTrace(e, true).GetFrames().FirstOrDefault(x => x.GetFileName() is string p && !p.Replace('\\', '/').Contains("/src/base/"));
            r["bug"] = F("%s: %s @%s:%d", errname(e), e.Message.Cut(0, 90), Path.GetFileName(f?.GetFileName()), (long)(f?.GetFileLineNumber() ?? 0));
        }
        r["sec"] = round(time() - t0, 2);
        return r;
    }

    // rclow.py:8084
    public static void cmd_rt(Lst<string> a) {
        var (names, o) = args(a);
        string tag = (string)o.Pop("tag", "last");
        long n = number(o.Pop("n", 1 << 20));
        string d = path(rcpath.ROOT, "runs", "low");
        Directory.CreateDirectory(d);
        using var @out = writer(path(d, tag + ".jsonl"));
        Counter<string> tot = new(), why = new();
        Dict<string, string> ex = new();
        double t0 = time();
        foreach (string nm in names) {
            Counter<string> c = new();
            foreach (var q in Pool.map("rclow.one", rcprint.sample(nm).Cut(null, n).Select(x => new Tup(x, Val.Of(o))), 2)) {
                var r = q.As<Obj>()!;
                r["s"] = nm;
                @out.WriteLine(Json.dumps(r));
                c["n"] += 1;
                c["exact"] += r.Get("rows") == 0 ? 1 : 0;
                foreach (string k in new[] { "unsup", "bug", "err" })
                    if (on(r.Get(k))) {
                        c[k] += 1;
                        string w = F("%s: %s", k, k == "err" ? r.Str(k).Strip().Lines()[-1].Cut(-110) : r.Str(k).Cut(0, 110));
                        why[w] += 1;
                        ex.SetDefault(w, r.Str("addr"));
                    }
            }
            foreach (var (k, m) in c.Items) tot[k] += m;
            print(nm, new Dict<string, long>(c), F("%.0f s", time() - t0));
            flush();
        }
        print("total", new Dict<string, long>(tot));
        foreach (var (w, m) in why.MostCommon(number(o.Get("top", 40)))) print(F("%4d %s  %s", m, w, ex[w]));
    }

    // rclow.py:8116
    public static void cmd_show(Lst<string> a) {
        var (names, o) = args(a);
        string addr = names[0];
        var L = new Lift(addr, o);
        if (names.Contains("dump") || on(o.Get("dump"))) print(L.dump());
        print("\n".Join(L.notes));
        string t = text(addr, o, L);
        print(t);
        var G = rccmp.game(int64(addr, 16), rctruth.size_of(addr)!.Value);
        foreach (var fl in cpp(rcbench.flag_sets_of(addr, G))) {
            var c = check(addr, t, fl);
            print(" ".Join(fl), "rows", rows(c), (c.err ?? "").Cut(-600));
            if (c.ok == true && c.rows != 0 && o.Get("asm", "1") == "1") print("\n".Join(c.diff.Cut(null, number(o.Get("top", 40))).Select(x => str(x))));
        }
    }

    /// <summary>number of different rows, None when nothing was compared</summary>
    static long? rows(rccmp.Res c) => c.ok == true ? c.rows : null;

    /// <summary>text of the lifted list beside the text of the compiler's own list at the optimizer's end</summary>
    // rclow.py:8136
    public static void cmd_cmp(Lst<string> a) {
        var (names, o) = args(a);
        foreach (string addr in names) {
            var d = rcfix.truth(addr, "opt");
            if (!on(d) || !on(d!.Get("F"))) {
                print(addr, "no list");
                continue;
            }
            string t;
            try {
                t = new rcil2c.Printer(rcun.undo(d["F"].As<rcil.Fun>()!)).text();
            } catch (Exception e) {
                print(addr, "list not printed:", e.Message);
                continue;
            }
            string u = text(addr, o);
            var flags = d["flags"].As<Lst<string>>()!;
            var c = check(addr, u, flags);
            var ct = check(addr, t, flags);
            print(F("== %s size %d: lifted %s rows, compiler's list %s rows", addr, d.Long("size", 0), rows(c), rows(ct)));
            var (A, B_) = (stripped(t), stripped(u));
            foreach (string x in difflib.unified_diff(A, B_, "compiler", "lifted", n: number(o.Get("n", 1)), lineterm: "")) print("  " + x.Cut(0, 180));
            if (o.Get("asm") == "1" && c.ok == true) print("\n".Join(c.diff.Cut(null, number(o.Get("top", 20))).Select(x => str(x))));
        }
    }

    /// <summary>the lines of a text without blanks around, without typedef and extern</summary>
    static Lst<string> stripped(string q) => new(q.Lines().Where(x => x.Strip() != "" && !x.StartsWith("typedef", "extern")).Select(x => x.Strip()));

    const string DOC = @"rclow: stage C of the reverse compiler: machine code back to a list the optimizer could have ended with.

    lift(addr, opts) -> F       F: the format of rcil0.capture, printed by rcil2c.Printer

What the passes behind the optimizer did to the list, and how it is undone here:
  Lower                  an operator became a machine operation; its first operand is copied into the result register
                         -> one statement per instruction, copies put through
  LoProcessFormalParams  incoming registers are copied into the parameters' registers -> copies put through
  NColor                 variables and temporaries got registers and frame slots, one register serves many of them
                         -> webs: definitions joined by the uses they reach
  LoFinalLower           prologue, epilogue, saved registers -> dead once registers are webs
  Schedule               order inside a block by the dependence graph -> a value with one reader goes back to it
  flow opts              returns joined behind one epilogue -> a return at the end of every way there

  rclow show ADDR [key=value ..]        statements, text, comparison with the game
  rclow cmp ADDR.. [asm=1]              the lifted text beside the text of the compiler's own list
  rclow rt SAMPLE.. [key=value ..]      every function of the samples; results in runs/low/<tag>.jsonl
";

    // rclow.py:8164
    public static void main(Lst<string> argv) {
        if (argv.Count == 0) print(DOC);
        else if (argv[0] == "rt") cmd_rt(argv.Cut(1));
        else if (argv[0] == "show") cmd_show(argv.Cut(1));
        else if (argv[0] == "cmp") cmd_cmp(argv.Cut(1));
        else throw new KeyError(repr(argv[0]));
    }
}
