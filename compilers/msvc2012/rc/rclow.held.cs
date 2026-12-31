using System; using System.Linq; using System.Collections.Generic; using System.Threading;

public static partial class rclow {
    public partial class Lift {
        /// <summary>the answer of `reaching`: a bit for every place of the function.  Good as long as the blocks and their order stay as they are</summary>
        public sealed class Held {
            internal bool[] bit = []; internal int[] start = []; internal Dict<long, Blk> B = null!;
            public bool Has((long i, long p) q) => bit[start[B[q.i].at] + (int)q.p];
        }
        static long stamps;
        internal static long stamp() => Interlocked.Add(ref stamps, 2);

        /// <summary>the places at whose start the value set by the statements gen still stands on every way (ends: also behind the last statement of a block).  The same answer as `holds`; the statements carry a mark instead of being looked up
        /// in sets, which is what functions above 8 KB spent most of their time with</summary>
        public Held reaching(IEnumerable<St> gen, IEnumerable<St> kill, bool ends = false) {
            long no = stamp(); foreach (var s in kill) s.mark = no; foreach (var s in gen) s.mark = no + 1;
            int n = order.Count; var bl = new Blk[n]; var start = new int[n + 1]; var ev = new sbyte[n]; int edges = 0;
            for (int k = 0; k < n; k++) { var b = bl[k] = B[order[k]]; b.at = k; b.mark = no; start[k + 1] = start[k] + b.S.Count + 1; edges += b.pred.Count; }
            var from = new int[n + 1]; var pred = new int[edges]; int m = 0;
            for (int k = 0; k < n; k++) {
                foreach (long p in bl[k].pred) if (B.Get(p) is { } q && q.mark == no) pred[m++] = q.at;
                from[k + 1] = m; var S = bl[k].S; sbyte e = -1; for (int j = S.Count - 1; j >= 0; j--) if (S[j].mark == no + 1) { e = 1; break; } else if (S[j].mark == no) { e = 0; break; }
                ev[k] = e;
            }
            var inn = new bool[n]; for (int k = 1; k < n; k++) inn[k] = true;
            for (bool ch = true; ch;) {
                ch = false;
                for (int k = 1; k < n; k++) {
                    if (!inn[k]) continue;                              // what fell stays down
                    for (int j = from[k]; j < from[k + 1]; j++) { int p = pred[j]; if (ev[p] < 0 ? !inn[p] : ev[p] == 0) { inn[k] = false; ch = true; break; } }
                }
            }
            var bit = new bool[start[n]];
            for (int k = 0; k < n; k++) {
                bool v = inn[k]; var S = bl[k].S; int at = start[k];
                if (ev[k] < 0) { if (v) bit.AsSpan(at, S.Count).Fill(true); }
                else for (int j = 0; j < S.Count; j++) { bit[at + j] = v; if (S[j].mark == no + 1) v = true; else if (S[j].mark == no) v = false; }
                bit[at + S.Count] = ends && v;
            }
            return new Held { bit = bit, start = start, B = B };
        }

        /// <summary>(block, position) pairs at whose start the value set by the statements gen still stands (ends: also behind the
        /// last statement)</summary>
        // rclow.py:3863
        public Set<(long, long)> holds(Set<Id> gen, Set<Id> kill, bool ends = false) {
            var h = reaching(gen.Select(x => (St)x.o!), kill.Select(x => (St)x.o!), ends); Set<(long, long)> ok = [];
            for (int k = 0; k < order.Count; k++) for (int j = h.start[k]; j < h.start[k + 1]; j++) if (h.bit[j]) ok.Add((order[k], j - h.start[k]));
            return ok;
        }
    }
}
