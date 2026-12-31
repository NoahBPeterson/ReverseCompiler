using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>rcfltbench: benchmark and reach analyzer for rcflt.forms scalar-float alternatives.
/// Enforces owner resource limits while owner is using the machine:
///   - procs &lt;= 2 (default 1)
///   - ProcessPriorityClass.BelowNormal
///   - stops if free RAM drops below 8.0 GB
///
///   rc rcfltbench reach [listfile]                    count reach over tx_z8 (default big9all.txt)
///   rc rcfltbench one 0xVA [family] [greedy=1]        test single function with detailed per-step output
///   rc rcfltbench run [fl60|big9|path] [procs=1] [greedy=0|1] [rounds=8] [max=0] [out=path]
/// </summary>
public static class rcfltbench {
    const string DOC = """
        rcfltbench: scalar-float forms reach & real-cl benchmark (procs <= 2, BelowNormal, >= 8 GB free RAM).

          rc rcfltbench reach [big9|fl60|path]
          rc rcfltbench one 0xVA [family=all|f1|f2|f3|f4|f5] [greedy=1] [rounds=8]
          rc rcfltbench run [fl60|big9|path] [procs=1] [greedy=0|1] [rounds=8] [max=0] [out=path]
        """;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    struct MEMORYSTATUSEX {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    static bool waitForRam() {
        for (int tries = 0; tries < 6; tries++) {
            if (freeRamGb() >= 8.0) return true;
            System.Threading.Thread.Sleep(4000);
        }
        return freeRamGb() >= 8.0;
    }

    static double freeRamGb() {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref m) ? m.ullAvailPhys / (1024.0 * 1024.0 * 1024.0) : 16.0;
    }

    static void setBelowNormal() {
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
    }

    static string txPath(string addr) => path(rcpath.ROOT, "runs", "low", "tx_z8", $"{addr}.cpp");

    static List<string> loadAddrs(string spec) {
        string p = spec switch {
            "fl60" or "fl_big9" => path(rcpath.ROOT, "runs", "low", "claude", "fl_big9.txt"),
            "big9" => path(rcpath.ROOT, "runs", "low", "claude", "big9all.txt"),
            _ => Path.IsPathRooted(spec) ? spec : path(rcpath.ROOT, spec)
        };
        return File.ReadAllLines(p).Select(l => l.Trim()).Where(l => l.StartsWith("0x")).ToList();
    }

    static void cmdReach(string spec) {
        var addrs = loadAddrs(spec);
        int have = 0, fltAny = 0, flt10 = 0, anyOffer = 0, flt10Offer = 0;
        var famFns = new Dictionary<string, int>();
        var famSites = new Dictionary<string, int>();
        var kindFns = new Dictionary<string, int>();
        var kindSites = new Dictionary<string, int>();

        foreach (string a in addrs) {
            string p = txPath(a);
            if (!File.Exists(p)) continue;
            have++;
            var s = new Src(File.ReadAllText(p));
            int ops = rcflt.scalar_float_ops(s);
            if (!rcflt.has_scalar_flt(s)) continue;
            fltAny++;
            if (ops >= 10) flt10++;
            var alts = rcflt.alternatives(s);
            if (alts.Count > 0) { anyOffer++; if (ops >= 10) flt10Offer++; }
            var seenF = new HashSet<string>();
            var seenK = new HashSet<string>();
            foreach (var (kind, _, _) in alts) {
                string fam = kind switch {
                    "flt_comm" or "flt_sum3" or "flt_np4" or "flt_cmp" => "F1_order_np4_cmp",
                    "flt_reread" or "flt_inline" or "flt_outline" => "F2_name_reread_out",
                    "flt_zero" or "flt_intcopy" or "flt_dat" => "F3_const_zero_copy",
                    "flt_ptr3" or "flt_vec3" => "F4_ptr3_vec3",
                    "flt_arith" => "F5_arith",
                    _ => kind
                };
                if (seenF.Add(fam)) famFns[fam] = famFns.GetValueOrDefault(fam) + 1;
                famSites[fam] = famSites.GetValueOrDefault(fam) + 1;
                if (seenK.Add(kind)) kindFns[kind] = kindFns.GetValueOrDefault(kind) + 1;
                kindSites[kind] = kindSites.GetValueOrDefault(kind) + 1;
            }
        }
        print($"Reach on {spec}: {have} texts | any-flt={fltAny} ({100.0 * fltAny / Math.Max(1, have):F1}%) | flt>=10ops={flt10} ({100.0 * flt10 / Math.Max(1, have):F1}%) | offered={anyOffer} (flt>=10: {flt10Offer}/{flt10})");
        print("--- By family ---");
        foreach (var fam in famFns.Keys.Order())
            print($"  {fam,-20} fns={famFns[fam],3} ({100.0 * famFns[fam] / Math.Max(1, have):F1}% of all)  candidates={famSites[fam]}");
        print("--- By kind ---");
        foreach (var k in kindFns.Keys.Order())
            print($"  {k,-14} fns={kindFns[k],3}  candidates={kindSites[k]}");
    }

    sealed class FnResult {
        public string addr = "";
        public long baseRows, baseSkel, bestRows, bestSkel;
        public bool baseOk;
        public string? baseErr;
        public int offered, applied, compiledOk, compiledErr, better, worse, same;
        public List<string> acceptedSteps = [];
        public List<(string kind, string name, bool ok, long rows, long skel, string? err)> trials = [];
    }

    static FnResult evalOne(string addr, string? family, bool greedy, int maxRounds = 8) {
        var r = new FnResult { addr = addr };
        string p = txPath(addr);
        if (!File.Exists(p)) { r.baseErr = "missing tx_z8"; return r; }
        long va = int64(addr, 16);
        long? szN = rctruth.size_of(addr);
        if (szN is null) { r.baseErr = "missing size"; return r; }
        long size = szN.Value;

        var G = rcbatch.game(va, size);
        var fls = rcbench.flag_sets_of(addr, G);
        var flags = fls[0];
        if (flags.Any(f => f.StartsWith("/compiler:", StringComparison.Ordinal))) { r.baseErr = "other compiler"; return r; }

        var cur = new Src(File.ReadAllText(p));
        var alts = rcflt.alternatives(cur, family);
        r.offered = alts.Count;

        var batch = new Lst<(Val, string, long, long)> { (Val.Of("base"), cur.text(), va, size) };
        var meta = new Dictionary<string, (string kind, string name, Src next)>();
        var seenTexts = new HashSet<string> { cur.text() };

        int idx = 0;
        foreach (var (kind, name, step) in alts) {
            Src? nxt;
            try { nxt = step(cur); } catch { continue; }
            if (nxt is null) continue;
            string txt = nxt.text();
            if (!seenTexts.Add(txt)) continue;
            string key = $"c{idx++}";
            meta[key] = (kind, name, nxt);
            batch.Add((Val.Of(key), txt, va, size));
        }
        r.applied = meta.Count;

        var res = rcbatch.run(batch, flags);
        if (!res.TryGet(Val.Of("base"), out var baseRes) || baseRes.ok != true) {
            r.baseErr = baseRes?.err ?? "base compile failed";
            return r;
        }
        r.baseOk = true;
        r.baseRows = baseRes.rows;
        r.baseSkel = rcread.skeleton(baseRes);
        r.bestRows = r.baseRows;
        r.bestSkel = r.baseSkel;

        Src bestSrc = cur;
        string? bestStepLabel = null;

        foreach (var (key, m) in meta) {
            if (!res.TryGet(Val.Of(key), out var cr) || cr.ok != true) {
                r.compiledErr++;
                r.trials.Add((m.kind, m.name, false, -1, -1, cr?.err ?? "err"));
                continue;
            }
            r.compiledOk++;
            long sk = rcread.skeleton(cr);
            r.trials.Add((m.kind, m.name, true, cr.rows, sk, null));
            bool isBetter = cr.rows < r.baseRows || (cr.rows == r.baseRows && sk < r.baseSkel);
            bool isWorse = cr.rows > r.baseRows || (cr.rows == r.baseRows && sk > r.baseSkel);
            if (isBetter) r.better++;
            else if (isWorse) r.worse++;
            else r.same++;

            if (cr.rows < r.bestRows || (cr.rows == r.bestRows && sk < r.bestSkel)) {
                r.bestRows = cr.rows;
                r.bestSkel = sk;
                bestSrc = m.next;
                bestStepLabel = $"[{m.kind}] {m.name} -> rows={cr.rows} skel={sk}";
            }
        }

        if (bestStepLabel is not null) r.acceptedSteps.Add(bestStepLabel);

        if (greedy && bestStepLabel is not null && r.bestRows > 0) {
            cur = bestSrc;
            for (int round = 2; round <= maxRounds && r.bestRows > 0; round++) {
                if (!waitForRam()) break;
                var nextAlts = rcflt.alternatives(cur, family);
                var b2 = new Lst<(Val, string, long, long)>();
                var m2 = new Dictionary<string, (string kind, string name, Src next)>();
                var s2 = new HashSet<string> { cur.text() };
                int k2 = 0;
                foreach (var (kind, name, step) in nextAlts) {
                    Src? nxt;
                    try { nxt = step(cur); } catch { continue; }
                    if (nxt is null) continue;
                    string txt = nxt.text();
                    if (!s2.Add(txt)) continue;
                    string key = $"r{round}_{k2++}";
                    m2[key] = (kind, name, nxt);
                    b2.Add((Val.Of(key), txt, va, size));
                }
                if (b2.Count == 0) break;
                var res2 = rcbatch.run(b2, flags);
                Src? winSrc = null;
                string? winLabel = null;
                foreach (var (key, m) in m2) {
                    if (!res2.TryGet(Val.Of(key), out var cr) || cr.ok != true) continue;
                    long sk = rcread.skeleton(cr);
                    if (cr.rows < r.bestRows || (cr.rows == r.bestRows && sk < r.bestSkel)) {
                        r.bestRows = cr.rows;
                        r.bestSkel = sk;
                        winSrc = m.next;
                        winLabel = $"R{round} [{m.kind}] {m.name} -> rows={cr.rows} skel={sk}";
                    }
                }
                if (winSrc is null) break;
                r.acceptedSteps.Add(winLabel!);
                cur = winSrc;
            }
        }
        return r;
    }

    static Obj toJson(FnResult fr) {
        var tr = new Lst<Val>();
        foreach (var t in fr.trials)
            tr.Add(Val.Of(new Obj([
                ("k", t.kind), ("n", t.name), ("ok", t.ok), ("r", t.rows), ("s", t.skel), ("e", t.err ?? "")
            ])));
        return new Obj([
            ("addr", fr.addr),
            ("base_ok", fr.baseOk),
            ("base_err", fr.baseErr ?? ""),
            ("base_rows", fr.baseRows),
            ("base_skel", fr.baseSkel),
            ("best_rows", fr.bestRows),
            ("best_skel", fr.bestSkel),
            ("offered", fr.offered),
            ("applied", fr.applied),
            ("ok", fr.compiledOk),
            ("err", fr.compiledErr),
            ("better", fr.better),
            ("same", fr.same),
            ("worse", fr.worse),
            ("steps", Val.Of(new Lst<Val>(fr.acceptedSteps.Select(x => (Val)x)))),
            ("trials", Val.Of(tr))
        ]);
    }

    static FnResult fromJson(Obj j) {
        var fr = new FnResult {
            addr = j.Str("addr"),
            baseOk = j["base_ok"].Truth,
            baseErr = j.Str("base_err"),
            baseRows = (long)j["base_rows"],
            baseSkel = (long)j["base_skel"],
            bestRows = (long)j["best_rows"],
            bestSkel = (long)j["best_skel"],
            offered = (int)(long)j["offered"],
            applied = (int)(long)j["applied"],
            compiledOk = (int)(long)j["ok"],
            compiledErr = (int)(long)j["err"],
            better = (int)(long)j["better"],
            same = (int)(long)j["same"],
            worse = (int)(long)j["worse"]
        };
        foreach (var st in j.List("steps")) fr.acceptedSteps.Add((string)st);
        foreach (var tv in j.List("trials")) {
            var o = tv.As<Obj>()!;
            fr.trials.Add((o.Str("k"), o.Str("n"), o["ok"].Truth, (long)o["r"], (long)o["s"], o.Str("e")));
        }
        return fr;
    }

    static void cmdShard(string listFile, string outFile, string? family, bool greedy, int rounds) {
        setBelowNormal();
        var addrs = File.ReadAllLines(listFile).Select(l => l.Trim()).Where(l => l.StartsWith("0x")).ToList();
        var sb = new StringBuilder();
        foreach (string a in addrs) {
            if (freeRamGb() < 8.0) { print($"SHARD STOP: free RAM < 8.0 GB before {a}"); flush(); break; }
            var r = evalOne(a, family, greedy, rounds);
            sb.AppendLine(Json.dumps(toJson(r)));
            string tag = !r.baseOk ? $" BASE_ERR:{r.baseErr}"
                : r.bestRows == 0 && r.baseRows > 0 ? $" EXACT! {r.acceptedSteps.LastOrDefault()}"
                : r.bestRows < r.baseRows ? $" (-{r.baseRows - r.bestRows}r) {r.acceptedSteps.LastOrDefault()}"
                : "";
            print($"  {r.addr} rows {r.baseRows,4}->{r.bestRows,4} skel {r.baseSkel,3}->{r.bestSkel,3} (ok={r.compiledOk}/{r.applied} err={r.compiledErr}){tag}");
            flush();
        }
        File.WriteAllText(outFile, sb.ToString());
    }

    static void cmdOne(string addr, string? family, bool greedy, int rounds) {
        setBelowNormal();
        double ram = freeRamGb();
        print($"Free RAM: {ram:F2} GB | Testing {addr} (family={family ?? "all"}, greedy={greedy}, rounds={rounds})");
        if (ram < 8.0) { print("STOP: free RAM < 8.0 GB"); return; }
        var sw = Stopwatch.StartNew();
        var r = evalOne(addr, family, greedy, rounds);
        sw.Stop();
        if (!r.baseOk) { print($"BASE FAILED: {r.baseErr}"); return; }
        print($"{addr}: base rows={r.baseRows} skel={r.baseSkel} -> best rows={r.bestRows} skel={r.bestSkel} (saved {r.baseRows - r.bestRows} rows, {r.baseSkel - r.bestSkel} skel) | offered={r.offered} applied={r.applied} ok={r.compiledOk} err={r.compiledErr} better={r.better} same={r.same} worse={r.worse} ({sw.Elapsed.TotalSeconds:F1}s)");
        if (r.acceptedSteps.Count > 0) {
            print("Accepted greedy path:");
            foreach (string st in r.acceptedSteps) print("  " + st);
        }
        print("Top 15 single-step improvements:");
        foreach (var t in r.trials.Where(t => t.ok && (t.rows < r.baseRows || (t.rows == r.baseRows && t.skel < r.baseSkel)))
                                  .OrderBy(t => t.rows).ThenBy(t => t.skel).Take(15))
            print($"  {t.rows,4} (d={t.rows - r.baseRows,+4}) sk={t.skel,3} [{t.kind,-11}] {t.name}");
        var errs = r.trials.Where(t => !t.ok).ToList();
        if (errs.Count > 0) {
            print($"Compile errors ({errs.Count}):");
            foreach (var t in errs.Take(10)) print($"  ERR [{t.kind}] {t.name}: {t.err}");
        }
    }

    static void cmdRun(string spec, int procs, bool greedy, int rounds, int maxN, string? outPath, string? family, bool min10) {
        setBelowNormal();
        if (procs > 2) { print($"Clamping procs {procs} -> 2 (owner limit while machine in use)"); procs = 2; }
        if (procs < 1) procs = 1;
        double ram0 = freeRamGb();
        print($"Free RAM: {ram0:F2} GB | spec={spec} procs={procs} greedy={greedy} rounds={rounds} family={family ?? "all"} BelowNormal=on");
        if (ram0 < 8.0) { print("STOP: free RAM < 8.0 GB"); return; }

        var allAddrs = loadAddrs(spec);
        var targetAddrs = new List<string>();
        foreach (string a in allAddrs) {
            string p = txPath(a);
            if (!File.Exists(p)) continue;
            var s = new Src(File.ReadAllText(p));
            if (min10 ? rcflt.scalar_float_ops(s) >= 10 : rcflt.has_scalar_flt(s)) targetAddrs.Add(a);
        }
        if (maxN > 0 && targetAddrs.Count > maxN) targetAddrs = targetAddrs.Take(maxN).ToList();
        int nProcs = Math.Min(procs, Math.Max(1, targetAddrs.Count));
        print($"Running on {targetAddrs.Count} scalar-float functions (out of {allAddrs.Count} in {spec}) using {nProcs} worker process(es)...");
        flush();

        var sw = Stopwatch.StartNew();
        var results = new List<FnResult>();

        if (nProcs == 1) {
            foreach (string a in targetAddrs) {
                if (!waitForRam()) { print("STOP: free RAM < 8.0 GB"); break; }
                var r = evalOne(a, family, greedy, rounds);
                results.Add(r);
                string tag = !r.baseOk ? $" BASE_ERR:{r.baseErr}"
                    : r.bestRows == 0 && r.baseRows > 0 ? $" EXACT! {r.acceptedSteps.LastOrDefault()}"
                    : r.bestRows < r.baseRows ? $" (-{r.baseRows - r.bestRows}r)"
                    : "";
                print($"  [{results.Count,3}/{targetAddrs.Count}] {r.addr} rows {r.baseRows,4}->{r.bestRows,4} skel {r.baseSkel,3}->{r.bestSkel,3} (ok={r.compiledOk}/{r.applied} err={r.compiledErr}){tag}");
                flush();
            }
        } else {
            string exe = Environment.ProcessPath!;
            string tmpDir = Path.Combine(Path.GetTempPath(), $"rcflt_{Process.GetCurrentProcess().Id}");
            Directory.CreateDirectory(tmpDir);
            var shards = Enumerable.Range(0, nProcs).Select(_ => new List<string>()).ToArray();
            for (int i = 0; i < targetAddrs.Count; i++) shards[i % nProcs].Add(targetAddrs[i]);

            var children = new List<(Process proc, string outFile)>();
            object printLock = new();
            for (int k = 0; k < nProcs; k++) {
                string lf = Path.Combine(tmpDir, $"list_{k}.txt");
                string of = Path.Combine(tmpDir, $"out_{k}.jsonl");
                File.WriteAllLines(lf, shards[k]);
                var psi = new ProcessStartInfo(exe) {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Environment.CurrentDirectory
                };
                psi.ArgumentList.Add("rcfltbench");
                psi.ArgumentList.Add("shard");
                psi.ArgumentList.Add(lf);
                psi.ArgumentList.Add(of);
                psi.ArgumentList.Add($"greedy={(greedy ? "1" : "0")}");
                psi.ArgumentList.Add($"rounds={rounds}");
                if (!string.IsNullOrEmpty(family)) psi.ArgumentList.Add($"family={family}");
                var pr = Process.Start(psi)!;
                try { pr.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                int wid = k;
                pr.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (printLock) { print($"[w{wid}] {e.Data}"); flush(); } };
                pr.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (printLock) { print($"[w{wid} ERR] {e.Data}"); flush(); } };
                pr.BeginOutputReadLine();
                pr.BeginErrorReadLine();
                children.Add((pr, of));
            }
            foreach (var (pr, of) in children) {
                pr.WaitForExit();
                if (File.Exists(of)) {
                    foreach (string line in File.ReadAllLines(of)) {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        results.Add(fromJson(Json.loads(line).As<Obj>()!));
                    }
                }
            }
            try { Directory.Delete(tmpDir, true); } catch { }
        }
        sw.Stop();

        var ordered = results.OrderBy(r => r.addr).ToList();
        var okFns = ordered.Where(r => r.baseOk).ToList();
        int fnsCloser = okFns.Count(r => r.bestRows < r.baseRows || (r.bestRows == r.baseRows && r.bestSkel < r.baseSkel));
        int fnsRowsCloser = okFns.Count(r => r.bestRows < r.baseRows);
        int fnsExact = okFns.Count(r => r.bestRows == 0 && r.baseRows > 0);
        int fnsAlreadyExact = okFns.Count(r => r.baseRows == 0);
        long totBaseRows = okFns.Sum(r => r.baseRows), totBestRows = okFns.Sum(r => r.bestRows);
        long totBaseSkel = okFns.Sum(r => r.baseSkel), totBestSkel = okFns.Sum(r => r.bestSkel);
        int totApplied = okFns.Sum(r => r.applied), totCompOk = okFns.Sum(r => r.compiledOk), totCompErr = okFns.Sum(r => r.compiledErr);

        print("");
        print($"=== SUMMARY ({spec}, greedy={greedy}, rounds={rounds}, {sw.Elapsed.TotalSeconds:F1}s, freeRAM={freeRamGb():F2}GB) ===");
        print($"Functions: {okFns.Count}/{targetAddrs.Count} base-ok | already-exact={fnsAlreadyExact} | NEW EXACT={fnsExact} | rows-closer={fnsRowsCloser} | rows-or-skel-closer={fnsCloser}");
        print($"Total rows: {totBaseRows} -> {totBestRows} (saved {totBaseRows - totBestRows}) | Total skel: {totBaseSkel} -> {totBestSkel} (saved {totBaseSkel - totBestSkel})");
        print($"Candidates: applied={totApplied} | compile-ok={totCompOk} ({100.0 * totCompOk / Math.Max(1, totApplied):F1}%) | compile-err={totCompErr}");

        var byKind = new Dictionary<string, (int tried, int ok, int err, int better, int same, int worse, int fnsWin, long maxSavedSum)>();
        foreach (var fr in okFns) {
            var kindBest = new Dictionary<string, long>();
            foreach (var t in fr.trials) {
                var cur = byKind.GetValueOrDefault(t.kind);
                cur.tried++;
                if (!t.ok) cur.err++;
                else {
                    cur.ok++;
                    bool b = t.rows < fr.baseRows || (t.rows == fr.baseRows && t.skel < fr.baseSkel);
                    bool w = t.rows > fr.baseRows || (t.rows == fr.baseRows && t.skel > fr.baseSkel);
                    if (b) {
                        cur.better++;
                        long saved = fr.baseRows - t.rows;
                        if (!kindBest.TryGetValue(t.kind, out long prev) || saved > prev) kindBest[t.kind] = saved;
                    } else if (w) cur.worse++;
                    else cur.same++;
                }
                byKind[t.kind] = cur;
            }
            foreach (var (k, saved) in kindBest) {
                var cur = byKind[k];
                cur.fnsWin++;
                cur.maxSavedSum += saved;
                byKind[k] = cur;
            }
        }

        print("--- Per-kind single-step stats ---");
        print($"  {"kind",-13} {"tried",6} {"ok%",6} {"err",5} {"better",7} {"same",6} {"worse",6} {"fnsWin",7} {"bestSaved",9}");
        foreach (var (k, v) in byKind.OrderBy(kv => kv.Key)) {
            double okPct = 100.0 * v.ok / Math.Max(1, v.tried);
            print($"  {k,-13} {v.tried,6} {okPct,5:F1}% {v.err,5} {v.better,7} {v.same,6} {v.worse,6} {v.fnsWin,7} {v.maxSavedSum,9}");
        }

        var sampleErrs = okFns.SelectMany(fr => fr.trials.Where(t => !t.ok).Select(t => (fr.addr, t.kind, t.name, t.err))).Take(12).ToList();
        if (sampleErrs.Count > 0) {
            print("--- Sample compile errors ---");
            foreach (var (a, k, nm, e) in sampleErrs) print($"  {a} [{k}] {nm}: {e}");
        }

        if (!string.IsNullOrEmpty(outPath)) {
            var sb = new StringBuilder();
            foreach (var fr in ordered) sb.AppendLine(Json.dumps(toJson(fr)));
            string fullOut = Path.IsPathRooted(outPath) ? outPath : path(rcpath.ROOT, outPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllText(fullOut, sb.ToString());
            print($"Wrote {ordered.Count} rows to {fullOut}");
        }
    }

    static void cmdDiff(string addr) {
        setBelowNormal();
        string p = txPath(addr);
        long va = int64(addr, 16), size = rctruth.size_of(addr)!.Value;
        var G = rcbatch.game(va, size);
        var flags = rcbench.flag_sets_of(addr, G)[0];
        var s = new Src(File.ReadAllText(p));
        var res = rcbatch.run([(Val.Of("base"), s.text(), va, size)], flags)[Val.Of("base")];
        print($"=== {addr} rows={res.rows} skel={rcread.skeleton(res)} ok={res.ok} ===");
        int shown = 0;
        foreach (var (tag, gl, ol) in res.diff) {
            if (tag == "=") continue;
            print($"[{tag}] G={gl.Count} O={ol.Count}");
            foreach (var g in gl.Take(8)) print($"  G: {g.mn} {g.ops}");
            foreach (var o in ol.Take(8)) print($"  O: {o.mn} {o.ops}");
            if (++shown >= 12) break;
        }
    }

    public static void main(Lst<string> argv) {
        if (!on(argv)) { print(DOC); return; }
        string cmd = argv[0];
        if (cmd == "diff" && argv.Count >= 2) {
            foreach (string a in argv.Cut(1)) cmdDiff(a);
        } else if (cmd == "reach") {
            cmdReach(argv.Count > 1 ? argv[1] : "big9");
        } else if (cmd == "shard" && argv.Count >= 3) {
            string? fam = null;
            bool greedy = false; int rounds = 8;
            foreach (string a in argv.Cut(3)) {
                if (a.StartsWith("family=")) fam = a[7..] == "all" ? null : a[7..];
                else if (a.StartsWith("greedy=")) greedy = a[7..] != "0";
                else if (a.StartsWith("rounds=")) rounds = int.Parse(a[7..]);
            }
            cmdShard(argv[1], argv[2], fam, greedy, rounds);
        } else if (cmd == "one" && argv.Count >= 2) {
            string? fam = null;
            bool greedy = true; int rounds = 8;
            foreach (string a in argv.Cut(2)) {
                if (a.StartsWith("family=")) fam = a[7..] == "all" ? null : a[7..];
                else if (a.StartsWith("greedy=")) greedy = a[7..] != "0";
                else if (a.StartsWith("rounds=")) rounds = int.Parse(a[7..]);
            }
            cmdOne(argv[1], fam, greedy, rounds);
        } else if (cmd == "run") {
            string spec = argv.Count > 1 ? argv[1] : "fl60";
            int procs = 1, maxN = 0, rounds = 8;
            bool greedy = false, min10 = spec == "big9";
            string? outPath = null, fam = null;
            foreach (string a in argv.Cut(2)) {
                if (a.StartsWith("procs=")) procs = int.Parse(a[6..]);
                else if (a.StartsWith("greedy=")) greedy = a[7..] != "0";
                else if (a.StartsWith("rounds=")) rounds = int.Parse(a[7..]);
                else if (a.StartsWith("max=")) maxN = int.Parse(a[4..]);
                else if (a.StartsWith("out=")) outPath = a[4..];
                else if (a.StartsWith("family=")) fam = a[7..] == "all" ? null : a[7..];
                else if (a.StartsWith("min10=")) min10 = a[6..] != "0";
            }
            cmdRun(spec, procs, greedy, rounds, maxN, outPath, fam, min10);
        } else {
            print(DOC);
        }
    }
}
