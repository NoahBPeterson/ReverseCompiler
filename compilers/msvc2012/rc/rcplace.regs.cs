using System; using System.Linq; using System.Collections.Generic; using System.Text.RegularExpressions;

/// <summary>Level 2 judged by the register allocator itself.  A line that differs says little: one early wrong register changes a hundred lines behind it, and a right change can make more lines differ.  The taught allocator (ColorWhy.taught: NColor 10066390 with every earlier value in the machine code's
/// register) judges each decision alone, so the number of wrong decisions falls with every right change.  Much of what decides them is structure that later passes wipe out: jumps and stores that FgTailMerge and its like join behind the allocator, copies that NColSubsumption 1009ab40 joins, addresses folded by lowering;
/// so all steps of the search are asked, not only the ones about registers.  From the bytes alone</summary>
public static partial class rcplace {
    /// <summary>wrong: decisions; cost: each wrong one counts a fifth and, for the rest, how far it is from turning over (ColorWhy.Wrong.gap); differing lines only between equals</summary>
    static readonly int MANY = (int)int64(env("RC_MANY") ?? "1500"), PAIRED = env("RC_PAIRED") is { Length: > 0 } pn ? (int)int64(pn) : 24;
    /// <summary>RC_SINGLY=1: one compiler run for each question, as before (to compare)</summary>
    static readonly bool SINGLY = env("RC_SINGLY") == "1";
    /// <summary>steps that change what stands in the stack frame: objects, their parts, sizes, alignment and blocks</summary>
    static readonly Regex ABOUTFRAME = new(@"^(?:all \d+: )?(?:frame|own scope|one object|two objects|object|scope|parts?|union|struct|divide|align|grow|shrink|split|merge|reuse)\b", RegexOptions.Compiled);
    /// <summary>RC_FIRST=0: every step of a stage is asked before one is taken</summary>
    static readonly bool FIRST = env("RC_FIRST") != "0";
    /// <summary>RC_FRAMECOST: what a wrong place in the stack frame counts beside a wrong register, which counts 0.2 to 1; 0: the frame is not judged</summary>
    static readonly double FRAMECOST = env("RC_FRAMECOST") is { Length: > 0 } fc ? double.Parse(fc, System.Globalization.CultureInfo.InvariantCulture) : 0.5;
    /// <summary>RC_LATEMODELS=1: asks the models of the inliner and of copies when no step helps, 17 seconds for each text; in 154 runs on near functions none of their answers was taken</summary>
    static readonly bool LATEMODELS = env("RC_LATEMODELS") == "1";
    public sealed record Verdict(int wrong, double cost, int decisions) { public HashSet<string> names = []; public HashSet<int> lines = []; }
    internal static Verdict? verdict(string t, Lst<string> fl, rccmp.Res r) {
        if (r.rows == 0) return new(0, 0, 0); try { return rated(rchidden.ask(t, fl, r.G!, r.O!, 30, true, r.obj, r.name), r); } catch (Exception e) when (e is not SystemExit) { missed("allocator verdict", e); return null; }
    }
    static Verdict? rated(model.ColorWhy? a, rccmp.Res r) => a is { left: "asked" } w ? new(w.wrongs.Count, w.wrongs.Sum(x => 0.2 + 0.8 * x.gap) + Math.Min(r.rows, 900) * 1e-4, w.decisions) { names = [.. w.wrongs.SelectMany(x => Regex.Matches(x.why + " " + x.name, @"\b(?:v\d+|a\d)\b").Select(q => q.Value))], lines = [.. w.wrongs.SelectMany(x => x.lines.Concat(Regex.Matches(x.why, @"@(\d+)").Select(q => long.Parse(q.Groups[1].Value)))).Select(l => (int)l)] } : null;
    /// <summary>the verdicts of many texts, asked together (rchidden.asks); not there: not asked any more</summary>
    internal static Dictionary<string, Verdict?> verdicts(IReadOnlyList<(string text, rccmp.Res r)> T, Lst<string> fl, Func<bool> over) {
        var D = new Dictionary<string, Verdict?>(); var L = new List<(string text, rccmp.Res r)>(); foreach (var x in T) if (x.r.rows == 0) D[x.text] = new(0, 0, 0); else L.Add(x); if (L.Count == 0) return D; rchidden.failed = e => missed("allocator verdict", e);
        model.ColorWhy?[] A; try { A = rchidden.asks(L, fl, over); } catch (Exception e) when (e is not SystemExit) { missed("allocator verdicts", e); A = new model.ColorWhy?[L.Count]; } bool cut = over(); for (int i = 0; i < L.Count; i++) if (A[i] is not null || !cut) D[L[i].text] = rated(A[i], L[i].r); return D;
    }
    /// <summary>what the frame model proposes for this text (model/FrameWhy.cs: StackPack::StackPacking 10091a70 and MdmCalculateFrameInfo 1006c4c0 asked backwards): sizes, orders and shared places of the locals</summary>
    static List<(string name, Alt f, string text)> frames(Src s, long va, long size, Lst<string> fl) {
        string t = s.text(); var L = new List<(string, Alt, string)>(); if (rcbatch.run([(0L, t, va, size)], fl)[0L] is not { ok: true } r || r.rows == 0) return L; List<(string name, int gain, string gate)>? P = null; bool done = false; var tr = new rctrace.Tracer();
        tr.on(model.FrameWhy.at, (q, c) => { if (done) return 1; var m = new model.Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; done = true; try { P = model.FrameWhy.ask(m, t, r.G!, 4, () => new model.Mem(q, c)); } catch (Exception e) when (e is not SystemExit) { missed("frame model", e); } return 1; }, (q, c, x) => { });
        try { tr.run(rcname.expand(t), new Lst<string>(fl), timeout: 60); } catch (Exception e) when (e is not SystemExit) { missed("frame trace", e); } if (P is null) return L;
        foreach (var (name, _, _) in P.Take(40)) { Alt f = x => model.FrameWhy.step(name, x) is { } g ? g(x) : null; Src? v; try { v = f(s); } catch (Exception e) when (e is not SystemExit) { missed("frame step", e); continue; } if (v is not null && v.text() is var vt && vt != t) L.Add(("frame model " + name, f, vt)); }
        if (DIVIDED) foreach (bool near in new[] { true, false }) { bool n = near; Alt f = x => divided(x, va, size, fl, n, 8)?.s; try { if (f(s) is { } v && v.text() is var vt && vt != t && L.All(q => q.Item3 != vt)) L.Add(("frame parts" + (n ? " near" : ""), f, vt)); } catch (Exception e) when (e is not SystemExit) { missed("division", e); } }
        return L;
    }
    /// <summary>what the models of the inliner (model/InlineWhy.cs: ActualsToFormals 10060930, ItfRemoveScopes) and of copies and repeated expressions (model/CopyWhy.cs) propose for this text; the walk over whole texts asks them too</summary>
    internal static List<(string name, Alt f, string text)> asked2(Src s, long va, long size, Lst<string> fl) {
        string t = s.text(); var L = new List<(string, Alt, string)>(); if (rcbatch.run([(0L, t, va, size)], fl)[0L] is not { ok: true } r || r.rows == 0) return L;
        void add(string name, Alt f) { try { if (f(s) is { } v && v.text() is var vt && vt != t) L.Add((name, f, vt)); } catch (Exception e) when (e is not SystemExit) { missed("model step", e); } }
        try { foreach (var (_, n, f) in rccopy2.steps(t, fl, r)) add("copies model " + n, f); } catch (Exception e) when (e is not SystemExit) { missed("copies model", e); }
        try { foreach (var (n, u) in rcinl2.texts(t, fl, r)) { string w = u; add("inliner model " + n, x => x.text() == t ? new Src(w) : null); } } catch (Exception e) when (e is not SystemExit) { missed("inliner model", e); } return L;
    }
    /// <summary>One value of ours has several registers in the program ("mixed"): the source has another variable there.  Where a variable of ours lives in that register at the same instruction it is written in place of this one; else a second variable is made in front of the line (NColSubsumption 1009ab40 joins a copy only when
    /// the two lives do not meet, so a second register means a second variable that lives beside the first)</summary>
    internal static List<(string name, Alt f, string text)> second(Src s, long va, long size, Lst<string> fl) {
        string t = s.text(); var L = new List<(string, Alt, string)>(); if (rcbatch.run([(0L, t, va, size)], fl)[0L] is not { ok: true } r || r.rows == 0) return L; model.ColorWhy? w; try { w = rchidden.ask(t, fl, r.G!, r.O!, 30, true, r.obj, r.name); } catch (Exception e) when (e is not SystemExit) { missed("second variables", e); return L; } if (w is null) return L;
        foreach (var x in w.wrongs.Where(x => x.name != "" && x.turns.Count > 0)) foreach (var q in x.turns) {
            int at = (int)rchidden.row(s, q.line); if (at < 0) continue; string v = x.name; var rx = re.compile($@"\b{v}\b"); var here = q.lines.Select(l => (int)rchidden.row(s, l)).Where(i => i >= at).Distinct().Order().ToList(); if (!here.Contains(at)) here.Insert(0, at);
            Src? put(string to, List<int> rows, bool copy) { var o = s.copy(); bool did = false; foreach (int i in rows) { string h = o.body[i]; var m = rcalt.DEF.match(h.Trim()); string n = m is not null && m.g(1) == v ? h.Replace(m.g(2), rx.sub(to, m.g(2))) : rx.sub(to, h); if (n != h) { o.body[i] = n; did = true; } } if (!did) return null; if (copy) { if (s.type(v) is not (string T, false)) return null; o.body.Insert(at, $"{to} = {v};"); o.decl.Add($"    {T} {to};"); } return o; }
            void add(string name, Func<Src?> f) { Src? u; try { u = f(); } catch (Exception e) when (e is not SystemExit) { missed("second step", e); return; } if (u is null || u.text() is var ut && ut == t) return; L.Add((name, z => z.text() == t ? u : null, ut)); }
            if (q.other != "" && q.other != v) { add($"second {q.other} for {v} at {q.line}", () => put(q.other, [at], false)); if (here.Count > 1) add($"second {q.other} for {v} from {q.line}", () => put(q.other, here, false)); }
            string u1 = s.@new(); add($"second copy of {v} at {q.line}", () => put(u1, [at], true)); if (here.Count > 1) add($"second copy of {v} from {q.line}", () => put(u1, here, true));
        }
        return L;
    }
    /// <summary>Most steps that bring the list in front of the allocator nearer to the source leave the finished code as it is (scripts/silent.cs: 504 of 601 on nine functions), so every step is asked, also a silent one, and taken when the cost falls</summary>
    public static (Src s, State last, List<string> log) registers(Src s, long va, long size, Lst<string> fl, double secs) {
        var clock = System.Diagnostics.Stopwatch.StartNew(); bool over() => clock.Elapsed.TotalSeconds > secs; string at = s.text(); lost.Clear(); var W = new Work(va, size, fl, at); W.judge([at]); var log = new List<string>(); if (W.known[at] is not { } S) return (s, new State { rows = 1 << 20, all = 1 << 20 }, ["no answer for this text"]); int asked = 0; var been = new Dictionary<string, Verdict?>(); HashSet<string>? hot = null;
        void ask(IEnumerable<string> T) { foreach (var part in T.Where(t => !been.ContainsKey(t)).Distinct().ToList().Chunk(40)) { if (over()) return; var R = rcbatch.run(new(part.Select((t, i) => ((Val)(long)i, t, va, size))), fl); var good = new List<(string, rccmp.Res)>(); for (int i = 0; i < part.Length; i++) if (R.TryGet((long)i, out var r) && r is { ok: true }) good.Add((part[i], r)); else { been[part[i]] = null; asked++; }
            if (SINGLY) { foreach (var (t, r) in good) { if (over()) break; been[t] = framed(t, verdict(t, fl, r)); asked++; } } else foreach (var (t, v) in verdicts(good, fl, over)) { been[t] = framed(t, v); asked++; } } }
        // a wrong place in the stack frame (rcplace.frame.cs) is a wrong decision like a wrong register; the allocator knows nothing of it
        Verdict? framed(string t, Verdict? v) => v is null || FRAMECOST == 0 ? v : v with { cost = v.cost + FRAMECOST * (W.known.GetValueOrDefault(t)?.frame ?? 0) };
        // every decision of the allocator is right already: it has nothing more to say, the lines that differ (order, frame, width) are the measure, and no text has to be asked
        // the values of the wrong decisions and the ones that stand in their way (ColorTaught names both): steps that change a line of theirs are asked first
        Func<string, bool> near(Verdict v) {
            var ln = at.Split('\n'); int head = Array.FindLastIndex(ln, y => y.Contains(" rt_fn(") && !y.TrimEnd().EndsWith(';')); var L = v.lines.Select(l => head + l).Where(l => l > head && l < ln.Length).Select(l => ln[l]).ToHashSet(); var rx = v.names.Count == 0 ? null : new Regex($@"\b(?:{string.Join("|", v.names)})\b"); var N = new Dictionary<string, int>(); foreach (var l in ln) N[l] = N.GetValueOrDefault(l) + 1;
            return t => { var H = new Dictionary<string, int>(N); foreach (var l in t.Split('\n')) if (H.TryGetValue(l, out int n) && n > 0) H[l] = n - 1; else if (rx is not null && rx.IsMatch(l)) return true; return H.Any(q => q.Value > 0 && (L.Contains(q.Key) || rx is not null && rx.IsMatch(q.Key))); };
        }
        // a step that removes a wrong calculation and leaves no more lines different is better whatever the registers say: the registers of a wrong text are compared at other places
        // the other way round: registers that fall into place at once (a quarter of the lines left) may cost one or two wrong calculations; the next round has the steps that take those away
        bool fits(State k, State b) => k.all <= b.all || k.all <= b.all + 2 && k.rows * 4 <= b.rows;
        // A text taken once is never taken again (review 6: in plain mode a made-up verdict let a step and its inverse be taken by turns until the time was out)
        var takenTexts = new HashSet<string> { at };
        bool gains(string t, Verdict v, double cost, State b) => !takenTexts.Contains(t) && W.known.GetValueOrDefault(t) is { } k && (k.all < b.all && k.rows <= b.rows || fits(k, b) && v.cost < cost - 1e-9);
        bool plain = false, modelled = false, whole = false; Verdict? V0 = null; void judged(IEnumerable<string> T) { if (!plain) { ask(T); return; } foreach (string t in T) if (W.known.GetValueOrDefault(t) is { } k) been[t] = framed(t, new(0, Math.Min(k.rows, 900) * 1e-4, V0!.decisions)); }
        var seenname = new HashSet<string>(); ask([at]); var V = been.GetValueOrDefault(at); if (V is null) { log.Add("no verdict"); return (s, S, log); } V0 = V; plain = V.wrong == 0;
        void again() { modelled = false; if (!plain) { plain = V!.wrong == 0; return; } been.Remove(at); ask([at]); if (been.GetValueOrDefault(at) is { } v) V = v; been.Clear(); been[at] = V; plain = V.wrong == 0; }      // the text taken by its lines is asked once; its registers may have changed
        (string name, Src s, Verdict v)? pairs(Src s, List<(string name, Alt f)> P) {
            var L = new List<(string name, Src s, string text)>(); for (int i = 0; i < P.Count; i++) for (int j = i + 1; j < P.Count; j++) if ((apply(s, [P[i].f, P[j].f]) ?? apply(s, [P[j].f, P[i].f])) is { } x) L.Add((P[i].name + " + " + P[j].name, x, x.text()));
            L = L.Where(q => !W.known.ContainsKey(q.text)).DistinctBy(q => q.text).ToList();
            foreach (var part in L.Chunk(120)) { if (over()) break; W.judge(part.Select(q => q.text)); if (part.FirstOrDefault(q => W.known.GetValueOrDefault(q.text) is { rows: 0 }) is { text: not null } hit) return (hit.name, hit.s, new(0, 0, 0)); }
            var T = L.Where(q => W.known.GetValueOrDefault(q.text) is { } k && fits(k, S)).OrderBy(q => W.known[q.text]!.rows).Take(160).ToList(); judged(T.Select(q => q.text));
            var B = T.Where(q => been.GetValueOrDefault(q.text) is { } v && gains(q.text, v, V!.cost, S)).OrderBy(q => W.known[q.text]!.all).ThenBy(q => been[q.text]!.cost).FirstOrDefault(); return B.text is null ? null : (B.name, B.s, been[B.text]!);
        }
        List<(string name, Alt f, string text)> steps() {
            var T = new List<(string name, Alt f, string text)>(); var spent = new List<string>(); void from(string what, Func<IEnumerable<(string name, Alt f, string text)>> f) { double t0 = clock.Elapsed.TotalSeconds; int n0 = T.Count; T.AddRange(f()); spent.Add($"{what} {T.Count - n0} in {clock.Elapsed.TotalSeconds - t0:0.0} s"); }
            from("frame", () => frames(s, va, size, fl)); from("second", () => second(s, va, size, fl)); from("places", () => rcread.places(s, va, size, fl, W.ask, true, false)); if (SAY) print("  " + string.Join(", ", spent)); T = T.DistinctBy(t => t.text).ToList(); if (hot is not null) T = T.Where(t => hot.Contains(t.name) || t.name.StartsWith("frame") || t.name.StartsWith("second") || t.name.Contains(" model ") || !seenname.Contains(t.name)).ToList(); foreach (var t in T) seenname.Add(t.name); return T;
        }
        // Every step is a compiler run and every judgement a run of the model, so the steps are asked in stages: 0 the ones that change every copy of a piece and the ones at the wrong decisions (values the allocator's model names; the steps about objects when a place in the frame is wrong), 2 the rest; a very big text has
        // the first two apart (0, 1).  The next stage is asked when no step so far takes a wrong decision away or lowers the cost by a tenth; what was judged stays known.  The list is made once for each text
        string listed = ""; List<(string name, Alt f, string text)> LT = [], LG = []; int stage = 0;
        for (int round = 0; round < 180 && !over() && S.rows > 0; round++) try {
            List<(string name, Alt f, string text)> T; bool many; if (listed != at) { T = steps(); LG = copies(at, T).Select(g => (g.name, g.f, g.text)).ToList(); (LT, listed, stage) = (T, at, 0); if (SAY && LG.Count > 0) print($"  {LG.Count} changes at every copy; largest: {string.Join(", ", LG.Take(3).Select(g => g.name.Cut(0, 60)))}"); }
            many = LT.Count > MANY; var close0 = plain ? null : near(V!); bool atwrong((string name, Alt f, string text) t) => S.frame > 0 && ABOUTFRAME.IsMatch(t.name) || close0 is not null && close0(t.text); if (!many && stage == 0 && plain && S.frame == 0) stage = 2;
            T = stage == 2 ? [.. LG, .. LT] : many && stage == 0 ? LG : [.. LG, .. LT.Where(atwrong)];
            double tj = clock.Elapsed.TotalSeconds; foreach (var part in T.Chunk(many ? 60 : 240)) {
                if (over()) break; W.judge(part.Select(t => t.text));
                if (part.FirstOrDefault(t => W.known.GetValueOrDefault(t.text) is { rows: 0 }) is { text: not null } hit && hit.f(s) is { } done && done.text() == hit.text) { log.Add("r: " + hit.name); return (done, W.known[hit.text]!, log); }   // nothing is left to ask when the bytes are right
            } T = T.Where(t => W.known.GetValueOrDefault(t.text) is { } q && fits(q, S)).OrderBy(t => W.known[t.text]!.rows).ToList(); int close = T.Count(atwrong); bool strong(string t, Verdict v) => W.known[t]!.all < S.all || v.wrong < V!.wrong || W.known[t]!.frame < S.frame || V!.cost - v.cost >= 0.1;
            // a step that leaves the finished code as it is can bring the list nearer to the source, but the ones that change it are asked first
            // and among them the ones with the fewest values in another register than the program's (State.elsewhere, known without asking); the first clear gain ends the questions of this round
            bool clear = false; void inturn(IEnumerable<(string name, Alt f, string text)> L) { foreach (var part in L.OrderBy(t => W.known[t.text]!.all).ThenBy(t => W.known[t.text]!.elsewhere).ThenBy(t => W.known[t.text]!.rows).Chunk(FIRST ? 40 : 1 << 20)) { if (clear) return; judged(part.Select(t => t.text)); clear = part.Any(t => been.GetValueOrDefault(t.text) is { } v && gains(t.text, v, V!.cost, S) && strong(t.text, v)); } }
            inturn(T.Where(t => W.known[t.text]!.code != S.code)); inturn(T.Where(t => W.known[t.text]!.code == S.code));
            var A = T.Where(t => been.GetValueOrDefault(t.text) is not null).Select(t => (t.name, t.f, t.text, v: been[t.text]!)).ToList(); var found = A.Where(q => gains(q.text, q.v, V.cost, S)).OrderBy(q => W.known[q.text]!.all).ThenBy(q => q.v.cost).ThenBy(q => W.known[q.text]!.rows).ToList(); hot = many || stage < 2 ? null : A.Where(q => Math.Abs(q.v.cost - V.cost) > 1e-9).Select(q => q.name).ToHashSet();
            if (SAY) { print($"registers round {round}.{stage}: {V.wrong} of {V.decisions} wrong, cost {V.cost:0.00}, frame {S.frame}, {S.all} places, {S.rows} rows; {T.Count} steps ({close} at the wrong values), {asked} asked, {found.Count} better ({found.Count(q => W.known[q.text]!.code == S.code)} silent); {clock.Elapsed.TotalSeconds:0} s (begun {tj:0.0}; so far compiler {W.cl.Elapsed.TotalSeconds:0.0}, runs {W.run.Elapsed.TotalSeconds:0.0}, allocator {rchidden.inrun:0.0})"); foreach (var q in found.Take(5)) print($"    {q.v.wrong} wrong, cost {q.v.cost:0.00}, rows {W.known[q.text]!.rows}: {q.name}"); }
            if (stage < 2 && !found.Any(q => strong(q.text, q.v))) { stage = many ? stage + 1 : 2; continue; }
            if (found.Count == 0 && !modelled && LATEMODELS) {   // the slower questions, once per text: the models of the inliner and of copies
                modelled = true; double t0 = clock.Elapsed.TotalSeconds; var M2 = asked2(s, va, size, fl).DistinctBy(t => t.text).ToList(); W.judge(M2.Select(t => t.text)); if (M2.FirstOrDefault(t => W.known.GetValueOrDefault(t.text) is { rows: 0 }) is { text: not null } hit2 && hit2.f(s) is { } done2) { log.Add("r: " + hit2.name); return (done2, W.known[hit2.text]!, log); }
                M2 = M2.Where(t => W.known.GetValueOrDefault(t.text) is { } q && fits(q, S)).ToList(); judged(M2.Select(t => t.text)); A.AddRange(M2.Where(t => been.GetValueOrDefault(t.text) is not null).Select(t => (t.name, t.f, t.text, v: been[t.text]!))); found = A.Where(q => gains(q.text, q.v, V.cost, S)).OrderBy(q => W.known[q.text]!.all).ThenBy(q => q.v.cost).ToList(); if (SAY) print($"  models: {M2.Count} steps, {found.Count} better, {clock.Elapsed.TotalSeconds - t0:0.0} s");
            }
            if (found.Count == 0) {   // no single step helps: two at once, from the ones that cost least and do change the code (a value split and its place, two values that swap a register)
                if (env("RC_PAIRS") == "0" || pairs(s, A.Where(q => W.known[q.text]!.code != S.code).OrderBy(q => q.v.cost).DistinctBy(q => W.known[q.text]!.code).Take(plain ? 2 * PAIRED : PAIRED).Select(q => (q.name, q.f)).ToList()) is not { } two) { if (!whole && hot is not null) { (hot, whole) = (null, true); listed = ""; seenname.Clear(); continue; } break; } if (!W.sound(two.s.text())) continue;
                (s, at, V) = (two.s, two.s.text(), two.v); S = W.known[at]!; takenTexts.Add(at); log.Add("r: " + two.name); if (SAY) print($"  two at once: {two.name} -> {V.wrong} wrong, cost {V.cost:0.00}, {S.rows} rows; {clock.Elapsed.TotalSeconds:0} s"); if (S.rows == 0) return (s, S, log); again(); continue;
            }
            var (bs, bt, bv) = (s, at, V); var names = new List<string>();
            foreach (var q in found.Take(24)) { if (over() && names.Count > 0 || W.known[bt]!.rows == 0) break; if (apply(bs, [q.f]) is not { } x || x.text() is var xt && xt == bt) continue; W.judge([xt]); if (W.known.GetValueOrDefault(xt) is not { } k || !fits(k, S)) continue; judged([xt]); if (been.GetValueOrDefault(xt) is { } v && gains(xt, v, bv.cost, W.known[bt]!) && W.sound(xt)) { (bs, bt, bv) = (x, xt, v); names.Add(q.name); } }
            if (names.Count == 0) { if (found.Any(q => W.known.GetValueOrDefault(q.text) is null)) continue; break; } whole = false; (s, at, V) = (bs, bt, bv); S = W.known[at] ?? S; takenTexts.Add(at); log.AddRange(names.Select(n => "r: " + n)); if (SAY) print($"  taken: {string.Join(" + ", names)} -> {V.wrong} wrong, cost {V.cost:0.00}, {S.rows} rows; {clock.Elapsed.TotalSeconds:0} s");
            again();
        } catch (Exception e) when (e is not SystemExit) { missed("level 2", e); break; }
        if (SAY && rchidden.questions > 0) print($"allocator questions: {rchidden.questions}, {rchidden.inrun / rchidden.questions * 1000:0} ms each, of these {rchidden.inmodel / rchidden.questions * 1000:0} ms in the model");
        if (lost.Count > 0) log.Add(losses());
        log.Add($"wrong {V0!.wrong} -> {V.wrong}, cost {V0.cost:0.00} -> {V.cost:0.00}, {asked} asked, {clock.Elapsed.TotalSeconds:0} s"); if (S.rows > 0 && W.exact() is { } own) { log.Add("exact among the texts judged"); return (new Src(own), W.known[own]!, log); } return (s, S, log);
    }
}
