/// <summary>rclow: block operations the lowering cut into pieces, put together again</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many fills filled() put together</summary>
        public long fills;
        /// <summary>stores that are the pieces of one memset.  CgiMemset 10153e30: a constant length of at most 128 bytes and less than ten elements (CgiGcpuMemsetUnrollWorthIt 101ae970); CgiSetupXVal 1014d300 puts the byte, repeated
        /// over the element, into a register of its own (`xor r,r` for 0, `mov r,imm`, for a variable `movzx` and a multiplication by 0x0101.. or two rounds of `shl; or`), CgiUnrollBlockIntrin 10151a10 stores the element
        /// as often as it fits, then halves of it down to one byte, always out of the low part of the same register.  The element has 8 bytes when the type of the pointer promises an alignment of 1 or 2 and the byte is
        /// a constant (CgiGcpuBlockIntrinBreakAlignOracle 10151930), otherwise as many as it promises.
        /// The bytes show it: a constant narrower than its register, when nothing else reads that register (CmdIdentifyImmedCandidates 10067bc0 keeps constants by value, uses of 4 and 8 bytes share one register, and
        /// CleanSsaMdSubstConst 1013f7e0 puts the low part of a register that holds the number into any store of it); a variable byte spread over an element; for the
        /// byte 0 a piece the function sets again before anybody has read it, which GoptDeadStores 1009cb80 would have taken away as a store of its own but leaves as a part of the block.
        /// Option fill: "0" off</summary>
        void filled() {
            fills = 0; if (opts.Get("fill") == "0") return;
            scan(); bool any = false;
            foreach (long i in order) {
                var S = B[i].S; var done = new HashSet<St>(ReferenceEqualityComparer.Instance);
                for (int p = 0; p < S.Count; p++) {
                    if (done.Contains(S[p]) || bpiece(S[p]) is not { } h) continue;
                    // the stores out of the same setting of the register, at the same address, one behind the other
                    var R = new List<(long at, long n, St s, int p)> { (h.at, h.n, S[p], p) };
                    for (int j = p + 1; j < S.Count; j++) if (bpiece(S[j]) is { } g && g.made == h.made && g.where == h.where) R.Add((g.at, g.n, S[j], j)); else if (S[j].kind is "br" or "ret" or "sw") break;
                    foreach (var q in R) done.Add(q.s);
                    R.Sort((a, b) => a.at.CompareTo(b.at));
                    while (R.Count > 0) {
                        var run = bpieces(R); R.RemoveRange(0, run.Count); long size = run.Sum(q => q.n), u = run[0].n; int lo = run.Min(q => q.p), hi = run.Max(q => q.p);
                        if (size > 128 || size / u > 9) continue;                                   // a longer one is a call or `rep stos`
                        if (whatof(run[0].s, h.made, u) is not { } what || !apartfrom(S, lo, hi, run)) continue;
                        if (what.op == "c" && u < 4 && run.Count > 1 && run[1].n == u) continue;     // the element of a constant has 8 bytes when the alignment is 1 or 2
                        bool sure = what.op != "c" || (what.i == 0 ? rewritten(S, hi, run) || ownzero(h.made, run) : run.Any(q => q.n < wide(h.made)) && alone(h.made, run));
                        if (!sure) continue;
                        // the alignment the pointer's type promises: 8 or nothing for a constant in elements of 8 bytes, else the element itself
                        long al = what.op == "c" && u == 8 ? 1 : run.Count > 1 || what.op != "c" ? u : 1; var m = run[0].s.dn;
                        var to = m.mem.so is long so && m.a[0] is null && m.a[1] is null ? new N("sa", null, (1, 8), so + m.mem.d) : address(new N("ea", m.a, (0, 8), m.x));
                        var e = new St("eff", default, new N("in", [to, what, C(size, 8), C(al, 8)], (8, 0), "memset"), run.Min(q => q.s.k));
                        foreach (var q in run) S[q.p].kind = "gone"; S[lo] = e; fills++; any = true;
                    }
                }
                if (any) S.RemoveAll(s => s.kind == "gone");
            }
            if (any) { scan(); while (dead()) { } scan(); }
        }
        /// <summary>a store of a whole register's low part: which setting of the register, the address without its distance, distance, size</summary>
        (long made, string where, long at, long n)? bpiece(St s) {
            if (s.kind != "store" || s.x == "vol" || s.dn is not { op: "m" } m || m.T.n > 8 || m.T.c == 5 || s.k < 0 || s.k >= ins.Count || ins[s.k] is not { mn: "mov" } x || x.ops[0].k != "m" || x.ops[1].k != "r" || x.ops[1].w != 8 * m.T.n) return null;
            long k = setting(s.k, x.ops[1].reg!); return k < 0 ? null : (k, spot(m).where, spot(m).at, m.T.n);
        }
        /// <summary>the instruction in this block, or in a block that is the only way here, that sets register r in front of k; -1: none</summary>
        long setting(long k, string r) {
            var b = B0[blk[k]]; for (int n = 0; n < 8; n++) { for (long j = min(k, b.end) - 1; j >= b.start; j--) if (written(ins[j]).Contains(r)) return j; if (b.pred.Count != 1) return -1; b = B0[b.pred.First()]; k = b.end; }
            return -1;
        }
        /// <summary>does nothing but these stores read what the instruction put into its register?</summary>
        bool alone(long made, List<(long at, long n, St s, int p)> run) {
            string r = ins[made].ops[0].reg!; var own = run.Select(q => q.s.k).ToHashSet(); var seen = new HashSet<long>(); var todo = new Stack<long>(); todo.Push(made + 1);
            while (todo.Count > 0) {
                long j = todo.Pop(); if (j >= ins.Count) continue; var b = B0[blk[j]];
                for (; ; j++) {
                    if (j >= b.end) { foreach (long q in b.succ) if (seen.Add(q)) todo.Push(B0[q].start); break; }
                    if (own.Contains(j)) continue; if (reads(ins[j]).Has(r) && !(ins[j].mn == "call" && rcfn.SAVED.Contains(r)) || ins[j].mn == "call" && r is "rcx" or "rdx" or "r8" or "r9") return false;
                    if (written(ins[j]).Contains(r) || ins[j].mn == "call" && !rcfn.SAVED.Contains(r) || ins[j].mn == "ret") break;
                }
            }
            return true;
        }
        /// <summary>how many bytes the instruction sets that made the constant</summary>
        long wide(long k) => ins[k].ops[0].w / 8;
        /// <summary>the longest beginning of the sorted stores that CgiUnrollBlockIntrin would have made: elements, then at most one of each half</summary>
        static List<(long at, long n, St s, int p)> bpieces(List<(long at, long n, St s, int p)> R) {
            var T = new List<(long at, long n, St s, int p)> { R[0] }; long u = R[0].n, last = u;
            for (int j = 1; j < R.Count && R[j].at == T[^1].at + T[^1].n && (R[j].n < last || R[j].n == last && last == u); j++) { T.Add(R[j]); last = R[j].n; }
            return T;
        }
        /// <summary>the byte that fills: a constant whose bytes are equal, or the variable that was spread over the element</summary>
        N? whatof(St s, long made, long u) {
            if (s.e is { op: "c" } c) {
                var x = ins[made]; if (c.x.IsNone) return null; var v = (Int)c.x & Py.mask(8 * u); var b = v & 0xff; for (int j = 1; j < u; j++) if ((v >> 8 * j & 0xff) != b) return null;
                if (b == 0) return x.mn == "xor" ? C(0, 4) : null; if (x.mn is not ("mov" or "movabs") || x.ops[1].k != "i") return null;
                for (int j = 0; j < x.ops[0].w; j += 8) if (((Int)x.ops[1].val >> j & 0xff) != b) return null; return C(b, 4);           // the whole register, not a constant of the size stored
            }
            return s.e is null ? null : spread(s.e, u);
        }
        /// <summary>the byte e repeats over u bytes: a product with 0x0101010101010101 (8), `v | v &lt;&lt; 8` (2) and that `| .. &lt;&lt; 16` (4)</summary>
        N? spread(N e, long u) {
            N open(N n) { for (int j = 0; j < 8; j++) if (n.op == "cv" && n.T.n <= n.a[0]!.T.n && n.T.n >= u) n = n.a[0]!; else if (n is { op: "r", isi: true } && dfn.Get(n.i, []) is { Count: 1 } D && D[0].Item3.e is { } v && v.op is "b" or "cv" or "r") n = v; else break; return n; }
            N? low(N n) { for (int j = 0; j < 8; j++) { if (n.op == "cv") { if (n.a[0]!.T.n == 1) return new N("cv", [n.a[0]], (1, 4)); n = n.a[0]!; } else if (n is { op: "b" } b && b.i == AND && b.a[1] is { op: "c" } k && k.x == 0xff) return new N("cv", [new N("cv", [b.a[0]], (2, 1))], (1, 4)); else if (n is { op: "r", isi: true } && dfn.Get(n.i, []) is { Count: 1 } D && D[0].Item3.e is { op: "cv" or "b" } v) n = v; else break; } return null; }
            var t = open(e); if (u == 8) return t.op == "b" && t.i == MUL && t.a[1] is { op: "c" } f && (Int)f.x == 0x0101010101010101 ? low(t.a[0]!) : null;
            N? doubled(N n, long bits) {                                       // x | x << bits, the shift also as a product
                n = open(n); if (n.op != "b" || n.i != OR) return null; for (int j = 0; j < 2; j++) { var a = open(n.a[j]!); var b = n.a[1 - j]!; if (a.op == "b" && a.a[1] is { op: "c" } k && (a.i == SHL && k.x == bits || a.i == MUL && k.x == 1L << (int)bits) && repr(open(a.a[0]!)) == repr(open(b))) return b; } return null;
            }
            if (u == 4) return doubled(t, 16) is { } h && doubled(h, 8) is { } b0 ? low(b0) ?? null : null; return u == 2 && doubled(t, 8) is { } b1 ? low(b1) : null;
        }
        /// <summary>may the stores between lo and hi become one at lo: what stands between them neither reads nor writes the block</summary>
        bool apartfrom(Lst<St> S, int lo, int hi, List<(long at, long n, St s, int p)> run) {
            var own = run.Select(q => q.p).ToHashSet(); var m = run[0].s.dn; long a = run[0].at, z = run[^1].at + run[^1].n; string w = bpiece(run[0].s)!.Value.where;
            for (int j = lo + 1; j < hi; j++) {
                if (own.Contains(j)) continue; if (S[j].kind == "gone") continue; if (S[j].nodes().Any(n => n.op is "call" or "in" or "vol")) return false;
                foreach (var n in S[j].nodes()) if (n.op == "m") {
                    var (v, at) = spot(n); long? so = n.mem.so;
                    if (v == w && (at + n.T.n <= a || at >= z)) continue; if (m.mem.so is not null != so is not null && (atobj(m.mem.so ?? so!.Value) is null)) continue; return false;
                }
            }
            return true;
        }
        /// <summary>is a whole piece set again behind the block, in the same basic block and before anything could have read it?  As a store of its own GoptDeadStores 1009cb80 would have removed it; one that is only covered in part stays
        /// anyway (`raw = 0; code = 1` of a union)</summary>
        bool rewritten(Lst<St> S, int hi, List<(long at, long n, St s, int p)> run) {
            string w = bpiece(run[0].s)!.Value.where; long a = run[0].at, z = run[^1].at + run[^1].n;
            for (int j = hi + 1; j < S.Count; j++) {
                var s = S[j]; if (s.kind == "gone") continue; bool to = s.kind == "store" && s.dn.op == "m";
                foreach (var n in s.nodes()) { if (n.op is "call" or "in" or "vol") return false; if (n.op == "m" && !(to && ReferenceEquals(n, s.dn)) && spot(n) is var (v, at) && !(v == w && (at + n.T.n <= a || at >= z)) && !(n.mem.so is null != run[0].s.dn.mem.so is null && n.mem.va is null)) return false; }
                if (to && spot(s.dn) is var (u, o) && u == w && run.Any(q => o <= q.at && o + s.dn.T.n >= q.at + q.n)) return true;
            }
            return false;
        }
        /// <summary>was the zero register made for these stores alone although another register holds 0 there already?  CmdIdentifyImmedCandidates 10067bc0 has one candidate for the constant 0 of the function, and CleanSsaMdSubstConst 1013f7e0
        /// takes a register that is known to hold it: a plain 0 would have come from the other one.  CgiSetupXVal 1014d300 makes a register for each block.  Option fillz: "0" off</summary>
        bool ownzero(long made, List<(long at, long n, St s, int p)> run) {
            if (opts.Get("fillz") == "0" || run.Count < 2 || run[0].n < 4 && run.Count < 3) return false; string r = ins[made].ops[0].reg!; var own = run.Select(q => q.s.k).ToHashSet();
            return zerolife(made, r, any(sts(), s => s.kind == "ret" && s.e is not null)) is { Count: > 0 } L && L.All(t => own.Contains(t.Item1)) && zeroat(made, r);
        }
        /// <summary>does a register other than r hold 0 in front of instruction k, made by `xor q,q` in this block, on the only way here, or as the only value the register has, in a block every way passes?</summary>
        bool zeroat(long k, string r) {
            foreach (string q in rcfn.SAVED.Concat(["rax", "rcx", "rdx", "r8", "r9", "r10", "r11"])) {
                if (q == r || q == "rsp") continue; long j = setting(k, q); if (j >= 0) { if (zeroes(ins[j], q)) return true; continue; } if (!rcfn.SAVED.Contains(q)) continue;
                var D = Enumerable.Range(0, (int)ins.Count).Where(n => written(ins[n]).Contains(q) && !(ins[n].mn == "pop" || ins[n].mn == "mov" && ins[n].ops[1].k == "m" && ins[n].ops[1].@base is "rsp" or "r11" or "rbp")).ToList();
                if (D.Count != 1 || !zeroes(ins[D[0]], q)) continue;
                long at = blk[D[0]], to = blk[k]; var S = new HashSet<long>(); var T = new Stack<long>(); if (at != 0) T.Push(0); bool past = false; while (T.Count > 0 && !past) { long i = T.Pop(); if (i == to) past = true; else if (i != at && S.Add(i)) foreach (long n in B0[i].succ) T.Push(n); }
                if (!past) return true;
            }
            return false;
        }
        /// <summary>an access as address without its distance, and the distance</summary>
        static (string where, long at) spot(N n) { var (sc, d, va, so) = n.mem; return ($"{sc} {repr(n.a[0])} {repr(n.a[1])} {(va is null ? "" : "g")}{(so is null ? "" : "f")}", d + (va ?? 0) + (so ?? 0)); }
    }
}
