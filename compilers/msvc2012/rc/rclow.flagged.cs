/// <summary>rclow: a truth value whose compare reads memory stands where the compare stands, not where `setcc` stands</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many truth values setabove() moved</summary>
        public long flags1;
        /// <summary>`cmp [m],c; mov [m],x; setcc r`: LoFinalLower 100b00b0 makes compare and `setcc` of one statement `b = m == c`, and Schedule 100bf7e0 may put a store between them that leaves the flags alone.  The lifter meets the store first and saves
        /// the loaded value in a variable of its own; that variable would be a load in front of the compare.  So the whole statement stands in front of the store.  Condition: the load belongs to a `cmp` or `test` with a memory operand, the
        /// variable has the one use, nothing in between sets what the statement reads or calls, and nothing in between touches the place it writes.  Option flg1: "0" off</summary>
        // probe: 0x141c14c80 (runs/low/claude/pr/f36.txt)
        void setabove() {
            flags1 = 0; if (opts.Get("flg1") == "0") return; scan();
            foreach (long i in order) {
                var S = B[i].S;
                for (int p = 0; p + 2 < S.Count; p++) {
                    var s = S[p]; if (s.kind != "def" || !s.d.IsInt || !s.alt.IsNone || s.x == "vol" || s.k < 0 || s.k >= ins.Count || ins[s.k] is not { mn: "cmp" or "test" } x || !x.ops.Any(o => o.k == "m") || pweb.Contains(s.dw)) continue;
                    var e = s.e; while (e is { op: "cv" }) e = e.a[0]; long v = s.dw; if (e is not { op: "m" } || dfn.Get(v, []).Count != 1 || use.Get(v, []).Count != 1) continue;
                    int q = p + 1; while (q < S.Count && !S[q].nodes().Any(n => n.op == "r" && n.isi && n.i == v)) q++; if (q >= S.Count || q == p + 1) continue; var t = S[q];
                    if (t.kind is not ("def" or "store") || t.k <= s.k || t.k >= ins.Count || !ins[t.k].mn!.StartsWith("set") || effect(t.e!) || t.nodes().Any(n => n.op == "m" && !ReferenceEquals(n, t.dn))) continue;
                    var R = t.nodes().Where(n => n.op == "r" && n.isi && n.i != v).Select(n => n.i).ToHashSet(); bool ok = true;
                    for (int j = p + 1; j < q && ok; j++) { var u = S[j]; if (u.kind is not ("def" or "store") || u.e is not null && effect(u.e) || u.x == "vol" || u.kind == "def" && u.d.IsInt && (R.Contains(u.dw) || t.kind == "def" && t.d.IsInt && u.dw == t.dw) || t.kind == "def" && t.d.IsInt && u.nodes().Any(n => n.op == "r" && n.isi && n.i == t.dw) || t.kind == "store" && u.nodes().Any(n => n.op == "m" && alias(n, t.dn))) ok = false; }
                    if (!ok) continue; var at = t.nodes().First(n => n.op == "r" && n.isi && n.i == v); if (at.T.n != s.e!.T.n) continue;
                    at.set(s.e.copy()); S.RemoveAt(q); S[p] = t; flags1++;
                }
            }
            if (flags1 > 0) scan();
        }
    }
}
