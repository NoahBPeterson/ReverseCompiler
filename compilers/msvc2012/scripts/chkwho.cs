namespace scripts;

/// <summary>chkwho FILE.cpp NAME: whichopt for a function of an own probe (made by `readown` before): which option of the lifter, set to 0, changes its first text, and the rows with it</summary>
public static class chkwho {
    public static void main(Lst<string> argv) {
        string name = winpath.name(Path.GetFullPath(argv[0])).RSplitBy(".", 1)[0];
        rcext.use(name, false);
        foreach (var (va, size, nm) in rcext.functions(name, ["own"]).Where(f => argv.Cut(1).Contains(f.Item3))) {
            string a = hex(va), b = rcread.start(a, new()); var T = new Dict<string, Lst<string>>();
            foreach (var k in whichopt.options()) {
                string t;
                try { t = rcread.start(a, new() { [k] = "0" }); } catch (Exception) { continue; }
                if (t != b) T.SetDefault(t, []).Add(k);
            }
            var R = rcbatch.run([((Val)b, b, va, size), .. T.Keys.Select(t => ((Val)t, t, va, size))], rcext.FLAGS.Copy());
            string rows(string t) => R[t].ok == true ? str(R[t].rows) : "None";
            print("==", nm, size, "rows", rows(b), "| changed by", " ".Join(T.Items.Select(q => $"{"+".Join(q.v)}:{rows(q.k)}")));
        }
    }
}
