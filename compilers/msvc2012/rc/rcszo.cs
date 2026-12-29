using static rclow;
/// <summary>rcszo: the way back from SizeOpt 10143160, which runs after the optimizer and makes compares and masks narrower.
///
/// A compare of 4 or 8 bytes becomes a compare of 1 byte when both sides have at most 8 significant bits and the relation
/// is unsigned or an equality, or fewer than 8 and any relation (SzoResizeCmp 10142bc0; what is known to be zero:
/// SzoInstrHiZero 10143670, SzoLeafHiZero 10142fc0).  Only the compare changes: the mask before it stays an operation of 4 bytes,
/// except when the constant is a power of two other than the mask (SmdResizeWorthIt 10142330).  A mask written in 1 byte in the
/// source would have been 1 byte wide in the code, and so would the load it reads.</summary>
public static partial class rcszo {
    public const long AND = 0x531, OR = 0x532, SHR = 0x537;
}
public static partial class rclow {
    // rcszo.py:13
    public partial class Lift {
        public long szos, argn, u2s;

        /// <summary>the only definition of a variable, or None</summary>
        // rcszo.py:14
        public rclow.St? one(Val w) {
            var D = rcvar.at(dfn, w) ?? [];
            return D.Count == 1 && !rcvar.isin(w, pweb) && D[0].Item3.d == w ? D[0].Item3 : null;
        }

        /// <summary>number of low bits that can be other than zero, as the compiler finds it</summary>
        // rcszo.py:19
        public long bitsof(rclow.N n, long deep = 4) {
            long full = 8 * (n.T.n != 0 ? n.T.n : 8);
            if (n.T.c == 5 || deep < 0) return full;
            if (n.op == "c") return full >= 128 && (Int)n.x < 0 ? full : bitlen((Int)n.x & Py.mask(full));
            if (n.op == "r") {
                var s = one(n.x);
                return s is not null && s.e is not null && s.e.T.c != 5 && s.e.T.n != 0 ? min(full, bitsof(s.e, deep - 1)) : full;
            }
            if (n.op == "cv" && n.a[0]!.T.c != 5 && n.a[0]!.T.n != 0) {
                var a = n.a[0]!;
                long k = bitsof(a, deep);
                if (n.T.n <= a.T.n) return min(full, k);
                return n.T.c == 2 || k < 8 * a.T.n ? k : full;
            }
            if (n.op == "b" && n.x == rcszo.AND) return min(bitsof(n.a[0]!, deep), bitsof(n.a[1]!, deep));
            if (n.op == "b" && n.x == rcszo.OR) return max(bitsof(n.a[0]!, deep), bitsof(n.a[1]!, deep));
            if (n.op == "b" && n.x == rcszo.SHR && n.a[1]!.op == "c" && (Int)n.a[1]!.x >= 0) {
                long k = bitsof(n.a[0]!, deep);
                return k < full || n.T.c == 2 ? (long)max((Int)0, k - (Int)n.a[1]!.x) : full;
            }
            return full;
        }

        /// <summary>compares of 1 or 2 bytes whose left side is made by an operation of 4 or 8 bytes with a clean upper part</summary>
        // rcszo.py:44
        public void szo() {
            szos = 0;
            unsigned2();
            if (!on("szo")) return;
            scan();
            foreach (long i in order)
                foreach (var s in B[i].S)
                    foreach (var n in list(s.nodes()))
                        if (n.op == "cmp" && n.T.n is 1 or 2 && n.T.c != 5) szocmp(n);
        }

        // rcszo.py:57
        public void szocmp(rclow.N n) {
            var (a, c) = (n.a[0]!, n.a[1]!);
            var (w, signed) = (n.T.n, n.T.c == 1);
            long lim = 8 * w - (signed ? 1 : 0);

            // the operand as it was before the compare was narrowed
            rclow.N? big(rclow.N x) {
                if (x.op == "cv" && x.T.c != 5 && x.a[0]!.T.c != 5 && x.a[0]!.T.n is 4 or 8 && x.T.n == w) return x.a[0];
                return null;
            }

            // is it made by an operation (and not only a value read again)?
            bool made(rclow.N x, long deep = 3) {
                if (x.op == "r") {
                    var s = one(x.x);
                    return s is not null && deep > 0 && s.e is not null && made(s.e, deep - 1);
                }
                return x.op == "b" && (x.x == rcszo.AND || x.x == rcszo.OR || x.x == rcszo.SHR);
            }
            var A = big(a);
            if (A is not null && made(A) && bitsof(A) <= lim) {
                long m = A.T.n;
                if (c.op == "c") {
                    Int K = (Int)c.x & Py.mask(8 * w);
                    if (bitlen(K) > lim) return;
                    n.a = [A, rclow.C(K, m)];
                } else {
                    var D = big(c);
                    if (D is null || D.T.n != m || bitsof(D) > lim) return;
                    n.a = [A, D];
                }
                (n.T, szos) = ((n.T.c, m), szos + 1);
                return;
            }
            // the mask was narrowed as well: the constant is a power of two and not the mask, the load still has 4 bytes
            if (a.op == "b" && a.x == rcszo.AND && a.T.n == 1 && w == 1 && a.a[1]!.op == "c" && c.op == "c" && 0 < (Int)c.x &&
                    ((Int)c.x & (Int)c.x - 1) == 0 && (Int)c.x != ((Int)a.a[1]!.x & 255) && ((Int)a.a[1]!.x & 255) < 0x80 && a.a[0]!.op == "cv" &&
                    a.a[0]!.a[0]!.op == "m" && a.a[0]!.a[0]!.T.n == 4 && a.a[0]!.a[0]!.T.c != 5) {
                n.a = [rclow.B(rcszo.AND, a.a[0]!.a[0]!, rclow.C((Int)a.a[1]!.x & 255, 4), 4, a.T.c), rclow.C((Int)c.x, 4)];
                (n.T, szos) = ((n.T.c, 4), szos + 1);
            }
        }

        // ---- the order in which arguments are set up
        /// <summary>the instructions that set the arguments of the call at kc, and for each whether it belongs to the first or the second part of the set-up.  A function with exception states is never scheduled
        /// (dop2_PreEncode 10092050), so its bytes stand in the order of the list: first the arguments that had to be calculated, then LoProcessArgs (reading notes 13.51) moves them to their places from the last one to the
        /// first, and what is a plain variable, a constant, the address of a variable or a plain place in memory is read only there.  'B' = certainly the second part, 'A' = certainly the first, '?' = cannot be told</summary>
        Dictionary<int, (long k, char part)> setup(long kc) {
            var R = new Dictionary<int, (long, char)>(); if (fn.eh is null || kc < 0 || kc >= ins.Count || ins[kc].mn is not ("call" or "jmp")) return R;
            string[] regs = ["rcx", "rdx", "r8", "r9"]; var b = B0[blk[kc]];
            for (long k = kc - 1; k >= b.start; k--) {
                var x = ins[k]; if (x.mn is "call" or "nop" || x.mn!.StartsWith("j", StringComparison.Ordinal)) break;
                if (x.ops.Count == 0) continue; var o = x.ops[0];
                if (o.k == "m" && x.mn == "mov" && o.@base == "rsp" && o.index is null && o.disp >= 0x20 && (o.disp & 7) == 0) { R.TryAdd(4 + (int)((o.disp - 0x20) >> 3), (k, 'B')); continue; }
                if (o.k != "r" || Array.IndexOf(regs, o.reg) is not (>= 0 and var j) || R.ContainsKey(j)) continue;
                var y = x.ops.Count > 1 ? x.ops[1] : null;
                char part = x.mn == "mov" && y!.k == "i" || x.mn == "xor" && y!.k == "r" && y.reg == o.reg || x.mn == "or" && y!.k == "i" && y.val == -1 || x.mn == "lea" && y!.@base is "rsp" or "rip" && y.index is null ? 'B'
                    : x.mn == "mov" && y!.k == "r" ? y.reg == "rax" ? '?' : 'B' : x.mn == "lea" || x.mn is "add" or "sub" or "and" or "imul" or "shl" or "sar" or "shr" ? 'A' : '?';
                R[j] = (k, part);
            }
            return R;
        }
        /// <summary>is argument j, set by instruction k, certainly read in the second part of the set-up?  A move of a later argument or a calculation for an earlier one stands in front of it</summary>
        bool second(Dictionary<int, (long k, char part)> R, long j, long k) => R.Any(q => q.Value.k < k && (q.Key > j && q.Value.part == 'B' || q.Key < j && q.Value.part == 'A'));
        /// <summary>how many call results stand in a variable because of their place in the set-up</summary>
        public long latecalls;
        /// <summary>the result of the call s handed to the call of statement q as its operand n: moved to its place behind the constant of a later argument.  A call written in the argument is calculated in the first part and
        /// goes to the argument's register at once; a variable is read in the second part.  Option lateb: "0" off</summary>
        bool latecall(St s, St q, N n) {
            if (fn.eh is null || s.e!.op != "call" || !on("lateb") || q.e is null) return false;
            var c = q.nodes().FirstOrDefault(t => t.op == "call" && t.a.Any(z => ReferenceEquals(z, n))); if (c is null) return false;
            long j = c.a.Select((z, i) => (z, i)).First(z => ReferenceEquals(z.z, n)).i - (c.call.t is not null ? 0 : 1); if (j is < 0 or > 3) return false;
            var R = setup(q.k); if (!R.TryGetValue((int)j, out var w) || w.k <= s.k || ins[w.k].mn != "mov" || ins[w.k].ops[1].k != "r" || ins[w.k].ops[1].reg != "rax") return false;
            if (!second(R, j, w.k)) return false; latecalls++; return true;
        }

        // ---- arguments of 1 and 2 bytes
        /// <summary>`movzx edx, bl` in front of a call, ebx being a clean copy of a byte: the parameter has 1 byte.  An int parameter
        /// gets the 4-byte register itself (`mov edx, ebx`: the extension of a value whose upper part is known to be zero is a
        /// move, PpZeroExtendPeep), and the extension of a 1-byte operation is done on its operands (`movzx edx, al / and edx`).
        /// The arguments are moved from the last to the first; a movzx in front of the constant of a LATER argument was computed
        /// before the moves: a conversion written in the argument</summary>
        // rcszo.py:98
        public void argbytes() {
            argn = 0;
            if (!on("argb")) return;

            // is the upper part of the register known to be clear behind this definition, or was it made in n bytes?  A constant
            // counts when its register is the next argument: one register for the constant of 4 bytes and the one of 1
            static bool small(rclow.Def d, long n, bool own = false) {
                if (d.st is null || !ReferenceEquals(d.st.d.Obj, d) || d.loc == "fl") return false;
                var e = d.st.e!;
                if (own && e.op == "c") return true;
                if (e.op == "cv" && e.T.c == 2 && e.T.n >= 4) return e.a[0]!.T.c != 5 && 0 < e.a[0]!.T.n && e.a[0]!.T.n <= n;
                return d.size <= n && e.op == "b" && e.T.n == n;
            }
            foreach (long i in order) {
                var at = dict(enumerate(B[i].S).Select(t => (new Id(t.x), t.i)));
                foreach (var s in B[i].S)
                    foreach (var n in s.nodes()) {
                        if (n.op != "call") continue;
                        var c = n.call;
                        long off = c.t is not null ? 0 : 1;
                        long last = -1;                        // place of the last constant that the arguments behind this one get
                        Dict<long, long> place = new();
                        for (long j = c.ts.Count - 1; j >= 0; j--) {
                            place[j] = last;
                            if (n.a[off + j]!.op == "r")
                                foreach (var d in n.a[off + j]!.d ?? [])
                                    if (d.st is not null && ReferenceEquals(d.st.d.Obj, d) && d.st.e!.op == "c") last = max(last, at.Get(new Id(d.st), -1));
                        }
                        for (long j = 0; j < c.ts.Count; j++) {
                            var ty = c.ts[j];
                            var a = n.a[off + j]!;
                            if (a.op == "r" && Py.on(a.d) && any(a.d, d => d.st is not null && at.Get(new Id(d.st), 1 << 30) < place[j])) continue;
                            if (a.op != "r" || !Py.on(a.d) || c.tags is not null && c.tags.Has(j) || ty.c == 5 || !a.x.IsStr || a.s.Cut(null, 3) == "xmm") continue;
                            // read from memory as it is, in the second part of the set-up: the parameter itself has 1 or 2 bytes, a widening would be a calculation of the first part
                            if (fn.eh is not null && a.d.Count == 1 && a.d.First() is { st: { } ls } ld && ReferenceEquals(ls.d.Obj, ld) && ls.e is { op: "cv" } le && le.T.c is 1 or 2 && le.a[0]!.op == "m" && le.a[0]!.T.n is 1 or 2 && le.a[0]!.T.c != 5 &&
                                    ls.k >= 0 && ls.k < s.k && second(setup(s.k), j, ls.k)) {
                                a.T = (a.T.c, le.a[0]!.T.n); c.ts[j] = (le.T.c, le.a[0]!.T.n); argn += 1; continue;
                            }
                            Set<long> w = []; bool broke = false;
                            foreach (var d in a.d) {
                                var e = d.st is not null && ReferenceEquals(d.st.d.Obj, d) ? d.st.e : null;
                                if (e is null || e.op != "cv" || e.T.c != 2 || e.T.n < 4 || e.a[0]!.op != "r" || !(e.a[0]!.T.n is 1 or 2) ||
                                        !Py.on(e.a[0]!.d) || !all(e.a[0]!.d!, q => small(q, e.a[0]!.T.n, any(n.a, z => z!.op == "r" && z.x == e.a[0]!.x)))) {
                                    broke = true;
                                    break;
                                }
                                w.Add(e.a[0]!.T.n);
                            }
                            if (!broke)
                                if (w.Count == 1) {
                                    long m = w.Pop();
                                    a.T = (a.T.c, m);
                                    c.ts[j] = (0, m);
                                    argn += 1;
                                }
                        }
                    }
            }
        }

        // ---- a result of 1 byte
        /// <summary>on some way the last write to rax in front of a return is a write to al alone (`mov al, 1`, `xor al, al`, `and al, 1`): the
        /// rest of the register is not part of the result.  LoReturn 1018d940 moves the value into as much of rax as the type has</summary>
        // rcszo.py:154
        public bool retlow() {
            foreach (var b in fn.blocks) {
                if (b.end <= b.start || ins[b.end - 1].mn != "ret") continue;
                Lst<(rcfn.Block, long)> todo = [(b, b.end - 1)]; Set<long> seen = [];
                while (Py.on(todo)) {
                    var (q, e) = todo.Pop();
                    var k = next(range(e - 1, q.start - 1, -1).Where(k => written(ins[k]).Contains("rax") || ins[k].mn == "call").Select(k => (long?)k), null);
                    if (k is null) {
                        foreach (long i in q.pred)
                            if (!seen.Has(i)) {
                                seen.Add(i);
                                todo.Add((B0[i], B0[i].end));
                            }
                        continue;
                    }
                    var x = ins[k.Value];
                    if (x.mn is "mov" or "xor" or "and" or "or" or "add" or "sub" && x.ops[0].k == "r" && x.ops[0].reg == "rax" && x.ops[0].w == 8 &&
                            !x.ops[0].hi) return true;
                }
            }
            return false;
        }

        // ---- a 2-byte constant stored from a register
        /// <summary>SmdWidenImmediate 10146a90 loads a constant of 2 bytes into 4: 65535 (`mov eax, 0xffff`) and -1 (`or eax, -1`) are the same 2
        /// bytes in memory, the register shows which of them the source has</summary>
        // rcszo.py:177
        public void unsigned2() {
            u2s = 0;
            if (!Py.on(u2c) || !on("uword")) return;
            foreach (long i in order)
                foreach (var s in B[i].S) {
                    if (s.kind != "store" || !u2c.Has(s.k) || s.dn.T.n != 2) continue;
                    var e = s.e!;
                    while (e.op == "cv" && e.a[0]!.op is "cv" or "c") e = e.a[0]!;
                    if (e.op == "c" && 0x8000 <= ((Int)e.x & 0xffff)) {
                        e = e.copy();
                        (e.T, e.x) = ((2, 2), (Int)e.x & 0xffff);
                        (s.e, s.dn.T) = (e, (2, 2));
                        u2s += 1;
                    }
                }
        }
    }
}
