using static rclow;
/// <summary>rcclean: what MscClean 1013fa90 leaves in the bytes.  It is the last pass in front of the scheduler (dop2_PreEncode 10092050): one walk over the instructions with groups of
/// registers known to hold the same value and the places and constants equal to them.  A label empties the groups (l. 86-93), a conditional jump does not.  A load of a
/// place that a register still holds becomes a copy of that register (l. 276-401), a constant a register holds becomes that register (l. 420-435), a reader of the younger
/// register of a group reads the older one when that costs no prefix more (l. 236-272).  Nothing behind it takes away what is no longer read, so a copy without a reader
/// is the mark of a second load or of readers that went over to the source; everywhere else LgoDeadCode 1007bb90 has deleted such a copy.  One more origin: a compare
/// the late flow phase took away (FgDoLateFlowOptsOnce 100b3600) leaves its operand (found by the second reader of this area; no inverse yet)</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>blocks in the order of the bytes: the one in front of b when b can only be reached by falling into it (no label between them)</summary>
        rcfn.Block? above(rcfn.Block b) {
            if (b.pred.Count != 1 || !B0.TryGet(b.pred[0], out var p) || p.end != b.start) return null;
            return p;
        }
        /// <summary>what register r is known to equal in front of instruction k: "load" a place loaded into it or stored from it that still stands, "const" a constant,
        /// "" nothing.  Walks back to the last label; a call and a store that may touch the place end it (l. 442-503), and so does a new value of a register in its address</summary>
        public string standing(long k, string r) {
            var b = fn.blocks.First(c => c.start <= k && k < c.end); long j = k - 1; Lst<rcfn.Ins> Z = [];
            for (rcfn.Block? c = b; c is not null; c = above(c), j = c is null ? 0 : c.end - 1)
                for (; j >= c.start; j--) {
                    var x = ins[j]; var o = x.ops;
                    bool load = x.mn is "mov" && o[0].k == "r" && o[0].reg == r && o[1].k == "m", put = x.mn is "mov" && o[0].k == "m" && o[1].k == "r" && o[1].reg == r;
                    if (load || put) {
                        var m = load ? o[1] : o[0];
                        if (!(load && (m.@base == r || m.index == r)) && !any(Z, z => z.mn == "call" || any(written(z), q => q == m.@base || q == m.index) || stores(z) is { } q2 && !apart(q2, m))) return "load";
                        if (load) return "";
                    } else if (written(x).Contains(r)) {
                        if (x.mn == "xor" && o[1].k == "r" && o[1].reg == r || x.mn == "mov" && o[1].k == "i") return "const";
                        if (x.mn == "mov" && o[1].k == "r" && o[1].w >= 32) { r = o[1].reg!; continue; }
                        return "";
                    }
                    Z.Add(x);
                }
            return "";
        }
        /// <summary>the place an instruction writes, null: none</summary>
        static rcfn.Op? stores(rcfn.Ins z) => Py.on(z.ops) && z.ops[0].k == "m" && !(z.mn is "cmp" or "test" or "bt" or "push" || z.mn.StartsWith("comis", "ucomis")) ? z.ops[0] : null;
        /// <summary>two places of one base that do not overlap</summary>
        static bool apart(rcfn.Op a, rcfn.Op b) => a.@base == b.@base && a.index == b.index && a.scale == b.scale && a.target is null == b.target is null &&
            (start(a) + fdiv(a.w, 8) <= start(b) || start(b) + fdiv(b.w, 8) <= start(a));
        /// <summary>where a place begins, from its registers on: a global's own address (its displacement counts from the instruction)</summary>
        static long start(rcfn.Op a) => a.target ?? a.disp;
        /// <summary>does an instruction behind the copy `mov r2,r1` at k read r1 before the next label, r1 and r2 unchanged</summary>
        public bool readon(long k, string r2, string r1) {
            var b = fn.blocks.First(c => c.start <= k && k < c.end); long j = k + 1;
            while (true) {
                for (; j < b.end; j++) {
                    if (reads(ins[j]).Has(r1) && ins[j].mn != "call") return true;
                    if (any(written(ins[j]), q => q == r1 || q == r2)) return false;
                }
                var n = fn.blocks.FirstOrDefault(c => c.start == b.end && c.idx != b.idx);      // the block whose bytes follow
                if (n is null || above(n) is null) return false;
                b = n; j = b.start;
            }
        }
        /// <summary>variables whose address was taken in front of the optimizer</summary>
        public Set<long> byref = [];
        /// <summary>`setcc r; test r,r; jcc` in one block, nobody else reads r: the condition was kept in a variable.  GoptSingleUseCopyProp 1010c770 moves the only definition of a
        /// variable into its only use (GoptSingleUseCpropUse 1010d710, GoptSingleUseCopyPropLegal 1009b880), and GoptConstantFold makes the test of a question one compare.  It
        /// keeps the definition when the variable is in the set of aliased symbols (TLS +0xec14, bit 0x10 of the symbol's +0x3a: l. 66-83 and 444-448, GoptSingleUseCpropAliasRefSym
        /// 10197e90).  AllocateSymAliasInfoStructs 1006f7d0 (l. 72, 270-273) puts a symbol there when ComputeAddressTaken 1010be60 (l. 165-222) saw its address as an operand: `const
        /// bool&amp; b = c`, a pointer or reference to it, element 0 of an array.  (An argument by reference of an inline function is gone by then: probe bt2 g_byref, m_out)
        /// Not when a volatile access can follow: ComputeReachesAndAliases 101ca080 lets it read and write every symbol whose address was taken, whether that address leaves the
        /// function or not (the set of ComputePointsAtSets 1006fe90), so RewriteAsGlobregs 100e1f70 would leave a store into the variable's cell behind the `setcc` (probe tw3).
        /// Without that store the variable had a second reader instead (`twice`).  A volatile access that shows in the bytes: a locked instruction</summary>
        public bool aliased(St s, St q) {
            if (s.k >= ins.Count || opts.Get("aref") == "0" || pweb.Contains(s.dw)) return false;
            var x = ins[s.k];
            if (!x.mn.StartsWith("set", StringComparison.Ordinal) || x.ops[0].k != "r") return false;
            string r = x.ops[0].reg!; var b = fn.blocks.First(c => c.start <= s.k && s.k < c.end);
            for (long k = s.k + 1; k < b.end; k++) {
                if (reads(ins[k]).Has(r)) {
                    var y = ins[k];
                    if (y.mn != "test" || y.ops[0].k != "r" || y.ops[1].k != "r" || y.ops[0].reg != r || y.ops[1].reg != r || !(q.kind == "br" || q.kind == "def" && q.e!.op == "fl")) return false;
                    if (opts.Get("aref") != "1" && locked(k)) return false;
                    byref.Add(s.dw);
                    return true;
                }
                if (written(ins[k]).Contains(r)) return false;
            }
            return false;
        }
        /// <summary>can a locked instruction follow instruction k</summary>
        bool locked(long k) {
            bool any(long a, long b) => range(a, b).Any(j => ins[j].@lock || ins[j].mn == "xchg" && ins[j].ops.Any(o => o.k == "m"));
            var b = fn.blocks.First(c => c.start <= k && k < c.end); Set<long> seen = []; Lst<long> todo = [.. b.succ];
            if (any(k + 1, b.end)) return true;
            while (todo.Count > 0) {
                long q = todo.Pop();
                if (seen.Has(q) || q >= fn.blocks.Count) continue;            // (a jump out of the function has no block)
                seen.Add(q);
                if (any(fn.blocks[q].start, fn.blocks[q].end)) return true;
                todo.Extend(fn.blocks[q].succ);
            }
            return false;
        }
        static readonly Set<string> FOLDED = ["add", "sub", "and", "or", "xor", "inc", "dec", "not"];
        /// <summary>PpSsaFoldMemOpEq 10185610: `r = [M]; r = r op x; [M] = r` becomes one instruction on [M] when the store is the only reader of the result (l. 43-46), the
        /// operation is add, and, dec, inc, not, or, sub or xor (l. 47-58), the loaded value has no other reader (MatchPattern1 10185960, MatchPattern2 10185990; MatchPattern3
        /// 101859d0: the place is the operation's own second operand, commutative ones only, l. 77), all in one block with nothing in between that touches the operands
        /// (l. 78-84), and the store is not volatile (l. 38).  Standing there in three instructions with the result in rax: the function returns it</summary>
        public bool unfolded(rclow.N n) {
            if (n.op != "r" || n.d!.Count != 1 || opts.Get("rmw") == "0") return false;
            var st = n.d.First().st;
            if (st is null || st.kind != "def" || st.k >= ins.Count) return false;
            long p = st.k; var y = ins[p];
            if (!FOLDED.Has(y.mn) || y.@lock || y.ops[0].k != "r" || y.ops[0].reg != "rax") return false;
            var b = fn.blocks.First(c => c.start <= p && p < c.end);
            for (long k = p + 1; k < b.end; k++) {
                var x = ins[k];
                if (x.mn == "mov" && x.ops[0].k == "m" && x.ops[1].k == "r" && x.ops[1].reg == "rax" && x.ops[1].w == y.ops[0].w) {
                    var m = x.ops[0];
                    bool here(rcfn.Op o) => o.k == "m" && o.@base == m.@base && o.index == m.index && o.scale == m.scale && o.target is null == m.target is null && start(o) == start(m) && o.w == m.w;
                    bool free(long i, long j) => !any(range(i, j), q => ins[q].mn == "call" || any(written(ins[q]), r => r == m.@base || r == m.index) || stores(ins[q]) is { } z && !apart(z, m));
                    if (m.@base == "rax" || m.index == "rax" || !free(p + 1, k)) return false;
                    if (y.ops.Count > 1 && here(y.ops[1])) return y.mn != "sub";
                    for (long q = p - 1; q >= b.start; q--)
                        if (written(ins[q]).Contains("rax")) return ins[q].mn == "mov" && here(ins[q].ops[1]) && free(q + 1, p) && !any(range(q + 1, p), j => reads(ins[j]).Has("rax"));
                    return false;
                }
                if (reads(x).Has("rax") && x.mn != "ret" || written(x).Contains("rax")) return false;
            }
            return false;
        }
        /// <summary>can the copy at k, which only a return may read, be left over from MscClean in a function without a value</summary>
        public bool leftcopy(long k) {
            var x = ins[k];
            return x.mn == "mov" && x.ops[0].k == "r" && x.ops[1].k == "r" && (standing(k, x.ops[1].reg!) != "" || readon(k, x.ops[0].reg!, x.ops[1].reg!));
        }
    }
}
