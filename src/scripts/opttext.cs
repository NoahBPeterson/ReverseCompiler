namespace scripts;

/// <summary>opttext ADDR opt=value .. : the lines of the first text that change when one option of the lifter changes</summary>
public static class opttext {
    public static void main(Lst<string> argv) {
        string a = argv[0];
        var opts = new Obj(argv.Cut(1).Select(x => { var p = x.SplitBy("=", 1); return (p[0], (Val)p[1]); }));
        static Lst<string> body(string a, Obj o) {
            var T = rclow.text(a, o, new rclow.Lift(a, o)).Lines();
            return T.Cut(next(enumerate(T).Where(q => q.x.Contains("rt_fn(") && !q.x.RStrip().EndsWith(";")).Select(q => q.i)));
        }
        var (A, B) = (body(a, new Obj()), body(a, opts));
        foreach (var l in difflib.unified_diff(A, B, "as it is", " ".Join(argv.Cut(1)), n: 2, lineterm: "")) print(l.Cut(null, 170));
    }
}
