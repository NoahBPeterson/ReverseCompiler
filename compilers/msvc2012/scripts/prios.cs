using System; using System.Linq; using System.Collections.Generic; using model;
namespace scripts;
/// <summary>prios ADDR FOLDER [all]: TEST SET, analysis only.  The priorities NColPrioritizeCandidates 10184d70 gives the values of our text (FOLDER/ADDR.cpp) and of the known source, in the order in which they get their registers: class, priority, blocks lived in, appearances, lines</summary>
public static class prios {
    static List<string> table(string text, IEnumerable<string> fl, string name) {
        var L = new List<string>(); bool done = false; var tr = new rctrace.Tracer();
        tr.on(0x10184d70, (q, c) => { if (done) return default; return default; }, (q, c, x) => {
            if (done) return; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return; done = true; for (long at = c.eax; m.u32(at) != 0; at += 4) { var l = new Life(m, m.u32(at)); long f = l.first, z = l.last, a = Life.block(m, f), b = Life.block(m, z); var seen = l.seen;
                L.Add($"{m.i32(l.p + 0x48),7} {(a == b ? "one " : $"{b - a + 1,3} ")} n{seen.Count,-3} s{l.sym.id,-5} t{l.sym.type:x} {f}-{z} lines {string.Join(",", seen.Select(t => Life.at(m, t).line).Distinct().Take(8))} blocks {string.Join(",", seen.Select(t => Life.block(m, t)).Distinct().Take(12))}"); }
        });
        tr.run(rcname.expand(text), new Lst<string>(fl), timeout: 60); return L;
    }
    public static void main(Lst<string> argv) {
        string a = argv[0]; print("== ours"); foreach (string x in table(new rcread.Src(read($"{argv[1]}/{a}.cpp")).text(), game.flags(a), "rt_fn")) print(x.Cut(0, 200));
        if (rctruth.whole(a) is not { } W) { print("no source"); return; } print("== the known source"); foreach (string x in table(System.IO.File.ReadAllText(W.file), W.flags + ["/w"], W.name)) print(x.Cut(0, 200));
    }
}
