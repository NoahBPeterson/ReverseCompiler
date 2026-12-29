namespace scripts;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using model;

/// <summary>inlinewhy TEXTS.json [n=N] [skip=N] [all=1] [budget=SEC] [show=N] [out=NAME]
///   or inlinewhy ADDR ..
/// Runs model.InlineWhy on functions (default: runs/low/claude/txt_big9_c312.json, >=900 B),
/// measures forward-model replay times, and verifies every proposed nameless variable by applying
/// rcname.marked + rcname.expand and compiling with real cl (printing rows before and after).</summary>
public static class inlinewhy {
    static long clRows(string text, Lst<string> fl, long va, long size, out long skel) {
        var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn");
        if (r.ok != true) { skel = 9999; return 9999; }
        skel = rcread.skeleton(r);
        return r.rows;
    }

    static string? applyNameless(string text, IEnumerable<string> names, out string status) {
        var set = new HashSet<string>(names);
        string m1 = rcname.marked(text, set);
        if (m1 == text) { status = "not-marked"; return null; }
        string e1 = rcname.expand(m1);
        if (e1 == m1 || e1 == text) { status = "expand-refused"; return null; }
        status = "ok";
        return e1;
    }

    static readonly Rx DECL_VAR = re.compile(@"^((?:__declspec\(align\(\d+\)\) )*)([^=(]*?)\s*\b(v\d+)((?:\[[^\]]*\])*);$");
    static readonly Rx LABEL_LN = re.compile(@"^(L\w+):");
    static readonly Rx GOTO_LN = re.compile(@"\bgoto (L\w+);");

    /// <summary>Move a function-level local variable `v` into a `{ <decl> ... }` block scope around its tightest
    /// valid sibling statement range in `rcalt.parse(s.body)` (generating 0x598/0x599 scope pragmas in c2.dll).</summary>
    static string? applyScopeOne(string text, string v, out string status) {
        Src s;
        try { s = new Src(text); } catch { status = "parse-err"; return null; }
        int di = -1;
        for (int i = 0; i < s.decl.Count; i++) {
            if (DECL_VAR.match(s.decl[i]) is { } dm && dm.g(3) == v) { di = i; break; }
        }
        if (di < 0) { status = "no-decl"; return null; }
        string decl = s.decl[di];
        var wr = re.compile($@"\b{v}\b");
        var root = rcalt.parse(s.body);
        string whole = string.Join("\n", rcalt.lines(root));
        int totalUses = (int)wr.findall(whole).Count;
        if (totalUses == 0) { status = "unused"; return null; }

        // Find deepest statement list L that contains ALL occurrences of v
        Lst<rcalt.Nd>? bestList = null;
        int bestFirst = -1, bestLast = -1;
        void findList(Lst<rcalt.Nd> L) {
            int first = -1, last = -1, count = 0;
            for (int i = 0; i < L.Count; i++) {
                string sub = string.Join("\n", rcalt.lines([L[i]]));
                int c = (int)wr.findall(sub).Count;
                if (c > 0) {
                    if (first < 0) first = i;
                    last = i;
                    count += c;
                }
            }
            if (count == totalUses && first >= 0) {
                bestList = L; bestFirst = first; bestLast = last;
                if (first == last && L[first].block) {
                    findList(L[first].b!);
                    if (L[first].e is not null) findList(L[first].e!);
                }
            }
        }
        findList(root);
        if (bestList is null || bestFirst < 0) { status = "no-span"; return null; }
        // Refuse if a label inside [bestFirst..bestLast] is jumped to from outside (C++ goto cannot jump past initialization/scope cleanly)
        var spanLines = rcalt.lines(new Lst<rcalt.Nd>(bestList.Skip(bestFirst).Take(bestLast - bestFirst + 1))).ToList();
        string spanText = string.Join("\n", spanLines);
        foreach (string l in spanLines) {
            if (LABEL_LN.match(l) is { } lm) {
                string g = "goto " + lm.g(1) + ";";
                if (whole.Split(g).Length != spanText.Split(g).Length) { status = "goto-into"; return null; }
            }
        }
        if (spanLines.Any(l => l.StartsWith("case ") || l.StartsWith("default:"))) { status = "switch-case"; return null; }

        var inner = new Lst<rcalt.Nd>(bestList.Skip(bestFirst).Take(bestLast - bestFirst + 1));
        var block = new rcalt.Nd("{ " + decl, inner, null, "}");
        bestList.RemoveRange(bestFirst, bestLast - bestFirst + 1);
        bestList.Insert(bestFirst, block);
        s.decl.RemoveAt(di);
        s.body = rcalt.lines(root);
        status = "ok";
        return s.text();
    }

    static string? applyProposal(string text, string name, string gate, out string status) {
        if (!gate.StartsWith("scope")) return applyNameless(text, [name], out status);
        string cur = text;
        foreach (string v in name.Split('+')) {
            var next = applyScopeOne(cur, v, out string st);
            if (next is null) { status = st; return null; }
            cur = next;
        }
        status = "ok";
        return cur;
    }

    public static object? f(Val H) {
        string a = (string)H[0]!;
        long size = (long)H[1];
        long va = Convert.ToInt64(a[2..], 16);
        string text = (string)H[2]!;
        bool allLocals = (long)H[3] != 0;
        double budget = (double)H[4];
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
            InlineWhy? why = null;
            bool hooked = false;
            var t = new rctrace.Tracer();
            t.on(InlineWhy.at, (q, c) => {
                if (hooked) return 1;
                var m = new Mem(q, c);
                if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1;
                hooked = true;
                why = new InlineWhy(m, text, G, freshMem: () => new Mem(q, c));
                why.run(allLocals, budget);
                return 1;
            }, (q, c, s) => { });
            t.run(text, new Lst<string>(fl), timeout: 120);
            res["trace_ms"] = swTrace.ElapsedMilliseconds;
            if (!hooked || why is null) { res["err"] = "hook not met"; return res; }

            res["locals"] = (long)why.totalLocals;
            res["gated"] = (long)why.gatedLocals;
            res["scope_locals"] = (long)why.scopeLocals;
            res["opt_replayed"] = (long)why.optReplayed;
            res["replayed"] = (long)why.replayed;
            res["opt_changed"] = (long)why.optChanged;
            res["scope_changed"] = (long)why.scopeChanged;
            res["changed"] = (long)why.changed;
            res["failed"] = (long)why.failed;
            res["front_ms"] = why.frontMs;
            res["to_hash_ms"] = why.toHashMs;
            res["from_table_ms"] = why.fromTableMs;
            res["back_ms"] = why.backMs;
            res["base_ms"] = why.baselineMs;
            res["replay_ms"] = why.totalMs;
            res["model_before"] = (long)why.baselineRows;
            res["model_best"] = (long)why.bestRows;
            if (why.error != "") res["model_err"] = why.error;

            var propList = new Lst<Val>();
            long bestCl = baseClRows;
            long bestClSkel = baseClSkel;
            string bestProp = "";
            var goodNameless = new List<string>();
            var goodScopes = new List<string>();

            foreach (var (name, gain, gate) in why.proposals) {
                var pObj = new Obj([("name", name), ("gain", (long)gain), ("gate", gate)]);
                var cand = applyProposal(text, name, gate, out string st);
                pObj["apply"] = st;
                if (cand is not null) {
                    long nr = clRows(cand, fl, va, size, out long ns);
                    pObj["cl_after"] = nr;
                    pObj["cl_skel_after"] = ns;
                    if (nr < bestCl) { bestCl = nr; bestClSkel = ns; bestProp = $"{name}[{gate}]"; }
                    if (nr < baseClRows) {
                        if (gate.StartsWith("scope")) { foreach (string v in name.Split('+')) if (!goodScopes.Contains(v)) goodScopes.Add(v); }
                        else if (!goodNameless.Contains(name)) goodNameless.Add(name);
                    }
                }
                propList.Add(Val.Of(pObj));
            }

            // Also test applying all nameless proposals together, and all winning proposals combined
            var allNameless = why.proposals.Where(p => !p.gate.StartsWith("scope")).Select(p => p.name).Distinct().ToList();
            if (allNameless.Count >= 2) {
                var candAll = applyNameless(text, allNameless, out string _);
                if (candAll is not null) {
                    long nrAll = clRows(candAll, fl, va, size, out long nsAll);
                    res["cl_all"] = nrAll;
                    res["cl_skel_all"] = nsAll;
                    if (nrAll < bestCl) { bestCl = nrAll; bestClSkel = nsAll; bestProp = "ALL_NAME"; }
                }
            }
            if (goodNameless.Count + goodScopes.Count >= 2) {
                string cur = text;
                if (goodNameless.Count > 0 && applyNameless(cur, goodNameless, out _) is { } cn) cur = cn;
                foreach (string v in goodScopes) if (applyScopeOne(cur, v, out _) is { } cs) cur = cs;
                if (cur != text) {
                    long nrGood = clRows(cur, fl, va, size, out long nsGood);
                    res["cl_good"] = nrGood;
                    if (nrGood < bestCl) { bestCl = nrGood; bestClSkel = nsGood; bestProp = "GOOD_COMBO"; }
                }
            }

            res["proposals"] = Val.Of(propList);
            res["cl_after"] = bestCl;
            res["cl_skel_after"] = bestClSkel;
            res["best_prop"] = bestProp;
        } catch (Exception e) {
            res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : "");
        }
        return res;
    }

    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        long allLocals = long.Parse(opt("all") ?? "0");
        double budget = double.Parse(opt("budget") ?? "10");
        int skip = int.Parse(opt("skip") ?? "0");
        int take = int.Parse(opt("n") ?? "100000");
        int show = int.Parse(opt("show") ?? "20");
        var W = argv.Where(x => !x.Contains('=')).ToList();
        var A = new List<object?>();

        if (W.Count == 0 || !W[0].StartsWith("0x")) {
            string path = W.Count > 0 ? W[0] : "runs/low/claude/txt_big9_c312.json";
            var J = Json.loads(read(path)).As<Obj>()!;
            foreach (var (addr, val) in J.Items) {
                var L = val.As<Lst<Val>>()!;
                long sz = (long)L[0];
                string txt = (string)L[2]!;
                A.Add(new Lst<Val>([addr, sz, txt, allLocals, budget]));
            }
        } else {
            foreach (string a in W) {
                long sz = rctruth.size(a);
                A.Add(new Lst<Val>([a, sz, "", allLocals, budget]));
            }
        }

        A = A.Skip(skip).Take(take).ToList();
        double t0 = time();
        int procs = int.Parse(opt("procs") ?? game.procs.ToString());
        var all = new List<Obj>();
        foreach (var z in Pool.map("scripts.inlinewhy.f", A, procs)) {
            if (z.As<Obj>() is { } o) all.Add(o);
        }

        var ok = all.Where(o => !o.Has("err") && !o.Has("skip")).ToList();
        var bad = all.Where(o => o.Has("err")).ToList();
        var baseMs = ok.Select(o => o.Long("base_ms")).Order().ToList();
        var toHashMs = ok.Select(o => o.Long("to_hash_ms")).Order().ToList();
        var fromTabMs = ok.Select(o => o.Long("from_table_ms")).Order().ToList();
        var backMs = ok.Select(o => o.Long("back_ms")).Order().ToList();
        var repMs = ok.Select(o => o.Long("replay_ms")).Order().ToList();
        long med(List<long> L) => L.Count == 0 ? 0 : L[L.Count / 2];
        long p90(List<long> L) => L.Count == 0 ? 0 : L[(int)(L.Count * 0.9)];

        int withProp = ok.Count(o => o["proposals"].As<Lst<Val>>()!.Count > 0);
        int clCloser = ok.Count(o => o.Long("cl_after") < o.Long("cl_before"));
        int clExact = ok.Count(o => o.Long("cl_after") == 0);
        int totalProps = ok.Sum(o => (int)o["proposals"].As<Lst<Val>>()!.Count);
        int appliedProps = ok.Sum(o => o["proposals"].As<Lst<Val>>()!.Count(p => p.As<Obj>()!.Str("apply") == "ok"));
        int refusedProps = ok.Sum(o => o["proposals"].As<Lst<Val>>()!.Count(p => p.As<Obj>()!.Str("apply") == "expand-refused"));
        int notMarkedProps = ok.Sum(o => o["proposals"].As<Lst<Val>>()!.Count(p => p.As<Obj>()!.Str("apply") == "not-marked"));

        int scopeProps = ok.Sum(o => o["proposals"].As<Lst<Val>>()!.Count(p => p.As<Obj>()!.Str("gate").StartsWith("scope")));
        int nameProps = totalProps - scopeProps;
        print($"{all.Count} functions ({ok.Count} measured, {all.Count(o => o.Has("skip"))} already exact, {bad.Count} err), {time() - t0:0.1} s");
        print($"timing med: front {med(ok.Select(o => o.Long("front_ms")).Order().ToList())} ms + toHash {med(toHashMs)} ms + fromTable {med(fromTabMs)} ms + back {med(backMs)} ms = {med(baseMs)} ms | total/fn med {med(repMs)} ms / p90 {p90(repMs)} ms");
        print($"locals: sum {ok.Sum(o => o.Long("locals"))}, gated {ok.Sum(o => o.Long("gated"))}, scope-cands {ok.Sum(o => o.Long("scope_locals"))}, opt-rep {ok.Sum(o => o.Long("opt_replayed"))}, back-rep {ok.Sum(o => o.Long("replayed"))}, opt-chg {ok.Sum(o => o.Long("opt_changed"))}, scope-chg {ok.Sum(o => o.Long("scope_changed"))}, bytes-chg {ok.Sum(o => o.Long("changed"))}, failed {ok.Sum(o => o.Long("failed"))}");
        print($"proposals: {totalProps} ({nameProps} nameless, {scopeProps} scope) across {withProp} fns (apply ok {appliedProps}, refused {refusedProps}, not-marked {notMarkedProps}) | cl closer {clCloser}, cl exact {clExact}");
        if (bad.Count > 0)
            print("errors: " + string.Join("; ", bad.GroupBy(o => o.Str("err").Cut(0, 60)).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} {g.Key}")));
        foreach (var o in ok.Where(x => x.Has("model_err")).Take(3)) print($"  model_err {o.Str("addr")}: {o.Str("model_err").Cut(0, 260)}");

        int shown = 0;
        foreach (var o in ok) {
            var P = o["proposals"].As<Lst<Val>>()!;
            if (P.Count == 0 && shown >= show) continue;
            if (shown++ >= show && P.Count == 0) continue;
            string pstr = string.Join(", ", P.Select(p => {
                var po = p.As<Obj>()!;
                string cl = po.Has("cl_after") ? $" cl->{po["cl_after"]}" : $" ({po.Str("apply")})";
                return $"{po.Str("name")}+{po["gain"]}[{po.Str("gate")}]{cl}";
            }));
            print($"  {o.Str("addr")} {o["size"],4}B | cl {o["cl_before"],3}->{o["cl_after"],3} | mod {o["model_before"],3}->{o["model_best"],3} | rep {o["opt_replayed"],2} opt {o["opt_changed"],2} chg {o["changed"],2}/{o["locals"],2} ({o["to_hash_ms"]}+{o["from_table_ms"]}+{o["back_ms"]}ms) {o["replay_ms"]}ms | {pstr}");
        }
        if (opt("out") is { } name) {
            string outPath = rcpath.in_project($"runs/low/gemini/{name}.json");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(outPath)!);
            System.IO.File.WriteAllText(outPath, Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
        }
    }
}
