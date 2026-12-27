namespace scripts;

/// <summary>doccheck: files, folders and commands that the documents name but that do not exist (examples and old names remain)</summary>
public static class doccheck {
    static Lst<string> glob(string dir) => Directory.Exists(rcpath.ROOT + "/" + dir) ? listdir(rcpath.ROOT + "/" + dir).Where(f => f.EndsWith(".md")).Select(f => $"{dir}/{f}").ToLst() : [];
    static bool exists(string q) => File.Exists(rcpath.ROOT + "/" + q) || Directory.Exists(rcpath.ROOT + "/" + q);

    public static void main(Lst<string> argv) {
        var D = new Lst<string> { "README.md", "CLAUDE.md", "AGENTS.md", "data/README.md", "local/README.md", "agents/README.md", "agents/BRIEF.md" } + glob("docs") + glob($"{rcpath.COMPILER}/docs") +
            flat(listdir(rcpath.in_compiler("docs")).Where(d => Directory.Exists(rcpath.in_compiler($"docs/{d}"))).Select(d => glob($"{rcpath.COMPILER}/docs/{d}"))) + new Lst<string> { "docs/history/README.md" };
        if (exists("src/README.md")) D.Add("src/README.md");
        var bad = new Dict<string, Lst<string>>();
        foreach (var p in D) {
            string s = read(rcpath.ROOT + "/" + p);
            foreach (var m in re.finditer(@"(?<![\w/.\\])((?:rc|scripts|src|docs|data|local|runs|agents|archive|\.claude)/[\w./*<>{}-]*[\w*>}/])", s)) {
                string q = m.g(1).RStrip(".,");
                if (re.search(@"[<>{}*]|NAME|ADDR|OUT|FILE|TAG|PROJECT", q) is not null) continue;
                if (!exists(q)) bad.SetDefault(q, () => []).Add(p);
            }
            foreach (var m in re.finditer(@"`(rc\w+|dop2|heavy|first|pdbfull|c2read|c2asm|devcalls|extbuild)\.(py|cs)`", s)) {
                string q = $"{m.g(1)}.{m.g(2)}";
                if (!(m.g(2) == "py" ? new[] { "rc", "scripts" } : [$"{rcpath.COMPILER}/rc", $"{rcpath.COMPILER}/scripts"]).Any(d => exists($"{d}/{q}"))) bad.SetDefault(q, () => []).Add(p);
            }
            foreach (var m in re.finditer(@"\bbin/rc(?:\.exe)? ([a-z]\w+)", s))
                if (m.g(1) is not ("help" or "worker") && Commands.Find(m.g(1)) is null) bad.SetDefault("bin/rc " + m.g(1), () => []).Add(p);
        }
        foreach (var (q, L) in sorted(bad.Items)) print(F("%-52s %s", q, sorted(set(L)).Cut(null, 4)));
        print(D.Count, "documents");
    }
}
