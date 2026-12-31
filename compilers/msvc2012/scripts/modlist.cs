namespace scripts;

/// <summary>modlist: writes docs/MODULES.md, one line per module and script, from the first sentence of the summary of each class in src/rc and src/scripts</summary>
public static class modlist {
    static readonly Lst<(string, string)> GROUPS = [
        ("The reader", "rcread rclow rcsem rcflow rcfn rcvar rckeep rcloop rcmem rcsub rcszo rcvec rcun rcil2c rcprint rcalt rcsched rctype rcways rccall rcwhole rcbatch"),
        ("The search in two levels, and the questions to the model", "rcplace rcrun rcuninl rcvars rcobjs rchidden rcback rccopy2 rcinl2 rcflow2 rcstruct2 rctriple rccallee"),
        ("Functions with exception tables", "rceh rcobj rcscope rcdtor rcjoin"),
        ("Game, compiler and comparison", "rcpath rcbase rcpe rccl rccmp rccoff rcintrin rcsig rctruth rcext extbuild cppprobe pdbfull devcalls"),
        ("Looking into the real compiler", "c2read c2asm rctrace rcil rcil0 rcforce rcfire rcprov rcfork rcfix rcncol rcstack rcwrap rcreg rcord rcframe rcfold rcfact rcsymids rcalloc rcpool rcchain rclw_scan"),
        ("Tests and working copies", "rcbench rcopen rccopy"),
        ("Older reader v14f and its analysis tools (still used by the tests, not developed further)", "rcdec rcemit rcsearch rcpairs rccat rcdefects rcstage rcwhy rcblock rcnum rcflip rcconst"),
    ];
    /// <summary>the names of the files of a folder below src/ without the parts of a module (rclow.b.cs) and its types</summary>
    static Lst<string> files(string dir) => listdir(rcpath.in_compiler(dir)).Where(p => p.EndsWith(".cs") && p.CountOf(".") == 1).Select(p => p.Cut(null, -3)).ToLst();

    static string first(string k) {
        string s = " ".Join(Commands.Doc(k).SplitBy("\n\n")[0].Words());
        s = re.sub($@"^{re.escape(k)}(\.py)?\s*[:-]\s*", "", s); var m = re.match(@"(.{40,260}?[.;])(\s|$)", s);
        return (m is not null ? m.g(1) : s.Cut(null, 260)).Replace("|", "\\|");
    }

    static Lst<string> table() {
        static string row(string k) => $"| `{k}` | {first(k)} |";
        Lst<string> T = ["# Modules and scripts", "", "Made by `bin/rc modlist` from the first sentence of each file. The full description: `bin/rc NAME --help`, or at the top of the file itself.", ""];
        var have = set(files("rc").Where(k => k != "types"));
        foreach (var (g, ks) in GROUPS) {
            T.Extend(["## " + g, "", "| Module | Purpose |", "|---|---|"]);
            foreach (var k in ks.Words()) if (have.Has(k)) { have.Remove(k); T.Add(row(k)); }
            T.Add("");
        }
        if (have.Count > 0) T.Extend(["## Others", "", "| Module | Purpose |", "|---|---|", .. sorted(have).Select(row), ""]);
        T.Extend(["## scripts", "", $"Measuring and looking ({rcpath.COMPILER}/scripts). They run from any folder: `bin/rc NAME ..`; results go to `runs/low/`.", "", "| Script | Use |", "|---|---|"]);
        T.Extend(files("scripts").Select(row));
        return T;
    }

    public static void main(Lst<string> argv) {
        var T = table();
        save(rcpath.in_project("docs/MODULES.md"), "\n".Join(T) + "\n", crlf: false);
        print(F("docs/MODULES.md: %d lines", T.Count));
    }
}
