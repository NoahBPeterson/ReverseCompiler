/// <summary>rcpath: the one place that knows where things lie (all other modules ask it).
/// ROOT is the project folder: the one above src/ or agents/NAME/ this program was built in, or RC_ROOT.
/// Folders: src/ code, rc/ the Python reference, agents/ working copies, data/ inputs of the reader, docs/, runs/ results and caches,
/// local/ everything that belongs to others and must never be published (game, compiler, checker, decompiled compiler, known sources).</summary>
public static class rcpath {
    public static readonly string ROOT = root();
    /// <summary>the game's exe the bytes are read from (RC_IMAGE names another one)</summary>
    public static readonly string IMAGE = env("RC_IMAGE") is { Length: > 0 } s ? s : in_project("local/game/Fallout4_1_10_163.exe");
    public static readonly string CAPSTONE = capstone();

    static string root() {
        if (env("RC_ROOT") is { Length: > 0 } r) return path(r);
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent) if (Directory.Exists(Path.Combine(d.FullName, "local")) && File.Exists(Path.Combine(d.FullName, "README.md"))) return path(d.FullName);
        throw new RuntimeError("the project folder is not above this program: set RC_ROOT");
    }
    static string capstone() {
        string p = in_project("local/capstone/capstone.dll"); if (File.Exists(p)) return p;
        return env("RC_CAPSTONE") ?? throw new RuntimeError("capstone.dll: put it into local/capstone/ or name it in RC_CAPSTONE");
    }
    /// <summary>baseline compiler folder relative to project root</summary>
    public const string COMPILER = "compilers/msvc2012";
    /// <summary>absolute path of a path relative to the active compiler folder, with forward slashes</summary>
    public static string in_compiler(string rel = "") => in_project(rel == "" ? COMPILER : COMPILER + "/" + rel);
    /// <summary>absolute path of a path relative to the project, with forward slashes</summary>
    public static string in_project(string rel = "") => RUNS is not null && (rel == "runs" || rel.StartsWith("runs/", StringComparison.Ordinal)) ? RUNS + rel[4..] : ROOT + "/" + rel;
    /// <summary>another folder in place of runs/ (RC_RUNS), for trials that must not touch kept results; null: none</summary>
    public static readonly string? RUNS = env("RC_RUNS") is { Length: > 0 } r ? path(r) : null;

    static rcpath() => Directory.CreateDirectory(in_project("runs/low"));
}
