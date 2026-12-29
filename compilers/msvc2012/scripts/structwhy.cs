namespace scripts;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using model;

/// <summary>structwhy TEXTS.json [n=N] [skip=N] [budget=SEC] [show=N] [procs=N] [out=NAME]
///   or structwhy ADDR .. [from=TEXTS.json]
/// Runs model.StructWhy on functions (default: runs/low/claude/txt_big9_c312.json, >=900 B),
/// and verifies every proposed struct / whole-copy / alias rewrite in C++ with real cl.</summary>
public static class structwhy {
    static long clRows(string text, Lst<string> fl, long va, long size, out long skel) {
        var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn");
        if (r.ok != true) { skel = 9999; return 9999; }
        skel = rcread.skeleton(r);
        return r.rows;
    }

    static readonly Dictionary<string, long> TYPE_SIZE = new() {
        ["s1"] = 1, ["u1"] = 1, ["char"] = 1, ["s2"] = 2, ["u2"] = 2,
        ["s4"] = 4, ["u4"] = 4, ["f4"] = 4, ["int"] = 4, ["long"] = 4,
        ["s8"] = 8, ["u8"] = 8, ["f8"] = 8, ["P"] = 8, ["PR"] = 8, ["PC"] = 8, ["PCR"] = 8,
        ["__m128"] = 16, ["__m128i"] = 16, ["__m128d"] = 16
    };

    static long declSize(rcread.Src s, string vn, out string declType, out string arrSuffix, out bool align16) {
        declType = ""; arrSuffix = ""; align16 = false;
        string? dl = s.decl.FirstOrDefault(d => Regex.IsMatch(d.Strip(), $@"\b{vn}(\[\d+\])?;$"));
        if (dl is null) return 0;
        string d = dl.Strip();
        if (d.Contains("align(16)")) align16 = true;
        if (d.Contains("align(")) d = Regex.Replace(d, @"__declspec\(align\(\d+\)\)\s*", "");
        var m = Regex.Match(d, @"^(.+?)\s+" + vn + @"(\[\d+\])?;$");
        if (!m.Success) return 0;
        declType = m.Groups[1].Value.Trim();
        arrSuffix = m.Groups[2].Value;
        long elemSz = TYPE_SIZE.GetValueOrDefault(declType, 0);
        if (elemSz == 0) {
            // Check // frame comment for exact size of struct U_v or anonymous struct
            foreach (string hl in s.head) {
                var fm = Regex.Match(hl, $@"^// frame .*\b{vn}:-?\d+:(\d+)");
                if (fm.Success && long.TryParse(fm.Groups[1].Value, out long fsz)) return fsz;
            }
            var sw = Regex.Match(declType, @"^struct \{ (\w+) o; \}$");
            if (sw.Success) elemSz = TYPE_SIZE.GetValueOrDefault(sw.Groups[1].Value, 8);
        }
        if (arrSuffix != "" && long.TryParse(arrSuffix.Trim('[', ']'), out long cnt)) return elemSz * cnt;
        return elemSz;
    }

    static string? applyGroupCpp(rcread.Src s, string arg, out string status) {
        var specs = new List<(string vn, long relOff)>();
        foreach (string tok in arg.Split('+')) {
            var p = tok.Split(':');
            if (p.Length != 2 || !long.TryParse(p[1], out long off)) { status = "bad-spec"; return null; }
            specs.Add((p[0], off));
        }
        specs.Sort((a, b) => a.relOff.CompareTo(b.relOff));
        var o = s.copy();
        string gn = o.@new();
        string stName = "U_" + gn;
        var fields = new List<string>();
        long cur = 0;
        bool needAlign16 = false;
        var memberMap = new Dictionary<string, string>();
        var dropDecls = new HashSet<string>();

        foreach (var (vn, off) in specs) {
            long sz = declSize(s, vn, out string ty, out string arr, out bool a16);
            if (sz <= 0 || ty == "" || off < cur) { status = "bad-layout"; return null; }
            if (a16 || ty.StartsWith("__m128")) needAlign16 = true;
            if (off > cur) fields.Add($"char p{cur}[{off - cur}];");
            fields.Add($"{ty} o{off}{arr};");
            cur = off + sz;
            memberMap[vn] = $"{gn}.o{off}";
            dropDecls.Add(vn);
        }

        string structDef = $"struct {stName} {{ {string.Join(" ", fields)} }};";
        int insAt = 0;
        for (int i = 0; i < o.head.Count; i++)
            if (o.head[i].StartsWith("typedef") || o.head[i].StartsWith("struct ") || o.head[i].StartsWith("union ")) insAt = i + 1;
        o.head.Insert(insAt, structDef);

        // Replace member decls with single struct decl at the first member's position
        int firstDeclIdx = -1;
        var newDecl = new Lst<string>();
        foreach (string d in o.decl) {
            bool isMem = dropDecls.Any(vn => Regex.IsMatch(d.Strip(), $@"\b{vn}(\[\d+\])?;$"));
            if (isMem) {
                if (firstDeclIdx < 0) {
                    firstDeclIdx = (int)newDecl.Count;
                    newDecl.Add((needAlign16 ? "__declspec(align(16)) " : "") + $"{stName} {gn};");
                }
            } else newDecl.Add(d);
        }
        o.decl = newDecl;

        // Rewrite all occurrences of each grouped local variable in body
        for (int i = 0; i < o.body.Count; i++) {
            string ln = o.body[i];
            foreach (var (vn, repl) in memberMap)
                ln = Regex.Replace(ln, $@"(?<![\w.]){vn}\b", repl);
            o.body[i] = ln;
        }
        status = "ok";
        return o.text();
    }

    static string? applyUngroupCpp(rcread.Src s, string vn, out string status) {
        string? dl = s.decl.FirstOrDefault(d => Regex.IsMatch(d.Strip(), $@"\b{vn};$"));
        if (dl is null) { status = "decl-not-found"; return null; }
        var um = Regex.Match(dl.Strip(), @"^(?:__declspec\(align\(\d+\)\) )*(U_v\d+) " + vn + ";$");
        if (!um.Success) { status = "not-uv"; return null; }
        string uName = um.Groups[1].Value;
        string? sdef = s.head.FirstOrDefault(h => h.StartsWith($"struct {uName} {{"));
        if (sdef is null) { status = "struct-not-found"; return null; }

        var fMatches = Regex.Matches(sdef, @"\b(s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|P|__m128|__m128i|__m128d) o(\d+);");
        if (fMatches.Count < 2) { status = "too-few-fields"; return null; }
        var o = s.copy();
        var fieldRepl = new Dictionary<string, string>();
        var newFieldDecls = new List<string>();
        foreach (Match fm in fMatches) {
            string fty = fm.Groups[1].Value, foff = fm.Groups[2].Value;
            string nv = o.@new();
            o.decl.Add($"{fty} {nv};"); // reserve unique name
            newFieldDecls.Add($"{fty} {nv};");
            fieldRepl[$"{vn}.o{foff}"] = nv;
        }
        // Remove the temporary appended decls and replace the struct decl in-place
        o.decl = new(o.decl.Take((int)s.decl.Count));
        var declOut = new Lst<string>();
        foreach (string d in o.decl) {
            if (d == dl) foreach (string nd in newFieldDecls) declOut.Add(nd);
            else declOut.Add(d);
        }
        o.decl = declOut;
        for (int i = 0; i < o.body.Count; i++) {
            string ln = o.body[i];
            foreach (var (from, to) in fieldRepl)
                ln = Regex.Replace(ln, $@"(?<![\w.]){Regex.Escape(from)}\b", to);
            o.body[i] = ln;
        }
        status = "ok";
        return o.text();
    }

    static string? applyProposal(string text, string spec, string gate, out string status) {
        rcread.Src s;
        try { s = new rcread.Src(text); } catch { status = "parse-err"; return null; }
        var parts = spec.Split(' ');
        string kind = parts[0];

        if (kind == "group" && parts.Length == 2) return applyGroupCpp(s, parts[1], out status);
        if (kind == "ungroup" && parts.Length == 2) return applyUngroupCpp(s, parts[1], out status);

        if (kind == "wrap" && parts.Length == 2) {
            string vn = parts[1];
            var o = (s.body.Any(l => Regex.IsMatch(l, $@"&{vn}\b")) ? rcalt.celled(vn) : rcread.wrapped(vn))(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind == "unwrap" && parts.Length == 2) {
            string vn = parts[1];
            var m = Regex.Match(text, @"^(\s*)struct (?:\w+ )?\{ (\w+) o; \} " + vn + ";", RegexOptions.Multiline);
            if (!m.Success) { status = "decl-not-found"; return null; }
            string u = text[..m.Index] + m.Groups[1].Value + m.Groups[2].Value + " " + vn + ";" + text[(m.Index + m.Length)..];
            status = "ok";
            return Regex.Replace(u, $@"\b{vn}\.o\b", vn);
        }

        if (kind is "restrict" or "unrestrict" && parts.Length == 2) {
            var o = rcalt.unaliased(parts[1])(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind == "returned") {
            var o = rcagg.returned(false)(s) ?? rcagg.returned(true)(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind is "whole_late" or "whole_early" && parts.Length == 2) {
            var at = parts[1].Split('@');
            if (at.Length != 2 || !int.TryParse(at[0], out int gIdx)) { status = "bad-spec"; return null; }
            var groups = rcwhole.groups(s);
            if (gIdx < 0 || gIdx >= groups.Count) { status = "group-not-found"; return null; }
            string how = kind == "whole_late" ? "late" : "early";
            var o = rcwhole.one(rcwhole.key(groups[gIdx].Item1), how)(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind is "cut" or "cut_f4" && parts.Length == 2 && parts[1].StartsWith("@") && long.TryParse(parts[1][1..], out long tuLn)) {
            int guess = (int)(tuLn - 2 - s.decl.Count);
            int idx = -1;
            for (int d = 0; d <= 4 && idx < 0; d++)
                foreach (int i in d == 0 ? new[] { guess } : new[] { guess - d, guess + d })
                    if (i >= 0 && i < s.body.Count && rcagg.CLINE.Is(s.body[i])) { idx = i; break; }
            if (idx < 0) { status = "line-not-found"; return null; }
            var o = rcagg.cut(s.body[idx], f4: kind == "cut_f4")(s);
            if (o is null) { status = "alt-null"; return null; }
            status = "ok";
            return o.text();
        }

        if (kind == "built" && parts.Length == 2) {
            var at = parts[1].Split('@');
            if (at.Length != 2 || !int.TryParse(at[0], out int bIdx)) { status = "bad-spec"; return null; }
            var gath = rcagg.gathered(s);
            if (bIdx < 0 || bIdx >= gath.Count) { status = "run-not-found"; return null; }
            var lines = new Lst<string>(gath[bIdx].Select(x => x.Item4).OrderBy(x => s.body.IndexOf(x)));
            var o = rcagg.built(lines, 0)(s);
            if (o is null) { status = "alt-null"; return null; }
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
            StructWhy? why = null;
            bool hooked = false;
            var t = new rctrace.Tracer();
            t.on(StructWhy.at, (q, c) => {
                if (hooked) return 1;
                var m = new Mem(q, c);
                if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1;
                hooked = true;
                why = new StructWhy(m, text, G, freshMem: () => new Mem(q));
                why.run(budget);
                return 1;
            }, (q, c, s) => { });
            t.run(text, new Lst<string>(fl), timeout: 120);
            res["trace_ms"] = swTrace.ElapsedMilliseconds;
            if (!hooked || why is null) { res["err"] = "hook not met"; return res; }

            res["aligned"] = (long)why.alignedInstrs;
            res["total_instrs"] = (long)why.totalInstrs;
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
        int show = int.Parse(opt("show") ?? "25");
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
        foreach (var z in Pool.map("scripts.structwhy.f", A, procs)) {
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
        print($"aligned: {ok.Sum(o => o.Long("aligned"))}/{ok.Sum(o => o.Long("total_instrs"))} | cands {ok.Sum(o => o.Long("candidates"))}, opt-rep {ok.Sum(o => o.Long("opt_replayed"))}, back-rep {ok.Sum(o => o.Long("back_replayed"))}, chg {ok.Sum(o => o.Long("changed"))}, failed {ok.Sum(o => o.Long("failed"))}");
        print($"proposals: {totalProps} across {withProp} fns (apply ok {appliedProps}, cl better {betterProps}) | cl closer {clCloser}/{ok.Count}, cl exact {clExact} (combo {comboExact}), rows saved {singleSaved} (combo {comboSaved})");
        if (bad.Count > 0)
            print("errors: " + string.Join("; ", bad.GroupBy(o => o.Str("err").Cut(0, 60)).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} {g.Key}")));
        foreach (var o in ok.Where(x => x.Has("model_err")).Take(3)) print($"  model_err {o.Str("addr")}: {o.Str("model_err").Cut(0, 200)}");

        var gateStats = new Dictionary<string, (int prop, int okApply, int better, int same, int worse, int err)>();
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
                print($"  {g,-15}: prop {st.prop,4}, apply {st.okApply,4}, better {st.better,4}, same {st.same,4}, worse {st.worse,4}, err {st.err,3}");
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
            print($"  {o.Str("addr")} {o["size"],4}B | cl {o["cl_before"],3}->{o["cl_after"],3} | mod {o["model_before"],3}->{o["model_best"],3} | rep {o["opt_replayed"],2}/{o["candidates"],2} chg {o["changed"],2} {o["replay_ms"]}ms | {pstr}");
        }
        if (opt("out") is { } name) {
            string outPath = rcpath.in_project($"runs/low/gemini/{name}.json");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(outPath)!);
            System.IO.File.WriteAllText(outPath, Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
        }
    }
}
