using System; using System.Linq; using System.Collections.Generic;

/// <summary>rcrun: is the machine code cut into the same values?  In front of the register allocator (NColor 10066390) every value is a symbol of its own; behind it a value is what one register holds from the instructions that write it to the ones that read it.  Which register that is follows from
/// all the values together, but where one value ends and the next begins was decided before: by the variables of the source, the copies the optimizer kept, the shared expressions and constants, and by NColSubsumption 1009ab40 joining two sides of a copy.  So with the instructions paired by what they calculate
/// (rcrun.partners) the two codes are compared cut by cut, whichever registers they use</summary>
public static partial class rcrun {
    static readonly HashSet<string> READONLY = new("cmp test push ucomiss comiss ucomisd comisd bt call jmp nop prefetchnta prefetcht0 prefetcht1 prefetcht2".Split(' '));
    /// <summary>registers an instruction reads, registers it writes, the ones it changes (one value goes on)</summary>
    static (List<string> reads, List<string> writes, List<string> goes) effect(rcfn.Ins i) {
        var R = new List<string>(); var W = new List<string>(); var B = new List<string>(); string mn = i.mn; string? fresh = made(i) ?? (PURE ? remade(i) : null); bool first = true; foreach (var o in i.ops) {
            if (o.k == "m") { if (o.@base is { } b && b != "rip") R.Add(b); if (o.index is { } x) R.Add(x); }
            else if (o.k == "r") { if (first && !READONLY.Contains(mn) && mn[0] != 'j') { W.Add(o.reg!); if (o.reg != fresh) { R.Add(o.reg!); B.Add(o.reg!); } } else { if (!(fresh == o.reg && mn is "xor" or "xorps" or "pxor" or "sub")) R.Add(o.reg!); if (mn is "xchg" or "xadd") { W.Add(o.reg!); } } }
            first = false;
        }
        void both(string r) { R.Add(r); W.Add(r); B.Add(r); }
        if (mn == "call") { W.Add("rax"); W.Add("xmm0"); foreach (string k in KILLED) W.Add(k); } else if (mn is "cdq" or "cqo") { R.Add("rax"); W.Add("rdx"); } else if (mn is "cwde" or "cdqe") both("rax"); else if (mn is "mul" or "div" or "idiv" || mn == "imul" && i.ops.Count == 1) { W.Clear(); B.Clear(); if (i.ops[0].k == "r") R.Add(i.ops[0].reg!); both("rax"); if (mn.EndsWith("div")) R.Add("rdx"); W.Add("rdx"); }
        else if (mn == "cmpxchg") both("rax"); else if (i.rep) { both("rcx"); both("rdi"); if (mn.StartsWith("movs")) both("rsi"); else R.Add("rax"); }
        return (R.Distinct().ToList(), W.Distinct().ToList(), B);
    }
    /// <summary>values are the results of calculations: which operand is overwritten, copies and constants are settled by the allocator (NColSubsumption 1009ab40, NColProcessCandidateRegion)</summary>
    static readonly bool PURE = env("RC_RUNPURE") != "0";
    static readonly HashSet<string> FRAME = new("push pop ret".Split(' '));
    static readonly string[] KILLED = ["rcx", "rdx", "r8", "r9", "r10", "r11", "xmm1", "xmm2", "xmm3", "xmm4", "xmm5"];
    /// <summary>for every instruction met: register (short name) and whether it is written -> the number of the value</summary>
    static Dictionary<(ulong pc, string reg, bool write), int> webs(Code code, Dictionary<ulong, HashSet<ulong>> flow, Dictionary<ulong, Seen> S0) {
        var P = new Dictionary<ulong, List<ulong>>(); foreach (var (a, S) in flow) foreach (ulong b in S) { if (!P.TryGetValue(b, out var L)) P[b] = L = []; L.Add(a); } var E = new Dictionary<ulong, (List<string> reads, List<string> writes, List<string> goes)>(); foreach (ulong a in flow.Keys) if (code.get(a).ins is { } i) E[a] = effect(i);
        // a place of the frame the allocator keeps a value in is one more register: the value goes through it
        var moves = new Dictionary<ulong, (string slot, string reg, bool store)>(); foreach (var (a, q) in S0) if (!q.saves && q.regs.FirstOrDefault(r => r[0] == '@') is { } sn && E.TryGetValue(a, out var e0) && code.get(a).ins is { } i) {
            string slot = sn[..sn.IndexOf(':')]; bool mov = i.mn.StartsWith("mov") && i.ops.Count == 2, first = i.ops[0].k == "m"; if (mov && i.ops[first ? 1 : 0].k == "r") moves[a] = (slot, i.ops[first ? 1 : 0].reg!, first); if (!(mov && first)) e0.reads.Add(slot); if (first && !READONLY.Contains(i.mn)) { e0.writes.Add(slot); if (!mov) e0.goes.Add(slot); }
        }
        var id = new Dictionary<(ulong, string), int>(); var up = new List<int>(); int node(ulong a, string r) { if (id.TryGetValue((a, r), out int x)) return x; id[(a, r)] = up.Count; up.Add(up.Count); return up.Count - 1; } int find(int x) { while (up[x] != x) x = up[x] = up[up[x]]; return x; } void unite(int a, int b) { a = find(a); b = find(b); if (a != b) up[Math.Max(a, b)] = Math.Min(a, b); }
        var O = new Dictionary<(ulong, string, bool), int>(); foreach (var (a, e) in E.OrderBy(q => q.Key)) {
            foreach (string r in e.writes) O[(a, r, true)] = node(a, r);
            foreach (string r in e.reads) {
                if (!SHORTREG.ContainsKey(r) && r[0] != '@') continue; int web = -1; var seen = new HashSet<ulong>(); var todo = new Stack<ulong>(); void from(ulong b) { if (b == code.at) join(node(0, r)); if (P.TryGetValue(b, out var L)) foreach (ulong p in L) if (seen.Add(p)) todo.Push(p); } void join(int x) { if (web < 0) web = x; else unite(web, x); }
                from(a); while (todo.TryPop(out ulong p)) { if (E.TryGetValue(p, out var f) && f.writes.Contains(r)) join(node(p, r)); else from(p); } if (web < 0) web = node(a + 1, r); O[(a, r, false)] = web; if (e.goes.Contains(r) && !(PURE && r[0] != '@')) unite(web, node(a, r));
            }
        }
        // the same variable, unless the register is changed later on and the change is not stored back: then the place holds a copy
        var changed = new Dictionary<int, List<ulong>>(); foreach (var (a, e) in E) foreach (string r in e.goes) if (O.TryGetValue((a, r, true), out int w)) { w = find(w); if (!changed.TryGetValue(w, out var L)) changed[w] = L = []; L.Add(a); }
        var back = moves.Where(q => q.Value.store && O.ContainsKey((q.Key, q.Value.reg, false))).Select(q => (q.Key, q.Value.slot, w: find(O[(q.Key, q.Value.reg, false)]))).ToList(); var same = new List<(int, int)>();
        foreach (var (a, (slot, reg, store)) in moves) if (O.TryGetValue((a, store ? reg : slot, false), out int from) && O.TryGetValue((a, store ? slot : reg, true), out int to)) { int w = find(store ? from : to); if (!changed.TryGetValue(w, out var G) || G.All(g => back.Any(q => q.slot == slot && q.w == w && q.Key > g && q.Key - g < 64))) same.Add((from, to)); }
        foreach (var (x, y) in same) unite(x, y);
        if (PURE) {
            // a copy into a register that gets no other value is the same value, and one that holds nothing but constants is made again wherever the allocator likes
            bool copy(ulong a) => code.get(a).ins is { } i && i.mn is "mov" or "movaps" or "movapd" or "movdqa" && i.ops.Count == 2 && i.ops[0].k == "r" && i.ops[1].k == "r"; bool constant(ulong a) => code.get(a).ins is { } i && i.ops.Count == 2 && i.ops[0].k == "r" && (i.mn == "mov" && i.ops[1].k == "i" || i.mn == "lea" && i.ops[1].@base == "rip" || setting(i) || i.mn is "xor" or "xorps" or "pxor" && i.ops[1].k == "r" && i.ops[1].reg == i.ops[0].reg);
            var D = new Dictionary<int, List<ulong>>(); foreach (var ((a, _, w), v) in O) if (w) { int f = find(v); if (!D.TryGetValue(f, out var L)) D[f] = L = []; L.Add(a); }
            foreach (var (f, L) in D) if (L.Count == 1 && copy(L[0]) && O.TryGetValue((L[0], code.get(L[0]).ins!.ops[1].reg!, false), out int src) && find(src) != f) unite(f, src);
            var plain = new HashSet<int>(); foreach (var g in O.Where(q => q.Key.Item3).GroupBy(q => find(q.Value))) if (g.All(q => copy(q.Key.Item1) || constant(q.Key.Item1)) && g.Any(q => constant(q.Key.Item1))) plain.Add(g.Key);
            foreach (var k in O.Where(q => plain.Contains(find(q.Value))).Select(q => q.Key).ToList()) O.Remove(k);
        }
        return O.ToDictionary(q => (q.Key.Item1, SHORTREG.GetValueOrDefault(q.Key.Item2, q.Key.Item2), q.Key.Item3), q => find(q.Value));
    }
    /// <summary>one place where the two codes differ in front of the allocator: "ours" / "theirs" an instruction only one of them has; "join": values of ours that are one there; "split": one value of ours that is several there.  at: our instructions (offsets), there: the ones of the machine code</summary>
    public sealed record Cut(string what, List<ulong> at, List<ulong> there, string id, int weight = 1, int[]? mine = null, int[]? them = null) { public override string ToString() => $"{what} {string.Join(",", at.Take(6).Select(x => x.ToString("x")))} | {string.Join(",", there.Take(6).Select(x => (x & 0xffff).ToString("x")))}"; }
    /// <summary>what of a code is the frame's own: the frame pointer, what the prologue saves (through rsp, or through rax that holds it), and the places whose address is taken</summary>
    sealed class Side {
        public readonly HashSet<ulong> own = [], saved = []; public readonly bool pointer; readonly List<ulong> taken; static readonly HashSet<string> KEPTREGS = new("rbx rbp rsi rdi r12 r13 r14 r15 xmm6 xmm7 xmm8 xmm9 xmm10 xmm11 xmm12 xmm13 xmm14 xmm15".Split(' '));
        public Side(Code code, Dictionary<ulong, Seen> S) {
            bool rax = false; var written = new HashSet<string>(); ulong pc = code.at; for (int n = 0; n < 60 && code.inside(pc); n++) {
                var c = code.get(pc); if (c.ins is not { } i) break; string mn = i.mn; if (mn == "call" || mn[0] == 'j' || mn == "ret") break; string? d = i.ops.Count > 0 && i.ops[0].k == "r" ? i.ops[0].reg : null; string? b = i.ops.FirstOrDefault(o => o.k == "m")?.@base;
                if (mn == "mov" && d == "rax" && i.ops[1].k == "r" && i.ops[1].reg == "rsp") { rax = true; own.Add(pc); }
                else if (d == "rbp" && (mn == "lea" && (b == "rsp" || rax && b == "rax") || mn == "mov" && i.ops[1].k == "r" && i.ops[1].reg is "rsp" or "rax" && (rax || i.ops[1].reg == "rsp"))) { pointer = true; own.Add(pc); written.Add("rbp"); }
                else { if (mn.StartsWith("mov") && i.ops.Count == 2 && i.ops[0].k == "m" && i.ops[1].k == "r" && KEPTREGS.Contains(i.ops[1].reg!) && !written.Contains(i.ops[1].reg!) && (b == "rsp" || b == "rbp" && pointer || rax && b == "rax")) { own.Add(pc); if (S.TryGetValue(pc, out var s) && s.at != 0) saved.Add(s.at); } else if (rax && b == "rax" && d != "rax") own.Add(pc); if (d is not null && mn is not ("push" or "cmp" or "test")) { written.Add(d); if (d == "rax") rax = false; } }
                pc = c.next;
            }
            taken = [.. S.Where(q => q.Value.takes != 0 && !own.Contains(q.Key) && code.get(q.Key).ins!.ops[0].reg is not ("r11" or "rsp")).Select(q => q.Value.takes).Distinct().Order()];
            // the way through a jump table (`mov r,[table + i*4]; add r,image; jmp r`): where the table lies is the linker's doing
            var K = S.Keys.Order().ToList(); for (int k = 2; k < K.Count; k++) if (code.get(K[k]).ins is { mn: "jmp" } jm && jm.ops.Count == 1 && jm.ops[0].k == "r") for (int b = k - 1; b >= 0 && b >= k - 4; b--) if (code.get(K[b]).ins is { } t && (t.mn == "add" && t.ops[0].reg == jm.ops[0].reg || t.mn.StartsWith("mov") && t.ops.Count == 2 && t.ops[1].k == "m" && t.ops[1].index is not null && t.ops[0].reg == jm.ops[0].reg)) own.Add(K[b]);
            // a variable the allocator keeps in memory (NColor 10066390): written and read directly, always from its first byte on, its address never taken.  Which variable that is says nothing about the source
            if (SPILLS) {
                var W = new Dictionary<ulong, (long w, bool load, bool store)>(); foreach (var (a, q) in S) if (q.at != 0 && !own.Contains(a) && !q.saves && code.get(a).ins is { } i && i.ops.FirstOrDefault(o => o.k == "m") is { } m) {
                    bool first = i.ops[0].k == "m", plain = i.mn.StartsWith("mov"), asks = i.mn is "cmp" or "test" || i.mn.StartsWith("ucom") || i.mn.StartsWith("com"); var c = W.GetValueOrDefault(q.at); W[q.at] = (Math.Max(c.w, (long)m.w / 8), c.load || !first || !plain, c.store || first && !asks);
                }
                var L = W.OrderBy(q => q.Key).ToList(); for (int k = 0; k < L.Count; k++) { var (at, c) = (L[k].Key, L[k].Value); if (c.load && c.store && taken.BinarySearch(at) < 0 && (k == 0 || L[k - 1].Key + (ulong)L[k - 1].Value.w <= at) && (k + 1 == L.Count || at + (ulong)c.w <= L[k + 1].Key)) spilled.Add(at); }
            }
        }
        static readonly bool SPILLS = env("RC_RUNSPILLS") != "0"; readonly HashSet<ulong> spilled = [];
        /// <summary>is this place in an object whose address is taken?  How large the object is does not stand in the bytes: up to 128 bytes behind the address</summary>
        public bool local(ulong at) { if (spilled.Contains(at)) return false; int i = taken.BinarySearch(at); if (i < 0) i = ~i - 1; return i >= 0 && at - taken[i] < 128; }
    }
    public sealed partial class Against {
        Side? side; (Code code, Dictionary<(ulong pc, string reg, bool write), int> webs, Side side)? lastmine; Dictionary<(ulong pc, string reg, bool write), int>? theirwebs; Dictionary<ulong, HashSet<ulong>> theirflow = [];
        /// <summary>values of the text asked about last that sit in another register than the program's</summary>
        public int elsewhere;
        /// <summary>all places where the two codes differ in front of the allocator; null: no answer</summary>
        public List<Cut>? cuts(rccoff.Obj o, string name) {
            try {
                if (linked(o, name) is not { } L) return null; if (partners(o, name) is not { } P) return null; theirwebs ??= webs(code, theirflow, theirs!); var M = webs(L.code, ourflow, ourseen!); var C = new List<Cut>(); ulong b0 = L.code.at; side ??= new(code, theirs!); var mine = new Side(L.code, ourseen!);
                foreach (ulong a in ourseen!.Keys.Order()) if (!P.ContainsKey(a - b0) && real(ourseen[a], L.code.get(a).ins, a, mine) && !known(ourseen[a], L.code.get(a).ins, true) && !carried(ourseen[a], L.code.get(a).ins, theirs!) && !reloaded(ourseen[a], L.code.get(a).ins, theirs!, code, side)) C.Add(new("ours", [a - b0], [], "o" + ourseen[a].key.ToString("x"))); var used = P.Values.Select(q => q.at).ToHashSet(); foreach (ulong a in theirs!.Keys.Order()) if (!used.Contains(a) && real(theirs[a], code.get(a).ins, a, side) && !known(theirs[a], code.get(a).ins, false) && !carried(theirs[a], code.get(a).ins, ourseen) && !reloaded(theirs[a], code.get(a).ins, ourseen, L.code, mine)) C.Add(new("theirs", [], [a], "t" + a.ToString("x")));
                var A = new Dictionary<int, Dictionary<int, (ulong, ulong)>>(); var B = new Dictionary<int, Dictionary<int, (ulong, ulong)>>(); var off = new HashSet<int>(); foreach (var (a, (at, regs)) in P) if (ourseen!.ContainsKey(a + b0) && theirs!.ContainsKey(at)) foreach (string x in regs.Keys) foreach (bool w in new[] { false, true }) if (x[0] != '>' && !(w && L.code.get(a + b0).ins!.mn == "call") && seat(regs, x, w, out string y) && x != "r4" && y != "r4" && !(mine.pointer && x == "r5") && !(side.pointer && y == "r5") && !mine.own.Contains(a + b0) && !side.own.Contains(at) && !ourseen[a + b0].saves && !theirs![at].saves && !FRAME.Contains(L.code.get(a + b0).ins!.mn) && M.TryGetValue((a + b0, x, w), out int u) && theirwebs.TryGetValue((at, y, w), out int v)) { if (!A.TryGetValue(u, out var D)) A[u] = D = []; D.TryAdd(v, (a, at)); if (!B.TryGetValue(v, out D)) B[v] = D = []; D.TryAdd(u, (a, at)); if (x != y) off.Add(u); } elsewhere = off.Count;
                lastmine = (L.code, M, mine); lastsingle = C.ToList(); alone = null; foreach (var (u, D) in A) if (D.Count > 1) C.Add(new("split", [.. D.Values.Select(q => q.Item1).Order()], [.. D.Values.Select(q => q.Item2).Order()], "s" + string.Join("/", D.Keys.Order()), D.Count - 1, [u], [.. D.Keys])); foreach (var (v, D) in B) if (D.Count > 1) C.Add(new("join", [.. D.Values.Select(q => q.Item1).Order()], [.. D.Values.Select(q => q.Item2).Order()], "j" + v, D.Count - 1, [.. D.Keys], [v])); return C;
            } catch (Unknown e) { why = e.Message; return null; }
        }
        /// <summary>a load whose value the other code reads in one operation, straight from memory</summary>
        static bool carried(Seen s, rcfn.Ins? i, Dictionary<ulong, Seen> other) { if (i is null || !i.mn.StartsWith("mov") || s.fresh < 0 || i.ops.Count != 2 || i.ops[1].k != "m") return false; ulong v = s.then[s.fresh]; int n = 0; foreach (var q in other.Values) for (int k = 0; k < q.regs.Length; k++) if (q.regs[k][0] == '$' && q.was[k] == v) n++; return n == 1; }
        /// <summary>a small value made wider in a register, which the other code makes wider while it loads it from a place where the allocator keeps it (NColor 10066390 gives the value a place in the frame, and the load takes the extension along): the same calculation</summary>
        static bool reloaded(Seen s, rcfn.Ins? i, Dictionary<ulong, Seen> other, Code there, Side frame) {
            if (i is null || !(i.mn.StartsWith("movz") || i.mn.StartsWith("movs") && i.mn is not ("movss" or "movsd")) || s.fresh < 0 || i.ops.Count != 2 || i.ops[1].k != "r") return false; ulong v = s.then[s.fresh];
            foreach (var (a, q) in other) if (q.at != 0 && q.fresh >= 0 && q.then[q.fresh] == v && there.get(a).ins is { } j && j.mn == i.mn && j.ops.Count == 2 && j.ops[1].k == "m" && j.ops[1].@base is "rsp" or "rbp" && !frame.local(q.at)) return true; return false;
        }
        /// <summary>the address of a global the other code makes too: how often is the allocator's choice (it keeps the address or makes it again)</summary>
        bool known(Seen s, rcfn.Ins? i, bool ours) { if (i is not { mn: "lea" } || i.ops[1].@base != "rip" || s.fresh < 0) return false; theirvalues ??= valuesof(theirs!); if (valuesfor != ourseen) (valuesfor, ourvalues) = (ourseen, valuesof(ourseen!)); return (ours ? theirvalues : ourvalues!).Contains(s.then[s.fresh]); }
        /// <summary>a constant or another place nobody writes: how often it is loaded is the allocator's choice, which makes it again (NColor 10066390).  A variable outside the function is loaded and stored as the source and the optimizer had it</summary>
        static bool unwritten(rcfn.Op o) => o.target is { } t && (0x160000000 <= t && t < 0x170000000 || program().Any(p => p.lo <= (ulong)t && (ulong)t < p.hi));
        /// <summary>copies between registers, the frame's own instructions and what the allocator makes again (constants, values of the frame) are its doing and say nothing by themselves</summary>
        static bool real(Seen s, rcfn.Ins? i, ulong a, Side fr) { if (i is null || s.saves || fr.own.Contains(a)) return false; string mn = i.mn; if (s.at != 0 && fr.saved.Contains(s.at)) return false;
            // the frame: a constant is made again and never kept there, so a store of one is the source's; a register is, when the object has its address taken somewhere (else it may be a value the allocator put there)
            if (s.at != 0 && mn.StartsWith("mov") && i.ops.Count == 2 && i.ops.Any(o => o.k == "m" && o.@base is "rsp" or "rbp")) return i.ops[0].k == "m" && i.ops[1].k == "i" || fr.local(s.at);
            if (setting(i) && i.ops[0].k == "r" || mn == "lea" && i.ops[0].reg == "r11" && i.ops[1].@base == "rsp") return false; if (mn is "push" or "pop" or "ret" or "nop" or "jmp" or "leave") return false; if (i.ops.Any(o => o.k == "r" && o.reg == "rsp")) return false; if (mn.StartsWith("mov") && i.ops.Count == 2) { if (i.ops[1].k is "r" or "i" && i.ops[0].k == "r") return mn.StartsWith("movs") && mn != "movss" && mn != "movsd" || mn.StartsWith("movz"); if (i.ops.Any(o => o.k == "m" && (o.@base == "rsp" || o.@base == "rip" && (!GLOBALS || o != i.ops[0] && unwritten(o))))) return false; } return !(made(i) is { } d && i.ops.Count == 2 && i.ops[1].k == "r" && i.ops[1].reg == d); }
    }
}
