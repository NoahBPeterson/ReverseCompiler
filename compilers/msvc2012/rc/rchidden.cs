using model;

/// <summary>Level 2 of the way back, the part around the model: our text is compiled, the compiler's own list in front of the register allocator (NColor 10066390) goes into the solver (ColorWhy.solve) with the machine code as the wish, and the steps it finds are
/// written into the text.  What counts is the compiled text: a solution of the model alone is worth nothing.  From the bytes alone</summary>
public static class rchidden {
    static readonly Rx SP = re.compile(@"\[rsp(?: \+ (?:0x[0-9a-f]+|\d+))?|\[rbp(?: [+-] (?:0x[0-9a-f]+|\d+))?");
    static string blind(rccmp.GI g) => rcread.shape(g);
    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");
    /// <summary>for each of our instructions the place in the machine code: aligned ones first, then the ones that stand somewhere else but are the same instruction but for the registers, the nearest first</summary>
    static Dictionary<int, int> matched(Lst<rccmp.GI> G, Lst<rccmp.GI> O) {
        var M = new Dictionary<int, int>(); var A = new List<(int i, int j)>(); foreach (var (tag, i1, i2, j1, _) in rccmp.align(G, O, A)) if (tag == "equal") for (int k = 0; k < i2 - i1; k++) M[(int)j1 + k] = (int)i1 + k; foreach (var (i, j) in A) M[j] = i;
        var used = M.Values.ToHashSet(); var g = G.Select(blind).ToList(); var o = O.Select(blind).ToList(); for (int far = 1; far <= 40; far++) for (int j = 0; j < o.Count; j++) if (!M.ContainsKey(j)) foreach (int d in new[] { -far, far }) { int near = (int)Math.Round(at(j)) + d; if (near >= 0 && near < g.Count && !used.Contains(near) && g[near] == o[j]) { M[j] = near; used.Add(near); break; } }
        return M;
        double at(int j) { for (int k = 0; k < 60; k++) { if (M.TryGetValue(j - k, out int a) && used.Contains(a)) return a + k; if (M.TryGetValue(j + k, out int b)) return b - k; } return j * (double)G.Count / Math.Max(1, O.Count); }
    }
    /// <summary>the registers wanted: from the pairing by values (rcrun.partners) where both codes ran through the instruction, from the listings side by side where they did not</summary>
    static readonly bool BYVALUE = env("RC_HIDPAIR") != "0";
    /// <summary>the pairing of the two codes for each code of ours met so far: texts with the same code share it</summary>
    static readonly Dictionary<ulong, (Dictionary<int, Dictionary<string, string>> V, Dictionary<int, int> M)> paired = []; static long pairedfor;
    /// <summary>seconds in the model and in the traced compiler runs as a whole, and how many there were</summary>
    internal static double inmodel, inrun; internal static int questions;
    /// <summary>A number for everything the allocator reads of a list: instructions, operands, types and marks of the symbols, with symbols, labels and alias sets counted in the order they appear.  Many steps of the search leave this list as it was; with the same finished code the answer is the same too.  Lines of the source are not in it</summary>
    static ulong digest(Mem m) {
        ulong h = 1469598103934665603; var W = told is null ? null : new List<string>(); string where = ""; void put(long v) { W?.Add($"{where} {v:x}"); unchecked { h = (h ^ (ulong)v) * 1099511628211; h ^= h >> 29; } } var N = new Dictionary<long, int>(); void place(long p) { if (p == 0) put(-1); else { if (!N.TryGetValue(p, out int n)) N[p] = n = N.Count; put(n); } }
        void sym(Sy s) { if (s.no) { put(-2); return; } bool seen = N.ContainsKey(s.p); place(s.p); if (seen) return; put(s.type); put(s.cls); put(s.b9); put(s.ba); put(s.bb); put(s.off); if (s.cls >= 3) sym(s.@base); }
        void leaf(Tu o) {
            put(o.kind); put(o.type); put(o.fl); put(o.bd); put(o.cc); if (o.kind is 1 or 2) { sym(o.sym); if (o.kind == 1) put(o.phys.no ? -1 : o.phys.id); } else if (o.kind is 5 or 6) { place(~o.aset); sym(o.msym); foreach (var r in new[] { o.@base, o.index }) if (r.no) put(-3); else leaf(r); put(o.disp); } else if (o.kind == 7) put(o.val); else if (o.kind == 4 && Flow.label(o) is { no: false } l) place(l.p); else { place(m.u32(o.p + 0x24)); if (o.kind is 3 or 4) put(o.disp); }
        }
        foreach (var x in m.list()) { if (W is not null) where = $"{x.op:x} kind {x.kind:x}"; put(x.kind); put(x.op); put(x.bd); put(x.cc); if (!x.instr) { place(x.p); continue; } put(x.type); if (x.fl < 0x10000) put(x.fl); else place(x.fl); foreach (var o in x.dsts()) leaf(o); put(-4); foreach (var o in x.srcs()) leaf(o); put(-5); } if (W is not null) told!.Add(W); return h;
    }
    internal static List<List<string>>? told;
    static readonly Dictionary<(ulong list, ulong code), ColorWhy> answered = []; internal static int again; internal static bool reuse = env("RC_REUSE") != "0";
    /// <summary>One question: the pairing of our finished code with the machine code, and what happens in front of the allocator</summary>
    sealed class Question {
        readonly Lst<rccmp.GI> G, O; readonly Dictionary<int, int> M; readonly Dictionary<int, Dictionary<string, string>> V = new(); readonly string[] ln; readonly int head; public ColorWhy? res; public bool done; readonly ulong code = 17; public double nudge; public (int before, int after, List<ColorWhy.Nudge> taken) nudged;
        public Question(string text, Lst<rccmp.GI> G0, Lst<rccmp.GI> O0, rccoff.Obj? obj, string? name) {
            G = new Lst<rccmp.GI>(G0.Where(g => !filler(g))); O = new Lst<rccmp.GI>(O0.Where(g => !filler(g))); double t0 = time(); ln = text.Split('\n'); head = Array.FindLastIndex(ln, y => y.Contains(" rt_fn(") && !y.TrimEnd().EndsWith(';'));
            unchecked { foreach (var g in O) { foreach (char c in g.mn) code = code * 1099511628211 ^ c; foreach (char c in g.ops) code = code * 1099511628211 ^ c; } }
            if (BYVALUE && G.Count > 0 && G0[0].addr == pairedfor && paired.TryGetValue(code, out var kept)) { (V, M) = kept; return; } M = matched(G, O);
            if (BYVALUE && obj is not null && name is not null && G.Count > 0 && new rcrun.Against(G0[0].addr, G0[^1].addr - G0[0].addr + G0[^1].raw.Count, text).partners(obj, name) is { } P) {
                var ig = new Dictionary<ulong, int>(); for (int i = 0; i < G.Count; i++) ig[(ulong)G[i].addr] = i; var taken = new HashSet<int>(); for (int j = 0; j < O.Count; j++) if (P.TryGetValue((ulong)(O[j].addr - O0[0].addr), out var x) && ig.TryGetValue(x.at, out int i)) { V[j] = x.regs; M[j] = i; taken.Add(i); }
                foreach (int j in M.Keys.ToList()) if (!V.ContainsKey(j) && taken.Contains(M[j])) M.Remove(j); if (pairedfor != G0[0].addr) { paired.Clear(); answered.Clear(); pairedfor = G0[0].addr; } paired[code] = (V, M);
            }
            inpair += time() - t0;
        }
        /// <summary>at the entry of NColor 10066390 for this function</summary>
        public void at(Mem m, bool only, double secs) {
            done = true; bool first = true; var key = (0UL, code); if (only && reuse && nudge == 0) { double t4 = time(); key = (digest(m), code); indigest += time() - t4; if (answered.TryGetValue(key, out var old)) { res = old; again++; return; } } res = new ColorWhy(m, L => {
                if (!first) return []; first = false; if (L.Count != O.Count) return null; var D = L.ToDictionary(p => p, _ => new Dictionary<string, string>());
                foreach (var (j, i) in M) { if (V.TryGetValue(j, out var v)) { foreach (var (x, y) in v) D[L[j]][x] = y; continue; } var a = scripts.colorwhy.registers(O[j]); var b = scripts.colorwhy.registers(G[i]); if (a.Count != b.Count) continue; var d = D[L[j]]; foreach (var (x, y) in a.Zip(b)) d[x] = d.TryGetValue(x, out var z) && z != y ? "" : y; } return D;
            }) { places = L => M.Where(p => p.Key < L.Count).ToDictionary(p => L[p.Key], p => p.Value) };
            if (nudge > 0) { bool count = Mem.counting; Mem.counting = false; try { res.namer = (D0, A) => rcobjs.named(ln, head, D0, A); nudged = res.nudge(nudge); } finally { Mem.counting = count; } } else if (only) { double t3 = time(); bool count = Mem.counting; Mem.counting = false; try { res.taught((D0, A) => rcobjs.named(ln, head, D0, A)); } finally { Mem.counting = count; inmodel += time() - t3; } if (reuse) answered[key] = res; } else res.solve((D0, A) => rcobjs.named(ln, head, D0, A), secs);
        }
    }
    internal static double inpair, indigest;
    /// <summary>The line of the text each finished instruction comes from, taken from the compiler's own list at the entry of EncodeFunction 100c0a30, where every instruction still knows its line.  The line table of the object names only the line on which a stretch of code begins, and Schedule 100bf7e0 mixes
    /// the instructions of neighbouring statements: there an instruction stands under a line it does not belong to.  Key: place in O0, value: line of the text counted from 0; null: no answer</summary>
    public static Dictionary<int, int>? lines(string text, Lst<string> fl, Lst<rccmp.GI> O0) {
        var ln = text.Split('\n'); int head = Array.FindLastIndex(ln, y => y.Contains(" rt_fn(") && !y.TrimEnd().EndsWith(';')); List<long>? A = null; var B = new Dictionary<long, long>(); var t = new rctrace.Tracer { listing = false };
        t.on(0x10066390, (q, c) => { if (B.Count > 0) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; foreach (var x in m.list()) if (x.instr && x.line > 0) B[x.p] = x.line; return 1; }, null);
        t.on(EncodeFunction.at, (q, c) => { if (A is not null) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; A = [.. m.list().Where(x => x.instr).Select(x => B.GetValueOrDefault(x.p, x.line))]; if (env("RC_TRIESSAY") == "1") print($"      {A.Count} instructions, {m.list().Count(x => x.instr && B.TryGetValue(x.p, out long b) && b != x.line)} with another line than in front of the allocator, {m.list().Count(x => x.instr && !B.ContainsKey(x.p))} new"); q.enough = true; return 1; }, null);
        t.run(text, new Lst<string>(fl), timeout: 60); if (A is null) return null; var O = range(O0.Count).Select(i => (int)i).Where(i => !filler(O0[i])).ToList(); if (O.Count != A.Count) return null;
        var D = new Dictionary<int, int>(); for (int k = 0; k < O.Count; k++) if (A[k] > 0 && head + A[k] < ln.Length) D[O[k]] = head + (int)A[k]; return D;
    }
    public static ColorWhy? ask(string text, Lst<string> fl, Lst<rccmp.GI> G0, Lst<rccmp.GI> O0, double secs, bool only = false, rccoff.Obj? obj = null, string? name = null) {
        var Q = new Question(text, G0, O0, obj, name); var t = new rctrace.Tracer { listing = false };
        t.on(0x10066390, (q, c) => { if (Q.done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; Q.at(m, only, secs); q.enough = true; return 1; }, null);
        double t2 = time(); t.run(text, new Lst<string>(fl), timeout: secs + 100); inrun += time() - t2; questions++; return Q.res;
    }
    /// <summary>moves of single calculations inside the model (ColorWhy.nudge) for one text</summary>
    public static (ColorWhy w, (int before, int after, List<ColorWhy.Nudge> taken) n)? nudge(string text, Lst<string> fl, rccmp.Res r, double secs) {
        var Q = new Question(text, r.G!, r.O!, r.obj, r.name) { nudge = secs }; var t = new rctrace.Tracer { listing = false };
        t.on(0x10066390, (q, c) => { if (Q.done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; Q.at(m, true, secs); q.enough = true; return 1; }, null);
        t.run(text, new Lst<string>(fl), timeout: secs + 100); return Q.res is { } w ? (w, Q.nudged) : null;
    }
    static readonly Rx NTH = re.compile(@"\?(?:\?[01])?rt_fn@(?:[TQ]_@)?N(\d+)_@@|\?FUN_[0-9a-f]+@rt_fn@N(\d+)_@@");
    /// <summary>The same question for many texts in one run of the compiler, each text in a namespace of its own as in rcbatch.objects; the compiler is ended when the last one has answered.  Most of the time of a single question is the start of the compiler.  over: no more questions</summary>
    public static ColorWhy?[] asks(IReadOnlyList<(string text, rccmp.Res r)> T, Lst<string> fl, Func<bool> over) {
        var A = new ColorWhy?[T.Count]; var Q = new Question?[T.Count]; Lst<string> head = [], buf = []; var seen = new HashSet<string>();
        for (int n = 0; n < T.Count; n++) { if (over()) break; Q[n] = new(T[n].text, T[n].r.G!, T[n].r.O!, T[n].r.obj, T[n].r.name); var (h, b) = rcbatch.parts(T[n].text); foreach (string l in h) if (seen.Add(l)) head.Add(l); buf.Add($"namespace N{n}_ {{\n{rcbatch.linked(b)}\n}}"); }
        int open = buf.Count; if (open == 0) return A; var t = new rctrace.Tracer { listing = false };
        t.on(0x10066390, (q, c) => {
            if (over()) { q.enough = true; return 1; } var m = new Mem(q, c); if (NTH.match(q.cstr(q.u32(q.u32(m.func) + 4), 400)) is not { } w) return 1; int n = int.Parse(w[1] is { Length: > 0 } a ? a : w[2]!); if (n >= T.Count || Q[n] is not { done: false } x) return 1;
            try { x.at(m, true, 30); } catch (Exception e) when (e is not SystemExit) { failed(e); x.res = null; } A[n] = x.res; if (--open == 0) q.enough = true; return 1;
        }, null);
        double t2 = time(); t.run(string.Join("\n", head) + "\n" + string.Join("\n", buf) + "\n", new Lst<string>(fl), timeout: 60 + 3 * T.Count); inrun += time() - t2; questions += T.Count; return A;
    }
    internal static Action<Exception> failed = _ => { };
    static readonly bool SAY = env("RC_HIDSAY") == "1";
    /// <summary>the steps of one solution written into the text; null when one of them cannot be written</summary>
    public static string? written(string t, List<ColorWhy.Step> S) {
        var s0 = new Src(t); if (s0.text() != t) return null; var id = range(s0.body.Count).Select(i => (long)i).ToList(); string u = t;      // id: which line of the old text stands where
        foreach (var x in S.Where(x => x.kind is "before" or "behind")) {
            var s = new Src(u); long a = id.IndexOf(row(s0, x.a)), b = id.IndexOf(row(s0, x.b)); if (a < 0 || b < 0 || a == b) return null; if (x.kind == "before" && a < b) b--; else if (x.kind == "behind" && a > b) b++; if (a == b) continue;
            if (rcsched.moved(a, b)(s) is not { } y) return null; long k = id[(int)a]; id.RemoveAt((int)a); id.Insert((int)b, k); u = y.text();
        }
        // split: `x = E` at that line gets a variable of its own, its readers behind it read that one (rcvars.split); the model's step is ColorWhy.split
        foreach (var x in S.Where(x => x.kind == "split").DistinctBy(x => x.a)) {
            var s = new Src(u); int i = id.IndexOf(row(s0, x.a)); if (i < 0 || rcread.DEF.match(s.body[i]) is not { } d) return null;
            if (rcvars.split(d.g(1), i, false, s.body[i])(s) is not { } y) return null; id.Insert(i + 1, -1); u = y.text();
        }
        // join: `w = E` at that line where a variable v of E dies: w is v (rcalt.own), the model's step is ColorWhy.join
        foreach (var x in S.Where(x => x.kind == "join").DistinctBy(x => x.a)) {
            var s = new Src(u); int i = id.IndexOf(row(s0, x.a)); if (i < 0 || rcread.DEF.match(s.body[i]) is not { } d) return null; string? done = null;
            foreach (System.Text.RegularExpressions.Match v in JOINED.Matches(d.g(2))) if (v.Value != d.g(1) && rcalt.own(d.g(1), v.Value)(s) is { } y) { done = y.text(); break; }
            if (done is null) return null; u = done;
        }
        foreach (var x in S.Where(x => x.kind == "object")) if (rcobjs.made(u, x.name) is { } y) u = y; else return null;
        return u == t ? null : u;
    }
    static readonly System.Text.RegularExpressions.Regex JOINED = new(@"\b[va]\d+\b");
    internal static long row(Src s, long line) => line - 2 - s.decl.Count is var i && i >= 0 && i < s.body.Count ? i : -1;
    /// <summary>ask, write, compile, and again from the best text, as long as it gets nearer</summary>
    public static (string text, rccmp.Res r, string log) best(string t, long va, long size, Lst<string> fl, rccmp.Res r, double seconds) {
        var clock = System.Diagnostics.Stopwatch.StartNew(); string log = ""; for (int go = 0; go < 6 && clock.Elapsed.TotalSeconds < seconds && r.ok == true && r.rows > 0 && r.G is not null; go++) {
            ColorWhy? w; try { w = ask(t, fl, r.G, r.O!, Math.Max(5, (seconds - clock.Elapsed.TotalSeconds) * 0.6), false, r.obj, r.name); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or TimeoutException) { log += $" [{errname(e)}]"; break; }
            if (w is null) { log += " [no list]"; break; } log += $" [{w.left}: {(w.start is { } z ? $"{z.off}+{z.order}" : "")}{(w.found.Count > 0 ? $" -> {w.found[0].off}+{w.found[0].order} by {string.Join(", ", w.found[0].steps)}" : "")}, {w.tried} tried, {w.spent:0} s]"; if (w.found.Count == 0) break;
            var T = new List<(string text, ColorWhy.State s)>(); int lost = 0; foreach (var f in w.found.Take(60)) if (written(t, f.steps) is { } u) { if (T.All(x => x.text != u)) T.Add((u, f)); } else lost++; if (T.Count == 0) { log += $" none of {lost} can be written"; break; }
            var R = rcbatch.run(new(T.Select((x, k) => ((Val)(long)k, x.text, va, size))), fl); long top = rcread.dist(r); int pick = -1; for (int k = 0; k < T.Count; k++) if (R.TryGet((long)k, out var y) && y is not null) { if (SAY) print($"  {T[k].s.off}+{T[k].s.order} {string.Join(", ", T[k].s.steps)}: {rcread.dist(y)} rows"); if (rcread.dist(y) < top) (top, pick) = (rcread.dist(y), k); }
            log += $" {T.Count} written, {lost} not, rows {rcread.dist(r)} -> {top}"; if (pick < 0) break; t = T[pick].text; r = R[(long)pick]!;
        }
        return (t, r, log);
    }
}
