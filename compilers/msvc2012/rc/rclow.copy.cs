/// <summary>rclow, what a copy between two registers says when both hold the same value</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many null values nullcopy() found, how many statements copylate() moved</summary>
        public long nullcopies, copylates;

        /// <summary>the block in front of b when it is the only one, else null</summary>
        rcfn.Block? lone1(rcfn.Block b) => b.pred.Count == 1 && B0.TryGet(b.pred[0], out var p) && p.idx != b.idx && p.end > p.start ? p : null;
        static bool wide(rcfn.Ins x) => x is { mn: "mov" } && x.ops.Count == 2 && x.ops[0] is { k: "r", w: 64 } && x.ops[1] is { k: "r", w: 64 } && x.ops[0].reg != x.ops[1].reg && x.ops[0].reg != "rsp" && x.ops[1].reg != "rsp";

        /// <summary>`mov rbx,rax; test rax,rax; je N; ..; N: mov rbx,rax`: the second copy changes nothing, and the late pass takes a copy of a register onto itself away.  It was the constant 0:
        /// CleanSsaMdSubstConst 1013f7e0 reads a constant from a register that is known to hold it (behind `test r,r; je` it is 0).  So the source set the variable to null on this way: `p = new T(..)`, whose
        /// constructor runs only when the memory is there (the front end writes `m ? (ctor(m), m) : 0`).  Option nulc: "0" off</summary>
        void nullcopy() {
            nullcopies = 0; if (opts.Get("nulc") == "0") return;
            foreach (var b in fn.blocks) {
                if (b.end <= b.start || !B.Has(b.idx) || lone1(b) is not { } p || ins[p.end - 1] is not { mn: "je" or "jne" } j || p.end - p.start < 2 || ins[p.end - 2] is not { mn: "test" } t) continue;
                if (t.ops[0] is not { k: "r", w: 64 } z || t.ops[1] is not { k: "r" } z1 || z1.reg != z.reg || (j.mn == "je") == (b.start == p.end)) continue;
                for (long k = b.start; k < b.end; k++) {
                    if (written(ins[k]).Contains(z.reg!) || ins[k].mn == "call") break;
                    if (!wide(ins[k]) || ins[k].ops[1].reg != z.reg) continue;
                    string r = ins[k].ops[0].reg!; long d = p.end - 1;
                    if (range(b.start, k).Any(q => written(ins[q]).Contains(r))) continue;
                    while (d >= p.start && !written(ins[d]).Contains(r) && !written(ins[d]).Contains(z.reg!)) d--;
                    if (d < p.start || !wide(ins[d]) || !(ins[d].ops[0].reg == r && ins[d].ops[1].reg == z.reg || ins[d].ops[0].reg == z.reg && ins[d].ops[1].reg == r)) continue;
                    if (B[b.idx].S.Where(s => s.k == k && s is { kind: "def", e: { op: "r" } }).ToList() is not [var s0]) continue;
                    s0.e = new N("c", null, s0.e!.T, 0); nullcopies++;
                }
            }
        }

        /// <summary>stores into the home place of register parameter i although nothing reads the place and its address goes nowhere: instruction -> i.  A scalar parameter whose address goes nowhere is a register candidate and
        /// has no such stores; a parameter of a class type keeps its place in memory, and every assignment to it is one store there, while its readers get the value out of a register (the value numbering forwards what was
        /// stored).  So the store says where the text assigned the parameter, and what the register goes through in between is another variable.  Which routine keeps the store: not verified in the code (probe
        /// runs/low/claude/fDh/i120b.txt, b1 and b2 exact, a1 to a6 not).  Option cells: "0" off</summary>
        Dict<long, long> cells() {
            var o = new Dict<long, long>(); if (opts.Get("cells") == "0") return o;
            for (int i = 0; i < 4 && i < @params.Count; i++) {
                if (!@params[i].Item1.IsStr || @params[i].Item1 != rcfn.ARG_G[i] || !homed.Has(8 + 8 * i)) continue;
                var W = new Lst<long>(); bool bad = false; long lo = 8 + 8 * i;
                for (int k = 0; k < ins.Count && !bad; k++) if (blk.Has(k)) foreach (var (z, x) in enumerate(ins[k].ops)) {
                    if (x.k != "m" || soff(x, k) is not long e || e >= lo + 8 || e + max(fdiv(x.w, 8), 1) <= lo) continue;
                    if (z == 0 && e == lo && ins[k].mn == "mov" && x.w == 64 && x.index is null && ins[k].ops[1].k == "r") W.Add(k); else bad = true;
                }
                if (!bad && W.Count > 1 && ins[W[0]].ops[1].reg == rcfn.ARG_G[i] && fn.rsp[W[0]] == 0) foreach (long k in W.Cut(1)) o[k] = i;
            }
            return o;
        }

        /// <summary>how many runs of local cells deadcells() made objects</summary>
        public long deads;
        /// <summary>local cells with a store that no way leads from to a read: neither a spilled value (the spiller stores for a later load only) nor a scalar variable (its dead store is taken away).  An object of a class
        /// type whose address was taken in an expanded member function lies there, and its last stores stay.  The run of neighbouring cells becomes one object.  Which routine keeps the stores: not verified in the
        /// code.  Option deadc: "1" on (off: alone it makes no text better, two exact ones worse)</summary>
        void deadcells(Set<long> esc, Dict<long, Set<long>> acc, Set<long> saves) {
            deads = 0; runs.Clear(); if (opts.Get("deadc") != "1" || fn.eh is not null) return;
            var C = new Set<long>(acc.Keys.Where(o => o < 0).Select(o => fdiv(o, 8) * 8).Where(o => !(saves.Has(o) || fn.wall.Has(o) || esc.Any(e => e < 0 && e <= o + 7))));
            if (C.Count == 0) return;
            // what an instruction does with the cell: 'r' reads any part, 'w' writes all of it, 'p' writes a part
            char use(long k, long c) {
                char u = ' ';
                if (args.TryGet(k, out var G) && G.Any(q => q.Item1.IsTup && (long)q.Item1[1] is var e && e < c + 8 && c < e + 8)) return 'r';      // an argument on the stack
                foreach (var (z, x) in enumerate(ins[k].ops)) {
                    if (x.k != "m" || soff(x, k) is not long e || e >= c + 8 || e + max(fdiv(x.w, 8), 1) <= c) continue;
                    if (z > 0 || !ins[k].mn!.StartsWith("mov") || x.index is not null) return 'r';
                    u = e == c && x.w >= 64 ? 'w' : 'p';
                }
                return u;
            }
            var dead = new Set<long>();
            foreach (long c in C) foreach (var b in fn.blocks) for (long k = b.start; k < b.end; k++) {
                if (use(k, c) != 'w' || dead.Has(c)) continue;
                var seen = new Set<long>(); var todo = new Lst<(long, long)> { (k + 1, b.idx) }; bool read = false;
                while (todo.Count > 0 && !read) {
                    var (j, i) = todo.Pop(); var q = B0[i]; bool cut = false;
                    for (; j < q.end && !cut && !read; j++) { char u = use(j, c); if (u == 'r') read = true; else if (u == 'w') cut = true; }
                    if (!cut && !read) foreach (long n in q.succ) if (!seen.Has(n)) { seen.Add(n); todo.Add((B0[n].start, n)); }
                }
                if (!read) dead.Add(c);
            }
            foreach (long c in dead) {
                long lo = c; while (C.Has(lo - 8)) lo -= 8;
                if (runs.Has(lo)) continue;
                long hi = c; while (C.Has(hi + 8)) hi += 8;
                runs[lo] = hi + 8 - lo; deads++;
            }
        }
        /// <summary>lowest cell -> bytes of the runs deadcells() found; laid() makes each of them one object, whatever the division of the frame said</summary>
        readonly Dict<long, long> runs = new();
        void laid(Dict<long, Set<long>> acc) {
            if (runs.Count == 0) return;
            foreach (var (lo, z) in runs.Items) {
                foreach (long e in objs.Keys.Where(e => lo <= e && e < lo + z).ToLst()) { objs.Del(e); algn.Pop(e, 0); }
                objs[lo] = z;
            }
            slots = set(acc.Where(o => inobj(o) is null));
        }

        /// <summary>blocks that fall into a padded label no jump goes back to.  EncLengthenBranches 1011b560 and EncSetOffsets 1011bd10 pad a label to 16 bytes only when it has the mark 4 "head of a loop", which LgFindLoops
        /// 10072360 gives to the target of a back arc; the mark stays when two labels become one (FgCoalesceLabelGroup 100b2b10).  So a loop stood there when the loops were looked for, and a later
        /// pass took it away because it is never entered (a count known to be 0; which pass: not verified in the code, probes runs/low/claude/fDh/i134.txt, i104d.txt, i104e.txt).  Option pads: "0" off</summary>
        Set<long> pads() {
            var o = new Set<long>(); if (opts.Get("pads") == "0") return o;
            foreach (var n in fn.blocks) {
                if (n.start < 2 || n.start >= ins.Count || ins[n.start].addr % 16 != 0 || ins[n.start - 1].mn != "nop" || ins[n.start - 1].size < 2 && ins[n.start - 2].mn == "call") continue;
                if (n.pred.Count < 2 || n.pred.Any(i => !B0.Has(i) || B0[i].start >= n.start)) continue;
                if (fn.blocks.FirstOrDefault(p => p.end == n.start) is { } q && q.succ.Count == 1 && q.succ[0] == n.idx && q.term == "fall") o.Add(q.idx);
            }
            return o;
        }

        /// <summary>registers that cost no extra byte in PpSsaMdRegCopySubstWorthIt 100755c0</summary>
        static readonly Set<string> SHORT = ["rax", "rcx", "rdx", "rbx"];
        /// <summary>`mov rbx,rax; ..; mov [rbx+24],0; lea rax,[X]; mov [rbx],rax`: the first store reads the copy although rax still holds the value.  PpSsaRegCopy 10074ed0 puts the source of a copy into every
        /// reader the source reaches (MdmCanReplaceOperandWithReg 10075230 allows the base of an address, PpSsaMdRegCopySubstWorthIt 100755c0 wants a register that is not longer).  So in the list the store stood behind
        /// the instruction that gives rax its next value, and Schedule 100bf7e0 took it up.  The statement goes behind the one that takes the new value.  Stores only.  Option cpyo: "0" off</summary>
        void copylate() {
            copylates = 0; if (opts.Get("cpyo") == "0") return;
            foreach (var b in fn.blocks) {
                if (!B.Has(b.idx)) continue;
                // copies (target, source) that hold at the start of the block
                var C = new List<(string r, string s)>();
                if (lone1(b) is { } p && B.Has(p.idx)) for (long k = p.start; k < p.end; k++) step(C, k);
                var U = new List<(long k, string s)>();
                for (long k = b.start; k < b.end; k++) {
                    var x = ins[k];
                    if (x.mn!.StartsWith("mov", StringComparison.Ordinal) && x.ops.Count == 2 && x.ops[0] is { k: "m", index: null, @base: { } g } && C.Where(c => c.r == g).Select(c => c.s).FirstOrDefault() is { } s) U.Add((k, s));
                    step(C, k);
                    if (x.mn == "call") { U.Clear(); continue; }
                    foreach (var (u, s1) in U.AsEnumerable().Reverse().ToList()) {               // the last one first: all go directly behind the same statement
                        if (!written(x).Contains(s1)) continue;
                        U.RemoveAll(q => q.k == u); if (x.ops.Count == 0 || x.ops[0] is not { k: "r" } to || to.reg != s1) continue;
                        move(b.idx, u, k, s1);
                    }
                }
            }
            if (copylates > 0) scan();

            void step(List<(string r, string s)> C, long k) {
                var x = ins[k]; var W = written(x);
                C.RemoveAll(c => W.Contains(c.r) || W.Contains(c.s) || x.mn == "call" && !rclow.KEPT.Has(c.s));
                if (wide(x) && (SHORT.Has(x.ops[1].reg!) || !SHORT.Has(x.ops[0].reg!))) C.Add((x.ops[0].reg!, x.ops[1].reg!));
            }
            // the store of instruction u behind the statement that takes what instruction w puts into register r
            void move(long i, long u, long w, string r) {
                var S = B[i].S; long a = S.IndexOf(S.FirstOrDefault(s => s.k == u && s.kind == "store")); if (a < 0) return;
                long z = a; while (z + 1 < S.Count && S[z + 1].k == u && S[z + 1].kind == "store") z++;                      // a store cut into its parts
                long t = -1;
                for (long q = z + 1; q < S.Count; q++) if (S[q].k == w || S[q].k > w && S[q].k < ins.Count && ins[S[q].k].ops.Any(o => o.k == "r" && o.reg == r || o.k == "m" && (o.@base == r || o.index == r))) { t = q; break; }
                if (t < 0 || S[t].kind is not ("store" or "def")) return;
                var M = S.Cut(a, z + 1); S.SetCut(a, z + 1, []); S.SetCut(t - M.Count + 1, t - M.Count + 1, M); copylates++;
            }
        }
    }
}
