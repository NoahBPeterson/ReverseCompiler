using model;

/// <summary>rcback: the text after the answer of a pass that was asked backwards.  model.ScheduleWhy says which facts in front of the scheduler (Schedule 100bf7e0) make the order of the machine code; here they go into the text:
///   own     accesses that need an order against the other places of the same pointer were made through a pointer of their own (GetShapeAndOffset 10055b00 stops at a named variable: the access gets a base number of its own)
///   later   the other way round: the taken one stands behind (a second variable, set there)
///   moved   of two independent instructions with one weight the earlier one wins (SchAddToReadyList 100e5ea0): its statement stands in front</summary>
public static class rcback {
    /// <summary>an instruction of the list as the text knows it: line (1 = the one with the function's name), distance from the pointer, written or read, a call, written to a variable's place in the frame; line 0: none</summary>
    public sealed record At(long line, long disp, bool write, bool memory, bool call = false, bool home = false);
    /// <summary>one change: what, the two instructions it names, the accesses it is about</summary>
    public sealed record Change(string what, At a, At b, Lst<At> group);
    /// <summary>one stretch of the scheduler: the changes of which each is enough; or those that are needed together</summary>
    public sealed class Stretch { public Lst<Change> before = [], any = [], all = []; public long size, from, to = -1; public string why = ""; public bool still; }

    static readonly Rx SP = re.compile(@"\[rsp(?: \+ (?:0x[0-9a-f]+|\d+))?");
    /// <summary>the instruction without the names of its registers and without places in the frame: the scheduler's order does not depend on them (it runs before the frame is laid out, its weights ask for the class only)</summary>
    static string blind(rccmp.GI g) => rcread.REG.sub(m => m.g(0) is var z && z.StartsWith("xmm") ? "X" : z == "rsp" ? z : z[0] == 'r' && !char.IsLetter(z[^1]) || z.Length == 3 && z[0] == 'r' ? "Q" : z[0] == 'e' || z[^1] == 'd' ? "D" : z[^1] is 'l' or 'h' or 'b' ? "B" : "W", SP.sub("[rsp", g.key));
    /// <summary>why `order` had nothing to say</summary>
    public static string WHY = "";
    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");

    /// <summary>which instructions of the function a run of ours stands for.  The two lists are aligned on `blind`; the run i0..i1 of ours lies between two aligned places (a stretch ends at labels, jumps and calls), and what the
    /// function has between them has to be the same instructions in any order</summary>
    sealed class Pairs {
        readonly Lst<rccmp.GI> O, G; readonly Lst<string> o, g; readonly Lst<(string tag, long i1, long i2, long j1, long j2)> ops;
        public Pairs(Lst<rccmp.GI> O, Lst<rccmp.GI> G) { (this.O, this.G) = (O, G); o = new(O.Select(blind)); g = new(G.Select(blind)); ops = new SequenceMatcher<string>(o, g, autojunk: false).get_opcodes(); }
        /// <summary>the place in the function in front of our instruction i; behind = the side of a gap that counts</summary>
        long? place(long i, bool behind) {
            foreach (var q in behind ? ops : ops.AsEnumerable().Reverse()) if (q.tag == "equal" && q.i1 <= i && i <= q.i2) return q.j1 + (i - q.i1);
            return i == 0 ? 0 : i == O.Count ? G.Count : null;
        }
        /// <summary>(the run in the function, for each of its instructions ours)</summary>
        public (long, long, Lst<long>)? run(long i0, long i1) {
            // in front: the end of the aligned part that stops at i0; behind: the beginning of the one that starts at i1
            if (place(i0, true) is not long j0 || place(i1, false) is not long j1 || j1 - j0 != i1 - i0) return null;
            var free = range(i0, i1).ToLst(); var of = new Lst<long>();
            for (long j = j0; j < j1; j++) of.Add(-1);
            foreach (bool exact in new[] { true, false }) for (long j = j0; j < j1; j++) {
                if (of[j - j0] >= 0) continue;
                long k = next(free.Where(i => exact ? O[i].key == G[j].key : o[i] == g[j]), -1); if (k < 0) { if (exact) continue; return null; }
                of[j - j0] = k; free.Remove(k);
            }
            return (j0, j1, of);
        }
    }

    static readonly Lst<string> LOW = ["a", "c", "d", "b", "sp", "bp", "si", "di"];
    /// <summary>(xmm, number of the register) of a register's name</summary>
    static (bool, long)? number(string n) {
        if (n.StartsWith("xmm")) return (true, long.Parse(n[3..])); if (n[0] == 'r' && n.Length > 1 && char.IsDigit(n[1])) return (false, long.Parse(new string([.. n.Skip(1).TakeWhile(char.IsDigit)])));
        string k = n.Length == 3 && n[0] is 'r' or 'e' && n.Length == 3 ? n[1..] : n; long i = LOW.IndexOf(k); if (i < 0) i = LOW.IndexOf(k[..1]) is var j && j < 4 && k.Length == 2 && k[1] is 'x' or 'l' or 'h' ? j : -1; if (i < 0 && k.Length == 3) i = LOW.IndexOf(k[..2]); return i < 0 ? null : (false, i);
    }
    /// <summary>which register of the function stands where ours has one, in one instruction; null when that is not one for one</summary>
    static Dictionary<(bool, long), long>? renamed(rccmp.GI o, rccmp.GI g) {
        var A = rcread.REG.findall(o.ops); var B = rcread.REG.findall(g.ops); if (A.Count != B.Count) return null; var D = new Dictionary<(bool, long), long>();
        foreach (var (a, b) in A.Zip(B)) { if (number((string)a) is not { } x || number((string)b) is not { } y || x.Item1 != y.Item1) return null; if (D.TryGetValue(x, out long was) && was != y.Item2) return null; D[x] = y.Item2; }
        return D;
    }

    /// <summary>the function itself, plain or as a member of the class it was written into (rcobj)</summary>
    static readonly Rx OURS = re.compile(@"^(rt_fn|\?rt_fn@.*|\?\?[01]rt_fn@@.*|\?FUN_[0-9a-f]+@rt_fn@@.*)$");
    /// <summary>a line of the text the compiler saw -> the line of the same statement in the flat text; 0 = none (a class around the function holds it)</summary>
    static Func<long, long> lines(string flat, string up) {
        if (flat == up) return x => x; static string norm(string x) => x.Replace("this", "a0").Strip(); var s = new rcread.Src(flat); var u = new rcread.Src(up); var to = new Dictionary<long, long>();
        foreach (var q in new SequenceMatcher<string>(new Lst<string>(u.body.Select(norm)), new Lst<string>(s.body.Select(norm)), autojunk: false).get_opcodes()) if (q.tag == "equal") for (long k = 0; k < q.i2 - q.i1; k++) to[q.i1 + k + 2 + u.decl.Count] = q.j1 + k + 2 + s.decl.Count;
        return x => to.GetValueOrDefault(x);
    }

    /// <summary>the scheduler asked backwards for a text that has the instructions of a stretch in another order, whatever else differs in the function (registers, frame, other stretches); null = nothing can be said, empty = the order is right</summary>
    public static Lst<Stretch>? order(string text, IEnumerable<string> flags, rccmp.Res r, long va = 0, double seconds = 6) {
        Lst<rccmp.GI> O = new(r.O!.Where(g => !filler(g))), G = new(r.G!.Where(g => !filler(g))); var P = new Pairs(O, G); Lst<Stretch>? found = null;
        WHY = "function not met"; var t = new rctrace.Tracer(); bool done = false; string up = va != 0 ? rcobj.raised(text, va) : text; var line = lines(text, up);
        // /EHsc: a function with C linkage does not throw, the states around a call to it would go; the batch that made `r` compiles without it too
        up = rcbatch.linked(up);
        t.on(0x100bf7e0, (q, c) => {
            if (done) return 1; var m = new Mem(q, c); string me = q.cstr(q.u32(q.u32(m.func) + 4), 400); if (env("SW_SAY") == "1") Console.Error.WriteLine("function " + me); if (!OURS.Is(me)) return 1; done = true;
            try {
                var keep = m.mark(); Schedule.run(m); LoFinalRunAtEnd.run(m); var L = m.list().Where(x => x.instr && x.op < 0x4f5).Select(x => x.p).ToList(); m.reset(keep); if (L.Count != O.Count) { if (env("SW_SAY") == "1") { foreach (long p in L) Console.Error.WriteLine($"  list {m.tu(p).op:x}"); foreach (var g in O) Console.Error.WriteLine($"  text {g.mn} {g.ops}"); } WHY = $"list: {(L.Count > O.Count ? "more" : "fewer")} than the text has"; return 1; }
                var pos = new Dictionary<long, long>(); for (int i = 0; i < L.Count; i++) pos[L[i]] = i; var clock = System.Diagnostics.Stopwatch.StartNew(); var where = new Dictionary<long, (long, long)>(); var there = new Dictionary<long, rccmp.GI>();
                List<long>? wanted(List<long> made) {
                    if (made.Count == 0 || !made.All(pos.ContainsKey)) return null; var I = made.Select(p => pos[p]).Order().ToList(); if (I[^1] - I[0] != I.Count - 1 || P.run(I[0], I[^1] + 1) is not { } z) return null;
                    foreach (long p in made) where[p] = (z.Item1, z.Item2); foreach (var (i, j) in z.Item3.Select((i, j) => (i, j))) there[L[(int)i]] = G[z.Item1 + j]; return z.Item3.Select(i => L[(int)i]).ToList();
                }
                var w = new ScheduleWhy(m, []) { ask = wanted, enough = () => clock.Elapsed.TotalSeconds > seconds, registers = p => there.TryGetValue(p, out var y) ? renamed(O[pos[p]], y) : null }; w.run(); found = [];
                if (env("SW_SAY") == "1") foreach (var z in w.answers) {
                    string name(long p) => pos.TryGetValue(p, out long k) ? $"{O[k].mn} {O[k].ops}" + (there.TryGetValue(p, out var y) ? $" => {y.ops}" : "") : $"mark {m.tu(p).op:x}"; Console.Error.WriteLine($"stretch {z.size}, right {z.right}, solved {z.solved}, why {z.left}, tries {z.tries}");
                    foreach (var (k, L1) in new[] { ("before", z.before), ("alone", z.alone), ("facts", z.facts) }) foreach (var fa in L1) Console.Error.WriteLine($"  {k} {fa.what}: {name(fa.a)} | {name(fa.b)}");
                }
                At at(long p) { var x = m.tu(p); var o = x.dsts().Where(z => z.kind == 6).Cast<Tu?>().FirstOrDefault(); bool st = o is not null; o ??= x.srcs().Where(z => z.kind == 6).Cast<Tu?>().FirstOrDefault(); return new(line(x.line), o?.disp ?? 0, st, o is not null, x.op == 0x18, x.dsts().Any(z => z.kind == 2)); }
                Change of(ScheduleWhy.Fact f) => new(f.what, at(f.a), at(f.b), new(f.group.Select(at)));
                foreach (var z in w.answers) { var (g0, g1) = where.GetValueOrDefault(z.first.p); found.Add(new Stretch { before = new(z.before.Select(of)), any = new(z.alone.Select(of)), all = z.solved ? new(z.facts.Select(of)) : [], size = z.size, why = z.left, still = z.still, from = g1 > g0 ? G[g0].addr : 0, to = g1 > g0 ? G[g1 - 1].addr : -1 }); }
            } catch (Exception e) when (e is NotImplementedException or MemoryError) { WHY = errname(e) + ": " + e.Message.Cut(0, 60); }
            return 1;
        }, (q, c, s) => { });
        t.run(up, new Lst<string>(flags), timeout: 60); return found;
    }

    /// <summary>the order put right as long as it helps: (rows, text, what went in, texts compiled).  Each round asks the scheduler once, compiles the answers, takes for every stretch the one that leaves the fewest rows there, and the best text of all</summary>
    public static (long, string, Lst<string>, long) settle(string text, Lst<string> flags, long va, long size, rccmp.Res r, long rounds = 3) {
        long d = rcread.dist(r), n = 0; Lst<string> log = [];
        for (long k = 0; k < rounds && 0 < d && d < 1 << 20; k++) {
            var S = order(text, flags, r, va); if (S is null || S.Count == 0) break; var s0 = new rcread.Src(text); if (s0.text() != text) break;
            // what the registers ask for goes in front of every answer
            var V = S.Select(z => new Lst<Change>(z.before.Where(c => c.a.line != c.b.line && c.a.line > 0 && c.b.line > 0).DistinctBy(c => (c.a.line, c.b.line)))).ToList();
            var U = S.Select(z => new Lst<Change>((z.any.Count > 0 ? z.any : z.all).Where(c => write(s0, c) is not null).Take(z.any.Count > 0 ? 8 : 9))).ToList(); if (U.All(u => u.Count == 0) && V.All(u => u.Count == 0)) break;
            string with(Func<int, long> pick) {                // the last stretch first, so that the lines of the others stay
                var s = s0; foreach (int i in Enumerable.Range(0, S.Count).OrderByDescending(i => V[i].Concat(U[i]).Select(c => Math.Max(c.a.line, c.b.line)).DefaultIfEmpty(0).Max())) { long j = pick(i); if (j < 0) continue; foreach (var c in V[i]) s = shifted(s0, s, c) ?? s; if (U[i].Count == 0) continue; foreach (var c in S[i].any.Count > 0 ? [U[i][Math.Min(j, U[i].Count - 1)]] : U[i]) s = shifted(s0, s, c) ?? s; }
                return s.text();
            }
            long wide = Enumerable.Range(0, S.Count).Max(i => S[i].any.Count > 0 && U[i].Count > 0 ? U[i].Count : Math.Min(1, U[i].Count + V[i].Count)); var T = new Lst<string>(range(wide).Select(j => with(_ => j)));
            var R = rcbatch.run(new(T.Select((t, i) => ((Val)(long)i, t, va, size))), flags); n += T.Count;
            long rows(rccmp.Res x, Stretch z) => x.ok != true ? 1 << 20 : x.diff.Sum(q => (long)q.G.Count(g => z.from <= g.addr && g.addr <= z.to));
            var best = Enumerable.Range(0, S.Count).Select(i => { long keep = rows(r, S[i]); var b = range(wide).Select(j => (rows(R[j], S[i]), j)).Min(); return b.Item1 < keep ? b.j : -1; }).ToList(); string mix = with(i => best[i]);
            var X = T.Select((t, i) => (rcread.dist(R[(long)i]), t, R[(long)i])).ToList(); if (mix != text && !T.Contains(mix)) { var y = rcbatch.run([((Val)0L, mix, va, size)], flags)[0L]; n++; X.Insert(0, (rcread.dist(y), mix, y)); }
            var (e, t1, r1) = X.MinBy(q => q.Item1); if (e >= d) break; (d, text, r) = (e, t1, r1); log.Add($"scheduler {S.Count(z => z.any.Count + z.all.Count > 0)} of {S.Count}");
        }
        return (d, text, log, n);
    }

    /// <summary>the answers for the best text of a round of the search, as steps: every change that settles a stretch (its statement moves, its pointer) alone, and all stretches at once.  Nothing when the text differs in more than ORDER_MOST rows:
    /// the stretches of such a text hold other instructions</summary>
    public static Lst<(string name, string text)> steps(string text, Lst<string> flags, long va, rccmp.Res r) {
        var T = new Lst<(string, string)>(); long d = rcread.dist(r); if (env("RC_BACK") == "0" || d <= 0 || d > ORDER_MOST) return T; var s0 = new rcread.Src(text); if (s0.text() != text || order(text, flags, r, va) is not { } S) return T;
        void add(string n, Src? s) { if (s is not null && s.text() is var t && t != text && T.All(x => x.Item2 != t)) T.Add((n, t)); }
        Src? front(Stretch z, Src s) { Src? o = null; foreach (var c in z.before.Where(c => c.a.line != c.b.line && c.a.line > 0 && c.b.line > 0).DistinctBy(c => (c.a.line, c.b.line))) o = shifted(s0, o ?? s, c) ?? o; return o; }
        foreach (var z in S) {
            string at = $"{z.from & 0xffffff:x}"; var b = front(z, s0); add($"scheduler {at} registers", b);
            foreach (var c in z.any.Take(8)) add($"scheduler {at} {c.what} {c.a.line} {c.b.line}", shifted(s0, b ?? s0, c)); foreach (var c in z.any.Take(3)) foreach (var (n, o1) in shared(b ?? s0, c)) add($"scheduler {at} {n}", o1); if (z.any.Count > 0) continue;
            Src? o = b; bool some = false; foreach (var c in z.all.Take(9)) if (shifted(s0, o ?? s0, c) is { } n) { o = n; some = true; } if (some) add($"scheduler {at} all of {z.all.Count}", o);
        }
        foreach (string t in texts(text, S, 4)) if (T.All(x => x.Item2 != t)) T.Add(("scheduler everywhere", t));
        return T;
    }
    static readonly Rx SUM = re.compile(@"\(s8\)(\w+) \+ (\d+)i64");
    /// <summary>two arguments of one call in the other order.  Arguments are loaded from the last to the first (LoProcessArgs 10147180); a sum `X + C` is calculated in front of all of them, unless it has more readers: then each reader calculates it
    /// anew, at its own place (probes pz/a1.cpp, a2.cpp: once = in front, twice = where the argument is loaded).  So a sum that stands among the loads is the address of an object that is used elsewhere too</summary>
    static IEnumerable<(string, Src)> shared(Src s, Change c) {
        if (c.a.line != c.b.line || c.what is not ("moved" or "later") || row(s, c.a.line) is var i && i < 0 || !CALLS.Has(s.body[(int)i])) yield break;
        foreach (var (x, k) in SUM.finditer(s.body[(int)i]).Select(m => (m.g(1), long.Parse(m.g(2)))).Distinct().ToList()) foreach (long n in new long[] { 16, 1 << 20, 64, 24, 32 }) if (k >= 8 && rcread.based(x, k, n)(s) is { } o) yield return ($"address {x}+{k} {n}", o);
    }
    static readonly long ORDER_MOST = long.Parse(env("RC_BACKMOST") ?? "60");

    /// <summary>what stays open in a text: per stretch the reason (the scheduler's rule at the first instruction it takes otherwise), and whether an answer was there that could not be written</summary>
    public static Lst<string> open(string text, Lst<string> flags, rccmp.Res r, long va) {
        if (order(text, flags, r, va) is not { } S) return ["no list: " + WHY]; var s0 = new rcread.Src(text);
        return new(S.Select(z => (z.still ? "UNSCHEDULED " : "") + (z.before.Count > 0 ? "registers+" : "") + (z.why == "registers" ? "" : z.any.Count + z.all.Count == 0 ? "open: " : (z.any.Count > 0 ? z.any : z.all).Any(c => write(s0, c) is not null) ? "answer does not hold: " : "not written: " + string.Join("+", z.any.Concat(z.all).Select(c => c.what).Distinct().Order()) + ": ") + z.why));
    }
    static long row(Src s, long line) => line - 2 - s.decl.Count is var i && i >= 0 && i < s.body.Count ? i : -1;
    /// <summary>the accesses of the group go through a new pointer</summary>
    static Src? own(Src s, Lst<At> group) {
        var A = rcsched.accesses(s); var J = new Lst<long>(); string? v = null;
        foreach (var g in group) {
            long i = row(s, g.line); if (i < 0) return null; var C = range(A.Count).Where(k => A[k].Item1 == i && !J.Contains(k)).ToLst(); var E = C.Where(k => A[k].Item6 == g.disp && A[k].Item4 == g.write).ToLst(); if (E.Count == 0) E = C.Where(k => A[k].Item6 == g.disp).ToLst();
            if (E.Count == 0 && C.Count(k => A[k].Item4 == g.write) == 1) E = C.Where(k => A[k].Item4 == g.write).ToLst(); if (E.Count == 0) return null; long j = E[0]; if (A[j].Item7 is null || v is not null && A[j].Item7 != v) return null; v = A[j].Item7; J.Add(j);
        }
        long c = J.Min(j => A[j].Item6), first = J.Min(j => A[j].Item1), end = J.Max(j => A[j].Item1); if (c == 0 || range(first, end).Any(i => s.body[i].StartsWith(v + " = ")) || s.body[first].StartsWith("} else")) return null;
        var o = s.copy(); string w = o.@new(); o.decl.Add($"P {w};"); foreach (long j in sorted(J, j => (-A[j].Item1, -A[j].Item2))) { var a = A[j]; string b = o.body[a.Item1]; o.body[a.Item1] = b.Cut(null, a.Item2) + (a.Item6 != c ? $"((s8){w} + {a.Item6 - c}i64)" : "(s8)" + w) + b.Cut(a.Item3); }
        o.body.Insert(first, $"{w} = (P)((s8){v} + {c}i64);"); return o;
    }
    static readonly Rx CALLS = re.compile(@"\b(?:FUN_\w+|v)\(");
    static readonly Rx SET = re.compile(@"^(v\d+) = .*;$");
    /// <summary>an instruction that stands further behind than its statement.  The store of a variable into its place in the frame is put right behind its definition by the allocator (NColSpill..); one that stands later is the definition of a second
    /// variable there, which has all later uses.  Anything else: the statement stands there</summary>
    static Src? later(Src s, Change c) {
        long i = row(s, c.a.line), j = row(s, c.b.line); if (i < 0 || j < 0 || i >= j) return null;
        if (!(c.a.home && SET.match(s.body[i]) is { } m)) return rcsched.moved(i, j)(s);
        if (!c.b.call && s.body[j].Contains('(') && CALLS.Has(s.body[j])) j--;            // an argument of a call: the second variable is set in front of the call
        if (i >= j) return null; string v = m.g(1); if (s.body.Count(x => x.StartsWith(v + " = ")) != 1 || s.decl.FirstOrDefault(d => d.EndsWith($" {v};") && !d.Contains('{')) is not { } d || s.body.Any(x => x.Takes(v)) || range(i, j + 1).Any(k => !rcread.simple(s.body[k]))) return null;
        var o = s.copy(); string w = o.@new(); o.decl.Add(d[..^(v.Length + 1)] + w + ";"); var rx = new Rx($@"\b{v}\b"); bool used = false; for (int k = (int)j + 1; k < o.body.Count; k++) if (rx.Has(o.body[k])) { o.body[k] = rx.sub(w, o.body[k]); used = true; }
        if (!used) return null; o.body.Insert((int)j + 1, $"{w} = {v};"); return o;
    }
    public static Src? write(Src s, Change c) => c.what switch {
        "own" => own(s, c.group), "tied" => own(s, [c.b]) ?? own(s, [c.a]),
        "later" => later(s, c), "moved" => row(s, c.a.line) is var i && row(s, c.b.line) is var j && i >= 0 && j >= 0 && i != j ? rcsched.moved(i, j)(s) : null, _ => null };

    /// <summary>texts made after the answers: in each every stretch gets one of the changes that are enough for it (the last stretch first, so that the lines of the others stay)</summary>
    public static Lst<string> texts(string text, Lst<Stretch> S, long most = 12) {
        Lst<string> T = []; var s0 = new rcread.Src(text); long widest = S.Select(z => z.any.Count).DefaultIfEmpty(0).Max();
        // every change as a text of its own first: only those that can be written count
        var U = S.Select(z => new Lst<Change>((z.any.Count > 0 ? z.any : z.all).Where(c => write(s0, c) is not null))).ToList(); if (U.All(u => u.Count == 0)) return T;
        for (long n = 0; n < Math.Max(1, widest) && T.Count < most; n++) {
            var s = s0; foreach (var (z, u) in S.Zip(U).OrderByDescending(q => q.Second.Count == 0 ? 0 : Math.Max(q.Second[0].a.line, q.Second[0].b.line))) { if (u.Count == 0) continue; foreach (var c in z.any.Count > 0 ? [u[Math.Min(n, u.Count - 1)]] : u) { var before = s; s = shifted(s0, s, c) ?? before; } }
            string t = s.text(); if (t != text && !T.Contains(t)) T.Add(t);
        }
        return T;
    }
    /// <summary>a change written against the first text, put into one that has changed below it: declarations moved the lines</summary>
    static Src? shifted(Src s0, Src s, Change c) { long d = s.decl.Count - s0.decl.Count; At up(At a) => a.line == 0 ? a : a with { line = a.line + d }; return write(s, new Change(c.what, up(c.a), up(c.b), new(c.group.Select(up)))); }
}
