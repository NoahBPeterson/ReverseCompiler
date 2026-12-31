using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>rcvecbench: benchmark and reach analyzer for rcvec.forms packed-vector alternatives.
/// Uses OS subprocesses (never shared static Dicts across threads) and enforces the owner's hard
/// memory limit: procs &lt;= 4 and stops if free RAM drops below 8 GB.
///
///   rc rcvecbench reach [listfile]                    count reach over tx_z8 (default big9all.txt)
///   rc rcvecbench one 0xVA [family] [greedy=1]        test single function with detailed per-step output
///   rc rcvecbench run [vec24|big9|path] [procs=4] [greedy=0|1] [max=N] [out=path]
/// </summary>
public static class rcvecbench {
    const string DOC = """
        rcvecbench: packed-vector forms reach & real-cl benchmark (enforces procs <= 4 and >= 8 GB free RAM).

          rc rcvecbench reach [listfile]
          rc rcvecbench one 0xVA [family=all|f1|f2|f3|f4] [greedy=1]
          rc rcvecbench run [vec24|big9|path] [procs=4] [greedy=0|1] [max=0] [out=path]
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

    static double freeRamGb() {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref m) ? m.ullAvailPhys / (1024.0 * 1024.0 * 1024.0) : 16.0;
    }

    static string txPath(string addr) => path(rcpath.ROOT, "runs", "low", "tx_z8", $"{addr}.cpp");

    static List<string> loadAddrs(string spec) {
        string p = spec switch {
            "vec24" => path(rcpath.ROOT, "runs", "low", "claude", "vec24.txt"),
            "big9" => path(rcpath.ROOT, "runs", "low", "claude", "big9all.txt"),
            _ => Path.IsPathRooted(spec) ? spec : path(rcpath.ROOT, spec)
        };
        return File.ReadAllLines(p).Select(l => l.Trim()).Where(l => l.StartsWith("0x")).ToList();
    }

    static void cmdReach(string spec) {
        var addrs = loadAddrs(spec);
        int have = 0, vecFns = 0, anyOffer = 0;
        var famFns = new Dictionary<string, int>();
        var famSites = new Dictionary<string, int>();
        var kindFns = new Dictionary<string, int>();
        var kindSites = new Dictionary<string, int>();

        foreach (string a in addrs) {
            string p = txPath(a);
            if (!File.Exists(p)) continue;
            have++;
            var s = new Src(File.ReadAllText(p));
            if (!rcvec.has_packed_vec(s)) continue;
            vecFns++;
            var alts = rcvec.alternatives(s);
            if (alts.Count > 0) anyOffer++;
            var seenF = new HashSet<string>();
            var seenK = new HashSet<string>();
            foreach (var (kind, _, _) in alts) {
                string fam = kind switch {
                    "vec_wcopy" or "vec_ls" or "vec_union" => "F1_copy_ls_union",
                    "vec_inline" or "vec_outline" or "vec_comm" => "F2_name_nest_comm",
                    "vec_const" or "vec_bcast" => "F3_const_bcast",
                    "vec_ref" => "F4_byref_helper",
                    _ => kind
                };
                if (seenF.Add(fam)) famFns[fam] = famFns.GetValueOrDefault(fam) + 1;
                famSites[fam] = famSites.GetValueOrDefault(fam) + 1;
                if (seenK.Add(kind)) kindFns[kind] = kindFns.GetValueOrDefault(kind) + 1;
                kindSites[kind] = kindSites.GetValueOrDefault(kind) + 1;
            }
        }
        print($"Reach on {spec}: {have} texts, {vecFns} packed-vector fns ({100.0 * vecFns / Math.Max(1, have):F1}%), {anyOffer} with >=1 form offered");
        print("--- By family ---");
        foreach (var fam in famFns.Keys.Order())
            print($"  {fam,-20} fns={famFns[fam],3} ({100.0 * famFns[fam] / Math.Max(1, have):F1}% of all, {100.0 * famFns[fam] / Math.Max(1, vecFns):F1}% of vec)  candidates={famSites[fam]}");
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

    static FnResult evalOne(string addr, string? family, bool greedy, int maxRounds = 6) {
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
        var alts = rcvec.alternatives(cur, family);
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
                if (freeRamGb() < 8.0) break;
                var nextAlts = rcvec.alternatives(cur, family);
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

    static void cmdShard(string listFile, string outFile, string? family, bool greedy) {
        var addrs = File.ReadAllLines(listFile).Select(l => l.Trim()).Where(l => l.StartsWith("0x")).ToList();
        var sb = new StringBuilder();
        foreach (string a in addrs) {
            if (freeRamGb() < 8.0) {
                print($"SHARD STOP: free RAM < 8.0 GB before {a}");
                flush();
                break;
            }
            var r = evalOne(a, family, greedy);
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

    static void cmdOne(string addr, string? family, bool greedy) {
        double ram = freeRamGb();
        print($"Free RAM: {ram:F2} GB | Testing {addr} (family={family ?? "all"}, greedy={greedy})");
        if (ram < 8.0) { print("STOP: free RAM < 8.0 GB"); return; }
        var sw = Stopwatch.StartNew();
        var r = evalOne(addr, family, greedy);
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

    static void cmdRun(string spec, int procs, bool greedy, int maxN, string? outPath, string? family) {
        if (procs > 4) { print($"Clamping procs {procs} -> 4 (hard owner limit)"); procs = 4; }
        if (procs < 1) procs = 1;
        double ram0 = freeRamGb();
        print($"Free RAM: {ram0:F2} GB | spec={spec} procs={procs} greedy={greedy} family={family ?? "all"}");
        if (ram0 < 8.0) { print("STOP: free RAM < 8.0 GB"); return; }

        var allAddrs = loadAddrs(spec);
        var vecAddrs = new List<string>();
        foreach (string a in allAddrs) {
            string p = txPath(a);
            if (!File.Exists(p)) continue;
            var s = new Src(File.ReadAllText(p));
            if (rcvec.has_packed_vec(s)) vecAddrs.Add(a);
        }
        if (maxN > 0 && vecAddrs.Count > maxN) vecAddrs = vecAddrs.Take(maxN).ToList();
        print($"Running on {vecAddrs.Count} packed-vector functions (out of {allAddrs.Count} in {spec}) using {Math.Min(procs, Math.Max(1, vecAddrs.Count))} worker process(es)...");
        flush();

        var sw = Stopwatch.StartNew();
        var results = new List<FnResult>();
        int nProcs = Math.Min(procs, Math.Max(1, vecAddrs.Count));

        if (nProcs == 1) {
            foreach (string a in vecAddrs) {
                if (freeRamGb() < 8.0) { print("STOP: free RAM < 8.0 GB"); break; }
                var r = evalOne(a, family, greedy);
                results.Add(r);
                string tag = r.bestRows == 0 && r.baseRows > 0 ? " EXACT!" : r.bestRows < r.baseRows ? $" (-{r.baseRows - r.bestRows}r)" : "";
                print($"  [{results.Count,3}/{vecAddrs.Count}] {r.addr} rows {r.baseRows,4}->{r.bestRows,4} skel {r.baseSkel,3}->{r.bestSkel,3} (ok={r.compiledOk}/{r.applied} err={r.compiledErr}){tag}");
                flush();
            }
        } else {
            string exe = Environment.ProcessPath!;
            string tmpDir = Path.Combine(Path.GetTempPath(), $"rcvec_{Process.GetCurrentProcess().Id}");
            Directory.CreateDirectory(tmpDir);
            var shards = Enumerable.Range(0, nProcs).Select(_ => new List<string>()).ToArray();
            for (int i = 0; i < vecAddrs.Count; i++) shards[i % nProcs].Add(vecAddrs[i]);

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
                psi.ArgumentList.Add("rcvecbench");
                psi.ArgumentList.Add("shard");
                psi.ArgumentList.Add(lf);
                psi.ArgumentList.Add(of);
                psi.ArgumentList.Add($"greedy={(greedy ? "1" : "0")}");
                if (!string.IsNullOrEmpty(family)) psi.ArgumentList.Add($"family={family}");
                var pr = Process.Start(psi)!;
                int wid = k;
                pr.OutputDataReceived += (_, e) => {
                    if (e.Data is not null) lock (printLock) { print($"[w{wid}] {e.Data}"); flush(); }
                };
                pr.ErrorDataReceived += (_, e) => {
                    if (e.Data is not null) lock (printLock) { print($"[w{wid} ERR] {e.Data}"); flush(); }
                };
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
        print($"=== SUMMARY ({spec}, greedy={greedy}, {sw.Elapsed.TotalSeconds:F1}s, freeRAM={freeRamGb():F2}GB) ===");
        print($"Functions: {okFns.Count}/{vecAddrs.Count} base-ok | already-exact={fnsAlreadyExact} | NEW EXACT={fnsExact} | rows-closer={fnsRowsCloser} | rows-or-skel-closer={fnsCloser}");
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

    public static void main(Lst<string> argv) {
        if (!on(argv)) { print(DOC); return; }
        string cmd = argv[0];
        if (cmd == "reach") {
            cmdReach(argv.Count > 1 ? argv[1] : "big9");
        } else if (cmd == "shard" && argv.Count >= 3) {
            string? fam = null;
            bool greedy = false;
            foreach (string a in argv.Cut(3)) {
                if (a.StartsWith("family=")) fam = a[7..] == "all" ? null : a[7..];
                else if (a.StartsWith("greedy=")) greedy = a[7..] != "0";
            }
            cmdShard(argv[1], argv[2], fam, greedy);
        } else if (cmd == "one" && argv.Count >= 2) {
            string? fam = null;
            bool greedy = true;
            foreach (string a in argv.Cut(2)) {
                if (a.StartsWith("family=")) fam = a[7..] == "all" ? null : a[7..];
                else if (a.StartsWith("greedy=")) greedy = a[7..] != "0";
            }
            cmdOne(argv[1], fam, greedy);
        } else if (cmd == "run") {
            string spec = argv.Count > 1 ? argv[1] : "vec24";
            int procs = 4, maxN = 0;
            bool greedy = false;
            string? outPath = null, fam = null;
            foreach (string a in argv.Cut(2)) {
                if (a.StartsWith("procs=")) procs = int.Parse(a[6..]);
                else if (a.StartsWith("greedy=")) greedy = a[7..] != "0";
                else if (a.StartsWith("max=")) maxN = int.Parse(a[4..]);
                else if (a.StartsWith("out=")) outPath = a[4..];
                else if (a.StartsWith("family=")) fam = a[7..] == "all" ? null : a[7..];
            }
            cmdRun(spec, procs, greedy, maxN, outPath, fam);
        } else {
            print(DOC);
        }
    }
}
