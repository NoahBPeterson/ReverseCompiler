namespace scripts;

/// <summary>ehtry FILE..: every file = '// ADDR' line + variants separated by lines '====': rows and differences of each variant</summary>
public static class ehtry {
    const string H = "typedef signed char s1; typedef short s2; typedef int s4; typedef long long s8;\ntypedef unsigned char u1; typedef unsigned short u2; typedef unsigned int u4; typedef unsigned long long u8;\n" +
        "typedef float f4; typedef double f8; struct P_; typedef P_* P; typedef char* PC;\n";

    public static void main(Lst<string> argv) {
        rcobj.RAISED = (t, va) => t;                          // the texts are written with objects already
        foreach (var f in argv) {
            string t = read(f), a = re.match(@"// (0x[0-9a-f]+)", t)!.g(1); t = t.SplitBy("\n", 1)[1];
            long size = rctruth.size_of(a)!.Value; var fl = game.flags(a);
            var V = re.split(@"(?m)^====.*$", t).Select(x => x!.Strip("\n")).ToLst();
            string com = V[0].StartsWith("// common") ? V[0] + "\n" : "";
            if (com != "") V = V.Cut(1);
            var r = rcbatch.run(new(enumerate(V).Select(q => ((Val)q.i, H + com + q.x + "\n", int64(a, 16), size))), fl);
            foreach (var (k, x) in enumerate(V)) {
                var q = r[k]; print("==", a, "variant", k, "rows", q.ok == true ? q.rows : null, (q.err ?? "").Cut(null, 200), "|", x.Strip().SplitBy("\n")[0].Cut(null, 90));
                foreach (var (_, g, o) in q.diff.Cut(null, 9)) {
                    print("    G", " | ".Join(g.Select(z => str(z).Cut(4))).Cut(null, 200)); print("    O", " | ".Join(o.Select(z => str(z).Cut(4))).Cut(null, 200));
                }
            }
        }
    }
}
