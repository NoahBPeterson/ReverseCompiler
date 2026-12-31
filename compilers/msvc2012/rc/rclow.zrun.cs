/// <summary>rclow: a run of zero stores against the other zeros of the function</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>does a load through a loaded pointer stand between the run and the store that sets it again, and does the object's address go out of the function?  GdfRemoveDeadStores 1009ea20 counts such a load as a reader of every object whose address
        /// is taken (GdfUpdateDeadKillForAliasedSyms 1014c640); a pointer that is a parameter cannot point at a local object.  Then a plain store stays although it is set again: `K k; k = p->q->k;` with a constructor that sets the members.
        /// Probes z4: d2, d3, d7 keep the plain stores, d1 (parameter) loses them.  Option fillr: "0" off</summary>
        bool aliased(Lst<St> S, int hi, List<(long at, long n, St s, int p)> run) {
            if ((opts.Get("fillr") is { IsNone: false } f ? (string)f : env("RC_FILLR") ?? "1") == "0" || run[0].s.dn.mem.so is not long o || run[0].s.dn.a.Any(a => a is not null)) return false;
            if (!any(sts(), s => s.nodes().Any(n => n.op == "sa" && n.i <= o && o < n.i + 256))) return false; string w = bpiece(run[0].s)!.Value.where;
            for (int j = run.Min(q => q.p) + 1; j < S.Count; j++) {
                var s = S[j]; if (s.kind == "gone") continue; bool to = s.kind == "store" && s.dn.op == "m";
                foreach (var n in s.nodes()) if (n is { op: "m" } && !(to && ReferenceEquals(n, s.dn)) && n.mem is { so: null, va: null } && n.a[0] is { op: "r", isi: true } b && !(pweb.Contains(b.i) && dfn.Get(b.i, []).Count == 0)) return true;
                if (to && spot(s.dn) is var (u, p) && u == w && j > hi && run.Any(q => p <= q.at && p + s.dn.T.n >= q.at + q.n)) return false;
            }
            return false;
        }
        /// <summary>do only these stores read the zero register?  `lea q,[r+C]` out of it is the short way to write `q = C` while the register is known to hold 0 (seen in the bytes, routine not looked up): no reader of the source.
        /// `rets`: the function hands a value back in rax</summary>
        bool onlyrun(long made, string r, HashSet<long> own, bool rets) {
            var S = new HashSet<long>(); var T = new Stack<long>(); T.Push(made + 1); int met = 0;
            while (T.Count > 0) {
                long j = T.Pop(); if (j >= ins.Count) return false; var b = B0[blk[j]];
                for (; ; j++) {
                    if (j >= b.end) { foreach (long q in b.succ) if (S.Add(q)) T.Push(B0[q].start); break; }
                    var y = ins[j]; if (j == made) return false; if (own.Contains(j)) { met++; continue; } if (y.mn == "ret") { if (r == "rax" && rets) return false; break; }
                    if (y.mn == "call") { if (r is "rcx" or "rdx" or "r8" or "r9") return false; break; } bool w = written(y).Contains(r); if (zeroes(y, r)) break;
                    if (y.mn == "lea" && y.ops[1].@base == r && y.ops[1].index is null) { if (w) break; continue; } if (reads(y).Has(r)) return false; if (w) break;
                }
            }
            return met >= own.Count;
        }
        /// <summary>is there another zero store on the way in front of or behind this run that did not come out of the same register?  CmdIdentifyImmedCandidates 10067bc0 has one candidate for the constant 0 of the whole function and GrgRewriteImmedAsReg
        /// 10188c00 puts its register into every plain store of 4 or 8 bytes: `*p = 0` at two places, one behind the other, means one register that lives from the first to the last (probes z1, z2: t22, a2, a7).  A run with a zero register of its own
        /// beside an immediate `mov [m],0`, or beside a second zero register that feeds stores, is a block operation: CgiSetupXVal 1014d300 makes a value for each (b2 to b6).  Two arms of a branch have registers of their own in any case (a1).
        /// Without a free callee-saved register the allocator cuts the life of the constant into pieces (probe z3): then the bytes do not say it, and nothing is changed.  Option fillo: "0" off</summary>
        bool otherzero(long made, List<(long at, long n, St s, int p)> run) {
            if ((opts.Get("fillo") is { IsNone: false } f ? (string)f : env("RC_FILLO") ?? "1") == "0") return false;
            var used = new HashSet<string>(); foreach (var x in ins) { if (x.mn is "push" or "pop") continue; foreach (string w in written(x)) if (rcfn.SAVED.Contains(w)) used.Add(w); }
            if (new[] { "rbx", "rsi", "rdi", "rbp", "r12", "r13", "r14", "r15" }.All(used.Contains)) return false;
            long at = blk[made]; HashSet<long>? below = null; var own = run.Select(q => q.s.k).ToHashSet();
            for (int j = 0; j < ins.Count; j++) {
                var x = ins[j]; if (own.Contains(j) || x.mn != "mov" || x.ops.Count != 2 || x.ops[0].k != "m" || x.ops[0].w < 32 || x.ops[0].@base is "rsp" || fn.eh is not null && fn.eh.cell is not null && fn.eh.cell.TryGet(j, out _)) continue;
                if (x.ops[1].k == "i") { if (x.ops[1].val != 0) continue; }
                else { if (x.ops[1].k != "r") continue; long d = setting(j, x.ops[1].reg!); if (d < 0 || d == made || !zeroes(ins[d], x.ops[1].reg!)) continue; }
                below ??= past(at); if (blk[j] == at || below.Contains(blk[j]) || past(blk[j]).Contains(at)) return true;
            }
            return false;
            HashSet<long> past(long i) { var S = new HashSet<long>(); var T = new Stack<long>(B0[i].succ); while (T.Count > 0) { long n = T.Pop(); if (B0.Has(n) && S.Add(n)) foreach (long q in B0[n].succ) T.Push(q); } return S; }
        }
    }
}
