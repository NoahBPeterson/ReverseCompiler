using System.Threading.Tasks;
namespace scripts;

/// <summary>mutlook FILE.jsonl ADDR: every single step of rcmut on the text of a result, and whether the alternatives of the changed text and its raising come to an end</summary>
public static class mutlook {
    public static void main(Lst<string> argv) {
        foreach (string l in System.IO.File.ReadLines(argv[0])) {
            var r = Json.loads(l).As<Obj>()!; if (r.Str("addr") != argv[1]) continue;
            var s = new rcread.Src(r.Str("text")); var M = rcmut.alternatives(s); print(M.Count, "steps"); long n = 0;
            foreach (var (_, name, f) in M) {
                rcread.Src? o = null; long k = -1;
                var t = Task.Run(() => { o = f(s); if (o is not null) { k = rcread.alternatives(o).Count; rcobj.raised(o.text(), int64(argv[1], 16)); } });
                try { if (!t.Wait(4000)) { print("HANGS", name); print(o?.text() ?? "the step itself"); System.Environment.Exit(1); } }
                catch (System.Exception e) { print("error", name, e.InnerException?.Message ?? e.Message); }
                n += k < 0 ? 0 : 1;
            }
            print(n, "end");
        }
    }
}
