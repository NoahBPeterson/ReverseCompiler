using System.Reflection;
namespace scripts;

/// <summary>whots ADDR K : which step of the lifter changes the argument types of the call at instruction K.
/// The steps are seen only in the program that `python src/test/stages.py tap` builds (Lift.Tap behind each of them), as in `rc stages`</summary>
public static class whots {
    public static void main(Lst<string> argv) {
        string addr = argv[0]; long K = int64(argv[1]);
        if (typeof(rclow.Lift).GetField("tap", BindingFlags.Public | BindingFlags.Static) is not FieldInfo tap) throw new SystemExit(1, "whots: this program does not show the steps of the lifter; `python src/test/stages.py tap` builds one that does");
        string? last = null;
        void look(string name, rclow.Lift L) {
            try {
                foreach (var i in L.order)
                    foreach (var s in L.B[i].S)
                        foreach (var n in s.nodes())
                            if (n.op == "call" && n.call.k == K) {
                                string t = str(n.call.ts);
                                if (t != last) {
                                    print(name, t, n.a.Select(a => (a!.op, a.T)).ToLst());
                                    last = t;
                                }
                                return;
                            }
            }
            catch (Exception) { }
        }
        tap.SetValue(null, (Action<string, rclow.Lift>)look);
        try { _ = new rclow.Lift(addr, new Obj()); } finally { tap.SetValue(null, null); }
    }
}
