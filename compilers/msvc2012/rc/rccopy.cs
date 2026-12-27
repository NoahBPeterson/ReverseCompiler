/// <summary>rccopy: a working copy of the program for one agent or one experiment, so that several can change it at the same time.
///
///     rccopy make NAME      src/ -> agents/NAME/src (to be changed) and agents/NAME/base (stays as it is), built into agents/NAME/bin and
///                           agents/NAME/basebin; all data stays shared
///     rccopy diff NAME      what the copy changed against the sources it was made from (unified diff, written to agents/NAME/patch.diff too)
///     rccopy apply NAME     merge these changes into src/ (three-way; with conflicts nothing is written, the merged files with their markers lie in agents/NAME/merge)
///     rccopy take NAME      the resolved files of that folder go into src/ (only when the program builds with them)
///
/// Heavy runs (anything that lifts or compiles more than about 100 functions) of all copies take turns: `heavy.turn()`
/// waits until no other heavy run is going on (lock file agents/heavy.lock, freed when the process ends).</summary>
public static partial class rccopy {
    const string DOC = """
        rccopy: a working copy of the program for one agent or one experiment, so that several can change it at the same time.

            rccopy make NAME      src/ -> agents/NAME/src (to be changed) and agents/NAME/base (stays as it is), without bin and obj;
                                  both programs are there: agents/NAME/bin (the copy) and agents/NAME/basebin (unchanged). All data stays shared.
                                  After a change: dotnet publish agents/NAME/src -c Release -o agents/NAME/bin
                                  agents/NAME/bin/rc COMMAND .. runs the copy, scripts are commands too (agents/NAME/bin/rc first ..)
            rccopy diff NAME      what the copy changed against the sources it was made from (unified diff, written to
                                  agents/NAME/patch.diff too)
            rccopy apply NAME     merge these changes into src/ (three-way; with conflicts nothing is written, the merged files
                                  with their markers lie in agents/NAME/merge). Files deleted in the copy are named, not deleted
            rccopy take NAME      the resolved files of that folder go into src/, when the program builds with them; the files
                                  before lie in agents/NAME/before. The program of the project has to be built again after that

        Heavy runs (anything that lifts or compiles more than about 100 functions) of all copies take turns: `heavy.turn()`
        waits until no other heavy run is going on (lock file agents/heavy.lock, freed when the process ends).
        """;
    public static readonly string SRC = rcpath.in_project("src");
    public static readonly string AG = rcpath.in_project("agents");

    /// <summary>the files below a folder as relative names with forward slashes, sorted; bin, obj and __pycache__ are left out</summary>
    static Lst<string> files(string d) {
        Lst<string> @out = [];
        void walk(string sub) {
            foreach (string f in Directory.EnumerateFiles(d + "/" + sub)) @out.Add(sub + Path.GetFileName(f));
            foreach (string q in Directory.EnumerateDirectories(d + "/" + sub))
                if (Path.GetFileName(q) is string n && !(n is "bin" or "obj" or "__pycache__")) walk(sub + n + "/");
        }
        if (Directory.Exists(d)) walk("");
        return sorted(@out);
    }

    static void put(string p, Bytes b) {
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, b.b);
    }

    static void drop(string d) {
        if (Directory.Exists(d)) Directory.Delete(d, true);
    }

    /// <summary>builds the program of a source folder into a folder of its own, without network; SystemExit with the errors when it does not build</summary>
    static void build(string src, string @out, string what) {
        using var none = new rccl.Temp("rccopy-");              // an empty package source: nothing is fetched
        Lst<(string, string)> e = [];
        foreach (System.Collections.DictionaryEntry q in Environment.GetEnvironmentVariables()) e.Add(((string)q.Key, (string)q.Value!));
        e.Extend([("DOTNET_CLI_TELEMETRY_OPTOUT", "1"), ("DOTNET_NOLOGO", "1"), ("MSBUILDDISABLENODEREUSE", "1")]);
        var r = Py.run(["dotnet", "publish", src + "/rc.csproj", "-c", "Release", "-o", @out, "-p:RestoreSources=" + none.path.Replace('\\', '/'), "-v", "q", "-nologo", "-clp:NoSummary"], cwd: src, env: e);
        if (r.returncode == 0) return;
        var L = once((r.stdout + r.stderr).Lines().Select(l => re.sub(@"\s*\[[^\]]*csproj\]\s*$", "", l.Strip())).Where(l => re.search(@"error \w+:|error :", l) is not null));
        throw new SystemExit(1, F("%s does not build:\n%s", what, on(L) ? "\n".Join(L.Cut(null, 20)) : (r.stdout + r.stderr).Cut(-1500)));
    }

    // rccopy.py:25
    public static void make(string name) {
        string d = path(AG, name);
        if (Directory.Exists(d) || File.Exists(d)) throw new SystemExit(1, F("%s exists already", d));
        long n = 0;
        foreach (string m in files(SRC)) {
            var b = readBytes(path(SRC, m));
            put(path(d, "src", m), b);
            put(path(d, "base", m), b);
            n += 1;
        }
        build(path(d, "src"), path(d, "bin"), path(d, "src"));
        foreach (string m in Directory.EnumerateFiles(path(d, "bin"), "*", SearchOption.AllDirectories))
            put(path(d, "basebin", Path.GetRelativePath(path(d, "bin"), m).Replace('\\', '/')), readBytes(m));
        print(F("%s: %d files, program in %s", d, n, path(d, "bin")));
    }

    /// <summary>the folder of a copy; SystemExit when there is none or when it was made of the Python modules</summary>
    static string copy(string name) {
        string d = path(AG, name);
        if (!Directory.Exists(path(d, "src")) || !Directory.Exists(path(d, "base"))) throw new SystemExit(1, F("%s is no working copy (src and base are needed)", d));
        return d;
    }

    /// <summary>[(file, old bytes of the copy or null, new bytes)]</summary>
    // rccopy.py:43
    public static Lst<(string m, Bytes? a, Bytes b)> changes(string name) {
        string d = copy(name);
        Lst<(string, Bytes?, Bytes)> @out = [];
        foreach (string m in files(path(d, "src"))) {
            string q = path(d, "base", m);
            var a = File.Exists(q) ? readBytes(q) : null;
            var b = readBytes(path(d, "src", m));
            if (a is null || a != b) @out.Add((m, a, b));
        }
        return @out;
    }

    /// <summary>the files the copy has deleted</summary>
    public static Lst<string> gone(string name) {
        string d = copy(name);
        return new(files(path(d, "base")).Where(m => !File.Exists(path(d, "src", m))));
    }

    // rccopy.py:55
    public static void diff(string name) {
        Lst<string> T = [];
        var L = changes(name);
        L.Extend(gone(name).Select(m => (m, (Bytes?)readBytes(path(AG, name, "base", m)), Bytes.Empty)));
        foreach (var (m, a, b) in sorted(L, key: q => q.m)) {
            Lst<string> cut(Bytes x) => new(x.Utf8().Replace("\r\n", "\n").Lines(true));
            T.Extend(difflib.unified_diff(cut(a ?? Bytes.Empty), cut(b), "src/" + m, "src/" + m, n: 3));
        }
        save(path(AG, name, "patch.diff"), "".Join(T), crlf: false);
        print("".Join(T));
    }

    static Bytes lf(Bytes b) => b.Latin1().Replace("\r\n", "\n").Encode("latin1");

    /// <summary>three-way merge (git merge-file) of the copy's changes into the present sources: base = the sources the copy was made from.
    /// Conflicts: nothing is written, the merged files with their markers lie in agents/NAME/merge; resolve them there, then `take`</summary>
    // rccopy.py:64
    public static void apply(string name) {
        string M = path(copy(name), "merge");
        drop(M);
        Directory.CreateDirectory(M);
        long bad = 0;
        foreach (var (m, a, b) in changes(name)) {
            string p = path(SRC, m);
            if (a is null && !File.Exists(p)) {
                put(path(M, m), b);
                continue;
            }
            if (!File.Exists(p)) throw new SystemExit(1, F("%s was changed in the copy, but is no longer in src/", m));
            var ours = readBytes(p);
            bool crlf = ours.Find("\r\n"u8) >= 0;
            Lst<string> F_ = [];
            foreach (var (tag, x) in ((string, Bytes)[])[("ours", ours), ("base", a ?? Bytes.Empty), ("theirs", b)]) {
                string f = path(M, m + "." + tag);
                put(f, lf(x));
                F_.Add(f);
            }
            var r = Py.run(["git", "merge-file", "-p", "--diff3", "-L", "src", "-L", "base", "-L", name, .. F_]);
            foreach (string f in F_) File.Delete(f);
            if (r.returncode is < 0 or > 127) throw new SystemExit(1, F("%s: git merge-file: %s", m, r.stderr.Strip()));
            put(path(M, m), crlf ? r.raw.Latin1().Replace("\n", "\r\n").Encode("latin1") : r.raw);
            long n = ("\n" + r.raw.Latin1()).CountOf("\n<<<<<<< ");
            if (n != 0) print(F("%s: %d conflicts, see %s", m, n, path(M, m)));
            bad += n;
        }
        foreach (string m in gone(name))
            if (File.Exists(path(SRC, m))) print(F("%s: deleted in the copy, still in src/", m));
        if (bad == 0) take(name);
    }

    /// <summary>the files in agents/NAME/merge go into src/ (no conflict marker may be left, the program has to build with them)</summary>
    // rccopy.py:95
    public static void take(string name) {
        string M = path(AG, name, "merge");
        var L = files(M);
        foreach (string m in L)
            if (re.search(@"^(<<<<<<<|=======|>>>>>>>|\|\|\|\|\|\|\|)", readBytes(path(M, m)).Latin1(), re.M) is not null) throw new SystemExit(1, F("%s still holds conflict markers", m));
        if (!on(L)) return;
        using (var T = new rccl.Temp("rccopy-")) {
            string t = T.path.Replace('\\', '/');
            foreach (string m in files(SRC)) put(path(t, "src", m), readBytes(path(SRC, m)));
            foreach (string m in L) put(path(t, "src", m), readBytes(path(M, m)));
            build(path(t, "src"), path(t, "bin"), "nothing written: src/ with the files of " + M);
        }
        foreach (string m in L) {
            string q = path(SRC, m);
            if (File.Exists(q)) put(path(AG, name, "before", m), readBytes(q));
            put(q, readBytes(path(M, m)));
            print("written", m);
        }
    }

    // rccopy.py:113
    public static void main(Lst<string> argv) {
        if (argv.Count != 2 || !argv[0].In("make", "diff", "apply", "take")) throw new SystemExit(1, DOC);
        Dict<string, Action<string>> todo = new([("make", make), ("diff", diff), ("apply", apply), ("take", take)]);
        todo[argv[0]](argv[1]);
    }
}
