namespace scripts;

/// <summary>ccmap: the map of the compiler: every routine of c2.dll that runs for the known sources, in the order of the compiler, with its reading status.  Reads runs/low/passmap.json (made by `passmap`) and
/// docs/compiler/map/status.tsv (address, status, where it is described, remark; written by hand), writes docs/compiler/map/routines.tsv and docs/compiler/map/README.md.
/// Status: "proved" rebuilt as a program that gives the compiler's own list, "checked" read completely and checked by a second reader, "read" read completely, every branch written down, "none" no effect on the code, "named" the notes name it, "-" not even that</summary>
public static class ccmap {
    static readonly Set<string> DRIVER = new(("_InvokeCompilerPassW@16 context_main MainCont MainContReal ThreadPool::Thread::ThreadMain ThreadPool::Thread::Main WorkerThreadMain ReadFunction ProcessFunction EmitFunction " +
        "dop2_GetInitialTuples dop2_InitialOptsAndSetup dop2_PreLowerGlobalOpts GlobalOptimize FUN_1009c460 dop2_Codegen dop2_CodegenFinish LateGlobalOptimize dop2_CodegenUpdate dop2_PreEncode dop2_EncodeAndRelated " +
        "dop2_GlobalRegAlloc SsaPeeps SsaPeepIterations SsaOptimize RdrReadProc").Split(' '));
    /// <summary>chapters in the order of the compiler: number, file, title, passes (whole names), drivers whose remaining passes belong here</summary>
    static readonly (string no, string title, string passes, string drivers)[] CH = [
        ("01", "Start-up, switches, tables, the files of the front end", "entry DoStartupInits MainInit InitializeMainThread build_predef read_gloil_header read_globsym read_initil dop2 EncInit MainEnd", ""),
        ("02", "The reader: from the expression stream to the first list", "RdrReadProc RdrGetTuples FUN_1012ab80 FUN_1012a490 FUN_1012b5c0 RdrFinalCleanup", "RdrReadProc"),
        ("03", "Setting a function up: returned objects, exceptions, buffer checks, warnings", "MscRVOProcessFunc FgBuildFlowGraphMinimal CxxEH_canons postprocess_CxxEH FgCppDestructorMerge GSOpt GSShadowPtrParams EhStateNumbering RgnCleanupInitialEh EhSynchronousCleanup MscGlobalCtorPrePass WrnEmitWarnings WrnUninitSyms", "dop2_GetInitialTuples dop2_InitialOptsAndSetup"),
        ("04", "Inline expansion", "Inline InlCollectInfo", ""),
        ("05", "Who may touch what: alias sets and definitions", "ItfBuildInterference ItfFuncInterf2 GoptRebuildSdsu", ""),
        ("06", "Flow graph and block order", "FgBuildFlowGraph FgDFOReorderLoopRecogEx SizeOptBlock FgDoEarlyLateFlowOptsOnce", "ReadFunction"),
        ("07", "Global optimizer, first part: constants, copies, dead stores", "GoptSimpleConstantFoldFunc GoptCanonicalize HshInit GdfRemoveDeadStores GoptSingleUseCopyProp OptFuncExpr GoptQuickConstantFoldCompare", "GlobalOptimize"),
        ("08", "Global optimizer on SSA form", "SsaGoptRename SsaPartiallyAvailable", "SsaOptimize"),
        ("09", "Vectorizer and dependence tests", "Vectorize_Finish Vectorize DataDependence::DD_BuildGraph DataDependence::DD_ParseStmt VNF_Init", ""),
        ("10", "Global optimizer, second part: common expressions, assertions, blocks", "GdfInsertAssertions MscAvoidStoreForwardStalls HshBuildTable GdfInsertArtificialAssigns WpaRangeGlobopt GoptOptimizeBlock btopt::btopt GdfAvailableExpressions GoptCleanUp GdfMarkRegionConstants", "FUN_1009c460"),
        ("11", "Loops: counts, strength reduction, unrolling", "GoptOptimizeLoop LurUnroll LurUnrollLoop LurBlockMoveInit", ""),
        ("12", "Behind the optimizer: updates in place, addresses, questions, products", "Opeq AddrModes MscBuildQuestion MsOpmul MsIntDivide MscGlobalCtorOpt", "dop2_PreLowerGlobalOpts"),
        ("13", "Lowering to machine operations", "Lower GSRecordVulnerableParameters", "dop2_Codegen"),
        ("14", "Between lowering and the registers: peepholes, early tails", "dop2_PostLowerPreRegAllocGlobalOpts FgEarlyTailDup", ""),
        ("15", "Which values become register candidates", "Globregs", ""),
        ("16", "The register allocator", "NColor NColDetectDuplicateSpills LinScanRegAlloc", "dop2_GlobalRegAlloc"),
        ("17", "Flow behind the registers: tails, exits, jumps", "dop2_FinalFlowOpts dop2_PostCodegenFlowOpts", ""),
        ("18", "The stack frame, prologue and epilogue", "StackPack::StkStackAlloc MdmCalculateFrameInfo MdmInsertEntryExit", "dop2_CodegenUpdate EmitFunction"),
        ("19", "Late peepholes on SSA form", "LoFinalLower LgoTrackZero LmdBegin LgoDeadCode CleanSsa PpSsaDeadStores", "LateGlobalOptimize SsaPeeps SsaPeepIterations dop2_CodegenFinish"),
        ("20", "Cleaning up and the scheduler", "MscClean Schedule LoFinalRunAtEnd", "dop2_PreEncode"),
        ("21", "Encoding", "EncEmitFunc RgnMdFindFunclets", "dop2_EncodeAndRelated"),
        ("22", "Object file, unwind data, debug data", "obj_end", ""),
    ];

    static readonly string[] SHORT = ["Start-up, switches and tables", "Reading the front end's output", "Function set-up", "Inline expansion", "Alias sets and definitions", "Flow graph", "Optimizer, first part", "Optimizer on SSA form", "Vectorizer", "Optimizer, second part", "Loops", "Steps behind the optimizer",
        "Lowering to machine operations", "Early peepholes", "Register candidates", "Register allocator", "Flow behind the registers", "Stack frame, prologue, epilogue", "Late peepholes", "Clean-up and scheduler", "Encoding", "Object file, unwind and debug data"];
    /// <summary>the table of the modules in README.md, between the marks `modules`: read = read, checked or proved; rebuilt = proved, or named in a model of src/model. The test results stand in docs/compiler/map/tests.tsv (set, right, all, date, written by hand)</summary>
    static void readme(System.Func<string, string> R, Lst<(string ch, string va, string name, long size, string st)> T) {
        const string BEGIN = "<!-- modules: written by `bin/rc ccmap`, do not edit -->", END = "<!-- end of modules -->"; string file = R("README.md"), text = System.IO.File.ReadAllText(file); int i = text.IndexOf(BEGIN), j = text.IndexOf(END); if (i < 0 || j < i) { print("README.md has no marks for the table"); return; }
        var models = new System.Collections.Generic.HashSet<string>(System.IO.Directory.GetFiles(R("src/model"), "*.cs").SelectMany(f => System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(f), @"[A-Za-z_][A-Za-z_0-9]{3,}|\b10[0-9a-f]{6}\b").Select(x => x.Value)));
        bool built((string ch, string va, string name, long size, string st) x) { string w = x.name.Split("::")[^1].Split('<')[0]; return x.st == "proved" || models.Contains(x.va) || w.Length > 5 && models.Contains(w); }
        var o = new System.Text.StringBuilder(BEGIN + "\n| Module of the compiler | Read | Rebuilt |\n|---|---|---|\n");
        string share(System.Collections.Generic.IEnumerable<(string ch, string va, string name, long size, string st)> q) { var Q = q.ToList(); double b = Q.Sum(x => x.size); return b == 0 ? "- | -" : F("%.0f %% | %.0f %%", 100 * Q.Where(x => x.st is "proved" or "checked" or "read").Sum(x => x.size) / b, 100 * Q.Where(built).Sum(x => x.size) / b); }
        for (int k = 0; k < CH.Length; k++) if (CH[k].no is not ("01" or "22")) o.Append($"| {CH[k].no} {SHORT[k]} | {share(T.Where(x => x.ch == CH[k].no))} |\n");
        o.Append($"| **02 to 21 together** | {share(T.Where(x => x.ch != "01" && x.ch != "22"))} |\n| 01 {SHORT[0]} | {share(T.Where(x => x.ch == "01"))} |\n| 22 {SHORT[21]} | {share(T.Where(x => x.ch == "22"))} |\n| Front end (c1xx.dll) | 0 % | 0 % |\n");
        string tests = R("docs/compiler/map/tests.tsv"); if (System.IO.File.Exists(tests)) {
            o.Append("\n| Test of the forward model | Right | Of | Share | Date |\n|---|---|---|---|---|\n");
            foreach (string l in lines(tests)) { var c = l.Split('\t'); if (c.Length >= 4 && !l.StartsWith('#')) o.Append($"| {c[0]} | {F("%d", int64(c[1]))} | {F("%d", int64(c[2]))} | {F("%.1f %%", 100.0 * int64(c[1]) / int64(c[2]))} | {c[3]} |\n"); }
        }
        System.IO.File.WriteAllText(file, text[..i] + o + text[j..]);
    }

    public static void main(Lst<string> argv) {
        string R(string x) => rcpath.in_project(x);
        var FN = new Dict<string, (string name, long size)>(Py.lines(R("local/c2decomp/functions.tsv")).Skip(1).Select(x => x.Split('\t')).Select(x => (x[0], (x[2], int64(x[1])))));
        var D = Json.obj(R("runs/low/passmap.json")); long n = (long)D["n"]; var at = D["at"].As<Obj>()!;
        var S = new Dict<string, (string st, string where, string rem)>();
        if (System.IO.File.Exists(R("docs/compiler/map/status.tsv"))) foreach (string l in lines(R("docs/compiler/map/status.tsv"))) { var x = l.Split('\t'); if (x.Length > 1 && x[0].Length == 8) S[x[0]] = (x[1], x.Length > 2 ? x[2] : "", x.Length > 3 ? x[3] : ""); }
        string notes = string.Join("\n", new[] { "rc_passes", "gopt", "lower", "regalloc_sched", "encode", "frontend", "pipeline" }.Where(x => x != "pipeline").Select(x => read(R($"docs/compiler/{x}.md"))));
        var word = new Set<string>(re.compile(@"[A-Za-z_][A-Za-z_0-9]*").findall(notes).Select(x => (string)x));
        string nm(string v) => FN.TryGet(v, out var f) ? f.name : v;
        var byPass = new Dict<string, string>(); var byDriver = new Dict<string, string>();
        foreach (var c in CH) { foreach (string p in c.passes.Split(' ')) byPass[p] = c.no; foreach (string d in c.drivers.Split(' ')) if (d != "") byDriver[d] = c.no; }
        var L = new Lst<(string ch, long first, string pass, string va, long srcs, string st, string where, string rem)>();
        foreach (var (va, o) in at.Items) {
            var C = new Counter<(string, string)>(); var r = o.As<Obj>()!;
            foreach (var w in r["ways"].As<Lst<Val>>()!) {
                var W = new Lst<string>(((string)w[0]).Split(' ').Where(x => x != "").Select(nm)) { nm(va) };
                int i = W.FindIndex(x => !DRIVER.Has(x)); string pass = i < 0 ? W[-1L] : W[i], drv = i > 0 ? W[i - 1] : i < 0 && W.Count > 1 ? W[-2L] : "";
                string ch = byPass.TryGet(pass, out var c1) ? c1 : byDriver.TryGet(pass, out var c3) ? c3 : byDriver.TryGet(drv, out var c2) ? c2 : "22";
                C[(ch, pass)] = C.Get((ch, pass), 0) + (long)w[1];
            }
            var (k, _) = C.Items.OrderByDescending(x => x.v).First();
            string name = nm(va), last = name.Split("::")[^1];
            var s = S.TryGet(va, out var z) ? z : name.StartsWith("`dynamic_initializer") || k.Item2 == "DoStartupInits" && name.Contains("dynamic_initializer") ? ("none", "", "fills a table at the start") : (word.Has(last) || word.Has(name) ? "named" : "-", "", "");
            L.Add((k.Item1, (long)r["first"], k.Item2, va, (long)r["n"], s.Item1, s.Item2, s.Item3));
        }
        var T = L.OrderBy(x => x.ch, StringComparer.Ordinal).ThenBy(x => x.first).ToLst();
        System.IO.Directory.CreateDirectory(R("docs/compiler/map"));
        using (var w = writer(R("docs/compiler/map/routines.tsv"), more: false, crlf: false)) {
            w.WriteLine("chapter\tpass\taddress\troutine\tbytes\tsources\tstatus\twhere\tremark");
            foreach (var x in T) w.WriteLine($"{x.ch}\t{x.pass}\t{x.va}\t{nm(x.va)}\t{FN[x.va].size}\t{100 * x.srcs / n}%\t{x.st}\t{x.where}\t{x.rem}");
        }
        using (var w = writer(R("docs/compiler/map/README.md"), more: false, crlf: false)) {
            w.WriteLine("# The map of the compiler\n");
            w.WriteLine($"Every routine of the back end (c2.dll 17.00.61030) that runs when {n} known sources are compiled, in the compiler's own order. Written by `bin/rc ccmap` from the recording of `bin/rc passmap` (at the first call of a");
            w.WriteLine("routine the chain of its callers) and from `status.tsv`, which is kept by hand. A routine called from several passes stands where it is called first most often. `routines.tsv` has one line per routine.\n");
            w.WriteLine("Status: **proved** = read completely and rebuilt as a program (`src/model/`) that gives the compiler's own instruction list for all test functions (`bin/rc prove`); **checked** = read from the first to the last line, every branch written down in the chapter, and checked against the code by a second reader; **read** = the same without the second reader; **none** = no effect on");
            w.WriteLine("the code (tables, files, messages, memory); **named** = an older note names it, which says nothing about how much of it was read; **-** = nobody has looked at it.\n");
            w.WriteLine("| Chapter | Routines | Bytes | proved | checked | read | none | named | - | understood, by bytes |\n|---|---|---|---|---|---|---|---|---|---|");
            var sum = new long[7]; long ok = 0, all = 0;
            foreach (var c in CH) {
                var Q = T.Where(x => x.ch == c.no).ToLst(); long b = Q.Sum(x => FN[x.va].size), good = Q.Where(x => x.st is "proved" or "checked" or "read" or "none").Sum(x => FN[x.va].size); all += b; ok += good;
                long cnt(string s) => Q.Count(x => x.st == s);
                w.WriteLine($"| {c.no} {c.title} | {Q.Count} | {b} | {cnt("proved")} | {cnt("checked")} | {cnt("read")} | {cnt("none")} | {cnt("named")} | {cnt("-")} | {F("%.0f", b > 0 ? 100.0 * good / b : 0)} % |");
            }
            { var Q = T.Where(x => x.ch != "01" && x.ch != "22").ToLst(); long b = Q.Sum(x => FN[x.va].size), good = Q.Where(x => x.st is "proved" or "checked" or "read" or "none").Sum(x => FN[x.va].size);
              string r = $"{Q.Count} | {b} | {Q.Count(x => x.st == "proved")} | {Q.Count(x => x.st == "checked")} | {Q.Count(x => x.st == "read")} | {Q.Count(x => x.st == "none")} | {Q.Count(x => x.st == "named")} | {Q.Count(x => x.st == "-")} | {F("%.1f", 100.0 * good / b)} %"; w.WriteLine($"| 02 to 21, the part that makes the code | {r} |"); print("02 to 21:", r); }
            w.WriteLine($"| all | {T.Count} | {all} | {T.Count(x => x.st == "proved")} | {T.Count(x => x.st == "checked")} | {T.Count(x => x.st == "read")} | {T.Count(x => x.st == "none")} | {T.Count(x => x.st == "named")} | {T.Count(x => x.st == "-")} | {F("%.0f", 100.0 * ok / all)} % |");
            foreach (var c in CH) {
                w.WriteLine($"\n## {c.no} {c.title}\n");
                var Q = T.Where(x => x.ch == c.no).ToLst();
                foreach (var g in Q.GroupBy(x => x.pass).Select(g => (g.Key, g.Count(), g.Sum(x => FN[x.va].size), g.Min(x => x.first), string.Join(", ", g.OrderByDescending(x => FN[x.va].size).Take(6).Select(x => $"`{nm(x.va)}` {FN[x.va].size}")))).Where(g => g.Item3 >= 300).OrderBy(g => g.Item4))
                    w.WriteLine($"- **{g.Key}**: {g.Item2} routines, {g.Item3} bytes; largest {g.Item5}");
            }
        }
        readme(R, T.Select(x => (x.ch, x.va, nm(x.va), FN[x.va].size, x.st)).ToLst());
        foreach (var c in CH) { var Q = T.Where(x => x.ch == c.no).ToLst(); print(c.no, F("%5d routines %7d bytes  named %4d  not looked at %4d  ", Q.Count, Q.Sum(x => FN[x.va].size), Q.Count(x => x.st == "named"), Q.Count(x => x.st == "-")), c.title); }
    }
}
