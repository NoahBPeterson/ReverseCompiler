using System; using System.Linq; using System.Collections.Generic;

/// <summary>The variables a loop steps.  Which there are LOPT decides: LoptStrengthReduce 1015e900 gives every address that goes with a counter a stepped value of its own, LoptCombineInductionVariables 1015f1c0 joins those a constant apart, LoptEliminateInductionVariables drops the counter where a stepped value can take its place.
/// What it starts from is the source: which variables count, how wide, with or without sign, and whether an index or a pointer is written.  So the two codes are compared loop variable by loop variable</summary>
public static partial class rcrun {
    /// <summary>one stepped value: the first instruction that steps it, how far, its bytes (0: a place of the frame)</summary>
    public sealed record Turning(ulong pc, long step, long w, int loop);
    /// <summary>strongly connected parts of the way the code was run: instruction -> number of the loop, only instructions in one</summary>
    static Dictionary<ulong, int> circles(Dictionary<ulong, HashSet<ulong>> F) {
        var R = new Dictionary<ulong, int>(); var num = new Dictionary<ulong, int>(); var low = new Dictionary<ulong, int>(); var on = new HashSet<ulong>(); var st = new Stack<ulong>(); int n = 0, c = 0;
        foreach (ulong root in F.Keys.Order()) {
            if (num.ContainsKey(root)) continue; var W = new Stack<(ulong v, IEnumerator<ulong> e)>(); void open(ulong v) { num[v] = low[v] = n++; st.Push(v); on.Add(v); W.Push((v, (F.TryGetValue(v, out var S) ? S : []).Order().ToList().GetEnumerator())); } open(root);
            while (W.Count > 0) {
                var (v, e) = W.Peek(); if (e.MoveNext()) { ulong w = e.Current; if (!num.ContainsKey(w)) open(w); else if (on.Contains(w)) low[v] = Math.Min(low[v], num[w]); continue; }
                W.Pop(); if (W.Count > 0) low[W.Peek().v] = Math.Min(low[W.Peek().v], low[v]); if (low[v] != num[v]) continue; var P = new List<ulong>(); ulong x; do { x = st.Pop(); on.Remove(x); P.Add(x); } while (x != v);
                if (P.Count > 1 || F.TryGetValue(v, out var self) && self.Contains(v)) { foreach (ulong p in P) R[p] = c; c++; }
            }
        }
        return R;
    }
    static List<Turning> turning(Code code, Dictionary<ulong, HashSet<ulong>> F) {
        var C = circles(F); var L = new List<Turning>(); foreach (var (a, k) in C.OrderBy(q => q.Key)) {
            if (code.get(a).ins is not { } i || i.ops.Count == 0) continue; var d = i.ops[0]; bool frame = d.k == "m" && d.@base is "rsp" or "rbp" && d.index is null; if (d.k != "r" && !frame || d.reg == "rsp") continue; long? s = i.mn switch { "inc" => 1, "dec" => -1, "add" when i.ops[1].k == "i" => i.ops[1].val, "sub" when i.ops[1].k == "i" => -i.ops[1].val, _ => null };
            if (i.mn == "lea" && i.ops[1].@base == d.reg && i.ops[1].index is null) s = i.ops[1].disp; if (s is { } v) L.Add(new(a, d.w <= 32 ? (int)v : v, frame ? 0 : d.w / 8, k));
        }
        return L;
    }
    public sealed partial class Against {
        /// <summary>stepped values of our code and of the program's; null: no answer</summary>
        public (List<Turning> ours, List<Turning> theirs)? turnings(rccoff.Obj o, string name) { try { if (partners(o, name) is null || linked(o, name) is not { } L) return null; return (turning(L.code, ourflow), turning(code, theirflow)); } catch (Unknown e) { why = e.Message; return null; } }
    }
}
