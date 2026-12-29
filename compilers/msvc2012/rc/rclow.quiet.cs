/// <summary>rclow: callees that leave the memory of this function alone, and constants inside the calculation of a statement</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>functions declared `__declspec(noalias)` in the text (`quiet`)</summary>
        public Set<string> quiets = [];
        /// <summary>a member of a local object whose address went out, loaded again and again into one register: the compiler keeps the member there itself, and loads it again behind everything that may write it.  A call it lives over cannot write it:
        /// ItfBuildCallInterf 100d0d40 asks the summary of a callee compiled earlier in the file, and takes `__declspec(noalias)` for every other one: such a call reads and writes only what its pointer arguments point at
        /// (WpaTupIsNoAliasCall 100cf940, ItfBuildNoAliasCallInterf 101a06d0), so none of them may point into the object.  Condition of the reader: at least three loads of the one cell, nothing else in the variable, and it lives over calls of one function only.  With two loads or several such functions the
        /// source has a variable: that limit is counted on test functions, not verified in the code.  The bytes prove the promise for this one object only; a callee that writes globals keeps its effect, but other
        /// loads in this function may then be kept too long.  Option quiet: "0" off</summary>
        // probe: runs/low/claude/pr/f19.txt (0x1409493b0: 38 rows without, 2 with)
        void quiet() {
            quiets = []; if (opts.Get("quiet") == "0" || ins.Any(x => x.mn == "mov" && x.ops.Count == 2 && x.ops[0].k == "r" && x.ops[1].k == "r" && x.ops[0].reg == "rdx" && x.ops[1].reg == "rsp")) return;     // `mov rdx, rsp`: setjmp gets the frame
            scan(); var let = new HashSet<long>();
            foreach (var s in sts()) foreach (var n in s.nodes()) if (n.op == "sa" && atobj(n.i) is long e) let.Add(e);
            if (let.Count == 0) return;
            foreach (var (v, D) in dfn.Items.ToLst()) {
                if (D.Count < 3 || pweb.Contains(v)) continue; var over = new HashSet<string>(); long? cell = null; bool ok = true;
                foreach (var d in D) { var e = d.Item3.e; while (e is { op: "cv" }) e = e.a[0]; if (d.Item3.kind != "def" || d.Item3.x == "vol" || e is not { op: "m" } m || m.a[0] is not null || m.a[1] is not null || m.mem.so is not long so || cell is not null && cell != so) { ok = false; break; } cell = so; }
                if (!ok || atobj(cell!.Value) is not long o || !let.Contains(o)) continue;
                foreach (long i in order) {
                    var S = B[i].S; for (int p = 0; p < S.Count; p++) {
                        var c = S[p].nodes().FirstOrDefault(n => n.op == "call" && n.call.t is not null); if (c is null || S[p].kind == "def" && S[p].d.IsInt && S[p].dw == v) continue; string f = Fmt.F("FUN_%x", c.call.t!.Value); if (quiets.Has(f)) continue;
                        bool? here = null; for (int q = p + 1; q < S.Count && here is null; q++) if (S[q].nodes().Any(n => n.op == "r" && n.isi && n.i == v)) here = true; else if (S[q].kind == "def" && S[q].d.IsInt && S[q].dw == v) here = false;
                        if (!(here ?? livein(v, i))) continue; over.Add(f); if (c.walk().Any(n => n != c && pointsat(n, o, 0))) over.Add("");
                    }
                }
                if (over.Count == 1) quiets.Add(over.First());
            }
        }
        /// <summary>is n the address of the frame object o or of a part of it, or a variable set to that?</summary>
        bool pointsat(N n, long o, int deep) => n.op == "sa" && atobj(n.i) == o || deep < 3 && n is { op: "r", isi: true } && dfn.Get(n.i, []).Any(d => d.Item3 is { kind: "def", e: { } e } && e.op is "r" or "sa" or "ea" or "b" or "cv" && e.walk().Any(q => pointsat(q, o, deep + 1)));
        /// <summary>how many constants inside() moved</summary>
        public long insides;
        /// <summary>`dec r; xor q,q; lea r,[r+r*2]`: the constant stands inside the calculation of the next statement.  A constant waits for nothing, so the scheduler could have it from the beginning of the block.  SchSelectInstrs 100e5600 asks for the number
        /// of successors and the height first (SchComputeStaticPriority 100e65c0), and only of equal weights it takes the first in the list (SchAddToReadyList 100e5ea0): written in front of the statement the constant would stand in front of its first
        /// instruction.  An arithmetic instruction that weighs more goes first wherever the constant was written; then the bytes prove nothing and the place behind is the reader's choice.  Condition: the constant has an instruction of its own (no copy of another register), between the statement before and the constant stands an arithmetic instruction that is not a
        /// statement of its own, and the next statement neither reads the variable nor writes it.  Option cins: "0" off</summary>
        // probe: runs/low/claude/pr/f20.txt (0x1409493b0: 3 rows in front, 0 behind)
        void inside() {
            insides = 0; if (opts.Get("cins") == "0") return; scan();
            var K = new SortedSet<long>(sts().Where(s => s.k >= 0).Select(s => s.k));
            foreach (long i in order) {
                var S = B[i].S;
                for (int p = 0; p + 1 < S.Count; p++) {
                    var (s, q) = (S[p], S[p + 1]);
                    if (s.kind != "def" || !s.d.IsInt || !s.alt.IsNone || s.x == "vol" || s.e is not { op: "c" } || pweb.Contains(s.dw) || q.kind != "def" || !q.d.IsInt || q.dw == s.dw || s.k < 1 || q.k <= s.k || s.k >= ins.Count || ins[s.k] is not { ops.Count: 2 } x || x.ops[1].k != "i" && !(x.mn == "xor" && x.ops[1].k == "r" && x.ops[1].reg == x.ops[0].reg)) continue; var W = K.GetViewBetween(0, s.k - 1); if (W.Count == 0) continue; long a = W.Max;
                    if (q.nodes().Any(n => n.op is "call" or "in" || n.op == "r" && n.isi && n.i == s.dw)) continue; long at = -1;
                    for (long j = a + 1; j < s.k; j++) if (ins[j].mn is "dec" or "inc" or "add" or "sub" or "neg" or "not" or "shl" or "shr" or "sar" or "imul" && ins[j].ops[0].k == "r") at = j;
                    if (at < 0) continue; (S[p], S[p + 1]) = (q, s); insides++; p++;
                }
            }
            if (insides > 0) scan();
        }
    }
}
