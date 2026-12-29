/// <summary>the lifter, places that are read again although their value was known: which pointer they were reached through, and which variable was
/// stored there.  The value of a place is known behind a load or store of it until something kills it (GoptCommonSubExpression 101565b0,
/// GoptFindCopyValue 1005b2e0); what kills it is decided by the alias number of the access (GetDerefIndex 100d3340, ItfPasInterf 100de4f0)
/// and by the variables its expression depends on (HshAddToKillList 1015dcf0)</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>places that got a pointer of their own (`ownptr`), and uses of a stored variable written as the place (`linked`)</summary>
        public long owns, links, places, pairs;

        /// <summary>one access `[w + d]` through the variable w alone</summary>
        sealed record Spot(long i, long j, St s, N n, bool st) {
            public (long, long, bool) key => (n.mem.d, n.T.n, n.T.c == 5);
        }

        /// <summary>the accesses through one variable, by variable, in the order of the blocks</summary>
        Dict<long, Lst<Spot>> spots() {
            Dict<long, Lst<Spot>> R = new();
            foreach (long i in order)
                foreach (var (j, s) in enumerate(B[i].S))
                    foreach (var n in s.nodes())
                        if (n.op == "m" && n.a[0] is { op: "r" } r && n.a[1] is null && !Py.on(n.mem.va) && n.mem.so is null)
                            R.SetDefault(r.i, () => []).Add(new(i, j, s, n, s.kind == "store" && ReferenceEquals(n, s.dn)));
            return R;
        }

        /// <summary>statements in front of which the value of the place of `L` (all its accesses) is still known when every access through w has the
        /// one alias number of w.  It is known by an entry of the table: the load itself, made by every load of the place and ended by every
        /// store there, or the copy `place = v`, made by the stores of v and ended by another store and by an assignment to v.  On a join the SAME
        /// entry has to come from every side (GdfCalcAvail 100d5210).  An assignment to w, a call and a store that may overlap the place
        /// end all of them; `more` = statements that do so as well</summary>
        Set<(long, long)> known2(long w, Lst<Spot> L, Set<Id> more) {
            var m = L[0].n;
            var S = L.Where(x => x.st).Select(x => x.s).ToLst();
            var here = ids(S);
            var kill = more | ids(sts().Where(x => !here.Has(new(x)) && (x.kind == "def" && x.dw == w || x.kind == "store" && alias(x.dn, m) ||
                x.e is not null && effect(x.e))));
            var ok = holds(ids(L.Where(x => !x.st).Select(x => x.s)) - here - kill, kill | here);
            Set<string> seen = [];
            foreach (var s in S) {
                string v = s.e!.op is "r" or "c" ? repr(s.e) : $"{s.k}";
                // behind `add [m], x` the value is only in memory (GoptRehashDst 100a6410, lines 240-259, mark 0xe; probes rmw.cpp k1 .. k3, k6)
                if (s.x == "vol" || seen.Has(v) || !ins[s.k].mn.StartsWith("mov") && ins[s.k].ops.Count > 0 && ins[s.k].ops[0].k == "m" && !ins[s.k].mn.StartsWith("set")) continue;
                seen.Add(v);
                var gen = ids(S.Where(x => s.e.op is "r" or "c" ? repr(x.e) == v : x == s));
                ok |= holds(gen, kill | here - gen | (s.e.op == "r" ? ids(dfnof(s.e.i).Select(d => d.Item3)) : []));
            }
            return ok;
        }

        /// <summary>the instructions of the block of the statement s that load the place m</summary>
        Lst<long> loading(St s, N m) {
            var b = next(fn.blocks.Where(b => b.start <= s.k && s.k < b.end).Select(b => b), null!);
            return b is null ? [] : range(b.start, b.end).Where(z => any(enumerate(ins[z].ops), t => t.x.k == "m" && (t.i > 0 || !(ins[z].mn.StartsWith("mov") || ins[z].mn.StartsWith("set") || ins[z].mn is "lea" or "pop")) &&
                Py.on(t.x.@base) && !Py.on(t.x.index) && t.x.disp == m.mem.d && t.x.w == 8 * m.T.n)).ToLst();
        }

        /// <summary>reads that a rule here wrote into the text; the machine code holds the value in a register</summary>
        readonly Set<Id> readback = [];

        /// <summary>places whose second load `linked` has explained</summary>
        readonly Set<string> told = [];

        /// <summary>is the load x an instruction of its own (not a value in a register that the text writes as the place)?</summary>
        bool real(Spot x, Lst<Spot> L) {
            if (readback.Contains(new(x.n))) return false;
            var Z = loading(x.s, x.n);
            if (Z.Count == 0 || Z.Count < L.Count(y => !y.st && loading(y.s, y.n).SequenceEqual(Z))) return false;
            // two forms show nothing, the plain text gives them as well (probe ev1.cpp p2, p6): `test [m], imm`, where the first value was destroyed
            // by its own `and`, and `cmov r, [m]`, the operands of a conditional value are loaded for themselves.  `and [m], x` does show something:
            // with a known value it becomes a constant or a plain store (probe rmw2.cpp r1, r3 .. r7 against r2)
            return !all(Z.Where(z => z <= x.s.k).Reverse().Take(1), z => ins[z].mn.StartsWith("cmov") || ins[z].mn == "test");
        }

        /// <summary>did the load x stand in front of a store through its own base w that the text now has in front of it?  Then the scheduler (or the
        /// source) took it over that store, and the two have one base number (DagChkMemrefDefs 100e1450, ItfPasInterf 100de4f0): x is read
        /// through w itself</summary>
        bool passed(long w, Spot x) {
            if (readback.Contains(new(x.n))) return false;
            long z = next(loading(x.s, x.n).Where(z => z <= x.s.k).Reverse(), -1);
            return z >= 0 && any(B[x.i].S.Cut(0, x.j), u => u.kind == "store" && u.k > z && u.dn.op == "m" && u.dn.a[0] is { op: "r" } r && r.i == w && u.dn.a[1] is null && !overlap(u.dn, x.n));
        }

        /// <summary>A place `[w + d]` is loaded again although its value is known, and all that stands between the two accesses are stores through w to other
        /// offsets.  Two accesses through one variable have one base number and these stores leave the place alone (ItfPasInterf 100de4f0, lines
        /// 53-72).  A variable of its own, `q = w + d` (the `this` of a member function on a member that uses it more than once: used once, the argument stands in its place, probe ds10.cpp m_g, m_h
        /// against m_this2; a reference to a member; also with d = 0 when
        /// it is the address of a member), gets a new alias number (GetDerefIndex 100d3340, lines 106-125): every store through w may hit it, and
        /// it is loaded again.  So the place is reached through such a variable (default), or one of the stores in between is (`own` = "more": when
        /// that explains more of the loads, "store": also when it explains as many)</summary>
        public void ownptr() {
            owns = 0;
            if (fn.eh is not null || opts.Get("own") == "0") return;
            scan();
            foreach (long w in spots().Keys.ToLst()) {
                if (dfnof(w).Count + (pweb.Contains(w) ? 1 : 0) != 1) continue;
                for (long turn = 0; turn < 12; turn++) {
                    var A = spots().Get(w, []);
                    Lst<(Spot x, Set<Id> S)> X = [];                                       // loads made again, each with the stores between
                    foreach (var key in A.Where(x => !x.st).Select(x => x.key).Distinct().ToLst()) {
                        var L = A.Where(x => x.key == key).ToLst();
                        var near = A.Where(x => x.st && !overlap(x.n, L[0].n)).Select(x => x.s).ToLst();
                        if (L.Count < 2 || any(L, x => x.s.x == "vol") || near.Count == 0 || opts.Get("own") == "int" && (key.Item3 || key.Item2 == 16)) continue;
                        var ok = known2(w, L, []);
                        var again = L.Where(x => !x.st && ok.Has((x.i, x.j))).ToLst();
                        if (again.Count == 0) continue;
                        var quiet = known2(w, L, ids(near));
                        again = again.Where(x => !quiet.Has((x.i, x.j)) && real(x, L)).ToLst();
                        if (again.Count == 0) continue;
                        var T = near.Select(s => (s, k: known2(w, L, ids([s])))).ToLst();
                        foreach (var x in again) X.Add((x, ids(T.Where(t => !t.k.Has((x.i, x.j))).Select(t => t.s))));
                    }
                    if (X.Count == 0) break;
                    var P = X.Select(x => x.x.key).Distinct().Select(k => (k, n: X.Count(x => x.x.key == k))).MaxBy(x => x.n);
                    var St_ = A.Where(x => x.st && X.Exists(y => y.S.Has(new(x.s)))).Select(x => (x, n: X.Count(y => y.S.Has(new(x.s))))).ToLst();
                    var T_ = St_.Count > 0 ? St_.Last(x => x.n == St_.Max(y => y.n)) : default;
                    if (St_.Count > 0 && (opts.Get("own") == "more" && T_.n > P.n || opts.Get("own") == "store" && T_.n >= P.n)) {
                        reached(w, [T_.x]);
                        continue;
                    }
                    var M = A.Where(x => x.key == P.k).ToLst();
                    reached(w, M.Where(x => x.st || !X.Exists(y => y.x == x) || !passed(w, x)).ToLst());
                }
            }
        }

        /// <summary>`mov [S],a; jmp J` and `mov [S],b; J: lea r,[S]; mov r,[r]`: a cell written on each way and read through its address.  With one variable behind the address the load
        /// takes the value (GoptCopyPropagation 1005aca0) and no cell is left; with a variable for each way the pointer has two values, the variables stay in the frame, never live
        /// together get one cell (StackPack colorElemental 10052ec0), and the two `lea`, equal by then, are joined in J (FgDoLateFlowOpts 100b3550, FgTryTailMerge 100b6d60).
        /// The source: `cond ? T(a) : T(b)` with T a class, the result copied (std::map::find).  Option armc; probes A5.cpp find, find1, find2, f3 against f1, f2, f5, f6</summary>
        public void armcells() {
            armcell = 0;
            if (opts.Get("armc") == "0") return;
            scan();
            foreach (var J in order.Where(B0.Has).Select(i => B0[i]).ToLst())
                for (long k = J.start; k < J.end; k++) {
                    var x = ins[k];
                    if (x.mn != "lea" || x.ops[1].k != "m" || Py.on(x.ops[1].index) || soff(x.ops[1], k) is not long o) continue;
                    string r = x.ops[0].reg!;
                    if (next(range(k + 1, J.end).Where(j => reads(ins[j]).Has(r) || written(ins[j]).Contains(r)).Select(j => (long?)j), null) is not long l) continue;
                    var y = ins[l];
                    if (y.mn is not ("mov" or "movss" or "movsd") || y.ops[0].k != "r" || y.ops[1].k != "m" || y.ops[1].@base != r || Py.on(y.ops[1].index) || y.ops[1].disp != 0) continue;
                    if (range(l + 1, J.end).Select(j => ins[j]).TakeWhile(z => !written(z).Contains(r)).Any(z => reads(z).Has(r)) && y.ops[0].reg != r) continue;
                    foreach (var (w, D) in dfn.Items.ToLst()) {
                        if (D.Count < 2 || pweb.Contains(w) || size[w] != fdiv(y.ops[1].w, 8) || !D.All(d => d.Item3.k >= 0 && d.Item3.k < ins.Count && ins[d.Item3.k] is { ops: { Count: 2 } } z &&
                            z.mn.StartsWith("mov") && z.ops[0].k == "m" && soff(z.ops[0], d.Item3.k) == o) || D.Select(d => d.Item1).Distinct().Count() != D.Count) continue;
                        if (useof(w) is not { Count: 1 } U || U[0].Item1 != J.idx) continue;
                        long n = size[w], at = max(objs.Keys.Where(q => q >= APART).Append(APART)), q = @new((1, 8));
                        foreach (var d in D) {
                            at += 32;
                            (objs[at], acc[at], lies[at]) = (n, acc.Get(o, []), o);
                            var s = d.Item3; var S = B[d.Item1].S; var T = U[0].Item4.T;
                            S.Insert(S.Index(s) + 1, new St("def", q, new N("sa", null, (1, 8), at), s.k));
                            (s.kind, s.d) = ("store", Val.Of(new N("m", [null, null], T, new Mem(1, 0, null, at))));
                        }
                        U[0].Item4.set(new N("m", [new N("r", null, (1, 8), q), null], U[0].Item4.T, new Mem(1, 0, null, null)));
                        armcell += 1;
                        scan();
                        break;
                    }
                }
        }
        /// <summary>how often `armcells` found a place read through its address</summary>
        public long armcell;

        /// <summary>A place is loaded twice although only an assignment to a variable v stands between the two loads, and v is stored there later.  When v is
        /// stored in a place and the place is read again behind that store, the read becomes v and v is linked to the access (GoptCopyPropagation
        /// 1005aca0, lines 207-221: HshAddToKillList 1015dcf0).  From then on every assignment to v ends what is known about the place, the one in
        /// front of the store as well.  So the uses of v behind the store were reads of the place</summary>
        public void linked() {
            links = 0;
            if (fn.eh is not null || opts.Get("link") == "0") return;
            scan();
            foreach (var (w, A) in spots().Items) {
                if (dfnof(w).Count + (pweb.Contains(w) ? 1 : 0) != 1) continue;
                foreach (var key in A.Where(x => x.st && x.s.x != "vol" && x.s.e!.op == "r").Select(x => x.key).Distinct().ToLst()) {
                    var L = A.Where(x => x.key == key).ToLst();
                    if (L.Count(x => !x.st) < 2) continue;
                    var ok = known2(w, L, []);
                    var again = L.Where(x => !x.st && ok.Has((x.i, x.j)) && real(x, L)).ToLst();
                    if (again.Count == 0) continue;
                    foreach (var y in L.Where(x => x.st && x.s.e!.op == "r")) {
                        long v = y.s.e!.i;
                        if (y.s.e.T.n != size[v] || pweb.Contains(v)) continue;
                        var D = ids(dfnof(v).Select(d => d.Item3));
                        var quiet = known2(w, L, D);
                        if (all(again, x => quiet.Has((x.i, x.j)))) continue;
                        var m = y.n;
                        var still = holds([new(y.s)], D | ids(sts().Where(x => x != y.s && (x.kind == "def" && x.dw == w || x.kind == "store" && alias(x.dn, m) || x.e is not null && effect(x.e)))));
                        var U = use.Get(v, []).Where(u => still.Has((u.Item1, u.Item2)) && u.Item4.T.n == m.T.n).ToLst();
                        if (U.Count == 0) continue;
                        foreach (var (_, _, _, n) in U) {
                            long c = n.T.c;
                            n.set(m.copy());
                            if (c is 1 or 2 or 5) n.T = (c, n.T.n);
                        }
                        links += 1;
                        told.Add($"{w} {key}");
                        scan();
                        break;
                    }
                }
            }
        }

        /// <summary>A place `[w + d]` is loaded again although nothing at all between the two loads ends its value: the two were different expressions
        /// for the table of values (HshFindEntry 100a1f20 compares the operands by name), and registers and addressing modes hide it.
        ///  - a pointer to the object around the place, `q = &w->part; q->n` beside `w->part.n`: (w + d0) + n and w + (d0 + n).  Only with two uses
        ///    of q: a variable read once goes into its use (GoptSingleUseCopyProp) and the sums become one (probes nm3.cpp n1, n2 against
        ///    n3 .. n7).  Not with d0 = 0 (the addition folds) and not with d0 = the place itself (nm2.cpp m7)
        ///  - the pointer was read twice from its place, `w = E; .. E->n`: in sweep 1 the second load of E still stands in the list and ends the
        ///    known copy `w = value of E`; when it goes in sweep 3 no variable takes a temporary's place any more (GoptCanCopyValue
        ///    1010f280, lines 98-143, +0xde5b).  Everything computed from the two names is computed twice (probes nm1.cpp g1 .. g5, g8, g9
        ///    against the plain copy g6; as2.cpp d2)
        /// `twin`: "0" = off, "part" / "read" = one of the two forms, "all" = floating point and vector places too (there the register allocator loads
        /// a value again by itself: 0x14093fdd0, 0x140935df0)</summary>
        public void twins() {
            pairs = 0;
            var how = opts.Get("twin");
            if (fn.eh is not null || how == "0") return;
            scan();
            foreach (long w in spots().Keys.ToLst()) {
                if (dfnof(w).Count + (pweb.Contains(w) ? 1 : 0) != 1) continue;
                for (long turn = 0; turn < 4; turn++) {
                    var A = spots().Get(w, []);
                    Lst<Spot> X = [];
                    foreach (var key in A.Where(x => !x.st).Select(x => x.key).Distinct().ToLst()) {
                        var L = A.Where(x => x.key == key).ToLst();
                        if (L.Count < 2 || told.Contains($"{w} {key}") || any(L, x => x.s.x == "vol") || how != "all" && (key.Item3 || key.Item2 == 16)) continue;
                        var ok = known2(w, L, []);
                        X.AddRange(L.Where(x => !x.st && ok.Has((x.i, x.j)) && real(x, L)));
                    }
                    if (X.Count == 0) break;
                    var (_, dom) = loops(order.ToDict(i => i, i => goes(i)));
                    var x0 = X.MinBy(x => (order.IndexOf(x.i), x.j))!;
                    bool behind(long i, long j) => i == x0.i ? j >= x0.j : dom[i].Has(x0.i);
                    var two = A.Where(x => behind(x.i, x.j)).ToLst();
                    var one = A.Where(x => !behind(x.i, x.j)).ToLst();
                    // a value taken over from in front belongs to the first name
                    two = two.Where(x => x.st || X.Contains(x) || !one.Exists(y => y.key == x.key) || X.Exists(y => y.key == x.key)).ToLst();
                    if (how != "read" && (pointer(w, two, X, opts.Get("own1") != "0") || pointer(w, one, X, opts.Get("own1") != "0") || opts.Get("own1") != "0" && (pointer(w, two, X, false) || pointer(w, one, X, false)))) continue;
                    if (how == "part" || !again(w, behind)) break;
                }
            }
        }

        /// <summary>`inc [w+80]; mov r,[w+24]; test r,r; jcc`: Schedule 100bf7e0 takes the load, the head of the longest chain of the block, in front of a store that cannot meet it, and two accesses through one variable at other offsets cannot
        /// (ItfPasInterf 100de4f0).  It stands behind, so it went through a variable of its own: the pointer to the container around the place (`w->list.begin()`), whose first member, a pointer, is read behind it.  Option own2: "0" off</summary>
        void waited() {
            if (fn.eh is not null || opts.Get("own2") == "0") return; scan();
            foreach (long w in spots().Keys.ToLst()) {
                if (dfnof(w).Count + (pweb.Contains(w) ? 1 : 0) != 1) continue;
                for (long turn = 0; turn < 4; turn++) {
                    var A = spots().Get(w, []); bool hit = false; var (LP, dom) = loops(order.ToDict(i => i, i => goes(i)));
                    foreach (var x in A.Where(x => !x.st && x.n.mem.d >= 24 && x.s.x != "vol")) {
                        long z = next(loading(x.s, x.n).Where(z => z <= x.s.k).Reverse(), -1); if (z < 1 || !blk.Has(z) || blk.Opt(z - 1) != blk.Opt(z)) continue; var y = ins[z]; var u = ins[z - 1];
                        if (!y.mn.StartsWith("mov") || y.ops[0].k != "r" || u.ops.Count == 0 || u.ops[0].k != "m" || u.mn is "cmp" or "test" or "lea" || u.ops[0].@base != y.ops[1].@base || u.ops[0].index is not null || !A.Any(q => q.st && q.n.mem.d == u.ops[0].disp && !overlap(q.n, x.n))) continue;
                        // a store whose place the block reads or writes again (`and [m],a .. or [m],b`) heads a chain of its own (SchAddToReadyList 100e5ea0): it stands in front anyway and says nothing
                        var put = A.First(q => q.st && q.n.mem.d == u.ops[0].disp && !overlap(q.n, x.n)).n; if (A.Any(q => q.i == x.i && q.s.k > z && overlap(q.n, put))) continue;
                        string r = y.ops[0].reg!; long e = B0[blk[z]].end; if (ins[e - 1].mn[0] != 'j' || ins[e - 1].mn == "jmp") continue; long k = z + 1; while (k < e && !(ins[k].mn is "test" or "cmp") && !written(ins[k]).Contains(r)) k++;
                        if (k >= e || ins[k].mn is not ("test" or "cmp") || !reads(ins[k]).Has(r)) continue;
                        bool behind(Spot q) => q.i == x.i ? q.j >= x.j : dom[q.i].Has(x.i); long d = x.n.mem.d; var L = A.Where(behind).ToLst();
                        var M = L.Where(q => !q.st && q.n.mem.d >= d - 16 && q.n.mem.d < d && q.n.T.n == 8 && q.n.mem.d % 8 == 0).ToLst(); if (M.Count == 0) continue; long at = M.Min(q => q.n.mem.d); if (at <= 0) continue;
                        // the accesses beside it, not the ones in loops further down (another call); a value taken over in a register goes along
                        reached(w, L.Where(q => q.n.mem.d >= at && q.n.mem.d <= at + 16 && (LP.Values.All(l => l.Has(q.i) == l.Has(x.i)) || !q.st && !real(q, A.Where(z => z.key == q.key).ToLst()))).ToLst(), at); owns -= 1; pairs += 1; hit = true; break;
                    }
                    if (!hit) break;
                }
            }
        }

        /// <summary>the accesses L through a pointer to the object around the places that are loaded again; false when there is no such pointer</summary>
        bool pointer(long w, Lst<Spot> L, Lst<Spot> X, bool near) {
            if (L.Count < 2) return false;
            var twice = X.Where(x => !near || L.Contains(x)).Select(x => x.n.mem.d).ToSet();
            if (!L.Exists(x => twice.Contains(x.n.mem.d))) return false;
            long lo = L.Min(x => x.n.mem.d), first = twice.Min();
            // a container of the class: its first member is a pointer, the number of elements stands behind it (up to 16 bytes away); its accesses go through the pointer, the others stay
            if (near && first - 16 > 0) {
                var M = L.Where(x => x.n.mem.d >= first - 16 && x.n.mem.d < first && x.n.T.n == 8 && x.n.mem.d % 8 == 0).ToLst();
                if (M.Count > 0) { long at = M.Min(x => x.n.mem.d); if (!twice.Contains(at)) { reached(w, L.Where(x => x.n.mem.d >= at && x.n.mem.d <= at + 16 && (x.st || X.Contains(x) || !twice.Contains(x.n.mem.d) || !real(x, L.Where(z => z.key == x.key).ToLst()))).ToLst(), at); owns -= 1; pairs += 1; return true; } }
            }
            var d0 = new Lst<long> { lo, first - 8, first - 4 }.Where(d => d > 0 && !twice.Contains(d) && d < first).ToLst();
            if (d0.Count == 0) return false;
            reached(w, L, d0[0]);
            owns -= 1; pairs += 1;
            return true;
        }

        /// <summary>the uses of w behind the second load read the pointer from its place once more</summary>
        bool again(long w, Func<long, long, bool> behind) {
            if (dfnof(w).Count != 1) return false;
            var (i, j, s) = dfnof(w)[0];
            if (s.kind != "def" || s.x == "vol" || s.e is not { op: "m" } e || use.Get(w, []).Count < 3) return false;
            var U = use[w].Where(u => behind(u.Item1, u.Item2)).ToLst();
            if (U.Count == 0 || U.Count == use[w].Count) return false;
            long v = @new((2, 8));
            foreach (var u in U) u.Item4.set(new N("r", [], u.Item4.T, v));
            B[i].S.Insert(j + 1, new St("def", v, e.copy(), s.k));
            pairs += 1;
            scan();
            return true;
        }

        /// <summary>`[w + d] = v; .. [w + d] = f(v)` with nothing reading the place in between: the first store would be dead (GdfRemoveDeadStores 1009ea20;
        /// GdfInstrLiveDead 100a0490, lines 95-135: the place is written again and no use between the two may meet it, ItfUseInRange 1016da30).
        /// It is still there, and the second value is made from the first: the place was read through a pointer VARIABLE, `q = w + d; *q = f(*q)`.  [q] and [w + d] are two access entries, so the optimizer
        /// never knows the value at [q]: the read, and with it the first store, stand behind the third sweep as well (record `avail` of ds7.cpp).  Up to 8 bytes the peepholes put that right: PpSsaIndirLoad
        /// 10073630 reads the stored register, PpSsaDeadStores 1007cec0 takes the first store out.  For 16 bytes MscCanResizeRegisterToSize 10074e50 says no (an xmm register serves 4 and 8), the load stays
        /// there and keeps the store; only MscClean 1013fa90, behind the allocation, reads the register.  So only a 16-byte value shows this form (probes ds9.cpp: w_q, w_g, w_i, w_d two stores; ds6.cpp q_mul,
        /// ds8.cpp i_q, f_q, d_q one).  An expanded member function shows nothing: sweep 1 writes the address for its `this`, and the access takes over the number of
        /// the store that is known there (GoptOptimizeInstr 1005a7a0, lines 100-284; ds9.cpp w_mem, w_gmem one store).  Not at d = 0: the addition folds in sweep 1, [q]
        /// becomes [w] (GoptCopyPropagation 1005aca0) and the first store goes (probes ds1.cpp z8, ds2.cpp w0, ds9.cpp w_q0).  A vector read with another type than it was stored with
        /// needs no pointer: `*(__m128*)P = v; *(__m128i*)P = f(*(__m128i*)P)` (probes ds4.cpp y1, y4, y7 against y5, ya with one type, y3, y8 without the read)</summary>
        public void onplace() {
            places = 0;
            if (fn.eh is not null || opts.Get("onpl") == "0") return;
            scan();
            foreach (long i in order) {
                var S = B[i].S;
                for (long p = 0; p < S.Count; p++) {
                    var s = S[p];
                    if (s.kind != "store" || s.x == "vol" || s.dn.op != "m" || s.dn.a[0] is not { op: "r" } r || s.dn.a[1] is not null || Py.on(s.dn.mem.va) || s.dn.mem.so is not null ||
                        s.e!.op != "r") continue;
                    long v = s.e.i;
                    for (long q = p + 1; q < S.Count; q++) {
                        var t = S[q];
                        if (t.kind is not ("store" or "def") || t.x == "vol" || t.e is not null && effect(t.e) || t.kind == "def" && (t.dw == r.i || t.dw == v) ||
                            any(t.e!.walk(), n => n.op == "m" && alias(s.dn, n)) || t.kind == "store" && t.dn.op != "m") break;
                        if (t.kind != "store" || repr(t.dn.a) != repr(s.dn.a) || t.dn.x != s.dn.x || t.dn.T.n != s.dn.T.n) continue;
                        var U = t.e!.walk().Where(n => n.op == "r" && n.i == v && n.T.n == s.dn.T.n).ToLst();
                        if (U.Count == 0) break;
                        // a vector stored as one type and read as another one cannot be taken over from the store (GoptCanCopyValue, lines 245-257)
                        bool other = s.dn.T.n == 16 && all(U, u => any(t.e!.walk(), n => n.op == "in" && n.a.Any(y => ReferenceEquals(y, u)) && n.T.n == 16 && n.T.c != s.dn.T.c &&
                            !str(n.x).StartsWith("cvt")));
                        if (!other && (s.dn.T.n != 16 || s.dn.mem.d == 0 || dfnof(r.i).Count + (pweb.Contains(r.i) ? 1 : 0) != 1)) break;
                        var m = s.dn.copy();
                        foreach (var n in U) {
                            var T = n.T;
                            n.set(m.copy());
                            n.T = T.c != 0 ? T : new(s.e.T.c, T.n);
                            readback.Add(new(n));
                        }
                        scan();
                        if (!other) reached(r.i, spots().Get(r.i, []).Where(x => x.s == t && x.n.x == m.x && x.n.T.n == m.T.n).ToLst());
                        places += 1;
                        break;
                    }
                }
            }
        }

        /// <summary>the accesses L of one place `[w + d]` go through a new variable, set in front of the first of them</summary>
        void reached(long w, Lst<Spot> L, long? from = null) {
            var (_, dom) = loops(order.ToDict(i => i, i => goes(i)));
            var use = set(L.Select(x => x.i));
            var top = order.Where(i => all(use, u => dom[u].Has(i))).MaxBy(i => dom[i].Count);
            long at = use.Has(top) ? L.Where(x => x.i == top).Min(x => x.j) : B[top].S.Count, d = from ?? L[0].n.mem.d;
            if (!use.Has(top) && at > 0 && B[top].S[-1].kind is "br" or "sw" or "ret") at -= 1;
            long q = @new((2, 8));
            var s = new St("def", q, new N("b", [new N("r", [], (0, 8), w), C(d, 8)], (0, 8), ADD), at < B[top].S.Count ? B[top].S[at].k : L[0].s.k);
            foreach (var x in L) {
                x.n.a = [new N("r", [], (0, 8), q), null];
                x.n.x = new Mem(0, from is null ? 0 : x.n.mem.d - d, x.n.mem.va, null);
            }
            B[top].S.Insert(at, s);
            owns += 1;
            scan();
        }
    }
}
