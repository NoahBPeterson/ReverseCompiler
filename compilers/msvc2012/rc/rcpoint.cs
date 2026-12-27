using System.Runtime.CompilerServices;
using static rclow;
using Key = ((Tup, long, bool, bool), long?);
/// <summary>rcpoint: float code on points and vectors (NiPoint2 / NiPoint3 / colours).
///
/// `r = a + b - c` on such a class runs operator by operator: every operator returns an object, its members are set in the order
/// x, y, z, and the next operator reads them.  To the compiler the members are symbols with one base symbol: definitions and uses
/// are counted there (GoptSingleUseCopyProp 1010c770, GoptSingleUseCpropDef 101a7ba0), so no member is ever put into its reader
/// as a scalar of its own would be.  The lifted text has the scalars; this pass finds the values of one form whose places in
/// memory lie 4 bytes apart and writes the operators back:
///
///     three stores (or three products of one sum) of one form   ->  one struct variable per inner operator, set x, y, z
///     a load of a component that several readers share           ->  the member read again by every reader
///     a component that is stored and read further on            ->  the member it was stored in is read again
///
/// An operator stands where the first load of its own stands; the stores of the result stand together where the first one stood.</summary>
public static partial class rcpoint {
    public static readonly Ty F4 = new(5, 4);
    public const long ADD = 0x52c, MUL = 0x52e;

    /// <summary>components of one form.  kind "same": one value for all; "mem": places 4 bytes apart; "regs": variables; "op": the operator all of them are, ch the forms of its operands;
    /// "one": values that are no vector, w the variable the value was loaded in (None: there is none)</summary>
    public sealed class Form : ITuple {
        public readonly string kind; public readonly Lst<N?> a; readonly Val rest; readonly int len;
        public Form(string kind, Lst<N?> a) => (this.kind, this.a, len) = (kind, a, 2);
        public Form(string kind, Lst<N?> a, Val rest) => (this.kind, this.a, this.rest, len) = (kind, a, rest, 3);
        public Lst<Form> ch => rest.As<Lst<Form>>()!;
        public long? w => rest.IsNone ? null : (long)rest;
        int ITuple.Length => len;
        object? ITuple.this[int i] => i == 0 ? kind : i == 1 ? a : rest;
    }

    /// <summary>is x, what a read names, a key of d</summary>
    static bool has<V>(Dict<long, V> d, Val x) => x.IsInt && d.Has((long)x);
    static Tup tuple(IEnumerable<long?> a) => new([.. a.Select(x => (Val)x)]);
    static Tup tuple(IEnumerable<long> a) => new([.. a.Select(x => (Val)x)]);
    static Tup tuple(IEnumerable<Val> a) => new([.. a]);
    /// <summary>type and x of a node as elements of a key</summary>
    static Val plain(Ty T) => Val.Of((T.c, T.n));
    static Val plain(Val x) => x.As<Mem>() is var (s, d, va, so) ? Val.Of((s, d, va, so)) : x;

    /// <summary>(what the place is relative to, distance in bytes)</summary>
    // rcpoint.py:22
    public static ((Tup, long, bool, bool), long) place(N m) {
        var (s, d, va, so) = m.mem;
        var a = tuple(m.a.Select(c => (Val)(c is not null ? repr(c) : "")));
        return ((a, s, on(va), so is not null), d + (va ?? 0) + (so ?? 0));
    }

    // rcpoint.py:29
    public static St again(St s) {
        var t = new St(s.kind, s.kind == "store" ? Val.Of(s.dn.copy()) : s.d, s.e is not null ? s.e.copy() : null, s.k, s.x);
        t.alt = s.alt;
        return t;
    }

    /// <summary>what a list of statements does, whatever the order of the statements that do not depend on each other: the values are
    /// numbered, a store or a load knows the stores in front of it that may hit its place</summary>
    // rcpoint.py:35
    public partial class Does {
        public Lift L; public Dict<Tup, long> ids;

        // rcpoint.py:39
        public Does(Lift L) => (this.L, ids) = (L, new());

        // rcpoint.py:42
        public long id(params Val[] t) => ids.SetDefault(new Tup(t), ids.Count);

        /// <summary>(stores, effects and branches in their order, {variable: value})</summary>
        // rcpoint.py:45
        public (Lst<long>, Lst<(string, long?)>, Dict<Val, long?>) of(Lst<St> S) {
            Dict<Val, long?> env = new(); Lst<(N?, Tup?, long?, long)> mem = []; Lst<long> st = []; Lst<(string, long?)> seq = [];

            Lst<(N?, Tup?, long?, long)> hits(N m) => list(mem.Where(t => t.Item1 is null || t.Item1.mem.so is null == m.mem.so is null && L.alias(t.Item1, m)));

            long? ev(N? n) {
                if (n is null) return null;
                if (n.op == "r") {
                    long w = id("w", n.x);
                    return env.TryGet(n.x, out var v) ? v : w;
                }
                var a = list(n.a.Select(c => ev(c)));
                if (n.op == "m") {
                    var h = hits(n);
                    if (on(h) && h[-1].Item2 == new Tup(tuple(a), plain(n.x), n.T.n)) return h[-1].Item3;
                    return id("m", tuple(a), plain(n.x), plain(n.T), tuple(sorted(h.Select(t => t.Item4))));
                }
                if (n.op == "b" && (n.x == ADD || n.x == MUL)) a.Sort();
                return id(n.op, plain(n.T), repr(n.x), tuple(a));
            }
            foreach (var s in S) {
                long? e = ev(s.e);
                bool eff = s.e is not null && Lift.effect(s.e);
                if (s.kind == "store") {
                    var k = new Tup(tuple(list(s.dn.a.Select(c => ev(c)))), plain(s.dn.x), s.dn.T.n);
                    long t = id("st", k, e, tuple(sorted(hits(s.dn).Select(t => t.Item4))));
                    mem.Add((s.dn, k, e, t));
                    st.Add(t);
                } else if (s.kind != "def" || eff) seq.Add((s.kind, e));
                if (eff) {
                    e = id("eff", seq.Count, e);
                    mem.Add((null, null, null, e.Value));
                }
                if (s.kind == "def") env[s.d] = e;
            }
            return (sorted(st), seq, env);
        }
    }

    // rcpoint.py:84
    public partial class Vec {
        public Lift L; public long i; public string make; public Lst<St> S;
        public Dict<long, (long, St)> one; public Dict<Id, Lst<long>> src; public Lst<N> held;
        public Lst<((long, long, long), St)> @new; public Set<long> gone; public Dict<Tup, (Lst<long>, long)> temp; public Dict<long, (string, Val)> rep; public long n;
        public Does does = null!;
        public (Lst<long>, Lst<(string, long?)>, Dict<Val, long?>)? was;
        public Dict<long, Lst<St>> keep = null!;

        // rcpoint.py:85
        public Vec(Lift L, long i, string make) {             // make: "" = only look
            (this.L, this.i, this.make, S) = (L, i, make, L.B[i].S);
            (one, src, held) = (new(), new(), []);
            foreach (var (p, s) in enumerate(S))
                if (s.kind == "def" && s.e!.T == F4 && L.dfn.Get(s.dw) is { Count: 1 } && !L.pweb.Contains(s.dw) && !Lift.effect(s.e)) one[s.dw] = (p, s);
            (@new, gone, temp, rep, n) = ([], [], new(), new(), 0);
            if (on(make)) {                                   // the statements as they were
                does = new(L);
                was = does.of(S);
                keep = L.order.ToDict(j => j, j => list(L.B[j].S.Select(s => again(s))));
            }
        }

        /// <summary>the variables whose value was put in as the node n</summary>
        Lst<long> from(N? n) => src.Get(new(n)) ?? [];

        /// <summary>(the object a place belongs to, distance): the frame holds many objects</summary>
        // rcpoint.py:97
        public (Key, long) @object(N m) {
            var (k, d) = place(m);
            return ((k, k.Item4 ? L.inobj(d) : null), d);
        }

        // ---- what the values are made from
        /// <summary>does nothing between the statements p and q change what e reads?  (a local object is no place a pointer of the
        /// function leads to)</summary>
        // rcpoint.py:103
        public bool stable(N e, long p, long q) {
            var rd = set(e.walk().Where(n => n.op == "r").Select(n => n.x));
            var ms = list(e.walk().Where(n => n.op == "m"));
            foreach (var s in S.Cut(p + 1, q)) {
                if (s.kind == "def" && rd.Has(s.d)) return false;
                if (on(ms) && s.kind == "store" && any(ms, m => s.dn.mem.so is null == m.mem.so is null && L.alias(s.dn, m))) return false;
                if (on(ms) && s.e is not null && Lift.effect(s.e)) return false;
            }
            return true;
        }

        /// <summary>the expression n at statement q with the values of this block put in</summary>
        // rcpoint.py:117
        public N? full(N? n, long q, long deep = 0) {
            if (n is null) return null;
            N m;
            if (n.op == "r" && has(one, n.x) && deep < 12) {
                var (p, s) = one[n.i];
                if (p < q && stable(s.e!, p, q)) {
                    m = full(s.e, q, deep + 1)!;
                    src.SetDefault(new(m), () => []).Add(n.i);
                    return m;
                }
            }
            m = new N(n.op, list(n.a.Select(c => full(c, q, deep))), n.T, n.x);
            m.d = n.d;
            held.Add(m);
            return m;
        }

        // rcpoint.py:132
        public N turned(N n) {
            var m = new N(n.op, n.a.Step(null, null, -1), n.T, n.x);
            held.Add(m);
            src[new(m)] = src.Get(new(n), []);
            return m;
        }

        /// <summary>components of one form -> (kind, nodes, operands), None = they are not</summary>
        // rcpoint.py:138
        public Form? vec(Lst<N?> a) {
            var (x, R) = (a[0], list(a.Select(n => repr(n))));
            if (all(R, r => r == R[0])) return new("same", a);
            if (x is null || any(a, n => n is null || n.op != x.op || n.T != x.T || n.a.Count != x.a.Count)) return null;
            if (x.op == "m") {
                var P = list(a.Select(n => place(n!)));
                return all(enumerate(P), t => t.x.Item1 == P[0].Item1 && t.x.Item2 == P[0].Item2 + 4 * t.i) ? new("mem", a) : null;
            }
            if (x.op == "r") {
                var t = tuple(a.Select(n => n!.x));
                return set(R).Count == R.Count && x.T == F4 && all(enumerate(t), w => !has(L.vwebs, w.x) || L.vwebs[(long)w.x] == Val.Of((t, w.i))) ? new("regs", a) : null;
            }
            if (x.op is not ("b" or "u" or "cv") || any(a, n => n!.x != x.x)) return null;
            Lst<Lst<N?>> ways = [a];
            if (x.op == "b" && (x.x == ADD || x.x == MUL))
                ways = list(product([.. range(a.Count - 1).Select(_ => new long[] { 0, 1 })]).Select(B => new Lst<N?> { x } + list(zip(a.Cut(1), B).Select(t => t.b != 0 ? turned(t.a!) : t.a))));
            foreach (var w in ways) {
                var ch = list(range(x.a.Count).Select(k => vec(list(w.Select(n => n!.a[k])))));
                if (all(ch, c => c is not null)) return new("op", w, Val.Of(ch));
            }
            return null;
        }

        /// <summary>every variable is one component of one vector</summary>
        // rcpoint.py:162
        public bool fine([As(typeof(Lst<Form>))] Form v) {
            Dict<Val, Val> seen = new();

            bool go(Form v) {
                if (v.kind == "regs") return all(enumerate(v.a), t => seen.SetDefault(t.x!.x, Val.Of((tuple(v.a.Select(m => m!.x)), t.i))) == Val.Of((tuple(v.a.Select(m => m!.x)), t.i)));
                return v.kind == "op" ? all(v.ch, c => go(c)) : true;
            }
            return go(v);
        }

        // rcpoint.py:173
        public static Lst<Form> leaves([As(typeof(Lst<Form>))] Form v) => v.kind == "op" ? flat(v.ch.Select(c => leaves(c))) : [v];

        /// <summary>operators below the first one</summary>
        // rcpoint.py:177
        public static long inner([As(typeof(Lst<Form>))] Form v) => v.kind == "op" ? sum(v.ch, c => (c.kind == "op" ? 1 : 0) + inner(c)) : 0;

        // ---- the operators written back
        /// <summary>the last statement in front of q that sets a variable of e</summary>
        // rcpoint.py:182
        public long bound(N e, long q) {
            var rd = set(e.walk().Where(n => n.op == "r").Select(n => n.x));
            return maxOr(list(enumerate(S.Cut(null, q)).Where(t => t.x.kind == "def" && rd.Has(t.x.d)).Select(t => t.i)) +
                list(temp.Values.Where(t => any(t.Item1, w => rd.Has(w))).Select(t => t.Item2)), -1);
        }

        /// <summary>the nodes that give the components of v at statement q</summary>
        // rcpoint.py:188
        public Lst<N> build([As(typeof(Lst<Form>))] Form v, long q, bool root) {
            var a = v.a;
            if (v.kind != "op") {
                if (v.kind == "mem")
                    foreach (var n in a)
                        foreach (long w in from(n)) rep[w] = ("mem", Val.Of(n));
                if (v.kind == "regs") {                       // a vector that is set in another block, or in several
                    var t = tuple(a.Select(n => n!.x));
                    L.vwebs.Update(list(enumerate(t).Select(w => ((long)w.x, Val.Of((t, w.i))))));
                }
                if (v.kind == "same") return list(a.Select(n => scalar(n!)));
                return list(a.Select(n => n!.copy()));
            }
            var ch = list(v.ch.Select(c => build(c, q, false)));
            var @new = list(range(a.Count).Select(k => new N(a[k]!.op, list(ch.Select(c => (N?)c[k])), a[k]!.T, a[k]!.x)));
            if (root || make == "3" && !any(a, n => any(from(n), w => L.use.Get(w) is { Count: > 1 }))) return @new;
            var key = tuple(@new.Select(n => (Val)repr(n)));
            Lst<long> W;
            if (!temp.Has(key)) {
                var own = list(v.ch.Where(c => c.kind == "mem").SelectMany(c => c.a).SelectMany(n => from(n)).Select(w => one[w].Item1));
                if (!on(own)) own = list(a.SelectMany(n => from(n)).Select(w => one[w].Item1));
                long p = max(new Lst<long> { minOr(own, q) } + list(@new.Select(e => bound(e, q))));
                W = list(a.Select(_ => L.@new(F4)));
                foreach (var (k, w) in enumerate(W)) {
                    L.fld[w] = (L.vecg, 4 * k, 4 * W.Count);
                    put(p, new St("def", w, @new[k], S[min(p, S.Count - 1)].k));
                }
                L.vecg += 1;
                temp[key] = (W, p);
            }
            W = temp[key].Item1;
            foreach (var (k, n) in enumerate(a))
                foreach (long w in from(n)) rep[w] = ("var", W[k]);
            return list(W.Select(w => new N("r", null, F4, w)));
        }

        /// <summary>a factor all components share: the variable it stood in stays one</summary>
        // rcpoint.py:223
        public N scalar(N n) {
            foreach (long w in from(n).Step(null, null, -1))
                if (L.use.Get(w) is { Count: > 1 }) return new N("r", null, n.T, w);
            return new N(n.op, list(n.a.Select(c => c is not null ? scalar(c) : null)), n.T, n.x);
        }

        // rcpoint.py:230
        public void put(long p, St s) {
            n += 1;
            @new.Add(((p, 1, n), s));
        }

        // ---- where the vectors are
        /// <summary>[(statement numbers, vec)] of neighbouring floats of one form that are stored next to each other</summary>
        // rcpoint.py:235
        public Lst<(Lst<long>, Form)> stores() {
            Dict<(Tup, long, bool, bool), Dict<long, long>> G = new();
            foreach (var (q, s) in enumerate(S))
                if (s.kind == "store" && s.dn.T.n == 4 && s.e!.T == F4) {
                    var (k, d) = place(s.dn);
                    G.SetDefault(k, () => new()).SetDefault(d, q);        // (the first store there)
                }
            Lst<(Lst<long>, Form)> @out = [];
            foreach (var (k, D) in G.Items) {
                var left = sorted(D);
                while (on(left)) {
                    long d = left[0];
                    Lst<long> run = [d];
                    while (D.Has(run[-1] + 4)) run.Add(run[-1] + 4);
                    (Lst<long>, Form)? hit = null;
                    foreach (long n in new long[] { 3, 4, 2 })
                        if (run.Count >= n && (n != 2 || run.Count != 3)) {
                            var Q = list(run.Cut(null, n).Select(x => D[x]));
                            var v = vec(list(Q.Select(q => full(S[q].e, q))));
                            if (v is not null && v.kind is "op" or "mem" && fine(v) && any(leaves(v), c => c.kind is "mem" or "regs")) {
                                hit = (Q, v);
                                break;
                            }
                        }
                    if (hit is not null) {
                        @out.Add(hit.Value);
                        left = list(left.Where(x => !run.Cut(null, hit.Value.Item1.Count).Contains(x)));
                    } else left = left.Cut(1);
                }
            }
            return @out;
        }

        /// <summary>the ways to take k of s one after the other, those that begin with the first of s first</summary>
        static IEnumerable<Lst<T>> permutations<T>(Lst<T> s, long k) {
            if (k == 0) {
                yield return [];
                yield break;
            }
            foreach (var (i, x) in enumerate(s))
                foreach (var r in permutations(s.Cut(null, i) + s.Cut(i + 1), k - 1)) yield return new Lst<T> { x } + r;
        }

        /// <summary>[(statement number, term nodes, vec)]: sums with two to four products of one form</summary>
        // rcpoint.py:265
        public Lst<(long, Lst<N>, Form)> sums() {
            Lst<(long, Lst<N>, Form)> @out = [];
            foreach (var (q, s) in enumerate(S)) {
                if (s.e is null) continue;
                Set<Id> below = [];
                foreach (var n in s.e.walk()) {
                    if (n.op != "b" || n.x != ADD || n.T != F4 || below.Has(new(n))) continue;
                    Lst<N> T = [], todo = [n];
                    while (on(todo)) {
                        var m = todo.Pop();
                        if (m.op == "b" && m.x == ADD && m.T == F4) {
                            below.Add(new(m));
                            todo.Extend(m.a.Step(null, null, -1).Select(c => c!));
                        } else T.Add(m);
                    }
                    var M = list(T.Select(t => (t, e: full(t, q)!)));
                    M = list(M.Where(t => t.e.op == "b" && t.e.x == MUL && t.e.T == F4));
                    (long, Lst<N>, Form)? hit = null;
                    foreach (long k in M.Count < 7 ? new long[] { 3, 2 } : []) {
                        foreach (var P in permutations(M, k)) {
                            var v = vec(list(P.Select(t => (N?)t.e)));
                            if (v is not null && v.kind == "op" && fine(v) && (any(leaves(v), c => c.kind == "mem") || known(v))) {
                                hit = (q, list(P.Select(t => t.t)), v);
                                break;
                            }
                        }
                        if (hit is not null) break;
                    }
                    if (hit is not null) @out.Add(hit.Value);
                }
            }
            return @out;
        }

        /// <summary>x * x + y * y + z * z of variables: is their order that of places in memory where they are set?</summary>
        // rcpoint.py:298
        public bool known([As(typeof(Lst<Form>))] Form v) {
            foreach (var c in leaves(v)) {
                var t = c.kind == "regs" ? tuple(c.a.Select(n => n!.x)) : new Tup();
                if (t.Count > 0 && has(L.vwebs, t[0])) return true;
                foreach (long i in set(t.Cut(null, 1).Where(w => has(L.dfn, w)).SelectMany(w => L.dfn[(long)w]).Select(d => d.Item1))) {
                    var V = new Vec(L, i, "");
                    var Q = V.where(t);
                    var e = on(Q) ? V.vec(list(Q!.Select(q => V.full(V.S[q].e, q)))) : null;
                    if (e is not null && e.kind != "same" && any(leaves(e), x => x.kind == "mem")) return true;
                }
            }
            return false;
        }

        /// <summary>the statements of this block that set the variables t, None when one is set twice here or not at all</summary>
        // rcpoint.py:312
        public Lst<long>? where(Tup t) {
            var Q = list(t.Select(w => list(enumerate(S).Where(p => p.x.kind == "def" && p.x.d == w).Select(p => p.i))));
            return all(Q, q => q.Count == 1) ? list(Q.Select(q => q[0])) : null;
        }

        /// <summary>the members of the vector variable t are set in the order x, y, z</summary>
        // rcpoint.py:317
        public bool sets(Tup t) {
            var Q = where(t);
            if (Q is null) return false;
            var full = list(Q.Select(q => this.full(S[q].e, q)));
            var v = vec(full);
            if (v is null || v.kind is "same" or "regs" || !fine(v)) v = new("one", list(Q.Select(q => S[q].e)));
            long lo = min(Q), hi = max(Q), p = lo;
            bool free = false;
            foreach (long r in new[] { lo, hi }) {            // as early as the first, else as late as the last of them
                p = r;
                if (!any(range(min(p, lo), hi + (p == hi ? 1 : 0)), r => any(S[r].nodes(), n => n.op == "r" && t.Contains(n.x) && !Q.Contains(r)))) {
                    free = true;
                    break;
                }
            }
            if (!free) return false;
            var @new = v.kind == "one" ? list(v.a.Select(e => e!)) : build(v, p, true);
            p = max(new Lst<long> { p } + list(@new.Select(e => bound(e, p))));
            foreach (var (w, q, e) in zip(t, Q, @new)) {
                gone.Add(q);
                put(p, new St("def", w, e, S[q].k));
            }
            finish();
            return true;
        }

        // ---- all together
        /// <summary>the statements in their new order, the readers of the values that are gone</summary>
        // rcpoint.py:341
        public void finish() {
            var (L, i) = (this.L, this.i);
            foreach (var (w, (kind, x)) in rep.Items) {
                long p = one[w].Item1;
                foreach (var (j, q, s, n) in L.use.Get(w) ?? []) {
                    if (n.op != "r") continue;                // it reads the place of the stored component now
                    if (kind == "var") n.x = x;
                    else if (j == i && stable(x.As<N>()!, p, q)) n.set(x.As<N>()!.copy());
                }
            }
            Lst<((long, long, long), St)> old = list(enumerate(S).Where(t => !gone.Has(t.i)).Select(t => ((t.i, 0L, 0L), t.x)));
            L.B[i].S.SetCut(null, null, list(sorted(old + @new, t => t.Item1).Select(t => t.Item2)));
            L.scan();
            var (st, seq, env) = does.of(L.B[i].S);
            var was = this.was!.Value;
            if (st != was.Item1 || seq != was.Item2 || any(was.Item3.Items, t => env.Get(t.k, null) != t.v && rcvar.at(L.use, t.k) is { Count: > 0 } U && any(U, u => u.Item1 != i)) ||
                    any(rep.Items, t => t.v.Item1 == "var" && env.Get(t.v.Item2, null) != was.Item3.Get(t.k, null))) {
                foreach (var (j, K) in keep.Items)            // something was taken across a statement it depends on
                    L.B[j].S.SetCut(null, null, K);
                L.vecbad += 1;
                L.scan();
                return;
            }
            L.dead();
        }

        // rcpoint.py:365
        public long run() {
            var A = stores();
            var B = list(A.Where(h => inner(h.Item2) != 0 || h.Item2.kind == "op" &&     // an operator whose result another one reads
                (make is "2" or "3" || any(leaves(h.Item2), c => c.kind == "regs"))));
            this.L.vecs1 += count(A, h => h.Item2.kind == "op");
            this.L.vecn = max(new Lst<long> { this.L.vecn } + list(A.Where(h => h.Item2.kind == "op").Select(h => (long)h.Item1.Count)));
            var W = set(B.SelectMany(h => leaves(h.Item2)).Where(c => c.kind == "mem").SelectMany(c => c.a).SelectMany(n => from(n)));
            if (!on(B)) return dots();
            if (on(make)) {
                A = list(A.Where(h => h.Item2.kind == "op" || any(h.Item2.a, n => any(from(n), w => W.Has(w)))));
                Dict<Key, long> last = new();
                foreach (var (p_, Q, v) in ordered(A + others(A))) {
                    Lst<N> @new;
                    if (v.kind == "one") {
                        if (v.w is long w) {                  // the load that was only made for this store
                            back(w, S[Q[0]].dn, Q[0]);
                            gone.Add(one[w].Item1);
                        }
                        @new = list(v.a.Select(e => e!));
                    } else @new = build(v, p_, make != "2" || v.kind != "op");
                    var k = @object(S[Q[0]].dn).Item1;
                    long p = last[k] = max(new Lst<long> { p_, last.Get(k, -1) } + list(@new.Select(e => bound(e, max(Q)))));
                    foreach (var (q, e) in zip(Q, @new)) {
                        var s = S[q];
                        gone.Add(q);
                        if (s.e!.op == "r" && has(one, s.e.x) && v.kind == "op") back(s.e.i, s.dn, q);
                        put(p, new St("store", s.d, e, s.k, s.x));
                    }
                }
                finish();
                var L = this.L;
                L.scan();
                new Vec(L, i, make).dots();
            }
            return B.Count;
        }

        /// <summary>[(position, statement numbers, vec)]: the members of one object are set in the order of their places; when a place is
        /// set twice the vectors alone are put together, where their first store stood</summary>
        // rcpoint.py:399
        public Lst<(long, Lst<long>, Form)> ordered([As(typeof(Lst<Form>))] Lst<(Lst<long>, Form)> A) {
            Dict<Key, Lst<(long, Lst<long>, Form)>> G = new(); Lst<(long, Lst<long>, Form)> @out = [];
            foreach (var (Q, v) in A) {
                var (k, d) = @object(S[Q[0]].dn);
                G.SetDefault(k, () => []).Add((d, Q, v));
            }
            foreach (var M in G.Values) {
                M.Sort(t => t.Item1);
                if (any(zip(M, M.Cut(1)), t => t.a.Item1 + sum(t.a.Item2, q => S[q].dn.T.n) > t.b.Item1)) {
                    @out.Extend(list(M.Where(t => t.Item3.kind != "one").Select(t => (min(t.Item2), t.Item2, t.Item3))));
                    continue;
                }
                foreach (var (j, (_, Q, v)) in enumerate(M)) @out.Add((min(M.Cut(j).SelectMany(t => t.Item2)), Q, v));
            }
            return sorted(@out, t => t.Item1);
        }

        /// <summary>the other stores into the objects the vectors go to: values that were only loaded for them are loaded there, and who
        /// reads such a value further on reads the member</summary>
        // rcpoint.py:415
        public Lst<(Lst<long>, Form)> others([As(typeof(Lst<Form>))] Lst<(Lst<long>, Form)> A) {
            var (K, done) = (set(A.Select(t => @object(S[t.Item1[0]].dn).Item1)), set(A.SelectMany(t => t.Item1))); Lst<(Lst<long>, Form)> @out = [];
            foreach (var (q, s) in enumerate(S))
                if (s.kind == "store" && !done.Has(q) && K.Has(@object(s.dn).Item1)) {
                    var e = s.e!; long? w = null;
                    if (e.op == "r" && has(one, e.x) && one[e.i].Item1 < q && one[e.i].Item2.e!.op == "m" &&
                            stable(one[e.i].Item2.e!, one[e.i].Item1, q) &&
                            all(L.use.Get(e.i) ?? [], t => ReferenceEquals(t.Item4, e) || t.Item1 == i && t.Item2 > q && stable(s.dn, q, t.Item2))) {
                        w = e.i;
                        e = one[w.Value].Item2.e!.copy();
                    }
                    @out.Add(([q], new("one", [e], w)));
                }
            return @out;
        }

        /// <summary>readers of a stored component read it from the place it was stored in</summary>
        // rcpoint.py:430
        public void back(long w, N m, long q) {
            foreach (var (j, r, _, n) in L.use.Get(w) ?? [])
                if (j == i && r > q && stable(m, q, r)) n.set(new N("m", list(m.a.Select(c => c is not null ? c.copy() : null)), F4, m.x));
        }

        // rcpoint.py:436
        public long dots() {
            var D = list(sums().Where(h => inner(h.Item3) != 0 || any(leaves(h.Item3), c => c.kind == "regs")));
            if (on(make) && on(D)) {
                foreach (var (q, T, v) in D)
                    foreach (var (t, e) in zip(T, build(v, q, true))) t.set(e);
                finish();
            }
            return D.Count;
        }
    }

    /// <summary>the vectors that live from block to block: three variables become the members of one struct, and every place that sets
    /// them sets them in the order x, y, z</summary>
    // rcpoint.py:446
    public static void variables(Lift L, string how) {
        Set<Tup> done = [];
        while (true) {
            var t = next(L.vwebs.Values.Select(v => (Tup)v[0]).Where(t => !done.Has(t)), null);
            if (t is null) return;
            done.Add(t);
            var D = list(t.Select(w => L.dfn.Get((long)w) ?? []));
            if (!all(D, d => on(d)) || any(t, w => L.pweb.Contains((long)w)) || any(D, d => any(d, q => q.Item3.kind != "def")) ||
                set(D.Select(d => tuple(sorted(d.Select(q => q.Item1))))).Count > 1) continue;
            foreach (var (k, w) in enumerate(t)) L.fld[(long)w] = (L.vecg, 4 * k, 4 * t.Count);
            L.vecg += 1;
            foreach (long i in sorted(set(D[0].Select(q => q.Item1)))) {
                new Vec(L, i, how).sets(t);
                L.scan();
            }
        }
    }

    /// <summary>count the places, then write them as asked for.  "" = the form most functions have: a result that is one operator is an
    /// object copied to its place ("2"), a result of several operators is built in its place from one object per inner operator ("1"),
    /// of sums of products with an inner operator only what several read ("3"); two neighbouring floats alone prove nothing ("-")</summary>
    // rcpoint.py:467
    public static long choose(Lift L, string? how) {
        var (n, m) = (vectors(L, "-"), L.vecs1);
        L.vauto = m == 0 ? n != 0 ? "3" : "-" : L.vecn < 3 ? "-" : n != 0 ? "1" : "2";
        how = on(how) ? how! : L.vauto;
        if (how != "-" && (n != 0 || m != 0)) vectors(L, how);
        L.vecs1 = m;
        return n;
    }

    /// <summary>how "-": only count the places; "1": write the operators back; "2": the result is an object of its own too, copied to its
    /// place afterwards (`p = a + b;` against `NiPoint3 p(a + b)`); "3": only values with several readers are objects</summary>
    // rcpoint.py:480
    public static long vectors(Lift L, string how) {
        how = how == "-" ? "" : how;
        long n = L.vecs1 = L.vecn = L.vecbad = 0;
        L.vweb = Val.Of(new Dict<long, Val>());               // variable -> (the variables of its vector, component)
        L.scan();
        L.vecg = 1 + maxOr(L.fld.Values.Select(t => t.Item1), -1);
        foreach (long i in L.order.Step(null, null, -1)) {    // (what a later block reads names the vectors of an earlier one)
            var S = L.B[i].S;
            if (count(S, s => s.kind == "store" && s.e is not null && s.e.T == F4) >= 2 ||
                    any(S, s => s.e is not null && count(s.e.walk(), m => m.op == "b" && m.x == MUL && m.T == F4) > 1)) {
                n += new Vec(L, i, how).run();
                L.scan();
            }
        }
        if (on(how)) {
            variables(L, how);
            L.scan();
        }
        return n;
    }
}
public static partial class rclow {
    public partial class Lift {
        public long vecg, vecn, vecbad;  // rcpoint.py:481
        public string? vauto;  // rcpoint.py:472
    }
}
