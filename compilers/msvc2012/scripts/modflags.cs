namespace scripts;

/// <summary>modflags [out=DIR]: the compiler's command line of every object file of the game (LF_BUILDINFO, S_BUILDINFO 0x114c and S_COMPILE3 0x113c of its debug
/// information) -> data/flt_mods.json, one entry per object file (out: another folder than data)</summary>
public static class modflags {
    /// <summary>the debug file of the game that is read back</summary>
    public static pdbfull.MSF debugfile() => new(rcpath.in_project("local/game/pdb_1_10_163/Fallout4.pdb"));
    /// <summary>the path of a result: in data/, or in the folder given as out=DIR</summary>
    public static string result(Lst<string> argv, string name) =>
        argv.FirstOrDefault(a => a.StartsWith("out=", StringComparison.Ordinal)) is string o ? Path.Combine(o[4..], name) : rcpath.in_project("data/" + name);
    /// <summary>the text of a zero-terminated name</summary>
    public static string name(Bytes b, long o) => b.Cut(o, b.Index([0], o)).Latin1();

    // agents/flt/run/modflags.py
    public static void main(Lst<string> argv) {
        var M = debugfile();
        var ipi = M.stream(4);
        long h = ipi.U32(4), tb = ipi.U32(8);
        var off = new Lst<long>();
        for (long o = h; o < ipi.Count;) { off.Add(o + 2); o += 2 + ipi.U16(o); }

        // the text of an LF_STRING_ID (with the substrings in front of it) or of an LF_SUBSTR_LIST
        string s(long i) {
            if (i < tb || i - tb >= off.Count) return "";
            long x = off[i - tb], k = ipi.U16(x);
            if (k == 0x1605) { long sub = ipi.U32(x + 2); return (sub != 0 ? s(sub) : "") + name(ipi, x + 6); }
            if (k == 0x1604) return string.Concat(range(ipi.U32(x + 2)).Select(j => s(ipi.U32(x + 6 + 4 * j))));
            return "";
        }
        // the parts of an LF_BUILDINFO: folder, compiler, source file, debug file, command line
        Lst<string> build(long i) { long x = off[i - tb]; return new(range(ipi.U16(x + 2)).Select(j => s(ipi.U32(x + 4 + 4 * j)))); }

        var (_, mods) = pdbfull.modules(M);
        var res = new Lst<Val>();
        var C = new Counter<string>(); var ver = new Counter<(string?, long?)>(); var nob = new Counter<(string?, long?, long?)>();
        foreach (var m in mods) {
            var e = new Obj([("obj", m.obj), ("mod", m.module), ("flags", Val.None), ("ver", Val.None), ("lang", Val.None), ("cf", Val.None)]);
            string? flags = null, v = null; long? lang = null, cf = null;
            if (m.stream != 0xFFFF && m.sym > 4) {
                var q = M.stream(m.stream);
                for (long o = 4; o + 4 <= m.sym; o += 2 + q.U16(o)) {
                    long t = q.U16(o + 2);
                    if (t == 0x114C) {
                        var b = build(q.U32(o + 4));
                        string a = b.Count > 4 ? re.sub("""-(?:I|D|external:I|FI)\s*(?:"[^"]*"|\S+)""", "", b[4]) : "";
                        a = re.sub("""-(?:D|I)"[^"]*["]""", "", a);
                        e["flags"] = flags = " ".Join(a.Words()); e["src"] = b[2];
                    }
                    else if (t == 0x113C) {
                        long fl = q.U32(o + 4);
                        e["ver"] = v = $"{q.U16(o + 18)}.{q.U16(o + 20)}.{q.U16(o + 22)}.{q.U16(o + 24)}"; e["lang"] = lang = fl & 0xFF; e["cf"] = cf = fl >> 8;
                        e["comp"] = name(q, o + 26);
                    }
                }
            }
            res.Add(Val.Of(e));
            if (flags is not null) C[flags]++;
            else nob[(v, lang, cf)]++;
            ver[(v, lang)]++;
        }
        print(mods.Count, "modules;", C.Values.Sum(), "with a command line");
        Json.dump(res, result(argv, "flt_mods.json"));
        foreach (var (f, n) in C.MostCommon(60)) print(n, f.Cut(0, 330));
        print(ver.MostCommon(30)); print(nob.MostCommon(30));
    }
}
