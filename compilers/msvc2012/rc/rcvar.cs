using System.Numerics;
using static rclow;
/// <summary>rcvar: one variable or two, a value held or read again (rules on the lifted statement list, methods of rclow.Lift)
///
/// pcopy   a parameter whose register is written again: the copy made at the entry is the parameter, the register a new variable
/// pfirst  an argument register copied twice at the entry: the first copy is the parameter, the second a variable
/// stay    a value made in front of a store is not carried behind it when the store changes a place the value was read from
/// reread  loads of a place that is updated from its own old value are written again (GoptOptimizeBlock shares them itself)
/// field   a variable that always equals a place in memory is that place
/// swaps   an argument register that only helps to exchange two others carries no argument
/// tags    an argument that comes out of a byte register is an object of one byte
/// hcopy   the value of a parameter with its address taken, used behind a call out of a register, is a variable
/// indvar  an address that moves with an index is the optimizer's (strength reduction): the source has the index only
/// truth4  width of a returned comparison: 4 bytes (`return a == b;` of a bool function) or 1 byte</summary>
public static partial class rcvar {
    public const long SHL = 0x530;

    public static readonly Set<string> LOW = ["rcx", "rdx", "r8", "r9", "r10", "r11"];

    /// <summary>is x, what a read names (the number of a variable, or a register that nothing set), one of the variables L</summary>
    internal static bool isin(Val x, Lst<long> L) => x.IsInt && L.Contains((long)x);
    /// <summary>the entry of d for x, what a read names; null: there is none</summary>
    internal static V? at<V>(Dict<long, V> d, Val x) where V : class => x.IsInt ? d.Get((long)x) : null;
    /// <summary>the number d holds for k, null: none</summary>
    internal static long? opt(Dict<long, long> d, long k) => d.TryGet(k, out long v) ? v : null;
    /// <summary>a place without base and index</summary>
    internal static bool none(Lst<rclow.N?> a) => a.Count == 2 && a[0] is null && a[1] is null;
}
public static partial class rclow {
    // rcvar.py:20
    public partial class Lift {
        public long pcopies, hcopies, rereads, fields, indvars, truths, homelocals;

        // rcvar.py:21
        public bool on(string k) => opts.Get(k) != "0";

        // ---- parameters
        /// <summary>NCol: a parameter starts as `sym &lt;- register`.  `mov s, p` at the entry with p written again later and s never:
        /// s is the parameter, p a variable that starts with its value</summary>
        // rcvar.py:25
        public void pcopy() {
            pcopies = 0;
            if (!on("pcopy")) return;
            scan();
            long f = order[0];
            if (Py.on(B[f].pred)) return;
            foreach (var s in list(B[f].S)) {
                if (s.kind != "def" || s.e!.op != "r" || !rcvar.isin(s.e.x, pweb) || rcvar.isin(s.d, pweb)) continue;
                long P = s.e.i, C_ = s.dw;
                var D = dfn.Get(P, []);
                if (!Py.on(D) || dfn[C_].Count != 1 || rcvar.opt(size, P) != rcvar.opt(size, C_) ||
                        any(D, t => t.Item1 == f && t.Item2 < dfn[C_][0].Item2 || t.Item3.e!.op == "r" && (t.Item3.e.x == P || t.Item3.e.x == C_))) continue;
                var kill = set(D.Select(t => new Id(t.Item3)));
                var ok = holds([new Id(s)], kill);
                var U = list(use.Get(C_, []).Where(u => ok.Has((u.Item1, u.Item2))));
                if (!Py.on(U) && opts.Get("pcopy") != "all") {    // the old value is only needed behind the update: `old = a;`
                    pcopies += 1;
                    continue;
                }
                long n = pweb.Index(P);
                foreach (var (i, p, q, m) in use.Get(P, []))
                    if (ok.Has((i, p)) && !ReferenceEquals(q, s)) m.x = C_;
                pweb[n] = C_;
                (s.d, s.e.x) = (P, C_);
                pcopies += 1;
                scan();
                if (!reaches(s, P)) {
                    drop(s);
                    scan();
                }
            }
        }

        public long pfirsts;
        /// <summary>LoProcessFormalParams 100645c0 (l. 34-49) and LoAllocFormalArgReg 10064e40 (l. 62-71) put the moves `parameter &lt;- register` in front of
        /// the first tuple of the body, the last parameter first.  A copy the source makes of a parameter therefore stands behind the parameter's own move, and
        /// PpSsaRegCopy 10074ed0 lets both read the argument register.  Of two copies of one argument register the first is the parameter: where the first one is
        /// written again later, the parameter changes (`old = a; do a = f(a); ..`) and the second one holds the old value</summary>
        public void pfirst() {
            pfirsts = 0;
            if (!on("pfirst")) return;
            long f = order[0];
            if (Py.on(B[f].pred)) return;
            foreach (long n in range(pweb.Count)) {
                scan();
                long P = pweb[n];
                if (Py.on(dfn.Get(P, []))) continue;
                Lst<(St s, long p)> L = [.. enumerate(B[f].S).Where(t => t.x.kind == "def" && t.x.e!.op == "r" && t.x.e.x == P && !rcvar.isin(t.x.d, pweb) &&
                    rcvar.opt(size, P) == rcvar.opt(size, t.x.dw)).OrderBy(t => t.x.k).Select(t => (t.x, t.i))];
                if (L.Count < 2 || L[0].s.dw == L[1].s.dw) continue;
                var (s, at) = L[0]; long V = s.dw; var D = dfn[V];
                if (D.Count < 2 || any(D, t => t.Item1 == f && t.Item2 < at)) continue;
                var ok = holds([new Id(s)], set(D.Where(t => !ReferenceEquals(t.Item3, s)).Select(t => new Id(t.Item3))));
                if (any(use.Get(P, []), u => !ReferenceEquals(u.Item3, s) && !ok.Has((u.Item1, u.Item2)) && !(u.Item1 == f && u.Item2 < at))) continue;
                foreach (var (_, _, q, m) in use.Get(P, [])) if (!ReferenceEquals(q, s)) m.x = V;
                pweb[n] = V;
                drop(s);
                pfirsts += 1;
            }
            scan();
        }

        /// <summary>does any reader of w see the value the statement s gives it</summary>
        // rcvar.py:61
        public bool reaches(rclow.St s, long w) {
            var D = set(dfn.Get(w, []).Where(t => !ReferenceEquals(t.Item3, s)).Select(t => new Id(t.Item3)));
            var U = set(use.Get(w, []).Select(u => new Id(u.Item3)));
            long i0 = next(order.Where(i => any(B[i].S, q => ReferenceEquals(q, s))));
            var S = B[i0].S;
            Lst<(long, long)> todo = [(i0, next(enumerate(S).Where(t => ReferenceEquals(t.x, s))).i + 1)];
            Set<long> seen = [];
            while (Py.on(todo)) {
                var (i, p) = todo.Pop();
                bool broke = false;
                foreach (var q in B[i].S.Cut(p)) {
                    if (U.Has(new Id(q))) return true;
                    if (D.Has(new Id(q))) { broke = true; break; }
                }
                if (!broke)
                    foreach (long t in B[i].succ)
                        if (!seen.Has(t)) {
                            seen.Add(t);
                            todo.Add((t, 0));
                        }
            }
            return false;
        }

        /// <summary>a struct handed over by value (byst): the register copy at the entry and the cell are one variable, the struct itself.  The store in front of the prologue is the copy LoAllocFormalArgReg 10064e40
        /// makes, a register filled again from the cell is a read of the struct; both statements go.  What is read is no wider than the struct: the callee takes the rest of the register as it is</summary>
        public void byvalue() {
            foreach (var (i, n) in byst.Items) {
                if (i >= pweb.Count) continue;
                long P = pweb[i], o = 8 + 8 * i;
                N bare(N e) { while (e.op == "cv") e = e.a[0]!; return e; }
                bool home(N e) => e.op == "m" && rcvar.none(e.a) && e.mem.va is null && e.mem.so == o;
                foreach (var j in order)
                    foreach (var s in list(B[j].S)) {
                        bool own = s.kind == "store" && home(s.dn) && s.e is not null && bare(s.e) is { op: "r" } r && r.x == P;
                        bool again = s.kind == "def" && s.d == P && s.e is not null && home(bare(s.e));
                        if (own || again) B[j].S.Remove(s);
                    }
                foreach (var j in order)
                    foreach (var s in B[j].S) {
                        foreach (var q in list(s.nodes()))    // handed on: as wide as the struct
                            if (q.op == "call")
                                foreach (var k in range(1, q.a.Count))
                                    if (q.a[k] is { } h && bare(h) is { op: "r" } r && r.x == P && r.T.n > n) h.set(new N("r", [], (h.T.c is 1 or 2 ? h.T.c : 2, n), P));
                        foreach (var m in list(s.nodes()))
                            if (m.op == "r" && m.x == P && m.T.n > n) {
                                var t = m.T; long c = t.c is 1 or 2 ? t.c : 2;
                                m.set(new N("cv", [new N("r", [], (c, n), P)], t.c == 0 ? (c, t.n) : t));
                            }
                    }
                size[P] = n;
                scan();
            }
        }

        /// <summary>how many call results callto() can put into their variable at the call</summary>
        public long calltos;
        /// <summary>`w = f(..); A; B; v = w` with w read nowhere else and v not touched by A, B: the result went into v at the call.  GoptSingleUseCopyProp 1010c770 moves a value to its only reader when nothing in between
        /// is in the way, so with w as a variable the call would stand behind A and B; the late `mov v, eax` is the order of the scheduler (SchComputeStaticPriority 100e65c0).  Option callto: "0" off</summary>
        public void callto() {
            calltos = 0;
            foreach (var j in order) {
                var S = B[j].S;
                for (int i = 0; i < S.Count; i++) {
                    var s = S[i];
                    if (s.kind != "def" || s.e!.op != "call" || dfnof(s.dw).Count != 1 || useof(s.dw).Count != 1 || rcvar.isin(s.d, pweb) || !s.alt.IsNone) continue;
                    int k = i + 1; bool ok = false;
                    for (; k < S.Count; k++) {
                        var t = S[k];
                        if (t.kind == "def" && t.e!.op == "r" && t.e.x == s.d && size[t.dw] == size[s.dw] && cls.Get(t.dw, 0) == cls.Get(s.dw, 0) && t.dw != s.dw) { ok = true; break; }
                        if (t.nodes().Any(q => q.op == "r" && q.x == s.d) || t.kind is not ("def" or "store" or "eff")) break;
                    }
                    if (!ok || k == i + 1) continue;
                    long v = S[k].dw;
                    if (range(i, k).Any(q => S[(int)q].nodes().Any(z => z.op == "r" && z.i == v) || q > i && S[(int)q].kind == "def" && S[(int)q].dw == v)) continue;
                    calltos += 1;
                    if (opts.Get("callto") == "0") continue;
                    s.d = v; S.RemoveAt(k);
                }
            }
            if (calltos > 0) scan();
        }
        /// <summary>how many values indexed() can split off</summary>
        public long idxs;
        /// <summary>`[x + p]` with p loaded from `[q + C]` and used nowhere else, x a plain variable, no scale.  OptFuncExpr 100a74b0 (OptLeftWeightTree 100abf60) sorts the operands of the sum by weight: the load is
        /// a tree and goes in front of x.  BuildAddr 10062950 (380, 475-486) then swaps `memory + register` only when the user of the sum is a copy (0x510), a return value (0x528), a compare (0x53d) or an
        /// argument that is the sum itself.  So in the machine code
        ///   x is the base: the value read there was put into a variable (or stored, returned, compared), or p had a variable of its own (then both are registers and nothing is swapped);
        ///   p is the base: the value is an operand of something else, or p had a variable.
        /// What the lifted text says otherwise gets the variable: the one of p when the load overwrites the register of p (`mov rcx,[p]; mov rcx,[x+rcx]`: p dies in the instruction it is preferred by), else the one
        /// of the value (`mov rax,[p]; mov rcx,[x+rax]`).  Option idxv: "0" off, "v" always the value, "p" always p</summary>
        public void indexed() {
            idxs = 0;
            string o = (string)opts.Get("idxv", "");
            foreach (var j in order) {
                var S = B[j].S;
                for (int i = 0; i < S.Count; i++) {
                    var s = S[i]; var hits = new Lst<(N n, bool direct)>();
                    void look(N n, bool direct) {
                        if (n.op == "m" && n.a.Count == 2 && n.a[0] is { } b && n.a[1] is { } x && n.mem.va is null && n.mem.so is null && n.mem.s <= 1 && n.T.n <= 8) {
                            bool load(N q) => q.op == "m" && q.T.n == 8 && q.mem.va is null && q.mem.so is null && q.a[0] is not null && (q.mem.d != 0 || q.a[1] is not null || q.a[0]!.op != "r");
                            if (b.op == "r" && load(x) && !direct || load(b) && x.op == "r" && direct) hits.Add((n, direct));
                        }
                        foreach (var q in n.a) if (q is not null) look(q, n.op == "cmp");
                    }
                    if (s.kind == "store" && s.dn is { } d) foreach (var q in d.a) if (q is not null) look(q, false);
                    if (s.e is not null) look(s.e, s.kind is "def" or "store" or "ret");
                    foreach (var (n, direct) in hits) {
                        idxs += 1;
                        if (o == "0") continue;
                        var load = direct ? n.a[0]! : n.a[1]!;
                        bool own = o == "p" || o != "v" && (direct || overwrites(j, i, n));
                        var t = own ? load : n;
                        long w = @new((t.T.c is 1 or 2 ? t.T.c : own ? 1 : t.T.c == 0 ? 1 : t.T.c, t.T.n));
                        S.Insert(i, new St("def", w, t.copy(), s.k)); i += 1;
                        t.set(new N("r", [], t.T, w));
                    }
                }
            }
            if (idxs > 0) scan();
        }
        /// <summary>is the value of n loaded into the very register its index was in?</summary>
        bool overwrites(long j, int i, N n) {
            var S = B[j].S; long to = S[i].k, from = i > 0 && S[i - 1].k >= 0 && S[i - 1].k < to ? S[i - 1].k + 1 : to - 12; bool? r = null;
            for (long k = Math.Max(from, 0); k <= to && k < ins.Count; k++) {
                var x = ins[k];
                if (x.ops.Count < 2 || x.ops[0].k != "r" || x.ops[1] is not { k: "m" } m || !Py.on(m.@base) || !Py.on(m.index) || m.scale != 1 || m.disp != n.mem.d) continue;
                if (r is null) r = x.ops[0].reg == m.index || x.ops[0].reg == m.@base;
            }
            return r == true;
        }

        /// <summary>a parameter whose address is taken lives in its home cell; its value still used out of a register behind a call is a
        /// variable set from it at the entry (nothing known about the cell outlives the call: GoptFindCopyValue)</summary>
        // rcvar.py:82
        public void hcopy() {
            hcopies = 0;
            if (!on("hcopy")) return;
            var b = B[order[0]];
            foreach (var s in list(b.S)) {
                if (s.kind != "store" || s.dn.op != "m" || !rcvar.none(s.dn.a) || s.dn.mem.va is not null || s.dn.mem.so is not long so || !homed.Has(so)) continue;
                long n = fdiv(so, 8) - 1;
                if (n >= pweb.Count || s.e!.op != "r" || s.e.x != pweb[n] || Py.on(dfn.Get(pweb[n]))) continue;
                long P = s.e.i, at = next(enumerate(b.S).Where(t => ReferenceEquals(t.x, s))).i;
                var U = list(use.Get(P, []).Where(u => !ReferenceEquals(u.Item3, s)));
                long C_ = next(enumerate(b.S).Where(t => t.i > at && any(t.x.trees(), effect)).Select(t => t.i), (long)b.S.Count);
                if (!any(U, u => u.Item1 != order[0] || u.Item2 >= C_)) continue;
                long K = @new((cls.Get(P, 0), size[P]));
                foreach (var u in U) u.Item4.x = K;
                var q = new St("def", K, new N("r", [], s.e.T, P), s.k);
                b.S[at] = q;
                hcopies += 1;
                scan();
            }
        }

        /// <summary>a conditional move was an `if`, so the machine block was three blocks (arm).  A value that stands in front of the cmov and has its only reader behind it, with nothing
        /// in the way, is written in the reader.  The compiler does not join the two texts: GoptSingleUseCopyProp 1010c770 (184-198) strikes off, at the start of every block with several
        /// predecessors, each value whose only reader it has not met yet, so nothing moves over the join behind the `if` (only inside a block or into an arm).  Which of the two the
        /// source had stays open: axis aft, the reader first (27 functions exact with it, 7 without, of 8,000; 15 of the 27 are copies of one function).  SchComputeStaticPriority 100e65c0 (bit 15: memory source) takes loads first, so the place in the machine code does not tell the two texts apart, but the one in
        /// front of the `if` lies inside the lives that end or begin at the branch and makes them longer (NColPrioritizeCandidates 10184d70, 115-120: K - length)</summary>
        public void behindcmov() {
            afts = 0;
            if (arms == 0) return;
            scan();
            foreach (var v in list(dfn)) {
                var (D, U) = (dfn.Get(v, []), use.Get(v, []));
                if (D.Count != 1 || U.Count != 1 || cls.Opt(v) == 5 || pweb.Contains(v) || twob.Has(v) || D[0].Item3.kind != "def") continue;
                var ((i, p, d), (j, q, u, n)) = (D[0], U[0]);
                if (i == j || armb.Has(i) || armb.Has(j) || d.e!.op is "r" or "c" or "f" || blk.Opt(d.k) is null || blk.Opt(d.k) != blk.Opt(u.k)) continue;
                if (n.T.n != d.e.T.n || effect(d.e) || !stays_put(d, i, p, u, j, q) || !inorder(u, n, d.e) || unfolded(d, u, n)) continue;
                var way = B[i].S.Cut(p) + B[j].S.Cut(null, q + 1);
                if (!moves(d.e, way, 0, way.Count - 1)) continue;
                afts += 1;
                if (!on("aft")) continue;
                long c = n.T.c;
                n.set(d.e);
                if (c is 1 or 2 && n.T.c == 0) n.T = (c, n.T.n);                       // the reader shows the signedness
                foreach (var t in u.trees()) tidy(t);
                B[i].S.Pop(p);
                scan();
            }
        }

        /// <summary>the fifth and later parameters lie in the caller's frame.  Their cell loaded into a register and filled again with that very value (`mov r,[c]; mov [c],r`)
        /// holds two objects: for one the store would be gone (GoptOptimizeBlock knows the value of the place).  ColorStackElements 100e1b40 gives an element the cell of a
        /// parameter whose life is over when it is no larger than the parameter, whose size is rounded up to 4 (so 4-, 2- and 1-byte parameters share theirs as well), and when the
        /// parameter is read as a plain operand in a block that every way goes through (MdmFlagUnsafeForStackPackParams 10072750; else all bits of its row are set and nothing may lie there).  So
        /// what lies there from the store on is a local set from the parameter, if the load, the only reading of it, stands on every way and no open home of a smaller parameter would have taken it
        /// before (AddStackElement 10091770: by size, then by references, and a parameter that is read in its cell has more of them than one in a register).  If not, only the parameter itself can
        /// be filled again, a volatile one (no inverse).  The address may be taken in front of the store when nothing in between can use it, the scheduler does that; the store is written in
        /// front of it then, because an object whose address is out is alive (ComputeReachesAndAliases 101ca080) and cannot share the cell with a parameter that is still to be read.  Probe hl1.cpp</summary>
        public void homelocal() {
            homelocals = 0;
            if (!on("homelocal")) return;
            foreach (long i in range(4, pweb.Count)) {
                long e = 8 + 8 * i, P = pweb[i];
                if (!homed.Has(e) || inobj(e) != e || Py.on(dfn.Get(P)) || Py.on(use.Get(P))) continue;
                bool there(N n) => n.op == "m" && n.mem.so is long a && e <= a && a < e + 8 || n.op == "sa" && e <= n.i && n.i < e + 8;
                var A = list(order.SelectMany(b => enumerate(B[b].S).SelectMany(t => t.x.nodes().Where(there).Select(n => (b, t.i, t.x, n)))));
                foreach (var (b, p, s, n) in A) {
                    if (s.kind != "store" || !ReferenceEquals(s.dn, n) || n.mem.so != e || !rcvar.none(n.a) || s.e!.op != "r" || !s.e.isi) continue;
                    var D = dfn.Get(s.e.i, []);
                    if (D.Count != 1 || D[0].Item3.e!.op != "m" || D[0].Item3.e!.mem.so != e || !rcvar.none(D[0].Item3.e!.a) || D[0].Item3.e!.T.n != n.T.n || n.T.n is not (1 or 2 or 4 or 8)) continue;
                    var l = D[0].Item3;
                    if (!everyway(D[0].Item1)) continue;
                    bool sooner(long q) {
                        long o = 8 + 8 * q, z = max(use.Get(pweb[q], []).Select(u => u.Item4.T.n).Append(0));
                        return z > 0 && z < n.T.n && n.T.n <= 4 && !homed.Has(o) && !slots.Has(o) && inobj(o) is null && plainly(pweb[q]);
                    }
                    if (range(4).Any(sooner)) continue;
                    var ok = holds([new Id(s)], []);
                    bool unused(long x, long q, N m) => m.op == "sa" && x == b && q < p && !B[b].S.Cut(q, p).Any(u => u.nodes().Any(k => k.op == "call" || k.op == "m" && !rcvar.none(k.a)));
                    if (!all(A, t => ReferenceEquals(t.Item3, l) || ReferenceEquals(t.Item3, s) || ok.Has((t.Item1, t.Item2)) || unused(t.Item1, t.Item2, t.Item4))) continue;
                    long up = min(A.Where(t => t.Item1 == b && t.Item2 < p && t.Item4.op == "sa").Select(t => t.Item2).Append(p));
                    if (up < p && (D[0].Item1 != b || D[0].Item2 < up)) { B[b].S.Pop(p); B[b].S.Insert(up, s); }
                    l.e = new N("r", [], l.e!.T, P);
                    (size[P], cls[P]) = (n.T.n, l.e.T.c == 5 ? 5 : cls.Get(P, 0));
                    homed.Remove(e);
                    homelocals += 1;
                    scan();
                    break;
                }
            }
        }

        // ---- places
        /// <summary>the place in memory a variable with one definition was loaded from, or None</summary>
        // rcvar.py:110
        public rclow.N? origin(Val w) {
            var D = rcvar.at(dfn, w) ?? [];
            if (D.Count != 1 || rcvar.isin(w, pweb)) return null;
            var e = D[0].Item3.e!;
            while (e.op == "cv") e = e.a[0]!;
            return e.op == "m" ? e : null;
        }

        /// <summary>is s a store to a place that a variable in the compound value e was loaded from (`mov d,s; op d; ..; inc s`: the
        /// two-address update takes the last life of s, so e was made before it)</summary>
        // rcvar.py:120
        public bool kept_in(rclow.N e, rclow.St s) {
            if (s.kind != "store" || s.dn.op != "m" || e.op is "r" or "cv" or "c" or "m" || !on("stay")) return false;
            var w = set(e.walk().Where(n => n.op == "r").Select(n => n.x));
            foreach (var r in w) {
                var m = origin(r);
                if (m is not null && repr(m.a) == repr(s.dn.a) && m.x == s.dn.x) return true;
            }
            return false;
        }

        /// <summary>ids of the statements that end what is known about the place m</summary>
        // rcvar.py:132
        public Set<Id> stands(rclow.N m, Set<Id>? extra = null) {
            var rg = set(m.walk().Where(n => n.op == "r").Select(n => n.x));
            Set<Id> @out = [];
            foreach (long i in order)
                foreach (var s in B[i].S)
                    if (s.kind == "store" && (s.dn.op != "m" || alias(s.dn, m)) || s.kind == "def" && rg.Has(s.d) ||
                            any(s.trees(), effect))
                        @out.Add(new Id(s));
            return @out - (extra ?? []);
        }

        /// <summary>`x->n = x->n + 1` with other readers of the old value in front of it: every reader has its own load</summary>
        // rcvar.py:143
        public void reread() {
            rereads = 0;
            if (!on("reread")) return;
            foreach (long w in list(dfn.Keys)) {
                var m = origin(w);
                if (m is null || rcvar.none(m.a) && m.mem.va is null) continue;
                var (i0, p0, s0) = dfn[w][0];
                var U = use.Get(w, []);
                if (opts.Get("reread") == "near" && any(U, u => u.Item1 != i0)) continue;
                if (U.Count < 2 || !any(U, u => u.Item3.kind == "store" && u.Item3.dn.op == "m" && repr(u.Item3.dn.a) == repr(m.a) && u.Item3.dn.x == m.x &&
                        any(u.Item3.e!.walk(), t => ReferenceEquals(u.Item4, t)))) continue;
                var ok = holds([new Id(s0)], stands(m, [new Id(s0)]));
                if (!all(U, u => ok.Has((u.Item1, u.Item2)))) continue;
                foreach (var (_, _, q, n) in U) {
                    long c = n.T.c;
                    n.set(s0.e!.copy());
                    if (c is 1 or 2 && n.T.c is 0 or 1 or 2) n.T = (c, n.T.n);
                }
                foreach (var (_, _, q, _) in U)
                    foreach (var t in q.trees()) tidy(t);
                drop(s0);
                rereads += 1;
                scan();
            }
        }

        /// <summary>does the instruction of a definition only copy a register that got the computed value (`lea ecx, [r8-1]; mov r8d, ecx`)</summary>
        // rcvar.py:174
        public bool bycopy(rclow.St s) {
            var x = ins[s.k];
            return !(s.e!.op is "r" or "c") && x.mn == "mov" && x.ops[0].k == "r" && x.ops[1].k == "r";
        }

        /// <summary>a variable set by loads of one place and by values that are stored there at once: the place itself; the register that
        /// carries it round a loop is the compiler's (partial availability)</summary>
        // rcvar.py:179
        public void field() {
            fields = 0;
            if (!on("field")) return;
            foreach (var (w, D) in list(dfn.Items)) {
                if (D.Count < 2 || pweb.Contains(w)) continue;
                var L = list(D.Where(t => t.Item3.e!.op == "m"));
                var O = list(D.Where(t => t.Item3.e!.op != "m"));
                if (!Py.on(L) || !Py.on(O) || set(L.Select(t => repr(t.Item3.e!.a) + repr(t.Item3.e.x))).Count != 1) continue;
                if (opts.Get("field") != "all" && !any(O, t => bycopy(t.Item3))) continue;    // updated in place: a variable of the source is that as well
                var m = L[0].Item3.e!;
                if (m.T.n != rcvar.opt(size, w) || m.a[0] is null && m.mem.va is null) continue;
                Lst<(long, rclow.St, rclow.St)> P = []; bool bad = false;
                foreach (var (i, p, s) in O) {
                    var S = B[i].S;
                    var q = p + 1 < S.Count ? S[p + 1] : null;
                    if (q is null || q.kind != "store" || q.dn.op != "m" || repr(q.dn.a) != repr(m.a) || q.dn.x != m.x || q.dn.T.n != m.T.n ||
                            q.e!.op != "r" || q.e.x != w || effect(s.e!)) {
                        bad = true;
                        break;
                    }
                    P.Add((i, s, q));
                }
                if (bad) continue;
                var st = set(P.Select(t => new Id(t.Item3)));
                var gen = set(L.Select(t => new Id(t.Item3))) | st;
                var kill = stands(m, gen) | set(O.Select(t => new Id(t.Item3)));
                var ok = holds(gen, kill);
                var U = list(use.Get(w, []).Where(u => !st.Has(new Id(u.Item3))));
                if (!all(U, u => ok.Has((u.Item1, u.Item2)))) continue;
                foreach (var (_, _, q, n) in U) {
                    long c = n.T.c;
                    n.set(m.copy());
                    if (c is 1 or 2 && n.T.c is 0 or 1 or 2) n.T = (c, n.T.n);
                }
                foreach (var (_, s, q) in P) {
                    q.e = s.e;
                    drop(s);
                }
                foreach (var (_, _, s) in L) drop(s);
                foreach (var u in U)
                    foreach (var t in u.Item3.trees()) tidy(t);
                fields += 1;
                scan();
            }
        }

        // ---- loops
        /// <summary>bytes the value e moves by when the variable x grows by one; None when e is not linear in x</summary>
        // rcvar.py:232
        public BigInteger? scaled(rclow.N e, Val x) {
            if (e.op == "r") return e.x == x ? 1 : 0;
            if (e.op == "c") return 0;
            if (e.op == "cv") return scaled(e.a[0]!, x);
            if (e.op == "b" && (e.x == 0x52C || e.x == 0x52D || e.x == 0x52E || e.x == rcvar.SHL)) {
                var (l, r) = (scaled(e.a[0]!, x), scaled(e.a[1]!, x));
                if (l is null || r is null) return null;
                if (e.x == 0x52C || e.x == 0x52D) return e.x == 0x52C ? l + r : l - r;
                Int? k = e.a[1]!.op == "c" && !e.a[1]!.x.IsNone ? (Int)e.a[1]!.x : null;
                return l == 0 && r == 0 ? 0 : k is not null && r == 0 ? l * (e.x == 0x52E ? (BigInteger)k.Value : k < 0 ? throw new ValueError("negative shift count") : BigInteger.One << (int)k.Value) : null;
            }
            if (e.op == "ea" && e.a[1] is not null) {
                var (l, r) = (e.a[0] is not null ? scaled(e.a[0]!, x) : 0, scaled(e.a[1]!, x));
                return l is null || r is null ? null : l + (r.Value << (int)e.mem.s);
            }
            return !any(e.walk(), n => n.op == "r" && n.x == x) && !effect(e) && all(e.walk(), n => n.op != "m") ? 0 : null;
        }

        /// <summary>an address that starts at i * S + K and moves by S wherever i moves by one is the optimizer's own (LoptStrengthReduce):
        /// the source has the index only</summary>
        // rcvar.py:253
        public void indvar() {
            indvars = 0;
            if (!on("indvar")) return;
            // (block, position, statement, constant) of the only `w = w + constant`, and the other definitions
            ((long, long, rclow.St, Int)?, Lst<(long, long, rclow.St)>) step(Val w) {
                var D = rcvar.at(dfn, w) ?? [];
                var U = list(D.Where(t => t.Item3.e!.op == "b" && t.Item3.e.x == 0x52C && t.Item3.e.a[0]!.op == "r" &&
                    t.Item3.e.a[0]!.x == w && t.Item3.e.a[1]!.op == "c" && t.Item3.e.a[1]!.x.Truth).Select(t => (t.Item1, t.Item2, t.Item3, (Int)t.Item3.e!.a[1]!.x)));
                return U.Count == 1 ? (U[0], list(D.Where(d => !ReferenceEquals(d.Item3, U[0].Item3)))) : (null, D);
            }
            var LP = fn.eh is not null ? loops(order.ToDict(i => i, goes)).Item1 : new();
            var own = set(LP.Values.Where(barred).SelectMany(L => L));    // loops the optimizer leaves alone
            foreach (long w in list(dfn.Keys)) {
                var (u_, O) = step(w);
                if (u_ is null || O.Count != 1 || pweb.Contains(w) || own.Has(u_.Value.Item1)) continue;
                var u = u_.Value;
                var e0 = O[0].Item3.e!;
                if (e0.op is "c" or "r" or "m") continue;
                foreach (var q in list(B[u.Item1].S.Where(s => s.kind == "def" && !ReferenceEquals(s, u.Item3)))) {
                    var (v_, V) = step(q.d);
                    if (v_ is null) continue;
                    long i = q.dw;
                    if (!ReferenceEquals(v_.Value.Item3, q) || V.Count > 1 || pweb.Contains(i) && Py.on(V) || !Py.on(V) && !pweb.Contains(i)) continue;
                    var v = v_.Value;
                    Val x = !Py.on(V) ? i : V[0].Item3.e!.op == "r" ? V[0].Item3.e!.x : default;
                    var k = !x.IsNone ? scaled(e0, x) : null;
                    if (k is null || k == 0 || k * v.Item4 != u.Item4 || x != i && Py.on(rcvar.at(dfn, x))) continue;
                    if (any(e0.walk(), n => n.op == "r" && n.x != x && (rcvar.at(dfn, n.x) ?? []).Count > (rcvar.isin(n.x, pweb) ? 0 : 1))) continue;
                    bool lastu = u.Item2 > v.Item2;                // in step again behind the second of the two updates
                    var (last, first) = lastu ? (u, v) : (v, u);
                    Set<Id> gen = [new Id(last.Item3), new Id(O[0].Item3)], kill = [new Id(first.Item3)];
                    if (Py.on(V)) {
                        var st = holds([new Id(V[0].Item3)], [new Id(q)]);
                        if (!st.Has((O[0].Item1, O[0].Item2))) {    // the index is set behind the address
                            if (V[0].Item1 != O[0].Item1) continue;
                            gen = [new Id(last.Item3), new Id(V[0].Item3)];
                            kill.Add(new Id(O[0].Item3));
                        }
                    }
                    var ok = holds(gen, kill);
                    var R = list(use.Get(w, []).Where(r => !ReferenceEquals(r.Item3, u.Item3)));
                    if (!Py.on(R) || !all(R, r => ok.Has((r.Item1, r.Item2)))) continue;
                    // LoptBuildAddressModes 10161000 puts index * 1, 2, 4, 8 + base + constant back into its uses when the index is read in the loop anyway and every use is a load or store (no struct or vector
                    // copy): with an index of 8 bytes next to it such an address is no temporary of the pass (probe hoist2.cpp st1_u: p[i] and p[i - 1] with an index without a sign are two addresses)
                    if (opts.Get("indmem") != "0" && size[i] == 8 && (k == 1 || k == 2 || k == 4 || k == 8) && e0.walk().Count(n => n.op == "r" && n.x != x) <= 1 && !any(e0.walk(), n => n.op == "m") &&
                        all(R, r => any(r.Item3.nodes(), m => m.op == "m" && ReferenceEquals(m.a[0], r.Item4) && m.a[1] is null && m.T.c is not (6 or 7)))) continue;
                    foreach (var (_, _, z, n) in R) {
                        var c = e0.copy();
                        foreach (var y in c.walk())
                            if (y.op == "r" && y.x == x) y.x = i;
                        n.set(c);
                        foreach (var y in z.trees()) tidy(y);
                    }
                    drop(u.Item3);
                    drop(O[0].Item3);
                    indvars += 1;
                    scan();
                    break;
                }
            }
        }

        // ---- calls
        /// <summary>index of the last instruction in lo..k-1 that writes the register r, or None</summary>
        // rcvar.py:314
        public long? lastwrite(string r, long k, long lo) {
            for (long j = k - 1; j >= lo; j--)
                if (written(ins[j]).Contains(r)) return j;
            return null;
        }

        /// <summary>is the argument register j at the call k only the stopover of a parameter on its way to a lower argument
        /// (`mov r8,rdx; mov rdx,rcx; mov rcx,r8`)?  Were it an argument as well, the parameter could not stay in it: its
        /// register is still needed behind the copy into the argument (NColDeterminePhysregAvail)</summary>
        // rcvar.py:321
        public bool swapped(long k, long j) {
            string r = rcfn.ARG_G[j]; long lo = B0[blk[k]].start;
            if (lastwrite(r, k, lo) is not long d) return false;
            var x = ins[d];
            if (x.mn != "mov" || x.ops[1].k != "r" || !rcfn.ARG_G.Contains(x.ops[1].reg!) || x.ops[0].w != 64) return false;
            string p = x.ops[1].reg!;
            if (lastwrite(p, d, lo) is not null || had[blk[k]].Has(p)) return false;    // no parameter any more
            var c = next(range(d + 1, k).Where(q => ins[q].mn == "mov" && ins[q].ops[0].k == "r" && rcfn.ARG_G.Cut(null, j).Contains(ins[q].ops[0].reg!) &&
                ins[q].ops[1].k == "r" && ins[q].ops[1].reg == r).Select(q => (long?)q), null);
            return c is not null && any(range(d + 1, c.Value + 1), q => written(ins[q]).Contains(p));
        }

        /// <summary>{argument: constant} of the arguments copied out of a byte register that holds a constant: `Tag()` or a class
        /// with one byte (a plain byte constant is set in the argument register itself)</summary>
        // rcvar.py:337
        public Dict<long, long> tagged(long k, Lst<(Val, (long, long))> L) {
            Dict<long, long> @out = new();
            if (!on("tags")) return @out;
            long lo = B0[blk[k]].start;
            foreach (var (i, r) in enumerate(rcfn.ARG_G.Cut(null, L.Count))) {
                if (L[i].Item1 != r) continue;
                if (lastwrite(r, k, lo) is not long d) continue;
                var x = ins[d];
                if (x.mn != "movzx" || x.ops[1].k != "r" || x.ops[1].w != 8 || x.ops[1].reg == r) continue;
                if (lastwrite(x.ops[1].reg!, d, lo) is not long q) continue;
                var y = ins[q];
                if (y.mn == "xor" && y.ops[1].k == "r" && y.ops[1].reg == y.ops[0].reg) @out[i] = 0;
                else if (y.mn == "mov" && y.ops[1].k == "i" && y.ops[0].w == 8) @out[i] = y.ops[1].val & 255;
            }
            if (on("tagst")) foreach (long i in range(4, L.Count)) if (cleartag(k, L[i], lo) is long v) @out[i] = v;
            if (on("tagu")) foreach (long i in range(0, L.Count)) if (!@out.Has(i) && rawtag(k, L[(int)i], i, lo)) @out[i] = 256;
            return @out;
        }

        /// <summary>an object of an empty class that nobody has set (`Tag t; return t;`, as the library's _Iter_cat and _Ptr_cat make it): the class value is copied in memory, so its byte is
        /// read from the object's place although nothing was ever stored there.  A plain variable without a value stays in a register and is not read at all; the byte of a parameter
        /// that was stored at the entry would come out of its register (the optimizer hands stored values on).  MdmPackLocals lays the object into a home place, 18.3, also into
        /// one that a parameter of a class type uses.  Probes em1.cpp to em3.cpp</summary>
        bool rawtag(long k, (Val, (long, long)) a, long i, long lo) {
            long g;                                                                    // where the byte is read
            if (i < 4) {
                string r = rcfn.ARG_G[(int)i];
                if (a.Item1 != r || lastwrite(r, k, lo) is not long d || !byteread(d)) return false;
                g = d;
            }
            else {
                if (!a.Item1.Is<Tup>()) return false;
                long off = (long)a.Item1.As<Tup>()[1];
                if (next(range(k - 1, lo - 1, -1).Where(j => ins[j].mn == "call" || ins[j].ops.Count == 2 && ins[j].ops[0].k == "m" && soff(ins[j].ops[0], j) == off).Select(j => (long?)j), null) is not long s) return false;
                var x = ins[s];
                if (x.mn != "mov" || x.ops[1].k != "r" || x.ops[1].w != 8 || lastwrite(x.ops[1].reg!, s, lo) is not long d || !byteread(d)) return false;
                g = d;
            }
            return true;

            bool byteread(long d) {
                var x = ins[d];
                if (x.mn != "movzx" || x.ops[1].k != "m" || x.ops[1].w != 8 || soff(x.ops[1], d) is not long at || at < 8 || at > 0x27) return false;
                bool whole = false, calls = false; long stored = 0;
                foreach (var (n, y) in enumerate(ins)) {
                    if (y.mn == "call" && n < d) calls = true;
                    foreach (var (z, o) in enumerate(y.ops)) {
                        if (o.k != "m" || soff(o, n) is not long q) continue;
                        if (y.mn == "lea") { if (q >= 8 && q <= at) return false; continue; }
                        if (q > at || q + fdiv(o.w, 8) <= at) continue;
                        if (z == 0 && y.mn != "cmp" && y.mn != "test") {
                            if (y.mn != "mov" || q != at || o.w != 64 || y.ops[1].k != "r" || y.ops[1].reg != rcfn.ARG_G[(int)fdiv(q - 8, 8)] || lastwrite(y.ops[1].reg!, n, 0) is not null) return false;
                            stored++;
                        }
                        else if (o.w == 64) whole = true;
                    }
                }
                return stored == 0 || stored == 1 && (whole || !calls);
            }
        }

        /// <summary>the same for an argument on the stack: 0 = `Tag()`, -8 / -4 = a class with one member of that size made by `T()`; null = a plain value.
        /// The front end clears T() with a memset and CgiUnrollBlockIntrin 10151a10 stores it out of a register of its own (CgiSetupXVal). A constant 0 stands in a register only
        /// when two operations of 4 or 8 bytes use it (CmdIdentifyImmedCandidates 10067bc0), a byte never asks for one: `mov byte [rsp+x],0`.  The register of T() is then
        /// used by one other zero of 4 or 8 bytes as well.  But any constant is read from a register that is known to hold it (CleanSsaMdSubstConst 1013f7e0), so a zero that stands there
        /// for two others, or as an argument of the call itself, explains a plain byte too.  Next to a word (its zero always has a register) nothing is decided.
        /// Probes A2.cpp f1-f9, A3.cpp f3-f9, fa, fb, lp3/tag.cpp pb1-pb4 against pt1-pt4</summary>
        long? cleartag(long k, (Val, (long, long)) a, long lo) {
            if (!a.Item1.Is<Tup>()) return null;
            long off = (long)a.Item1.As<Tup>()[1];
            if (next(range(k - 1, lo - 1, -1).Where(j => ins[j].mn == "call" || ins[j].ops.Count == 2 && ins[j].ops[0].k == "m" && soff(ins[j].ops[0], j) == off).Select(j => (long?)j), null) is not long s) return null;
            var x = ins[s];
            if (x.mn != "mov" || x.ops[1].k != "r" || rcfn.SAVED.Contains(x.ops[1].reg!)) return null;
            string r = x.ops[1].reg!;
            if (lastwrite(r, s, lo) is not long d || ins[d] is not { mn: "xor" } z || z.ops[1].k != "r" || z.ops[1].reg != z.ops[0].reg) return null;
            long wide = 0, n = fdiv(x.ops[1].w, 8); bool over = false;
            for (long j = d + 1; j < k; j++) {
                var y = ins[j];
                if (j > s && written(y).Contains(r)) { over = true; break; }
                if (!reads(y).Has(r)) continue;
                if (y.mn != "mov" || y.ops[0].k != "m" || y.ops[1].k != "r" || y.ops[1].reg != r || y.ops[0].@base == r || y.ops[0].index == r || y.ops[1].w == 16) return null;
                if (y.ops[1].w > 16) wide += 1;
            }
            if (!over && (r is "rcx" or "rdx" or "r8" or "r9")) return null;
            if (n == 1) return wide == 0 || wide == 1 && range(0, ins.Count).Count(zeroput) == 1 ? 0 : null;
            return wide == 1 && (n is 4 or 8) && !range(d + 1, k).Any(j => j != s && reads(ins[j]).Has(r)) && !range(0, ins.Count).Any(j => j != s && zeroput(j)) ? -n : null;
        }

        /// <summary>a zero of 4 or 8 bytes stored out of a scratch register. CmdIdentifyImmedCandidates 10067bc0 walks over the whole function: one more of them anywhere, on another way too,
        /// is the second user of the same constant, and a plain 0 stands in a register then</summary>
        bool zeroput(long j) {
            var x = ins[j];
            if (x.mn != "mov" || x.ops.Count != 2 || x.ops[0].k != "m" || x.ops[1].k != "r" || x.ops[1].w is not (32 or 64) || rcfn.SAVED.Contains(x.ops[1].reg!) || !blk.Has(j)) return false;
            string r = x.ops[1].reg!;
            return lastwrite(r, j, B0[blk[j]].start) is long d && ins[d] is { mn: "xor" } z && z.ops[1].k == "r" && z.ops[1].reg == z.ops[0].reg;
        }

        Set<long>? _fimm;
        /// <summary>is `mov dword [frame or global],0` at k the store of a float 0?  A float constant stored into a variable is `movss [v],const` up to GrgAvoidFpConstantLoads 1016ad10, which
        /// writes the constant into the instruction when two operands of the function use it; it never is a register candidate.  An integer 0 is one (CmdIdentifyImmedCandidates 10067bc0,
        /// used by two operands of 4 or 8 bytes in the whole function), and the allocator gives it a scratch register when no call lies between the stores, a saved one from four stores on
        /// (NColBenefitOfUsesInRange; probes fz/c.cpp s, t, u).  Constants that stayed in two such instructions are floats then.  Through a pointer both kinds are the same integer.
        /// Only inside an object whose address is taken or that is read as a whole: an argument on the stack keeps its type.  Probes fz/z.cpp a_, b_, e_.  Option fimm</summary>
        bool floatzero(long k) {
            if (_fimm is null) {
                _fimm = [];
                if (!on("fimm")) return false;
                Lst<long> Z = [], F = []; Lst<(long lo, long n)> objects = [];
                foreach (var b in fn.blocks)
                    for (long j = b.start; j < b.end; j++) {
                        var x = ins[j];
                        if (x.ops.Count == 0) continue;
                        if (x.ops.Count == 2 && x.ops[1].k == "m" && soff(x.ops[1], j) is long o && (x.mn == "lea" || x.ops[1].w >= 64)) objects.Add((o, x.mn == "lea" ? 64 : fdiv(x.ops[1].w, 8)));
                        if (x.mn != "mov" || x.ops[0].k != "m" || x.ops[1].k != "i" || x.ops[1].val != 0 || x.ops[0].w is not (32 or 64)) continue;
                        if (fn.eh is not null && fn.eh.cell is not null && fn.eh.cell.Has(j)) continue;
                        Z.Add(j);
                    }
                foreach (long j in Z) {
                    var d = ins[j].ops[0];
                    if (d.w != 32) continue;
                    if (d.@base == "rip" || soff(d, j) is long o && any(objects, q => q.lo <= o && o < q.lo + q.n)) F.Add(j);
                }
                if (F.Count < 2) return false;
                if (Z.Count >= 4 || !range(Z.Min(), Z.Max()).Any(j => ins[j].mn == "call")) _fimm = set(F);
            }
            return _fimm.Has(k);
        }

        // ---- truth values
        /// <summary>`return a == b;` of a bool function makes a 4-byte 0 / 1 (xor r,r in front of the comparison, so the operands
        /// of the comparison keep out of rax; a comparison with 0 uses that register), a comparison turned into a byte at once
        /// (`? true : false`, an assignment to a bool) does not</summary>
        // rcvar.py:362
        public void truth4() {
            truths = 0;
            if (!on("truth")) return;
            foreach (long i in order)
                foreach (var s in B[i].S)
                    if (s.kind == "ret" && s.e is not null && s.e.op == "bool" && s.e.T.n == 1 && s.e.a[0]!.op == "cmp" && wide4(s.k)) {
                        s.e = new N("cv", [new N("sel", [s.e.a[0], rclow.C(1, 4), rclow.C(0, 4)], (1, 4), s.e.x)], s.e.T);
                        truths += 1;
                    }
        }

        // rcvar.py:376
        public bool wide4(long k) {
            var b = B0[blk[k]];
            if (lastwrite("rax", min(k, b.end), b.start) is not long j || !ins[j].mn.StartsWith("set")) return false;
            if (next(range(j - 1, b.start - 1, -1).Where(q => ins[q].mn is "cmp" or "test" || ins[q].mn.StartsWith("comis", "ucomis")).Select(q => (long?)q), null) is not long c) return false;
            var x = ins[c];
            var R = reads(x);
            if (R.Has("rax")) {
                var y = lastwrite("rax", c, b.start) is long d ? ins[d] : null;
                return y is not null && y.mn == "xor" && x.mn == "cmp" && x.ops[0].k == "m" && x.ops[1].k == "r" &&
                    x.ops[1].reg == "rax" && y.ops[1].k == "r" && y.ops[1].reg == "rax" && x.ops[0].@base != "rax";
            }
            foreach (string r in R & rcvar.LOW) {
                if (lastwrite(r, c, b.start) is long d) {
                    var y = ins[d];
                    if (y.mn is "mov" or "movzx" or "movsx" or "movsxd" or "lea" && (y.ops[1].k == "m" || y.ops[1].k == "r" && y.ops[1].reg == "rax") &&
                            !any(range(d, c), q => written(ins[q]).Contains("rax") || reads(ins[q]).Has("rax") && q > d)) return true;
                } else if (Py.on(b.pred)) {
                    var Q = list(b.pred.Select(p => (B0[p], lastwrite(r, B0[p].end, B0[p].start))));
                    if (all(Q, t => t.Item2 is long q && ins[q].mn == "mov" && ins[q].ops[1].k == "r" && ins[q].ops[1].reg == "rax")) return true;
                }
            }
            return false;
        }
    }
}
