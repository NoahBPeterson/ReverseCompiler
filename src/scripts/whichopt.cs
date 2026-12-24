namespace scripts;

/// <summary>whichopt ADDR..: which option of the lifter (value 0) changes the first text, and the rows with it</summary>
public static class whichopt {
    static readonly Rx GET = re.compile(@"\bopts?(?:\.(?:Get|Has|TryGet)\(|\[)""(\w+)"""), ON = re.compile(@"(?<![\w.])(?:this\.)?on\(""(\w+)""");
    /// <summary>the names of the options, read from the source of the lifter and the modules that write its text</summary>
    public static Lst<string> options() {
        var O = new Set<string>();
        foreach (var p in listdir(rcpath.in_project("src/rc")))
            if (re.match(@"(rclow|rckeep|rcvar|rcszo|rcloop|rcobj|rcscope)\.(\w+\.)?cs$", p) is not null) {
                string t = read(rcpath.in_project("src/rc/" + p));
                foreach (var k in GET.findall(t).Concat(ON.findall(t))) O.Add(k);
            }
        O.Remove("types");
        return sorted(O);
    }
    public static void main(Lst<string> argv) {
        var O = options();
        foreach (var a in argv) {
            var L = new rclow.Lift(a, new()); long va = int64(a, 16), z = rctruth.size_of(a)!.Value; var fl = game.flags(a);
            string b = rclow.text(a, new(), L); var T = new Dict<string, Lst<string>>();
            foreach (var k in O) {
                string t;
                try { t = rclow.text(a, new() { [k] = "0" }, new rclow.Lift(a, new() { [k] = "0" })); } catch (Exception) { continue; }
                if (t != b) T.SetDefault(t, []).Add(k);
            }
            var R = rcbatch.run([((Val)b, b, va, z), .. T.Keys.Select(t => ((Val)t, t, va, z))], fl);
            string rows(string t) => R[t].ok == true ? str(R[t].rows) : "None";
            print("==", a, z, "rows", rows(b), "| changed by", " ".Join(T.Items.Select(q => $"{"+".Join(q.v)}:{rows(q.k)}")));
        }
    }
}
