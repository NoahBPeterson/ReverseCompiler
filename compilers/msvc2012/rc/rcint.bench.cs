using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

/// <summary>rcintbench: benchmark and reach analyzer for rcint.forms whole-number alternatives.
/// Enforces owner resource limits while owner is using the machine:
///   - procs &lt;= 2 (default 1)
///   - ProcessPriorityClass.BelowNormal
///   - stops if free RAM drops below 8.0 GB
///
///   rc rcintbench reach [big9|path]                   count reach per kind over tx_z8 (default big9all.txt)
///   rc rcintbench one 0xVA [family] [greedy=0|1]      test single function with detailed per-step output
///   rc rcintbench run [big9|path] [procs=1] [greedy=0|1] [rounds=4] [max=0] [out=path]
/// </summary>
public static class rcintbench {
    const string DOC = """
        rcintbench: whole-number forms reach & real-cl benchmark (procs <= 2, BelowNormal, >= 8 GB free RAM).

          rc rcintbench reach [big9|path]
          rc rcintbench one 0xVA [family=all|f1|f2|f3|f4|f5] [greedy=0|1] [rounds=4]
          rc rcintbench run [big9|path] [procs=1] [greedy=0|1] [rounds=4] [max=0] [out=path]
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

    static bool waitForRam() {
        for (int tries = 0; tries < 6; tries++) {
            if (freeRamGb() >= 8.0) return true;
            System.Threading.Thread.Sleep(4000);
        }
        return freeRamGb() >= 8.0;
    }

    static void setBelowNormal() {
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
    }

    static List<string> loadList(string spec) {
        string p = spec switch {
            "big9" => rcpath.in_project("runs/low/claude/big9all.txt"),
            _ => rcpath.in_project(spec),
        };
        if (File.Exists(p))
            return File.ReadAllLines(p).Select(l => l.Trim()).Where(l => l.StartsWith("0x")).Distinct().ToList();
        if (spec.StartsWith("0x")) return [spec];
        throw new FileNotFoundException($"List not found: {p}");
    }

    static string textPath(string addr) => rcpath.in_project($"runs/low/tx_z8/{addr}.cpp");

    static (long rows, long skel, bool ok, string? err) evalText(string addr, long va, long size, string text, Lst<string> flags) {
        try {
            var r = rcbatch.run([(Val.Of(0L), text, va, size)], flags)[Val.Of(0L)];
            if (r.obj is null) return (1L << 20, 1L << 20, false, r.err ?? "compile failed");
            long rows = rcread.dist(r);
            long skel = rcread.skeleton(r);
            return (rows, skel, true, null);
        } catch (Exception ex) {
            return (1L << 20, 1L << 20, false, ex.Message);
        }
    }

    static Dictionary<long, (long rows, long skel, bool ok, string? err)> evalBatch(
        long va, long size, List<(long id, string text)> items, Lst<string> flags) {
        var res = new Dictionary<long, (long, long, bool, string?)>();
        if (items.Count == 0) return res;
        try {
            var batch = new Lst<(Val, string, long, long)>();
            foreach (var it in items) batch.Add((Val.Of(it.id), it.text, va, size));
            var outMap = rcbatch.run(batch, flags);
            foreach (var it in items) {
                if (outMap.TryGet(Val.Of(it.id), out var r) && r.obj is not null)
                    res[it.id] = (rcread.dist(r), rcread.skeleton(r), true, null);
                else
                    res[it.id] = (1L << 20, 1L << 20, false, outMap.TryGet(Val.Of(it.id), out var r2) ? r2.err : "compile failed");
            }
        } catch {
            foreach (var it in items) res[it.id] = evalText($"0x{va:x}", va, size, it.text, flags);
        }
        return res;
    }

    static bool isBetter(long r1, long s1, long r0, long s0) =>
        r1 < r0 || (r1 == r0 && s1 < s0);

    static bool isWorse(long r1, long s1, long r0, long s0) =>
        r1 > r0 || (r1 == r0 && s1 > s0);

    static void cmdReach(string spec) {
        var addrs = loadList(spec);
        int total = 0, hasInt = 0, offered = 0;
        var kindFns = new Dictionary<string, int>();
        var kindSteps = new Dictionary<string, int>();
        var kindMat = new Dictionary<string, int>();
        long totalSteps = 0;

        foreach (string a in addrs) {
            string tp = textPath(a);
            if (!File.Exists(tp)) continue;
            total++;
            var s = new rcread.Src(File.ReadAllText(tp));
            if (!rcint.has_whole_int(s)) continue;
            hasInt++;
            var alts = rcint.alternatives(s);
            if (alts.Count > 0) offered++;
            totalSteps += alts.Count;
            var seenK = new HashSet<string>();
            var matK = new HashSet<string>();
            string baseText = s.text();
            foreach (var (kind, _, step) in alts) {
                kindSteps[kind] = kindSteps.GetValueOrDefault(kind) + 1;
                seenK.Add(kind);
                if (!matK.Contains(kind)) {
                    try {
                        var nxt = step(s);
                        if (nxt is not null && nxt.text() != baseText) matK.Add(kind);
                    } catch { }
                }
            }
            foreach (string k in seenK) kindFns[k] = kindFns.GetValueOrDefault(k) + 1;
            foreach (string k in matK) kindMat[k] = kindMat.GetValueOrDefault(k) + 1;
        }

        print($"Whole-number reach over {spec}: {total} texts");
        print($"  has_whole_int : {hasInt}/{total} ({(total > 0 ? 100.0 * hasInt / total : 0):F1}%)");
        print($"  offered >=1   : {offered}/{total} ({(total > 0 ? 100.0 * offered / total : 0):F1}%)");
        print($"  total steps   : {totalSteps} (avg {(offered > 0 ? (double)totalSteps / offered : 0):F1}/fn)");
        print("  Per-kind reach (offered fns | materialized fns | total steps):");
        foreach (var kv in kindFns.OrderByDescending(x => x.Value))
            print($"    {kv.Key,-18} : {kv.Value,3}/{total} offered ({100.0 * kv.Value / Math.Max(1, total),5:F1}%), {kindMat.GetValueOrDefault(kv.Key),3} materialized, {kindSteps[kv.Key],5} steps");
    }

    sealed class FnResult {
        public string addr = "";
        public long size;
        public long baseRows, baseSkel;
        public long bestRows, bestSkel;
        public bool baseOk;
        public int candsTried, candsOk, candsErr;
        public string bestKind = "", bestStep = "";
        public List<string> appliedSteps = [];
        public Dictionary<string, int> kindTried = new();
        public Dictionary<string, int> kindCloser = new();
        public Dictionary<string, int> kindFurther = new();
        public Dictionary<string, int> kindSame = new();
        public Dictionary<string, int> kindErr = new();
        public Dictionary<string, int> kindExact = new();
        public string? note;
    }

    static FnResult runOne(string addr, string? family, bool greedy, int maxRounds, bool verbose) {
        var res = new FnResult { addr = addr };
        string tp = textPath(addr);
        if (!File.Exists(tp)) { res.note = "missing tx_z8"; return res; }
        long va = Convert.ToInt64(addr[2..], 16);
        long size = rctruth.size(addr);
        res.size = size;
        var flags = new Lst<string>(rcread.L0_flags(addr)[0]);
        string curText = File.ReadAllText(tp);
        var curSrc = new rcread.Src(curText);

        var (r0, s0, ok0, err0) = evalText(addr, va, size, curText, flags);
        res.baseRows = res.bestRows = r0;
        res.baseSkel = res.bestSkel = s0;
        res.baseOk = ok0;
        if (!ok0) { res.note = "base compile error: " + (err0 ?? ""); return res; }
        if (verbose) print($"{addr} ({size} B): base rows={r0} skel={s0}");
        if (r0 == 0) return res;

        int rounds = greedy ? maxRounds : 1;
        for (int round = 0; round < rounds; round++) {
            if (round > 0 && !waitForRam()) { res.note = "RAM < 8 GB"; break; }
            var alts = rcint.alternatives(curSrc, family);
            var seenTexts = new HashSet<string> { curText };
            var cands = new List<(long id, string kind, string name, string text)>();
            long nid = 1;
            foreach (var (kind, name, step) in alts) {
                try {
                    var nxt = step(curSrc);
                    if (nxt is null) continue;
                    string nt = nxt.text();
                    if (!seenTexts.Add(nt)) continue;
                    cands.Add((nid++, kind, name, nt));
                } catch { }
            }
            if (cands.Count == 0) break;

            var evals = new Dictionary<long, (long rows, long skel, bool ok, string? err)>();
            const int CHUNK = 16;
            for (int off = 0; off < cands.Count; off += CHUNK) {
                var sub = cands.Skip(off).Take(CHUNK).Select(c => (c.id, c.text)).ToList();
                foreach (var kv in evalBatch(va, size, sub, flags)) evals[kv.Key] = kv.Value;
            }

            long bestR = res.bestRows, bestS = res.bestSkel;
            (long id, string kind, string name, string text)? winner = null;

            foreach (var c in cands) {
                var ev = evals[c.id];
                res.candsTried++;
                if (round == 0) res.kindTried[c.kind] = res.kindTried.GetValueOrDefault(c.kind) + 1;
                if (!ev.ok) {
                    res.candsErr++;
                    if (round == 0) res.kindErr[c.kind] = res.kindErr.GetValueOrDefault(c.kind) + 1;
                    if (verbose) print($"  [ERR] [{c.kind}] {c.name}: {(ev.err ?? "").Split('\n')[0]}");
                    continue;
                }
                res.candsOk++;
                if (round == 0) {
                    if (isBetter(ev.rows, ev.skel, r0, s0)) {
                        res.kindCloser[c.kind] = res.kindCloser.GetValueOrDefault(c.kind) + 1;
                        if (ev.rows == 0) res.kindExact[c.kind] = res.kindExact.GetValueOrDefault(c.kind) + 1;
                    } else if (isWorse(ev.rows, ev.skel, r0, s0)) {
                        res.kindFurther[c.kind] = res.kindFurther.GetValueOrDefault(c.kind) + 1;
                    } else {
                        res.kindSame[c.kind] = res.kindSame.GetValueOrDefault(c.kind) + 1;
                    }
                }
                if (verbose && isBetter(ev.rows, ev.skel, res.bestRows, res.bestSkel))
                    print($"  [r{round}] [{c.kind}] {c.name}: rows {res.bestRows}->{ev.rows} ({ev.rows - res.bestRows:+0;-0;0}), skel {res.bestSkel}->{ev.skel}");
                if (isBetter(ev.rows, ev.skel, bestR, bestS)) {
                    bestR = ev.rows; bestS = ev.skel; winner = c;
                }
            }

            if (winner is null) break;
            res.bestRows = bestR;
            res.bestSkel = bestS;
            if (round == 0) { res.bestKind = winner.Value.kind; res.bestStep = winner.Value.name; }
            res.appliedSteps.Add($"[{winner.Value.kind}] {winner.Value.name} -> {bestR}/{bestS}");
            curText = winner.Value.text;
            curSrc = new rcread.Src(curText);
            if (bestR == 0) break;
        }
        return res;
    }

    static string serializeResult(FnResult r) {
        static Obj dictObj(Dictionary<string, int> d) {
            var o = new Obj();
            foreach (var kv in d) o[kv.Key] = (long)kv.Value;
            return o;
        }
        var o = new Obj([
            ("addr", r.addr), ("size", r.size), ("baseOk", r.baseOk),
            ("baseRows", r.baseRows), ("baseSkel", r.baseSkel),
            ("bestRows", r.bestRows), ("bestSkel", r.bestSkel),
            ("candsTried", (long)r.candsTried), ("candsOk", (long)r.candsOk), ("candsErr", (long)r.candsErr),
            ("bestKind", r.bestKind), ("bestStep", r.bestStep),
            ("applied", Val.Of(new Lst<Val>(r.appliedSteps.Select(Val.Of)))),
            ("kindTried", Val.Of(dictObj(r.kindTried))),
            ("kindCloser", Val.Of(dictObj(r.kindCloser))),
            ("kindFurther", Val.Of(dictObj(r.kindFurther))),
            ("kindSame", Val.Of(dictObj(r.kindSame))),
            ("kindErr", Val.Of(dictObj(r.kindErr))),
            ("kindExact", Val.Of(dictObj(r.kindExact))),
            ("note", r.note ?? ""),
        ]);
        return Json.dumps(o);
    }

    static FnResult parseResult(string line) {
        var o = Json.loads(line).As<Obj>()!;
        static Dictionary<string, int> readDict(Obj parent, string key) {
            var d = new Dictionary<string, int>();
            if (parent.Has(key) && parent[key].As<Obj>() is { } sub)
                foreach (var kv in sub.Items) d[kv.k] = (int)(long)kv.v;
            return d;
        }
        return new FnResult {
            addr = o.Str("addr"), size = o.Long("size"), baseOk = (bool)o["baseOk"],
            baseRows = o.Long("baseRows"), baseSkel = o.Long("baseSkel"),
            bestRows = o.Long("bestRows"), bestSkel = o.Long("bestSkel"),
            candsTried = (int)o.Long("candsTried"), candsOk = (int)o.Long("candsOk"), candsErr = (int)o.Long("candsErr"),
            bestKind = o.Str("bestKind"), bestStep = o.Str("bestStep"),
            appliedSteps = o.List("applied").Select(v => (string)v).ToList(),
            kindTried = readDict(o, "kindTried"), kindCloser = readDict(o, "kindCloser"),
            kindFurther = readDict(o, "kindFurther"), kindSame = readDict(o, "kindSame"),
            kindErr = readDict(o, "kindErr"), kindExact = readDict(o, "kindExact"),
            note = o.Str("note"),
        };
    }

    static void cmdRun(string spec, int procs, bool greedy, int rounds, int maxN, string? outPath, string? family) {
        setBelowNormal();
        if (procs > 2) { print($"Clamping procs {procs} -> 2 (owner limit)"); procs = 2; }
        if (procs < 1) procs = 1;
        double ram0 = freeRamGb();
        print($"Free RAM: {ram0:F2} GB | spec={spec} procs={procs} greedy={greedy} rounds={rounds} family={family ?? "all"}");
        if (ram0 < 8.0) { print("ABORT: free RAM below 8.0 GB."); return; }

        var allAddrs = loadList(spec);
        var addrs = allAddrs.Where(a => File.Exists(textPath(a))).ToList();
        if (maxN > 0 && addrs.Count > maxN) addrs = addrs.Take(maxN).ToList();

        int nProcs = Math.Min(procs, Math.Max(1, addrs.Count));
        print($"Running on {addrs.Count} functions from {spec} using {nProcs} worker process(es)...");

        var sw = Stopwatch.StartNew();
        var results = new List<FnResult>();

        if (nProcs == 1) {
            int done = 0;
            foreach (string a in addrs) {
                if (!waitForRam()) { print($"STOPPED at {done}/{addrs.Count}: RAM < 8 GB"); break; }
                var r = runOne(a, family, greedy, rounds, verbose: false);
                results.Add(r);
                done++;
                if (done % 25 == 0 || done == addrs.Count)
                    print($"  progress: {done}/{addrs.Count} ({sw.Elapsed.TotalSeconds:F1}s, RAM {freeRamGb():F2} GB)");
            }
        } else {
            string tmpDir = Path.Combine(Path.GetTempPath(), $"rcint_{Environment.ProcessId}_{DateTime.UtcNow.Ticks}");
            Directory.CreateDirectory(tmpDir);
            var shards = Enumerable.Range(0, nProcs).Select(_ => new List<string>()).ToArray();
            for (int i = 0; i < addrs.Count; i++) shards[i % nProcs].Add(addrs[i]);
            string exe = Environment.ProcessPath!;
            var procsList = new List<(Process p, string outF)>();
            for (int k = 0; k < nProcs; k++) {
                string listF = Path.Combine(tmpDir, $"shard_{k}.txt");
                string outF = Path.Combine(tmpDir, $"out_{k}.jsonl");
                File.WriteAllLines(listF, shards[k]);
                var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = false, RedirectStandardError = false };
                psi.ArgumentList.Add("rcintbench");
                psi.ArgumentList.Add("worker");
                psi.ArgumentList.Add(listF);
                psi.ArgumentList.Add(outF);
                psi.ArgumentList.Add(greedy ? "1" : "0");
                psi.ArgumentList.Add(rounds.ToString());
                psi.ArgumentList.Add(family ?? "all");
                var p = Process.Start(psi)!;
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                procsList.Add((p, outF));
            }
            foreach (var (p, outF) in procsList) {
                p.WaitForExit();
                if (File.Exists(outF))
                    foreach (string line in File.ReadAllLines(outF))
                        if (!string.IsNullOrWhiteSpace(line)) results.Add(parseResult(line));
            }
            try { Directory.Delete(tmpDir, true); } catch { }
        }

        if (!string.IsNullOrEmpty(outPath)) {
            string fullOut = rcpath.in_project(outPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            File.WriteAllLines(fullOut, results.Select(serializeResult));
            print($"Saved results to {fullOut}");
        }

        summarize(results, sw.Elapsed.TotalSeconds);
    }

    static void cmdWorker(string listF, string outF, bool greedy, int rounds, string family) {
        setBelowNormal();
        var addrs = File.ReadAllLines(listF).Select(l => l.Trim()).Where(l => l.StartsWith("0x")).ToList();
        string? fam = family == "all" ? null : family;
        using var w = new StreamWriter(outF);
        foreach (string a in addrs) {
            if (!waitForRam()) break;
            var r = runOne(a, fam, greedy, rounds, verbose: false);
            w.WriteLine(serializeResult(r));
            w.Flush();
        }
    }

    static void summarize(List<FnResult> results, double secs) {
        var ok = results.Where(r => r.baseOk).ToList();
        int nCloser = ok.Count(r => isBetter(r.bestRows, r.bestSkel, r.baseRows, r.baseSkel));
        int nExactNew = ok.Count(r => r.baseRows > 0 && r.bestRows == 0);
        int nExactAlready = ok.Count(r => r.baseRows == 0);
        long sumR0 = ok.Sum(r => r.baseRows), sumR1 = ok.Sum(r => r.bestRows);
        long sumS0 = ok.Sum(r => r.baseSkel), sumS1 = ok.Sum(r => r.bestSkel);
        long cTried = ok.Sum(r => (long)r.candsTried), cOk = ok.Sum(r => (long)r.candsOk), cErr = ok.Sum(r => (long)r.candsErr);

        print($"\n=== SUMMARY ({results.Count} fns, {ok.Count} base-ok, {secs:F1}s) ===");
        print($"  Closer      : {nCloser}/{ok.Count} ({(ok.Count > 0 ? 100.0 * nCloser / ok.Count : 0):F1}%)");
        print($"  Exact (new) : {nExactNew} (already exact: {nExactAlready})");
        print($"  Rows        : {sumR0} -> {sumR1} ({sumR1 - sumR0:+0;-0;0}, {(sumR0 > 0 ? 100.0 * (sumR1 - sumR0) / sumR0 : 0):F1}%)");
        print($"  Skel        : {sumS0} -> {sumS1} ({sumS1 - sumS0:+0;-0;0}, {(sumS0 > 0 ? 100.0 * (sumS1 - sumS0) / sumS0 : 0):F1}%)");
        print($"  Compile-ok  : {cOk}/{cTried} ({(cTried > 0 ? 100.0 * cOk / cTried : 100):F1}%), errs={cErr}");

        // Per-kind stats (by # of functions where kind was tried, closer, further, exact, err, and # of functions where kind won!)
        var allKinds = ok.SelectMany(r => r.kindTried.Keys).Distinct().OrderBy(k => k).ToList();
        print("\n  Per-kind breakdown (round-0 single-step across functions):");
        print($"    {"kind",-18} {"fns":>4} {"closer":>7} {"further":>8} {"exact":>6} {"err":>5} {"wins":>5}");
        foreach (string k in allKinds) {
            int fTried = ok.Count(r => r.kindTried.GetValueOrDefault(k) > 0);
            int fCloser = ok.Count(r => r.kindCloser.GetValueOrDefault(k) > 0);
            int fFurther = ok.Count(r => r.kindFurther.GetValueOrDefault(k) > 0);
            int fExact = ok.Count(r => r.kindExact.GetValueOrDefault(k) > 0);
            int fErr = ok.Sum(r => r.kindErr.GetValueOrDefault(k));
            int fWins = ok.Count(r => r.bestKind == k && isBetter(r.bestRows, r.bestSkel, r.baseRows, r.baseSkel));
            print($"    {k,-18} {fTried,4} {fCloser,7} {fFurther,8} {fExact,6} {fErr,5} {fWins,5}");
        }

        if (nExactNew > 0) {
            print("\n  NEW EXACTS:");
            foreach (var r in ok.Where(r => r.baseRows > 0 && r.bestRows == 0))
                print($"    {r.addr} ({r.size} B): {r.baseRows}->0 (skel {r.baseSkel}->0) via {string.Join(" ; ", r.appliedSteps)}");
        }
        print("\n  Top 15 biggest row drops:");
        foreach (var r in ok.OrderBy(r => r.bestRows - r.baseRows).Take(15))
            if (r.bestRows < r.baseRows)
                print($"    {r.addr} ({r.size} B): rows {r.baseRows}->{r.bestRows} ({r.bestRows - r.baseRows}), skel {r.baseSkel}->{r.bestSkel} | {r.bestKind}: {r.bestStep}");
    }

    public static void main(Lst<string> argv) {
        if (argv.Count < 1) { print(DOC); return; }
        string cmd = argv[0];
        if (cmd == "reach") {
            cmdReach(argv.Count >= 2 ? argv[1] : "big9");
        } else if (cmd == "one") {
            setBelowNormal();
            string addr = argv[1];
            string? fam = null; bool greedy = false; int rounds = 4;
            for (int i = 2; i < argv.Count; i++) {
                if (argv[i].StartsWith("family=")) fam = argv[i][7..];
                else if (argv[i].StartsWith("greedy=")) greedy = argv[i][7..] == "1";
                else if (argv[i].StartsWith("rounds=")) rounds = int.Parse(argv[i][7..]);
                else if (argv[i] is "all" or "f1" or "f2" or "f3" or "f4" or "f5") fam = argv[i];
            }
            var r = runOne(addr, fam == "all" ? null : fam, greedy, rounds, verbose: true);
            print($"RESULT {addr}: rows {r.baseRows}->{r.bestRows}, skel {r.baseSkel}->{r.bestSkel}, ok={r.candsOk}/{r.candsTried}, errs={r.candsErr}");
            foreach (string s in r.appliedSteps) print("  APPLIED: " + s);
        } else if (cmd == "run") {
            string spec = argv.Count >= 2 && !argv[1].Contains('=') ? argv[1] : "big9";
            int procs = 1, rounds = 4, maxN = 0; bool greedy = false; string? outPath = null; string? fam = null;
            for (int i = 1; i < argv.Count; i++) {
                string a = argv[i];
                if (a.StartsWith("procs=")) procs = int.Parse(a[6..]);
                else if (a.StartsWith("greedy=")) greedy = a[7..] == "1";
                else if (a.StartsWith("rounds=")) rounds = int.Parse(a[7..]);
                else if (a.StartsWith("max=")) maxN = int.Parse(a[4..]);
                else if (a.StartsWith("out=")) outPath = a[4..];
                else if (a.StartsWith("family=")) fam = a[7..];
            }
            cmdRun(spec, procs, greedy, rounds, maxN, outPath, fam == "all" ? null : fam);
        } else if (cmd == "worker") {
            cmdWorker(argv[1], argv[2], argv[3] == "1", int.Parse(argv[4]), argv[5]);
        } else {
            print(DOC);
        }
    }
}
