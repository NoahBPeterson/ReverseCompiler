public static partial class rclow {
    public partial class Lift {
        /// <summary>how many updates of a volatile place volup() found</summary>
        public long volups;
        /// <summary>`dec [m]; mov eax, [m]; jne`, the loaded value read by nobody: the value of `--m` with a volatile m.  The front end works the result out in a variable of its own, T = m - 1; m = T, and the reader of the value
        /// reads T.  opeq_tuple 1004de80 makes `m = m - 1` of it and gives T its value behind that by a copy of m (T has other readers than the assignment); the compare takes the flags of the operation, and the copy stays because
        /// the place is volatile.  With `v = m - 1; m = v` the operation stays in a register (the value assigned is a variable, no temporary).  The text: v = --m.  Option vup: "0" off</summary>
        void volup() {
            volups = 0; if (opts.Get("vup") == "0") return;
            foreach (long i in order) {
                var S = B[i].S;
                for (int p = 0; p < S.Count; p++) {
                    var s = S[p];
                    if (s.kind != "store" || s.dn is not { op: "m" } m || m.T.n > 8 || m.T.c == 5 || s.k < 0 || s.k >= ins.Count || ins[s.k] is not { } x || x.ops.Count == 0 || x.ops[0].k != "m" || x.mn is not ("inc" or "dec" or "add" or "sub" or "and" or "or" or "xor")) continue;
                    // the value: a definition of the same instruction that reads the place
                    if (s.e is not { op: "r" } r || !r.isi) continue;
                    int q = -1; for (int j = p - 1; j >= 0 && S[j].k == s.k; j--) if (S[j].kind == "def" && S[j].dw == r.i) q = j;
                    if (q < 0 || S[q].e is not { op: "b" } b || b.a.Count != 2 || !same(b.a[0]!, m) || dfn[r.i].Count != 1) continue;
                    // the next access to memory is a load of the place: read by nobody, or it takes the value of the update (not volatile, the operation would have stayed in a register)
                    int z = p + 1; while (z < S.Count && S[z].kind == "def" && !S[z].nodes().Any(n => n.op is "m" or "call" or "in" or "vol")) z++;
                    if (z >= S.Count || S[z].kind != "def" || S[z].k == s.k) continue;
                    var e = S[z].e!; while (e.op == "cv") e = e.a[0]!;
                    if (!same(e, m) || S.Skip(p + 1).Take(z - p - 1).Any(t => m.walk().Any(n => n.op == "r" && n.isi && n.i == t.dw))) continue;
                    vols.Add(((m.mem.s, m.mem.d, m.mem.va, m.mem.so), m.T.n));
                    S[q].e = new N("in", [address(new N("ea", m.a, (0, 8), m.x)), b.a[1], C(b.i, 4)], b.T, "vupd");
                    if (use.Get(S[z].dw)?.Count > 0) S[z].e = S[z].e!.op == "m" ? new N("r", null, b.T, r.i) : new N("cv", [new N("r", null, b.T, r.i)], S[z].e!.T); else S.RemoveAt(z);
                    S.RemoveAt(p); p--; volups++;
                }
            }
            if (volups != 0) scan();
            static bool same(N a, N m) => a.op == "m" && a.T.n == m.T.n && a.mem == m.mem && repr(a.a) == repr(m.a);
        }
        /// <summary>is n a part of the address of a volatile update, and e a load?  RdrOpEq 1008c590 writes the address of `m op= y` twice (read and store), and a volatile access keeps the load in it from becoming one value: the
        /// bytes load the pointer once, so it stood in a variable</summary>
        bool twicein(N e, St q, N n) => volups != 0 && e.walk().Any(x => x.op is "m" or "call") && q.nodes().Any(x => x.op == "in" && x.s == "vupd" && x.a[0]!.walk().Any(y => ReferenceEquals(y, n)));
        /// <summary>how many sums summed() joined with the variable they were made of</summary>
        public long sums;
        /// <summary>`add x, y` of two registers that both hold a variable, the result one of several values its variable gets (`if (c) n = 0; else n = n + y;`).  A sum of two variables has three operands up to the register allocator
        /// and comes out as `lea r, [x + y]`; `add x, y` works in the register of x.  Opeq 1004dde0 (opeq_tuple 1004de80) makes it of `x = x + y`, where the target stands among the operands: x before and behind it is one life then,
        /// and the other values are assigned to x as well.  Two variables with one register by chance give the same bytes.  Option sumv: "0" off, "all" also when the sum is the only value</summary>
        IEnumerable<(long, long)> summed(Def UND, Func<long, long> find) {
            sums = 0; var how = opts.Get("sumv"); var Z = new List<(long, long)>(); if (how == "0") return Z;
            var n = new Dictionary<long, long>(); foreach (long i in D) { long w = find(i); n[w] = n.GetValueOrDefault(w) + 1; }
            var uses = new Dictionary<long, long>(); foreach (long i in order) foreach (var s in B[i].S) foreach (var m in s.nodes()) if (m.op == "r" && m.d is not null) foreach (var d in m.d) uses[d.id] = uses.GetValueOrDefault(d.id) + 1;
            foreach (long i in order) foreach (var s in B[i].S) {
                if (s.kind != "def" || !s.dd.loc.IsStr || s.k < 0 || s.k >= ins.Count || ins[s.k] is not { mn: "add" } q || q.ops.Count != 2 || q.ops[0].k != "r" || q.ops[1].k != "r" || !ReferenceEquals(s.dd.st, s) || s.e is not { op: "b" } e || e.i != ADD || e.a.Count != 2) continue;
                if (e.a[0] is not { op: "r" } a || e.a[1] is not { op: "r" } b) continue; var (x, y) = a.x == s.dd.loc ? (a, b) : (b, a);
                if (x.x != s.dd.loc || y.x == x.x || x.d is not { Count: > 0 } || y.d is not { Count: > 0 } || x.d.Any(d => ReferenceEquals(d, UND) || d.entry == -1 || d.size != s.dd.size)) continue;
                // both are variables: read somewhere else too, or more than one value
                bool plain(N v) => v.d!.Count > 1 || v.d!.Any(d => d.st is null || uses.GetValueOrDefault(d.id) > 1);
                if (!plain(x) || !plain(y) || how != "all" && n.GetValueOrDefault(find(s.dd.id)) < 2 || find(s.dd.id) == find(x.d.First().id)) continue;
                sums++; Z.Add((x.d.First().id, s.dd.id));
            }
            return Z;
        }
        /// <summary>how many copies loadfirst() moved up</summary>
        public long copied1;
        /// <summary>two copies whose loads and stores stand crossed, `load A; load B; store B; store A`: which one the list had first.  SchSelectInstrs 100e5600 takes, of two instructions with one weight, the one that stands first in the
        /// list, and the loads are free from the beginning; a store is free only behind its load, and then its weight counts (SchAddToReadyList 100e5ea0).  So the loads show the order of the statements, not the stores.
        /// Both copies have to be free of each other, else DagBuildGraph 100e29e0 keeps the first store in front of the second load.  True: the copy of statement p, stored by statement j, stands in front of the ones between.
        /// Option ldf: "0" off, "1" loads only</summary>
        bool loadfirst(long i, long p, long j, N n) {
            if (opts.Get("ldf") == "0" || fn.eh is not null) return false;
            var S = B[i].S; var (s, q) = (S[p], S[j]);
            if (q.kind != "store" || q.x == "vol" || !ReferenceEquals(q.e, n) || q.dn.op != "m" || q.k < 0 || s.k < 0 || s.k >= q.k || q.k >= ins.Count || effect(q.dn)) return false;
            // an address, `lea r, [rip+x]; mov [m1], r1; mov [m], r`: with the store of r1 in front, r1 would have been free for the address (NColDeterminePhysregAvail 10069570 takes the first free register of the fixed order)
            bool place = ins[s.k] is { mn: "lea" } a0 && a0.ops[1].@base == "rip" && opts.Get("ldf") != "1"; if (!place && s.e is not { op: "m" }) return false;
            bool leaves(long k, string r) { if (Array.IndexOf(FREE1, r) is var a && (a < 0 || a >= Array.IndexOf(FREE1, ins[s.k].ops[0].reg!))) return false; for (long z = k + 1; z < B0[blk[s.k]].end; z++) { if (reads(ins[z]).Has(r)) return false; if (written(ins[z]).Contains(r)) return z > q.k && !(ins[z].mn == "call" && r != "rax"); } return false; }
            bool crossed = false; var parts = q.dn.a.Where(x => x is not null).SelectMany(x => x!.walk()).ToList(); if (parts.Any(x => x.op == "m")) return false;
            foreach (var t in S.Cut(p + 1, j)) {
                if (t.kind is not ("def" or "store") || t.e is null || effect(t.e) || t.x == "vol") return false;
                if (t.kind == "def" && parts.Any(x => x.op == "r" && x.i == t.dw)) return false;
                if (t.nodes().Any(m => m.op == "m" && !(t.kind == "store" && ReferenceEquals(m, t.dn)) && alias(q.dn, m)) || t.kind == "store" && (t.dn.op != "m" || alias(q.dn, t.dn))) return false;
                if (place) { crossed |= t.kind == "store" && t.k > s.k && t.k < q.k && ins[t.k] is { mn: "mov" } y && y.ops[1].k == "r" && leaves(t.k, y.ops[1].reg!); continue; }
                if (t.kind != "store" || t.e.op is not ("m" or "r" or "cv") || t.k <= s.k || t.k >= q.k || ins[t.k] is not { mn: "mov" } x || x.ops[1].k != "r") continue;
                long k = t.k - 1; while (k > s.k && !written(ins[k]).Contains(x.ops[1].reg!)) k--;
                crossed |= k > s.k && ins[k].ops.Count == 2 && ins[k].ops[1].k == "m";
            }
            return crossed;
        }
        /// <summary>the same for addresses, in front of the settling, which puts an address into its reader at once</summary>
        void placefirst() {
            if (opts.Get("ldf") is var o && (o == "0" || o == "1") || fn.eh is not null) return; bool ch = false;
            foreach (long i in order) {
                var S = B[i].S; for (int j = 0; j < S.Count; j++) {
                    var q = S[j]; if (q.kind != "store" || q.e is not { op: "r" } n || dfn.Get(n.i) is not { Count: 1 } D || D[0].Item1 != i || use.Get(n.i) is not { Count: 1 } || D[0].Item3 is not { e: { op: "ga" or "fn" } } s) continue;
                    long p = S.Index(s); if (p < 0 || p >= j || s.k < 0 || s.k >= ins.Count || !loadfirst(i, p, j, n)) continue; S.Remove(q); S.Insert(p + 1, q); copied1++; ch = true;
                }
            }
            if (ch) scan();
        }
        /// <summary>how many stores through the returned pointer kept a place the scheduler would have moved them from</summary>
        public long waits;
        /// <summary>is the pointer in web w a plain one although every way hands it back?  The place of an object returned by value is unaliased (WpaIsRestrictByDesignParam 101976c0), so a store through it depends on no access through
        /// another pointer (DagBuildGraph 100e29e0), and SchSelectInstrs 100e5600 takes it as soon as nothing better is ready: at the latest in the cycles after a load whose value the next instruction waits for.  A store that has its
        /// value and address already there and still stands behind such a pair, with an access through another pointer in between, was held back by that access: the pointer may touch the other place (`iterator&amp;` as a result,
        /// `return *this`).  Not for functions with exception states, they are not scheduled.  Option slw: "0" off</summary>
        bool waited(long w) {
            waits = 0; if (opts.Get("slw") == "0" || fn.eh is not null) return false;
            foreach (var s in sts()) {
                if (s.kind != "store" || s.dn is not { op: "m" } m || m.a[1] is not null || m.a[0] is not { op: "r" } r || r.i != w || s.k < 0 || s.k >= ins.Count || ins[s.k] is not { mn: "mov" } x || x.ops[0].k != "m" || x.ops[0].@base is not { } b) continue;
                bool foreign = false; long lo = B0[blk[s.k]].start; string? v = x.ops[1].k == "r" ? x.ops[1].reg : null;
                for (long k = s.k - 1; k >= lo && s.k - k < 60; k--) {
                    var y = ins[k]; if (y.mn is "call" || y.mn[0] == 'j' || written(y).Contains(b) || v is not null && written(y).Contains(v)) break;
                    if (foreign && y.mn == "mov" && y.ops[0].k == "r" && y.ops[1].k == "m" && reads(ins[k + 1]).Has(y.ops[0].reg!)) { waits++; break; }
                    if (y.ops.Any(o => o.k == "m" && o.@base != b && o.@base != "rsp") && y.mn != "lea") foreign = true;
                }
            }
            return waits > 0;
        }
        /// <summary>webs of the text that ranked() found in front of the whole numbers; the base symbol of every web in the last list F() made</summary>
        public Lst<long> firsts = []; public List<(long at, int n)> selfzeros = []; public Dict<long, long>? symof; public Lst<string> firstnames = [];
        /// <summary>webs loaded from a local whose address was taken that ranked() found in front of the value made from them: that local is a class object with one member (a smart pointer)</summary>
        public Lst<long> holders = []; public Lst<string> cellnames = [];
        /// <summary>variables with more than one definition whose constant was read as a number somewhere (consts), and their names in the text: rcalt.sunk</summary>
        public Lst<long> waitwebs = []; public Lst<string> waitnames = [];
        /// <summary>one value in one register, as the machine code has it</summary>
        sealed class Life { public int id; public string r = ""; public HashSet<int> gaps = [], defs = []; public int apps, first = int.MaxValue, last = -1, len; public bool bound, konst = true, many, zero, alone, kept; public double prio; public Dictionary<long, int> at = []; }
        static readonly string? RWIN = env("RC_RWIN");
        static readonly double RKO = double.Parse(env("RKO_K") ?? "2", System.Globalization.CultureInfo.InvariantCulture);
        static readonly string[] FREE1 = ["rax", "rcx", "rdx", "r8", "r9", "r10", "r11"], FREE2 = ["rbx", "rdi", "rsi", "rbp", "r14", "r15", "r12", "r13"];
        /// <summary>which variables got their register in front of values that come first among whole numbers.  NColPrioritizeCandidates 10184d70 takes lives of a type class outside 1..4 (floats and aggregates) before every whole number, and
        /// NColDeterminePhysregAvail 10069570 gives each life the first register of NColMdGetPrefRegOrder 1009e500 that is free for it.  So: v holds a register that stands earlier in that order than the one of w, the register is free over
        /// the whole life of w but for v, and as a whole number w would have come before v (inside one block against several; the shorter one; the higher priority).  Then v is the only member of a class object (an iterator, a handle).
        /// Left out: registers wanted by a call, a parameter or a return next to them (windows, NColAddRegPrefRange 101850c0), constants (classes 4 and 5), and a v of more than 16 times the best priority of the whole numbers (NColMdAdjustPriority 10185150 puts it in front of them).
        /// The limits (2, 1.3, 16, twice the length and 3, 4 uses, the window of 18) are counted on test functions: the real priority needs the list in front of the allocator, which the bytes do not give (not verified in the code).  Option rko: "0" off</summary>
        void ranked() {
            firsts = []; selfzeros = []; holders = []; if (opts.Get("rko") == "0" || ins.Count > 1500 || ins.Any(x => x.rep) || order.Count == 0 || order[0] != fn.blocks[0].idx) return;
            int N = (int)ins.Count; var argc = new Dictionary<long, int>(); bool val = false; static bool ones(rcfn.Ins x) => x.mn == "or" && x.ops.Count == 2 && x.ops[0].k == "r" && x.ops[1] is { k: "i" } i && (i.val & 0xffffffff) == 0xffffffff;          // `or r,-1` is the constant -1: it reads nothing
            foreach (long i in order) foreach (var s in B[i].S) { if (s.kind == "ret" && s.e is not null) val = true; foreach (var n in s.nodes()) if (n.op == "call") argc[n.call.k] = Math.Max(argc.GetValueOrDefault(n.call.k), (int)n.call.ts.Count); }
            var J0 = fn.blocks.Where(b => b.term == "tail").Select(b => (int)b.end - 1).ToHashSet(); var R = new List<string>[N]; var W = new List<string>[N];
            for (int k = 0; k < N; k++) {
                var x = ins[k]; W[k] = [.. written(x)]; R[k] = [.. reads(x)];
                if (x.mn == "call") { R[k].RemoveAll(q => rcfn.ARG_G.Contains(q)); if (argc.TryGetValue(k, out int c)) R[k].AddRange(rcfn.ARG_G.Take(c)); else R[k].AddRange(rcfn.ARG_G); foreach (var o in x.ops) if (o.k == "r") R[k].Add(o.reg!); else if (o.k == "m") { if (o.@base is { } b1) R[k].Add(b1); if (o.index is { } b2) R[k].Add(b2); } }
                if (ones(x)) R[k].Remove(x.ops[0].reg!); if (x.mn == "jmp" && J0.Contains(k)) R[k].AddRange(rcfn.ARG_G); if (x.mn == "ret" && !val) R[k].Remove("rax"); R[k] = [.. R[k].Distinct()];
            }
            // definitions that reach the reads, one register after the other; one life = everything joined by reads
            var up = new List<int>(); var reg = new List<string>(); var dk = new List<int>(); int top(int a) { while (up[a] != a) a = up[a] = up[up[a]]; return a; } int make(string r, int k) { up.Add(up.Count); reg.Add(r); dk.Add(k); return up.Count - 1; }
            var J = fn.blocks.ToDictionary(b => b.idx, b => b); var useof = new Dictionary<(int, string), int>(); var defof = new Dictionary<(int, string), int>(); var IN = fn.blocks.ToDictionary(b => b.idx, _ => new Dictionary<string, HashSet<int>>());
            foreach (var b in fn.blocks) for (long k = b.start; k < b.end; k++) foreach (var r in W[k]) defof[((int)k, r)] = make(r, (int)k);
            var first = fn.blocks[0].idx; foreach (var r in FREE1.Concat(FREE2)) IN[first][r] = [make(r, -1)];
            var todo = new Queue<long>(fn.blocks.Select(b => b.idx));
            while (todo.Count > 0) {
                long i = todo.Dequeue(); var b = J[i]; var st = IN[i].ToDictionary(q => q.Key, q => q.Value); for (long k = b.start; k < b.end; k++) foreach (var r in W[k]) st[r] = [defof[((int)k, r)]];
                foreach (long t in b.succ) { if (!IN.TryGetValue(t, out var to)) continue; bool ch = false; foreach (var (r, S) in st) { if (!to.TryGetValue(r, out var Z)) to[r] = Z = []; foreach (int q in S) ch |= Z.Add(q); } if (ch) todo.Enqueue(t); }
            }
            foreach (var b in fn.blocks) {
                var st = IN[b.idx].ToDictionary(q => q.Key, q => q.Value);
                for (int k = (int)b.start; k < b.end; k++) {
                    foreach (var r in R[k]) if (st.TryGetValue(r, out var S) && S.Count > 0) { int a = top(S.First()); foreach (int q in S) up[top(q)] = a; useof[(k, r)] = a; }
                    foreach (var r in W[k]) { int q = defof[(k, r)]; if (useof.TryGetValue((k, r), out int a) && !(ins[k].mn is "call" or "lea" or "pop" || ins[k].mn.StartsWith("mov") || ins[k].mn.StartsWith("cvt") || ins[k].mn.StartsWith("set"))) up[top(q)] = top(a); st[r] = [q]; }
                }
            }
            var L = new Dictionary<int, Life>(); Life life(int q) { q = top(q); if (!L.TryGetValue(q, out var l)) L[q] = l = new Life { id = q, r = reg[q] }; return l; }
            void seen(Life l, int k, int n) { l.apps += n; l.first = Math.Min(l.first, k); l.last = Math.Max(l.last, k); if (k >= 0 && blk.Opt(k) is long b) l.at[b] = l.at.GetValueOrDefault(b) + n; }
            for (int q = 0; q < up.Count; q++) { var l = life(q); if (dk[q] < 0) { l.bound = true; l.konst = false; continue; } }
            foreach (var ((k, r), q) in defof) { var l = life(q); l.defs.Add(k); if (ins[k].mn is "call" or "rdtsc" or "cpuid" or "mul" or "div" or "idiv" or "cdq" or "cqo" || ins[k].mn == "cmpxchg" && r == "rax" || ins[k].mn == "imul" && ins[k].ops.Count == 1) l.bound = true; var x = ins[k]; bool c = x.ops.Count == 2 && (x.mn == "mov" && x.ops[1].k == "i" || ones(x) || x.mn == "xor" && x.ops[1].k == "r" && x.ops[0].reg == x.ops[1].reg || x.mn == "lea" && x.ops[1].@base is "rip" or "rsp"); if (!c) l.konst = false; seen(l, k, 1); }
            foreach (var ((k, r), q) in useof) { var l = life(q); if (ins[k].mn is "mov" or "lea") foreach (var o in ins[k].ops) if (o.k == "m" && o.@base == r) { l.zero |= o.disp == 0; l.alone |= o.index is null; } l.kept |= ins[k].mn == "mov" && ins[k].ops[0].k == "m" && ins[k].ops[0].@base == "rsp" && ins[k].ops[1].reg == r; int n = ins[k].ops.Count == 0 ? 1 : (int)ins[k].ops.Sum(o => o.k == "r" ? (o.reg == r ? 1 : 0) : o.k == "m" ? (o.@base == r ? 1 : 0) + (o.index == r ? 1 : 0) : 0); if (W[k].Contains(r) && ins[k].mn != "call" && ins[k].ops.Count > 0 && ins[k].ops[0].reg == r && ins[k].ops.Count == 1) n = 1; if ((ins[k].mn == "call" || J0.Contains(k)) && !ins[k].ops.Any(o => o.reg == r || o.@base == r || o.index == r) || ins[k].mn is "ret" or "cdq" or "cqo" or "div" or "idiv" or "mul" or "cdqe" or "cwde" or "cmpxchg" || ins[k].mn == "imul" && ins[k].ops.Count == 1 || ins[k].mn.StartsWith("sh") && ins[k].ops.Count == 2 && ins[k].ops[1].k == "r" && r == "rcx") l.bound = true; seen(l, k, Math.Max(1, n)); }
            // where each life is alive: behind instruction k
            var OUT = fn.blocks.ToDictionary(b => b.idx, _ => new HashSet<int>()); bool more = true;
            HashSet<int> walk(rcfn.Block b, bool mark) {
                var live = new HashSet<int>(OUT[b.idx]);
                for (int k = (int)b.end - 1; k >= b.start; k--) {
                    if (mark) foreach (int q in live) L[q].gaps.Add(k);
                    foreach (var r in W[k]) { int q = top(defof[(k, r)]); if (mark) L[q].gaps.Add(k); if (!useof.TryGetValue((k, r), out int u) || top(u) != q) live.Remove(q); } foreach (var r in R[k]) if (useof.TryGetValue((k, r), out int u)) live.Add(top(u));
                }
                return live;
            }
            while (more) { more = false; foreach (var b in fn.blocks.AsEnumerable().Reverse()) { var live = walk(b, false); foreach (long p in b.pred) if (OUT.TryGetValue(p, out var O)) foreach (int q in live) more |= O.Add(q); } }
            foreach (var b in fn.blocks) walk(b, true);
            // the value that should have come first says nothing when it was cut into regions or loaded again (16.128: X has one register for its whole life, is not cut and not loaded again; NColMinimizeRangeLiveness 100c7f00,
            // NColExtraLoad 100c9bc0, NColAttemptToReuseParamHome 10065930): a place in the frame that a register is stored to and a register is loaded from is such a value's home; the lives stored there and loaded from there are no w.  Option rkcut: "0" off
            var cutoff = new HashSet<int>(); if (opts.Get("rkcut") != "0") {
                var depth = new long[N]; long dd = 0; for (int k = 0; k < N; k++) { depth[k] = dd; var x = ins[k]; if (x.mn == "push") dd -= 8; else if (x.mn == "pop") dd += 8; else if (x.mn is "sub" or "add" && x.ops.Count == 2 && x.ops[0].reg == "rsp" && x.ops[1].k == "i") dd += x.mn == "sub" ? -x.ops[1].val : x.ops[1].val; }
                long? slot(rcfn.Op o, int k) => o.k == "m" && o.@base == "rsp" && o.index is null ? o.disp + depth[k] : null;
                var stored = new Dictionary<long, List<int>>(); var loadedAt = new Dictionary<long, List<int>>();
                for (int k = 0; k < N; k++) { var x = ins[k]; if (!x.mn.StartsWith("mov") || x.ops.Count != 2) continue; if (slot(x.ops[0], k) is long d && x.ops[1].k == "r") { if (!stored.TryGetValue(d, out var Ls)) stored[d] = Ls = []; Ls.Add(k); } else if (x.ops[0].k == "r" && slot(x.ops[1], k) is long e) { if (!loadedAt.TryGetValue(e, out var Ll)) loadedAt[e] = Ll = []; Ll.Add(k); } }
                foreach (var (d, S) in stored) if (loadedAt.TryGetValue(d, out var Ld)) { foreach (int k in S) if (useof.TryGetValue((k, ins[k].ops[1].reg!), out int u)) cutoff.Add(top(u)); foreach (int k in Ld) if (defof.TryGetValue((k, ins[k].ops[0].reg!), out int q)) cutoff.Add(top(q)); }
            }
            var X = L.Values.Where(l => l.apps > 0 && l.gaps.Count > 0 && (Array.IndexOf(FREE1, l.r) >= 0 || Array.IndexOf(FREE2, l.r) >= 0) && !(l.bound && l.defs.Count == 0 && FREE2.Contains(l.r)) && !(FREE2.Contains(l.r) && l.apps == l.defs.Count)).ToList();
            var (LP, _) = loops(fn.blocks.ToDict(b => b.idx, b => new Lst<long>(b.succ.Where(J.ContainsKey)))); var deep = fn.blocks.ToDictionary(b => b.idx, b => (int)LP.Values.Count(l => l.Has(b.idx)));
            var press = fn.blocks.ToDictionary(b => b.idx, b => X.Count(l => l.at.ContainsKey(b.idx) || l.gaps.Any(k => k >= b.start && k < b.end))); int C = press.Values.DefaultIfEmpty(0).Max() + 4;
            foreach (var l in X) {
                l.many = blk.Opt(l.first) != blk.Opt(l.last) || l.first < 0 || l.at.Count > 1; l.len = l.last - l.first;
                if (!l.many) l.prio = N - l.len; else foreach (var b in fn.blocks) { int n = l.at.GetValueOrDefault(b.idx); if (n == 0 && !l.gaps.Any(k => k >= b.start && k < b.end)) continue; l.prio += (double)(n > 0 ? (C - press[b.idx]) * n * 8 : -press[b.idx]) * Math.Pow(4, deep[b.idx]); }
            }
            double best = LP.Count == 0 ? 1e9 : X.Where(l => !l.many && !l.konst).Select(l => l.prio).DefaultIfEmpty(1).Max();
            // zero for n neighbouring members, in the n-th free register: every member of a local object had a zero of its own (served first, one register each, NColPrioritizeCandidates 10184d70), and only one of them is left
            // behind the allocator.  `p->a = p->b = 0` has one value and takes the first.  Option bz: "0" off
            if (opts.Get("bz") != "0") foreach (var b in fn.blocks) for (int j = (int)b.start; j < b.end; j++) {
                if (ins[j] is not { mn: "xor" } x || x.ops[0].k != "r" || x.ops[1].k != "r" || x.ops[0].reg != x.ops[1].reg || x.ops[0].reg is not { } r || Array.IndexOf(FREE1, r) < 1) continue; var z = life(defof[(j, r)]); if (z.defs.Count != 1 || !z.konst || Enumerable.Range(0, ins.Count).Any(k => k != j && zeroes(ins[k], r))) continue;
                var U = useof.Where(q => q.Key.Item2 == r && top(q.Value) == z.id).Select(q => q.Key.Item1).Order().ToList(); if (U.Count < 2 || U[^1] >= b.end) continue; var S = U.Select(k => ins[k]).ToList();
                if (S.Any(y => y.mn != "mov" || y.ops[0].k != "m" || y.ops[0].w != 64 || y.ops[1].reg != r || y.ops[0].@base is null or "rsp" || y.ops[0].@base != S[0].ops[0].@base || y.ops[0].index is not null)) continue;
                var O = S.Select(y => y.ops[0].disp).Order().ToList(); if (Enumerable.Range(1, O.Count - 1).Any(i => O[i] != O[i - 1] + 8)) continue;
                bool taken(string q) => L.Values.Any(u => u.r == q && u.gaps.Overlaps(z.gaps)) || Enumerable.Range(j, (int)b.end - j).Any(k => ins[k].mn == "call" && rcfn.ARG_G.Contains(q)) || q == "rax" && (Enumerable.Range((int)b.start, j - (int)b.start).Any(k => ins[k].mn == "call") || ret is not null && ins[b.end - 1].mn == "ret");
                if (FREE1.TakeWhile(q => q != r).Count(q => !taken(q)) == U.Count - 1) selfzeros.Add((O[0], U.Count));
            }
            // a register that a call, the entry or the return wants next to the beginning of w
            // rax only for a value that takes the result of the call and still lives there: its window ends with it (NColPrioritizeCandidates 10184d70, step 3a)
            bool result(int k, int at) {
                if (defof.TryGetValue((k, "rax"), out int q) && life(q) is var z && z.apps > 1 && z.last >= at) return true;
                for (int j = k + 1; j < Math.Min(N, k + 8); j++) { if (ins[j].mn == "mov" && ins[j].ops[1].k == "r" && ins[j].ops[1].reg == "rax" && ins[j].ops[0].k == "r" && defof.TryGetValue((j, ins[j].ops[0].reg!), out int c) && life(c).last >= at) return true; if (W[j].Contains("rax")) break; }
                return false;
            }
            bool wanted(string r, Life w) {
                for (int k = Math.Max(0, w.first - 18); k < Math.Min(N, w.first + 18); k++) if (ins[k].mn is "call" && (r == "rax" ? k < w.first && (RWIN == "0" || result(k, w.first)) : rcfn.ARG_G.Contains(r) && k >= w.first) || r == "rax" && ins[k].mn == "ret" || r == "rcx" && ins[k].mn.StartsWith("sh") && ins[k].ops.Count == 2 && ins[k].ops[1].k == "r") return true;
                return w.first < 18 && rcfn.ARG_G.Contains(r);
            }
            if (env("RKO_SHOW") == "1" && fn.eh is not null) print("RKO eh"); if (env("RKO_SHOW") == "2") foreach (var l in X.OrderBy(l => l.first)) print($"LIFE {l.r} {(l.first < 0 ? "entry" : hex(ins[l.first].addr))}..{(l.last < 0 ? "" : hex(ins[l.last].addr))} {(l.many ? "many" : "one")} {l.prio} apps {l.apps}{(l.bound ? " bound" : "")}{(l.konst ? " const" : "")}");
            var hit = new List<Life>();
            var heads = order.SelectMany(i => B[i].S).Where(s => s.kind == "def" && s.d.IsInt).GroupBy(s => (int)s.k).ToDictionary(g => g.Key, g => g.First());
            // every definition is a load from a local in memory: likely the member of a class object
            bool cell(int k) => heads.TryGetValue(k, out var h) && h.e is { op: "m", T: { n: >= 1 and <= 8 } } m && m.a[0] is null && m.a[1] is null && m.mem.so is not null;
            // (a load the lifter has joined with another one of the same place has no statement left)
            bool again(int k, Life v) => !heads.ContainsKey(k) && ins[k] is { mn: "mov" } x && x.ops[1].k == "m" && v.defs.Any(j => cell(j) && ins[j].ops[1].@base == x.ops[1].@base && ins[j].ops[1].disp == x.ops[1].disp && ins[j].ops[1].index == x.ops[1].index);
            bool loaded(Life v) => v.defs.Any(cell) && v.defs.All(k => cell(k) || again(k, v));
            // NColDeterminePhysregUseable 10068d50: a value whose last read is `lea B,[v+d]` wishes for the register of B, and gets it when B was served before and its register is free.  A v that stands somewhere else was served first
            if (opts.Get("rkw") != "0") foreach (var v in X) {
                if (v.konst || v.bound || !FREE1.Contains(v.r) || ins[v.last] is not { mn: "lea" } e || e.ops[0] is not { k: "r", w: 64 } to || to.reg == v.r || e.ops[1].@base != v.r || e.ops[1].index is not null || !useof.TryGetValue((v.last, v.r), out int u0) || top(u0) != v.id) continue;
                if (L.GetValueOrDefault(top(defof[(v.last, to.reg!)])) is not { } w || !loaded(v)) continue;
                // w would have come first as a whole number: it lies in one block, or it has more appearances than the three of v (load, test, address)
                if (w.many && w.apps < 4 || L.Values.Any(z => !ReferenceEquals(z, v) && z.r == to.reg && z.gaps.Overlaps(v.gaps))) continue; foreach (int k in v.defs) if (cell(k) && !holders.Contains(heads[k].dw)) holders.Add(heads[k].dw);
                if (env("RKO_SHOW") == "1") print($"RKO wish v {v.r} @{string.Join(",", v.defs.Select(k => hex(ins[k].addr) + ":" + (heads.TryGetValue(k, out var h) ? h.e!.op + " " + h.e : "?")))} apps {v.apps} last {hex(ins[v.last].addr)} w {w.r} {(w.many ? "many" : "one")} apps {w.apps}");
            }
            // the window: v got its value from the register R of a call's result, and w took R within the 15 instructions that keep it for v.  NColProcessCandidate 10068300 takes the window away when v itself is served
            // (15 tuples, labels and block marks counted, and only as far as the stretch of the list goes in which v lives without a gap)
            bool near(int a, int b) => b - a + 3 * fn.blocks.Count(q => q.start > a && q.start <= b) <= 9;
            // a block without a way out (`if (!p) throw`) stood in between and was put to the end of the function: v does not live in it
            bool cold(int a, int b) => fn.blocks.Any(q => q.end > a && q.end <= b && q.succ.Any(t => J.TryGetValue(t, out var z) && z.start > b && z.succ.Count == 0 && ins[z.end - 1].mn != "ret"));
            // a life has one window, at the first of its copies (one copy behind two calls whose ends were joined afterwards: the bytes do not show where it lay, no proof); and a window in front of the ones already there is lost (NColAddRegPrefRange 101850c0 forgets to move the head of its list): lives are entered in the order of their first appearance
            bool copy(int k, out string q, out Life from) { (q, from) = ("", null!); if (ins[k] is not { mn: "mov" } x || x.ops[1].k != "r" || x.ops[1].reg is not { } y || !FREE1.Contains(y) || !useof.TryGetValue((k, y), out int u) || L[top(u)] is not { bound: true } f || !f.defs.Any(z => ins[z].mn == "call")) return false; (q, from) = (y, f); return true; }
            // the head: the first life with a window for this register; what comes in front of it later is not found any more
            bool lost(Life v, int k, string q) {
                foreach (var u in X.Where(u => u.first < v.first).OrderBy(u => u.first)) {
                    int at = -1; foreach (int z in u.defs.Order()) if (at < 0 && copy(z, out var p, out _) && p == q) at = z;
                    if (at < 0 && ins[u.last] is { mn: "mov" } e && e.ops[0].k == "r" && e.ops[0].reg == q && e.ops[1].reg == u.r) at = u.last; if (at >= 0) return at > k;
                }
                return false;
            }
            if (opts.Get("rko") != "1") foreach (var v in X) {
                if (v.konst || v.bound || !v.many) continue;
                foreach (int k in v.defs) {
                    if (!copy(k, out var q, out var from) || v.defs.Any(z => z < k && copy(z, out _, out _)) || from.defs.Count(z => ins[z].mn == "call") > 1 || lost(v, k, q)) continue;
                    var w = X.FirstOrDefault(w => w.r == q && !w.bound && !w.konst && !w.many && w.first > k && near(k, w.first) && Enumerable.Range(k, w.first - k).All(j => v.gaps.Contains(j) && (j == k || !v.defs.Contains(j) && ins[j].mn is not ("jmp" or "ret"))) && !cold(k, w.first) && !w.kept && blk.Opt(w.first) is not null && v.prio < 16 * best &&
                        FREE1.Any(r => r != q && !wanted(r, w) && !L.Values.Any(z => z.r == r && z.gaps.Overlaps(w.gaps))));
                    if (w is null) continue;
                    if (env("RKO_SHOW") == "1") print($"RKO window v {v.r} @{hex(ins[k].addr)} {v.prio} before w {w.r} @{hex(ins[w.first].addr)} {w.prio}");
                    foreach (int z in from.defs) v.defs.Add(z); hit.Add(v); break;
                }
            }
            // one life inside the other, a call between both beginnings and both ends: whatever the list held there (labels, moves that are gone), the outer one is the longer one, and the scheduler moves nothing over a call.  Option rkn: "0" off
            bool nest = opts.Get("rkn") != "0"; bool calls(int a, int b) => Enumerable.Range(a, Math.Max(0, b - a)).Any(k => ins[k].mn == "call");
            bool inside(Life w, Life v) => nest && v.defs.Count == 1 && w.defs.Count == 1 && calls(v.first, w.first) && calls(w.last, v.last);
            // (with exception states a store into the frame that kept a value alive may be gone from the bytes: not decided there)
            if (fn.eh is null || env("RKO_EH") == "1") foreach (var v in X) {
                if (v.konst || v.bound || v.defs.Count == 0) continue; var O = FREE1.Contains(v.r) ? FREE1 : FREE2; int a = Array.IndexOf(O, v.r);
                foreach (var w in X) {
                    if (ReferenceEquals(v, w) || w.konst || w.bound || cutoff.Contains(w.id) || Array.IndexOf(O, w.r) <= a || !w.gaps.Overlaps(v.gaps)) continue;
                    if (!(!w.many && v.many ? v.prio < 16 * best : !w.many && !v.many ? v.len > 2 * w.len + 3 || inside(w, v) : w.many && v.many && w.prio > 0 && w.prio > (loaded(v) ? Math.Min(RKO, 1.3) : RKO) * v.prio)) continue;
                    // rbp and r13 cost a byte more as the base of an address without a distance, r12 as one without an index: for a life that is one in a mov or lea they stand at the end (NColMdAddToPreferences 10069010)
                    if (v.r is "rbp" or "r13" && w.zero || v.r == "r12" && w.alone) continue;
                    // a register that another life gives up in the very instruction that begins w is not free for w (last part of NColDeterminePhysregAvail: the free stretch begins at the defining tuple and the register is one of its operands)
                    if (L.Values.Any(u => u.r == v.r && !ReferenceEquals(u, v) && u.last == w.first)) continue;
                    if (O == FREE1 && wanted(v.r, w) || X.Any(u => u.r == v.r && !ReferenceEquals(u, v) && u.gaps.Overlaps(w.gaps)) || O == FREE1 && L.Values.Any(u => u.r == v.r && !ReferenceEquals(u, v) && u.gaps.Overlaps(w.gaps))) continue;
                    if (env("RKO_SHOW") == "1") print($"RKO v {v.r} @{string.Join(",", v.defs.Select(k => hex(ins[k].addr)))} {(v.many ? "many" : "one")} {v.prio} before w {w.r} @{string.Join(",", w.defs.Select(k => hex(ins[k].addr)))} {(w.many ? "many" : "one")} {w.prio}");
                    hit.Add(v); break;
                }
            }
            // a life served in front of all whole numbers finds every register free that only they hold: the ones in front of its own are held by others of its kind, or by calls and parameters
            for (bool ch = true; ch;) {
                ch = false; foreach (var v in hit.ToList()) {
                    var O = FREE1.Contains(v.r) ? FREE1 : FREE2; bool turn = O.TakeWhile(r => r != v.r).All(r => X.Any(x => x.r == r && !ReferenceEquals(x, v) && (hit.Contains(x) || x.bound) && x.gaps.Overlaps(v.gaps)) || O == FREE1 && wanted(r, v) || r is "rbp" or "r13" && v.zero || r == "r12" && v.alone);
                    if (!turn) { if (env("RKO_SHOW") == "1") print($"RKO not first {v.r}"); hit.Remove(v); ch = true; }
                }
            }
            foreach (var v in hit) {
                var G = order.SelectMany(i => B[i].S).Where(s => s.kind == "def" && s.d.IsInt && v.defs.Contains((int)s.k)).Select(s => s.dw).Distinct().ToList();
                foreach (long w in G) if (!firsts.Contains(w) && order.SelectMany(i => B[i].S).Where(s => s.kind == "def" && s.d.IsInt && s.dw == w).All(s => v.defs.Contains((int)s.k))) firsts.Add(w);
                if (loaded(v)) foreach (long w in G) if (!holders.Contains(w)) holders.Add(w);          // the local it is loaded from is the object: the optimizer reads that one, not the copy
            }
        }
        /// <summary>the register of a zero that two blocks share.  `xor ecx, ecx` for two or more 8-byte stores in a last block where rax holds at most the value of the return, copied from a parameter: alone in its block the zero would have
        /// got rax.  A zero that another block needs too is one value over both (one life, made anew in each: record of rcncol, mesa 0x140ab7190), and it takes the first register free in all of them (NColDeterminePhysregAvail 10069570):
        /// rax was taken in the other block.  So the store of a lone zero there, made by the same `xor ecx, ecx`, belongs to it and is a plain `= 0`; the operand of a memset (CgiMemset 10153e30) is a value of its own.
        /// Option zshare: "0" off</summary>
        string? sharedzero() {
            if (opts.Get("zshare") == "0") return null; bool hands = any(sts(), s => s.kind == "ret" && s.e is not null);
            foreach (var b in fn.blocks) {
                if (b.end - b.start < 4 || ins[b.end - 1].mn != "ret") continue;
                for (long j = b.start; j < b.end; j++) {
                    if (ins[j] is not { mn: "xor" } x || x.ops[0].k != "r" || x.ops[1].k != "r" || x.ops[0].reg != x.ops[1].reg || x.ops[0].reg is not { } r || r == "rax" || !FREE1.Contains(r)) continue;
                    var S = new List<long>(); long c = -1; bool ok = true; for (long k = j + 1; k < b.end - 1 && ok; k++) {
                        var y = ins[k]; if (y.mn == "call" || written(y).Contains(r)) break; bool store = y.mn == "mov" && y.ops[0].k == "m" && y.ops[0].w == 64 && y.ops[1].k == "r" && y.ops[1].reg == r;
                        if (store) S.Add(k); else if (reads(y).Has(r)) ok = false; else if (written(y).Contains("rax")) { if (c >= 0 || y.mn != "mov" || y.ops[1].k != "r" || !FREE2.Contains(y.ops[1].reg)) ok = false; c = k; } else if (reads(y).Has("rax")) ok = false;
                    }
                    if (!ok || S.Count < 2 || c < 0 && hands || c > S[^1] || S.Any(k => ins[k].ops[0].@base is null or "rsp")) continue;
                    if (!fn.blocks.Any(o => o.idx != b.idx && Enumerable.Range((int)o.start, (int)(o.end - o.start)).Any(k => zeroes(ins[k], r)))) continue; if (c < 0) return r;
                    string q = ins[c].ops[1].reg!; var D = Enumerable.Range(0, (int)ins.Count).Where(k => written(ins[k]).Contains(q) && !(ins[k].mn == "pop" || ins[k].mn == "mov" && ins[k].ops[1].k == "m" && ins[k].ops[1].@base == "rsp")).ToList();
                    if (D.Count == 1 && ins[D[0]] is { mn: "mov" } p && p.ops[1].k == "r" && rcfn.ARG_G.Contains(p.ops[1].reg) && blk.Opt(D[0]) == fn.blocks[0].idx) return r;
                }
            }
            return null;
        }
        static bool zeroes(rcfn.Ins x, string r) => x.mn == "xor" && x.ops.Count == 2 && x.ops[0].k == "r" && x.ops[1].k == "r" && x.ops[0].reg == r && x.ops[1].reg == r;
        /// <summary>does the conditional move k choose between two addresses of the frame?  Then it is a `?:` with two objects as results (`max(a, b)` that hands back a reference): the operands name the objects in the order of the arms,
        /// and of two cells with one size and one number of references the one that reached it first comes first (ColorStackElements 100e1b40); `p = &amp;b; if (..) p = &amp;a;` names them the other way round.  Option cond: "arm" off, "sel" every conditional move</summary>
        bool oftwo(long k) {
            if (opts.Get("cond") == "arm" || ins[k].ops.Count != 2 || ins[k].ops[1].k != "r") return false; long lo = B0[blk[k]].start; bool frame(string r) { for (long j = k - 1; j >= lo; j--) if (written(ins[j]).Contains(r)) return ins[j].mn == "lea" && ins[j].ops[1].@base == "rsp"; return false; }
            if (frame(ins[k].ops[0].reg!) && frame(ins[k].ops[1].reg!)) return true;
            // `(c ? 0 : p) == 0`: with a branch the arm that sets the constant knows the answer of the test behind it, and the jump would go there at once (GoptConstantFoldCompareBlk 101119f0, the same as `nested` with the constant in the source of the cmov); a conditional move with the test behind it was one expression
            bool known(string r) { for (long j = k - 1; j >= lo; j--) if (written(ins[j]).Contains(r)) return ins[j].mn == "mov" && ins[j].ops[1].k == "i" || ins[j].mn == "xor" && ins[j].ops[1].k == "r" && ins[j].ops[1].reg == r; return false; }
            return k + 2 < ins.Count && ins[k + 1] is { mn: "test" } t && t.ops[0].k == "r" && t.ops[1].k == "r" && t.ops[0].reg == ins[k].ops[0].reg && t.ops[1].reg == t.ops[0].reg && ins[k + 2].mn is "je" or "jne" && B0[blk[k]].end == k + 3 &&
                (known(ins[k].ops[0].reg!) || known(ins[k].ops[1].reg!));
        }
    }
}
