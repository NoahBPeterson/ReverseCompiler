using System.Diagnostics;
using model;

namespace scripts;

/// <summary>framewhy [FILE.json | ADDR..] [n=N] [skip=K] [budget=6] [procs=P] [out=PATH]:
/// measure FrameWhy on >900 B functions and verify every proposal with real cl.exe.
///
/// Examples:
///   rc framewhy runs/low/claude/txt_big9_c312.json n=100 procs=8 budget=6 out=runs/low/gemini/framewhy_100.json
///   rc framewhy 0x140669e00 from=runs/low/claude/txt_big9_c312.json procs=1
/// </summary>
public static class framewhy {
    static long clRows(string text, Lst<string> fl, long va, long size, out long skel) {
        var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn");
        if (r.ok != true) { skel = 1 << 20; return 1 << 20; }
        skel = rcread.skeleton(r);
        return rcread.dist(r);
    }

    public static object? f(Val arg) {
        var A = arg.As<Lst<Val>>()!;
        string addr = (string)A[0]!;
        long size = (long)A[1];
        string text = (string)A[2]!;
        double budget = A.Count > 3 ? (double)A[3] : 6.0;
        long va = int64(addr, 16);
        var res = new Obj([("addr", addr), ("size", size)]);

        try {
            var fl = game.flags(addr);
            if (text == "") text = rcread.start(addr);
            var r0 = rccmp.compile_and_compare(text, fl, va, size, "rt_fn");
            if (r0.ok != true || r0.G is null) { res["err"] = "compile_fail"; return res; }
            long beforeCl = rcread.dist(r0);
            long beforeSkel = rcread.skeleton(r0);
            res["cl_before"] = beforeCl;
            res["cl_skel_before"] = beforeSkel;
            if (beforeCl == 0) { res["skip"] = "exact"; return res; }

            var tr = new rctrace.Tracer();
            FrameWhy? fw = null;
            bool done = false;
            var sw = Stopwatch.StartNew();
            tr.on(FrameWhy.at, (q, c) => {
                if (done) return 1;
                var m = new Mem(q, c);
                if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1;
                done = true;
                fw = new FrameWhy(m, text, r0.G!, freshMem: () => new Mem(q, c));
                fw.run(budget);
                return 1;
            }, (q, c, s) => { });
            tr.run(rcname.expand(text), new Lst<string>(fl), timeout: 60 + budget);
            res["wall_ms"] = sw.ElapsedMilliseconds;
            if (fw is null) { res["err"] = "no_hook"; return res; }

            res["base_rows"] = fw.baselineRows;
            res["base_skel"] = fw.baselineSkel;
            res["mod_best"] = fw.bestRows;
            res["mod_skel_best"] = fw.bestSkel;
            res["want_frame"] = fw.wantFrame;
            res["have_frame"] = fw.haveFrame;
            res["frame_diff"] = fw.wantFrame - fw.haveFrame;
            res["off_diffs"] = fw.frameOffsetDiffs;
            res["elems"] = fw.frameElements;
            res["aligned"] = fw.alignedInstrs;
            res["total_ins"] = fw.totalInstrs;
            res["sim_tested"] = fw.simTested;
            res["sim_ms"] = fw.simMs;
            res["sim_us_trial"] = fw.simUsPerTrial;
            res["rep_ms_trial"] = fw.replayMsPerTrial;
            res["wrong_places"] = fw.wrongPlaces.Count;
            res["ncolor_save_diff"] = fw.ncolorSaveDiff;
            res["sp_area_diff"] = fw.stackPackAreaDiff;
            res["cands"] = fw.candidates;
            res["back_rep"] = fw.backReplayed;
            res["chg"] = fw.changed;
            res["failed"] = fw.failed;
            res["base_ms"] = fw.baselineMs;
            res["replay_ms"] = fw.totalMs;
            res["mod_err"] = fw.error;

            // Verify top proposals on real cl.exe
            var propList = new Lst<Val>();
            long bestCl = beforeCl, bestClSkel = beforeSkel;
            string bestProp = "";
            var winningSpecs = new List<string>();

            foreach (var (name, gain, gate) in fw.proposals.Take(8)) {
                var po = new Obj([("name", name), ("gain", gain), ("gate", gate)]);
                var newTxt = FrameWhy.applyToSource(text, name, out string st);
                po["apply"] = st;
                if (st == "ok" && newTxt is not null) {
                    long nr = clRows(newTxt, fl, va, size, out long ns);
                    po["cl_after"] = nr;
                    po["cl_skel_after"] = ns;
                    po["cl_gain"] = beforeCl - nr;
                    if (nr < beforeCl) winningSpecs.Add(name);
                    if (nr < bestCl || (nr == bestCl && ns < bestClSkel)) {
                        bestCl = nr;
                        bestClSkel = ns;
                        bestProp = name;
                    }
                }
                propList.Add(Val.Of(po));
            }

            // Greedy combo of top winning proposals
            long comboCl = bestCl;
            if (winningSpecs.Count >= 2 && bestCl > 0) {
                string cur = text;
                long curRows = beforeCl;
                int appliedCombo = 0;
                foreach (var wn in winningSpecs) {
                    if (appliedCombo >= 4 || curRows == 0) break;
                    var nextTxt = FrameWhy.applyToSource(cur, wn, out string cst);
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
        double budget = double.Parse(opt("budget") ?? "6");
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
        if (procs <= 1) {
            foreach (var item in A) if (f(Val.Of(item)) is Obj o) all.Add(o);
        } else {
            foreach (var z in Pool.map("scripts.framewhy.f", A, procs)) {
                if (z.As<Obj>() is { } o) all.Add(o);
            }
        }

        var ok = all.Where(o => !o.Has("err") && !o.Has("skip")).ToList();
        var bad = all.Where(o => o.Has("err")).ToList();
        var baseMs = ok.Select(o => o.Long("base_ms")).Order().ToList();
        var repMs = ok.Select(o => o.Long("replay_ms")).Order().ToList();
        var simMs = ok.Select(o => o.Long("sim_ms")).Order().ToList();
        long med(List<long> L) => L.Count == 0 ? 0 : L[L.Count / 2];
        long p90(List<long> L) => L.Count == 0 ? 0 : L[(int)(L.Count * 0.9)];

        int withFrameProblem = ok.Count(o => o.Long("frame_diff") != 0 || o.Long("off_diffs") > 0);
        int withFrameSizeDiff = ok.Count(o => o.Long("frame_diff") != 0);
        int withProp = ok.Count(o => o["proposals"].As<Lst<Val>>()!.Count > 0);
        int clCloser = ok.Count(o => o.Long("cl_after") < o.Long("cl_before"));
        int clExact = ok.Count(o => o.Long("cl_after") == 0);
        int comboExact = ok.Count(o => o.Has("cl_combo") ? o.Long("cl_combo") == 0 : o.Long("cl_after") == 0);
        long singleSaved = ok.Sum(o => Math.Max(0, o.Long("cl_before") - o.Long("cl_after")));
        long comboSaved = ok.Sum(o => Math.Max(0, o.Long("cl_before") - (o.Has("cl_combo") ? o.Long("cl_combo") : o.Long("cl_after"))));
        int totalProps = ok.Sum(o => (int)o["proposals"].As<Lst<Val>>()!.Count);
        int appliedOk = 0, clBetterProps = 0;

        var byGate = new Dictionary<string, (int prop, int apply, int better, int same, int worse, long gain)>();
        foreach (var o in ok) {
            foreach (var pv in o["proposals"].As<Lst<Val>>()!) {
                var po = pv.As<Obj>()!;
                string g = po.Str("gate");
                int br = g.IndexOf('[');
                string gk = br > 0 ? g[..br] : g;
                var cur = byGate.GetValueOrDefault(gk);
                cur.prop++;
                if (po.Str("apply") == "ok") {
                    appliedOk++;
                    cur.apply++;
                    long cg = po.Long("cl_gain");
                    if (cg > 0) { clBetterProps++; cur.better++; cur.gain += cg; }
                    else if (cg == 0) cur.same++;
                    else cur.worse++;
                }
                byGate[gk] = cur;
            }
        }

        var simUs = ok.Where(o => o.Long("sim_tested") > 0).Select(o => (double)o["sim_us_trial"]).Order().ToList();
        var repPer = ok.Where(o => o.Long("back_rep") > 0).Select(o => (double)o["rep_ms_trial"]).Order().ToList();
        double medD(List<double> L) => L.Count == 0 ? 0 : L[L.Count / 2];
        double p90D(List<double> L) => L.Count == 0 ? 0 : L[(int)(L.Count * 0.9)];
        string f1(double v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        print($"{all.Count} functions ({ok.Count} measured, {all.Count(o => o.Has("skip"))} already exact, {bad.Count} err), {time() - t0:0} s");
        print($"frame mismatches: {withFrameProblem}/{ok.Count} (size diff: {withFrameSizeDiff}, off diffs sum: {ok.Sum(o => o.Long("off_diffs"))}, wrongPlaces sum: {ok.Sum(o => o.Long("wrong_places"))})");
        print($"timing: base med {med(baseMs)} ms / p90 {p90(baseMs)} ms | sim med {f1(medD(simUs))} us/trial (p90 {f1(p90D(simUs))} us) | replay med {f1(medD(repPer))} ms/trial (p90 {f1(p90D(repPer))} ms) | total/fn med {med(repMs)} ms / p90 {p90(repMs)} ms");
        print($"aligned: {ok.Sum(o => o.Long("aligned"))}/{ok.Sum(o => o.Long("total_ins"))} | simTested {ok.Sum(o => o.Long("sim_tested"))}, cands {ok.Sum(o => o.Long("cands"))}, back-rep {ok.Sum(o => o.Long("back_rep"))}, chg {ok.Sum(o => o.Long("chg"))}, failed {ok.Sum(o => o.Long("failed"))}");
        print($"proposals: {totalProps} across {withProp} fns (apply ok {appliedOk}, cl better {clBetterProps}) | cl closer {clCloser}/{ok.Count}, cl exact {clExact} (combo {comboExact}), rows saved {singleSaved} (combo {comboSaved})");
        foreach (var (gk, v) in byGate.OrderByDescending(kv => kv.Value.prop))
            print($"  gate {gk,-18} prop {v.prop,3} apply {v.apply,3} better {v.better,3} same {v.same,3} worse {v.worse,3} clGain +{v.gain}");
        foreach (var o in bad.Take(10)) print($"  err {o.Str("addr")}: {o.Str("err")}");
        foreach (var o in ok.Where(o => o.Str("mod_err") != "").Take(10)) print($"  model_err {o.Str("addr")}: {o.Str("mod_err")}");

        foreach (var o in ok.OrderByDescending(o => o.Long("cl_before") - o.Long("cl_after")).ThenByDescending(o => Math.Abs(o.Long("frame_diff")) + o.Long("off_diffs")).Take(show)) {
            string best = o.Str("best_prop");
            long fd = o.Long("frame_diff");
            print($"  {o.Str("addr")} {o.Long("size"),4}B | cl {o.Long("cl_before"),3}->{o.Long("cl_after"),3} | mod {o.Long("base_rows"),3}->{o.Long("mod_best"),3} | fr {o.Long("have_frame"),4}->{o.Long("want_frame"),4}({fd:+0;-0;0}) off {o.Long("off_diffs"),3} | sim {o.Long("sim_tested"),3} rep {o.Long("back_rep"),2}/{o.Long("cands"),2} {o.Long("replay_ms"),4}ms | {best}");
        }

        if (opt("out") is { } outPath) {
            Directory.CreateDirectory(Path.GetDirectoryName(outPath) ?? ".");
            save(outPath, Json.dumps(Val.Of(new Lst<Val>(all.Select(o => Val.Of(o))))));
            print($"saved {outPath}");
        }
    }
}
