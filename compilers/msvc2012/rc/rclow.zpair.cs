/// <summary>rclow: zeros written as constants into objects of the frame are floats</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many zero stores zeropairs() made floats</summary>
        public long zpairs;
        /// <summary>`mov qword [f],0; mov dword [f+8],0`: a vector of three float zeros.  CmdIdentifyImmedCandidates 10067bc0 puts a whole number 0 that is stored twice (4 or 8 bytes) into a register; a float 0 stored into an object of the frame becomes a whole number
        /// only behind that (GrgAvoidFpConstantLoads 1016ad10) and stays a constant, and PpSsaCombineStores 1007de40 joins two neighbours to one store of 8 bytes.  So two constants 0 of this kind in one block, no call between them, are
        /// floats (one of them may be a whole number; the bytes do not say which).  Over a call the register would have to be a saved one and may not pay (0x140f26960: two far zeros of pointers stay constants).  Probes z6: f1, f7, f10 (floats: constants) against f2, f3 (whole numbers: `xor`); through a pointer both use the register (f5, f6).  Option zprs: "0" off, "1" one block (default), "2" on one way while a callee-saved register is free</summary>
        void zeropairs() {
            zpairs = 0; string how = opts.Get("zprs") is { IsNone: false } f ? (string)f : env("RC_ZPRS") ?? "1"; if (how == "0") return;
            var Z = new List<(long b, St s)>();
            foreach (long i in order) foreach (var s in B[i].S) {
                if (s.kind != "store" || s.x == "vol" || s.k < 0 || s.k >= ins.Count || s.dn is not { op: "m" } m || m.T.n is not (4 or 8) || m.mem.so is null || m.a.Any(a => a is not null)) continue;
                var x = ins[s.k]; if (x.mn != "mov" || x.ops.Count != 2 || x.ops[0].k != "m" || x.ops[0].w != 8 * m.T.n || x.ops[1].k != "i" || x.ops[1].val != 0 || fn.eh is not null && fn.eh.cell is not null && fn.eh.cell.TryGet(s.k, out _)) continue;
                if (s.e is { op: "c" } c && c.x.IsInt && (Int)c.x == 0 || s.e is { op: "f" }) Z.Add((i, s));
            }
            if (Z.Count < 2) return;
            var used = new HashSet<string>(); foreach (var x in ins) { if (x.mn is "push" or "pop") continue; foreach (string w in written(x)) if (rcfn.SAVED.Contains(w)) used.Add(w); }
            bool free = !new[] { "rbx", "rsi", "rdi", "rbp", "r12", "r13", "r14", "r15" }.All(used.Contains); var below = new Dictionary<long, HashSet<long>>();
            HashSet<long> past(long i) { if (below.TryGetValue(i, out var S)) return S; S = []; var T = new Stack<long>(goes(i)); while (T.Count > 0) { long n = T.Pop(); if (B.Has(n) && S.Add(n)) foreach (long q in goes(n)) T.Push(q); } return below[i] = S; }
            var P = new HashSet<St>(ReferenceEqualityComparer.Instance);
            // an object of 8 bytes that is set or read as one whole number elsewhere is a pointer or a count, no pair of floats
            bool whole(St s) => s.dn.T.n == 8 && s.dn.mem.so is long o && any(sts(), t => !ReferenceEquals(t, s) && t.nodes().Any(n => n is { op: "m" } && n.T is { c: not 5, n: 8 } && n.mem.so == o && !Z.Any(z => ReferenceEquals(z.s.dn, n))));
            bool near(St s, St t) { long lo = min(s.k, t.k), hi = max(s.k, t.k); for (long j = lo + 1; j < hi; j++) if (ins[(int)j].mn == "call") return false; return true; }
            foreach (var (i, s) in Z) if (Z.Any(q => !ReferenceEquals(q.s, s) && (how == "2" && free && (past(i).Contains(q.b) || past(q.b).Contains(i)) || q.b == i && near(s, q.s))) && !whole(s)) P.Add(s);
            foreach (long i in Z.Select(z => z.b).Distinct()) B[i].S = [.. B[i].S.SelectMany(s => {
                if (!P.Contains(s) || s.e is { op: "f" }) return (Lst<St>)[s]; zpairs++;
                if (s.dn.T.n == 4) { s.dn.T = (5, 4); s.e = new N("f", null, (5, 4), 0.0); return (Lst<St>)[s]; }
                var (sc, d, va, so) = s.dn.mem;
                return [.. new long[] { 0, 1 }.Select(j => new St("store", Val.Of(new N("m", s.dn.a.Select(y => y?.copy()), (5, 4), new Mem(sc, d, va, so + 4 * j))), new N("f", null, (5, 4), 0.0), s.k, s.x))];
            })];
            if (zpairs > 0) scan();
        }
    }
}
