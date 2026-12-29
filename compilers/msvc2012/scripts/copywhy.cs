namespace scripts;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using model;

/// <summary>copywhy TEXTS.json [n=N] [skip=N] [budget=SEC] [show=N] [procs=N] [out=NAME]
///   or copywhy ADDR .. [from=TEXTS.json]
/// Runs model.CopyWhy on functions (default: runs/low/claude/txt_big9_c312.json, >=900 B),
/// and verifies every proposed copy/expression/part/constant rewrite by applying the exact
/// C++ transform (rcvars.direct, rcvars.join, rcvars.one, rcvars.copied, rcvars.split,
/// rcvars.part, const_var) and compiling with real cl.</summary>
public static class copywhy {
    static long clRows(string text, Lst<string> fl, long va, long size, out long skel) {
        var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn");
        if (r.ok != true) { skel = 9999; return 9999; }
        skel = rcread.skeleton(r);
        return r.rows;
    }

    static int findBodyLine(rcread.Src s, long tuLine, Func<string, bool> match) {
        int guess = (int)(tuLine - 2 - s.decl.Count);
        for (int d = 0; d <= 4; d++) {
            foreach (int i in d == 0 ? new[] { guess } : new[] { guess - d, guess + d }) {
                if (i >= 0 && i < s.body.Count && match(s.body[i])) return i;
            }
        }
        return -1;
    }

    static string? applyProposal(string text, string spec, string gate, out string status) {
        rcread.Src s;
        try { s = new rcread.Src(text); } catch { status = "parse-err"; return null; }
        var parts = spec.Split(' ');
        if (parts.Length < 2) { status = "bad-spec"; return null; }
        string kind = parts[0], arg = parts[1];

        if (kind == "one") {
            var ab = arg.Split('=');
            if (ab.Length != 2) { status = "bad-spec"; return null; }
            var o = rcvars.one(ab[0], ab[1])(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        var at = arg.Split('@');
        if (at.Length != 2 || !long.TryParse(at[1], out long tuLine)) { status = "bad-spec"; return null; }
        string lhs = at[0];

        if (kind == "direct") {
            string vX = lhs;
            int idx = findBodyLine(s, tuLine, ln => ln.StartsWith(vX + " = ") || ln.StartsWith("auto " + vX + " = "));
            if (idx < 0) { status = "line-not-found"; return null; }
            var o = rcvars.direct(idx, idx, false, s.body[idx], s.body[idx])(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind == "join") {
            var ab = lhs.Split('=');
            if (ab.Length != 2) { status = "bad-spec"; return null; }
            string vX = ab[0], vY = ab[1];
            int idx = findBodyLine(s, tuLine, ln => ln.StartsWith(vX + " = ") && Regex.IsMatch(ln, $@"\b{vY}\b"));
            if (idx < 0) { status = "line-not-found"; return null; }
            var o = rcvars.join(vX, vY, idx, s.body[idx])(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind is "copy" or "copy_once") {
            string vX = lhs;
            bool once = kind == "copy_once";
            int idx = findBodyLine(s, tuLine, ln => Regex.IsMatch(ln, $@"(?<![\w.&]){vX}\b(?!\.)"));
            if (idx < 0) { status = "line-not-found"; return null; }
            var o = rcvars.copied(vX, idx, once, s.body[idx])(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind is "split" or "split_late") {
            string vX = lhs;
            bool late = kind == "split_late";
            int idx = findBodyLine(s, tuLine, ln => ln.StartsWith(vX + " = "));
            if (idx < 0) { status = "line-not-found"; return null; }
            var o = rcvars.split(vX, idx, late, s.body[idx])(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind == "part") {
            var vc = lhs.Split('+');
            if (vc.Length != 2 || !long.TryParse(vc[1], out long cOff)) { status = "bad-spec"; return null; }
            string vX = vc[0];
            int idx = findBodyLine(s, tuLine, ln => ln.Contains($"((s8){vX} + {cOff}i64)"));
            if (idx < 0) { status = "line-not-found"; return null; }
            var o = rcvars.part(vX, idx, cOff, 1 << 30, false, false, s.body[idx])(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind == "const_var") {
            if (!long.TryParse(lhs, out long cv)) { status = "bad-spec"; return null; }
            string litRx = cv == 0 ? @"(?<![\w.])0(?:i64|ui64|u)?\b(?!\.)" : $@"(?<![\w.]){Regex.Escape(cv.ToString())}(?:i64|ui64|u)?\b(?!\.)";
            bool safeConstLine(string l) => !l.StartsWith("case ") && !l.Contains("_mm_") && !l.Contains("T_<");
            int idx = findBodyLine(s, tuLine, ln => safeConstLine(ln) && Regex.IsMatch(ln, litRx));
            if (idx < 0) { status = "line-not-found"; return null; }
            string ln0 = s.body[idx];
            if (ln0.StartsWith("}") || ln0.StartsWith("case ") || ln0.StartsWith("default:")) { status = "no-room"; return null; }
            var o = s.copy();
            string t = o.@new();
            bool is64 = Regex.IsMatch(ln0, $@"(?<![\w.]){Regex.Escape(cv.ToString())}(?:i64|ui64)\b(?!\.)");
            string ty = is64 ? "s8" : "s4";
            string valStr = is64 ? $"{cv}i64" : $"{cv}";
            var (_, end) = rcread.span(o, rcread.block(o, new Set<long>([idx])));
            int n = 0;
            for (long k = idx; k < end; k++) {
                if (!safeConstLine(o.body[k])) continue;
                string w = Regex.Replace(o.body[k], litRx, m => { n++; return t; });
                o.body[k] = w;
            }
            if (n == 0) { status = "alt-null"; return null; }
            o.body.Insert(idx, $"{t} = {valStr};");
            o.decl.Add($"{ty} {t};");
            status = "ok";
            return o.text();
        }

        status = "unknown-kind";
        return null;
    }

    public static object? f(Val H) {
        string a = (string)H[0]!;
        long size = (long)H[1];
        long va = Convert.ToInt64(a[2..], 16);
        string text = (string)H[2]!;
        double budget = (double)H[3];
        var res = new Obj([("addr", a), ("size", size)]);
        try {
            if (text == "") text = rcread.start(a);
            var fl = game.flags(a);
            var G = rccmp.game(va, size);
            long baseClRows = clRows(text, fl, va, size, out long baseClSkel);
            res["cl_before"] = baseClRows;
            res["cl_skel_before"] = baseClSkel;
            if (baseClRows >= 9999) { res["err"] = "compile failed"; return res; }
            if (baseClRows == 0) { res["cl_after"] = 0L; res["skip"] = "exact already"; return res; }

            var swTrace = Stopwatch.StartNew();
            CopyWhy? why = null;
            bool hooked = false;
            var t = new rctrace.Tracer();
            t.on(CopyWhy.at, (q, c) => {
                if (hooked) return 1;
                var m = new Mem(q, c);
                if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1;
                hooked = true;
                why = new CopyWhy(m, text, G, freshMem: () => new Mem(q));
                why.run(budget);
                return 1;
            }, (q, c, s) => { });
            t.run(text, new Lst<string>(fl), timeout: 120);
            res["trace_ms"] = swTrace.ElapsedMilliseconds;
            if (!hooked || why is null) { res["err"] = "hook not met"; return res; }

            res["aligned"] = (long)why.alignedInstrs;
            res["total_instrs"] = (long)why.totalInstrs;
            res["surplus_hunks"] = (long)why.surplusHunks;
            res["missing_hunks"] = (long)why.missingHunks;
            res["const_hunks"] = (long)why.constHunks;
            res["candidates"] = (long)why.candidates;
            res["opt_replayed"] = (long)why.optReplayed;
            res["back_replayed"] = (long)why.backReplayed;
            res["opt_changed"] = (long)why.optChanged;
            res["changed"] = (long)why.changed;
            res["failed"] = (long)why.failed;
            res["base_ms"] = why.baselineMs;
            res["replay_ms"] = why.totalMs;
            res["model_before"] = (long)why.baselineRows;
            res["model_best"] = (long)why.bestRows;
            if (why.error != "") res["model_err"] = why.error;

            var propList = new Lst<Val>();
            long bestCl = baseClRows;
            long bestClSkel = baseClSkel;
            string bestProp = "";
            var winners = new List<(string name, string gate, long rows)>();

            foreach (var (name, gain, gate) in why.proposals.Take(12)) {
                var pObj = new Obj([("name", name), ("gain", (long)gain), ("gate", gate)]);
                var cand = applyProposal(text, name, gate, out string st);
                pObj["apply"] = st;
                if (cand is not null) {
                    long nr = clRows(cand, fl, va, size, out long ns);
                    pObj["cl_after"] = nr;
                    pObj["cl_skel_after"] = ns;
                    if (nr < bestCl) { bestCl = nr; bestClSkel = ns; bestProp = $"{name}[{gate}]"; }
                    if (nr < baseClRows) winners.Add((name, gate, nr));
                }
                propList.Add(Val.Of(pObj));
            }

            // Greedy combination when >=2 independent proposals each improved real cl
            long comboCl = bestCl;
            if (winners.Count >= 2) {
                winners.Sort((x, y) => x.rows.CompareTo(y.rows));
                string cur = text;
                long curRows = baseClRows;
                int appliedCombo = 0;
                foreach (var (wn, wg, _) in winners) {
                    if (appliedCombo >= 5 || curRows == 0) break;
                    var nextTxt = applyProposal(cur, wn, wg, out string cst);
                    if (cst != "ok" || nextTxt is null) continue;
                    long nr = clRows(nextTxt, fl, va, size, out _);
                    if (nr < curRows) { cur = nextTxt; curRows = nr; appliedCombo++; }
                }
                if (curRows < comboCl) comboCl = curRows;
            }

            res["proposals"] = Val.Of(propList);
            res["cl_after"] = bestCl;
            res["cl_combo"] = comboCl;
            res["cl_skel_after"] = bestClSkel;
            res["best_prop"] = bestProp;
        } catch (Exception e) {
            res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : "");
        }
        return res;
    }

    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        double budget = double.Parse(opt("budget") ?? "10");
        int skip = int.Parse(opt("skip") ?? "0");
        int take = int.Parse(opt("n") ?? "100000");
        int show = int.Parse(opt("show") ?? "20");
        string? fromJson = opt("from");
        var W = argv.Where(x => !x.Contains('=')).ToList();
        var A = new List<object?>();

        if (W.Count == 0 || !W[0].StartsWith("0x")) {
            string path = W.Count > 0 ? W[0] : "runs/low/claude/txt_big9_c312.json";
            var J = Json.loads(read(path)).As<Obj>()!;
            foreach (var (addr, val) in J.Items) {
                var L = val.As<Lst<Val>>()!;
                A.Add(new Lst<Val>([addr, (long)L[0], (string)L[2]!, budget]));
            }
        } else {
            Obj? J = fromJson is not null ? Json.loads(read(fromJson)).As<Obj>() : null;
            foreach (string a in W) {
                if (J is not null && J.Has(a)) {
                    var L = J[a].As<Lst<Val>>()!;
                    A.Add(new Lst<Val>([a, (long)L[0], (string)L[2]!, budget]));
                } else {
                    A.Add(new Lst<Val>([a, rctruth.size(a), "", budget]));
                }
            }
        }

        A = A.Skip(skip).Take(take).ToList();
        double t0 = time();
        int procs = int.Parse(opt("procs") ?? game.procs.ToString());
        var all = new List<Obj>();
        foreach (var z in Pool.map("scripts.copywhy.f", A, procs)) {
            if (z.As<Obj>() is { } o) all.Add(o);
        }

        var ok = all.Where(o => !o.Has("err") && !o.Has("skip")).ToList();
        var bad = all.Where(o => o.Has("err")).ToList();
        var baseMs = ok.Select(o => o.Long("base_ms")).Order().ToList();
        var repMs = ok.Select(o => o.Long("replay_ms")).Order().ToList();
        long med(List<long> L) => L.Count == 0 ? 0 : L[L.Count / 2];
        long p90(List<long> L) => L.Count == 0 ? 0 : L[(int)(L.Count * 0.9)];

        int withProp = ok.Count(o => o["proposals"].As<Lst<Val>>()!.Count > 0);
        int clCloser = ok.Count(o => o.Long("cl_after") < o.Long("cl_before"));
        int clExact = ok.Count(o => o.Long("cl_after") == 0);
        int comboExact = ok.Count(o => o.Has("cl_combo") ? o.Long("cl_combo") == 0 : o.Long("cl_after") == 0);
        long singleSaved = ok.Sum(o => Math.Max(0, o.Long("cl_before") - o.Long("cl_after")));
        long comboSaved = ok.Sum(o => Math.Max(0, o.Long("cl_before") - (o.Has("cl_combo") ? o.Long("cl_combo") : o.Long("cl_after"))));
        int totalProps = ok.Sum(o => (int)o["proposals"].As<Lst<Val>>()!.Count);
        int appliedProps = ok.Sum(o => o["proposals"].As<Lst<Val>>()!.Count(p => p.As<Obj>()!.Str("apply") == "ok"));
        int betterProps = ok.Sum(o => o["proposals"].As<Lst<Val>>()!.Count(p => p.As<Obj>()!.Str("apply") == "ok" && p.As<Obj>()!.Long("cl_after") < o.Long("cl_before")));

        print($"{all.Count} functions ({ok.Count} measured, {all.Count(o => o.Has("skip"))} already exact, {bad.Count} err), {time() - t0:0.1} s");
        print($"timing: 1 replay med {med(baseMs)} ms / p90 {p90(baseMs)} ms | total/fn med {med(repMs)} ms / p90 {p90(repMs)} ms");
        print($"aligned: {ok.Sum(o => o.Long("aligned"))}/{ok.Sum(o => o.Long("total_instrs"))} | hunks: surplus {ok.Sum(o => o.Long("surplus_hunks"))}, missing {ok.Sum(o => o.Long("missing_hunks"))}, const {ok.Sum(o => o.Long("const_hunks"))} | cands {ok.Sum(o => o.Long("candidates"))}, opt-rep {ok.Sum(o => o.Long("opt_replayed"))}, back-rep {ok.Sum(o => o.Long("back_replayed"))}, chg {ok.Sum(o => o.Long("changed"))}, failed {ok.Sum(o => o.Long("failed"))}");
        print($"proposals: {totalProps} across {withProp} fns (apply ok {appliedProps}, cl better {betterProps}) | cl closer {clCloser}/{ok.Count}, cl exact {clExact} (combo {comboExact}), rows saved {singleSaved} (combo {comboSaved})");
        if (bad.Count > 0)
            print("errors: " + string.Join("; ", bad.GroupBy(o => o.Str("err").Cut(0, 60)).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} {g.Key}")));
        foreach (var o in ok.Where(x => x.Has("model_err")).Take(3)) print($"  model_err {o.Str("addr")}: {o.Str("model_err").Cut(0, 200)}");

        // Breakdown by gate
        var gateStats = new Dictionary<string, (int prop, int okApply, int better, int worse, int same, int err)>();
        foreach (var o in ok) {
            long before = o.Long("cl_before");
            foreach (var pv in o["proposals"].As<Lst<Val>>()!) {
                var po = pv.As<Obj>()!;
                string g = po.Str("gate").Split('[')[0];
                var st = gateStats.GetValueOrDefault(g);
                st.prop++;
                if (po.Str("apply") == "ok") {
                    st.okApply++;
                    long after = po.Long("cl_after");
                    if (after >= 9999) st.err++;
                    else if (after < before) st.better++;
                    else if (after > before) st.worse++;
                    else st.same++;
                }
                gateStats[g] = st;
            }
        }
        if (gateStats.Count > 0) {
            print("by gate:");
            foreach (var (g, st) in gateStats.OrderByDescending(kv => kv.Value.better))
                print($"  {g,-14}: prop {st.prop,4}, apply {st.okApply,4}, better {st.better,4}, same {st.same,4}, worse {st.worse,4}, err {st.err,3}");
        }

        int shown = 0;
        foreach (var o in ok) {
            var P = o["proposals"].As<Lst<Val>>()!;
            if (P.Count == 0 && shown >= show) continue;
            if (shown++ >= show && P.Count == 0) continue;
            string pstr = string.Join(", ", P.Select(p => {
                var po = p.As<Obj>()!;
                string cl = po.Has("cl_after") ? $" cl->{po["cl_after"]}" : $" ({po.Str("apply")})";
                return $"{po.Str("name")}+{po["gain"]}[{po.Str("gate").Split('[')[0]}]{cl}";
            }));
            print($"  {o.Str("addr")} {o["size"],4}B | cl {o["cl_before"],3}->{o["cl_after"],3} | mod {o["model_before"],3}->{o["model_best"],3} | h {o["surplus_hunks"]}/{o["missing_hunks"]}/{o["const_hunks"]} rep {o["opt_replayed"],2}/{o["candidates"],2} chg {o["changed"],2} {o["replay_ms"]}ms | {pstr}");
        }
        if (opt("out") is { } name) {
            string outPath = rcpath.in_project($"runs/low/gemini/{name}.json");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(outPath)!);
            System.IO.File.WriteAllText(outPath, Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
        }
    }
}
