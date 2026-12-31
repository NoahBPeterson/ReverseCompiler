public static partial class rclow {
    public partial class Lift {
        /// <summary>arrays of the frame a loop runs over with a pointer: (first byte, first byte behind) of each</summary>
        public Lst<(long lo, long hi)> walks = [];
        /// <summary>instruction that loads the address behind such an array -> the array's first byte</summary>
        public Dict<long, long> arrend = new();
        /// <summary>added to the offset of an address behind an array: the place itself may belong to the next object</summary>
        public const long BEHIND = 1L << 40;
        /// <summary>the offset without this mark (array number i + 1 times BEHIND)</summary>
        public static long bare(long off) => off >= BEHIND / 2 ? off - (off + BEHIND / 2) / BEHIND * BEHIND : off;
        static readonly bool WALKS = env("RC_WALKS") != "0";

        /// <summary>`T a[n];` whose elements are set one by one and then all taken in a loop (the destructors of the elements from the last one down, a function's own loop).  StackPack::colorElemental 10052ec0 gives
        /// the array one place, as it is one symbol, and the address of each element is that symbol with an offset; the machine code shows only addresses that lie n times the step of the loop's pointer apart.  A loop
        /// whose pointer starts at a place of the frame, whose step and number of rounds are constants, runs over one object: a pointer of the source cannot leave the object it points into</summary>
        void walked(Set<long> saves) {
            (walks, arrend, this.saves) = ([], new(), saves);
            if (!WALKS) return;
            for (long k = 0; k < ins.Count; k++) {
                var x = ins[k];
                if (!blk.Has(k) || x.@lock || x.rep || x.ops.Count < 2 || x.ops[0] is not { k: "r", w: 64, reg: { } r } || r == "rsp" || fr.Get(k)?.Has(r) == true) continue;
                long s = x.mn is "add" or "sub" && x.ops[1].k == "i" ? (x.mn == "sub" ? -x.ops[1].val : x.ops[1].val) : x.mn == "lea" && x.ops[1].@base == r && !Py.on(x.ops[1].index) ? x.ops[1].disp : 0;
                if (s == 0 || abs(s) > 4096 || mod(s, 4) != 0) continue;
                var L = around(blk[k]); if (L.Count == 0) continue;
                bool once(string q, long but) => !L.Any(b => range(B0[b].start, B0[b].end).Any(j => j != but && written(ins[j]).Contains(q)));
                if (!once(r, k) || before(L, r) is not long d || ins[d].mn != "lea" || Py.on(ins[d].ops[1].index) || soff(ins[d].ops[1], d) is not long e || e > 0 || rounds(L, k, r, s, e) is not long n || n < 2) continue;
                long? low = null;                                   // the first byte a round touches, from the pointer at its start
                foreach (var b in L) foreach (var j in range(B0[b].start, B0[b].end)) foreach (var o in ins[j].ops) if (o.k == "m" && o.@base == r && !Py.on(o.index)) low = min(low ?? long.MaxValue, o.disp + (j > k ? s : 0));
                long lo = s > 0 ? e + min(low ?? 0, 0) : low is null ? e + n * s : e + (n - 1) * s + low.Value, hi = lo + n * abs(s);
                if (lo < -fn.frame || hi > 0) continue;
                if (env("WALK_SAY") == "1") print("walk", hex(ins[(int)k].addr), lo, hi, n, s);
                if (!walks.Contains((lo, hi))) walks.Add((lo, hi)); if (e >= hi) arrend[d] = lo;
            }
        }
        /// <summary>the blocks of the innermost loop block b lies in; empty: in none</summary>
        Set<long> around(long b) {
            Set<long> best = []; long first = fn.blocks[0].idx;
            foreach (var p in fn.blocks) foreach (long h in p.succ) {      // a jump back to h: the loop is what reaches p without h
                if (!B0.Has(h) || B0[h].start > p.start) continue;
                Set<long> S = [h]; Lst<long> W = [p.idx];
                while (W.Count > 0) { long q = W.Pop(); if (S.Has(q) || !B0.Has(q)) continue; S.Add(q); W.AddRange(B0[q].pred); }
                if (S.Has(b) && (h == first || !S.Has(first)) && (best.Count == 0 || S.Count < best.Count)) best = S;
            }
            return best;
        }
        /// <summary>the instructions whose value of r arrives at the end of the blocks P (or in front of instruction j); -1: the value from outside the function</summary>
        Set<long> arriving(string r, IEnumerable<long> P, long j = -1) {
            Set<long> D = [], seen = []; Lst<long> W = [.. P];
            bool scan(long b, long from) { for (long i = from; i >= B0[b].start; i--) if (written(ins[i]).Contains(r)) { D.Add(i); return true; } return false; }
            if (j >= 0) { if (scan(blk[j], j - 1)) return D; if (B0[blk[j]].pred.Count == 0) D.Add(-1); W.AddRange(B0[blk[j]].pred); }
            while (W.Count > 0) {
                long b = W.Pop(); if (seen.Has(b) || !B0.Has(b)) continue; seen.Add(b);
                if (!scan(b, B0[b].end - 1)) { if (B0[b].pred.Count == 0) D.Add(-1); W.AddRange(B0[b].pred); }
            }
            return D;
        }
        IEnumerable<long> entries(Set<long> L) => L.SelectMany(b => B0[b].pred).Where(p => !L.Has(p)).Distinct();
        /// <summary>the one instruction that gives r its value in front of the loop L, else null</summary>
        long? before(Set<long> L, string r) => arriving(r, entries(L)) is { Count: 1 } D && D.First() is >= 0 and var d ? d : null;
        /// <summary>the constant r holds when the loop L begins, the same on every way; else null</summary>
        long? starts(Set<long> L, string r) => one(arriving(r, entries(L)), 0);
        long? one(Set<long> D, int deep) { if (D.Count is 0 or > 8 || D.Has(-1)) return null; var V = D.Select(d => number(d, deep)).Distinct().ToLst(); return V.Count == 1 ? V[0] : null; }
        /// <summary>the constant instruction j puts into its register, else null</summary>
        long? number(long j, int deep) {
            var y = ins[j]; if (y.ops.Count < 2 || deep > 3) return null;
            if (y.mn == "mov" && y.ops[1].k == "i") return y.ops[1].val;
            if (y.mn == "xor" && y.ops[1].k == "r" && y.ops[1].reg == y.ops[0].reg) return 0;
            var (q, d) = y.mn == "mov" && y.ops[1].k == "r" ? (y.ops[1].reg, 0) : y.mn == "lea" && !Py.on(y.ops[1].index) ? (y.ops[1].@base, y.ops[1].disp) : (null, 0L);
            return q is null or "rsp" or "rip" ? null : one(arriving(q, [], j), deep + 1) + d;
        }
        /// <summary>how often the loop L runs when that is a constant: a counter with a constant start and step against a constant, or the pointer r (start e, step s at instruction k) against an address of the frame</summary>
        long? rounds(Set<long> L, long k, string r, long s, long e) {
            foreach (long b in L) {
                var q = B0[b]; if (q.term != "jcc" || q.succ.Count != 2 || L.Has(q.succ[0]) == L.Has(q.succ[1])) continue;
                bool stay = L.Has(q.succ[0]); string cc = ins[q.end - 1].mn.Cut(1); long c = -1;
                for (long j = q.end - 2; j >= q.start; j--) if (ins[j].mn is "cmp" or "test" or "dec" or "inc" or "sub" or "add") { c = j; break; }
                if (c < 0 || ins[c].ops[0] is not { k: "r", reg: { } v } w) continue;
                var y = ins[c]; long lim = 0, at = c, step;
                if (y.mn == "cmp" && v == r) {                        // the pointer against the end
                    if (y.ops[1] is not { k: "r", reg: { } u } || (fr.Get(c)?.TryGet(u, out long f) == true ? f : before(L, u) is long g && ins[g].mn == "lea" && !Py.on(ins[g].ops[1].index) ? soff(ins[g].ops[1], g) : null) is not long z) continue;
                    if (mod(z - e, abs(s)) == 0 && fdiv(z - e, s) is var n0 and > 0 && cc is "ne" or "nz" or "b" or "l" or "a" or "g") return n0 + (c < k ? 1 : 0);
                    continue;
                }
                if (y.mn == "cmp") { if (y.ops[1].k != "i") continue; lim = y.ops[1].val; }
                if (y.mn is "cmp" or "test") {
                    if (y.mn == "test" && !(y.ops[1].k == "r" && y.ops[1].reg == v)) continue;
                    var D = L.SelectMany(z => range(B0[z].start, B0[z].end)).Where(j => written(ins[j]).Contains(v)).ToLst(); if (D.Count != 1) continue; at = D[0];
                }
                else if (L.Any(z => range(B0[z].start, B0[z].end).Any(j => j != c && written(ins[j]).Contains(v)))) continue;
                var a = ins[at];
                step = a.mn switch { "dec" => -1, "inc" => 1, "add" when a.ops[1].k == "i" => a.ops[1].val, "sub" when a.ops[1].k == "i" => -a.ops[1].val, "lea" when a.ops[1].@base == v && !Py.on(a.ops[1].index) => a.ops[1].disp, _ => 0 };
                if (step == 0 || starts(L, v) is not long val) continue;
                for (long n = 1; n <= 1024; n++) {
                    long was = val; val += step; long t = at <= c ? val : was;
                    bool? take = cc switch { "ne" or "nz" => t != lim, "e" or "z" => t == lim, "s" => t - lim < 0, "ns" => t - lim >= 0, "l" or "b" => t < lim, "ge" or "ae" => t >= lim, "le" or "be" => t <= lim, "g" or "a" => t > lim, _ => null };
                    if (take is null) break;
                    if (take != stay) return n;
                }
            }
            return null;
        }
    }
}
