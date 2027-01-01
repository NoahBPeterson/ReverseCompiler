namespace scripts;
using model;

/// <summary>splitprobe FILE.cpp ONE TWO [other] [join]: (join: ONE has `w = x op y`, TWO `x = x op y`, and ONE is joined.) the split step of the allocator's solver (ColorWhy.split, model/HiddenSolve.cs) checked against the compiler.  ONE has `x = x op y`, TWO the same with `w = x op y`;
/// the first two-operand instruction of ONE is split in front of NColor 10066390, then the model runs NColor and the passes behind it.  The finished lists of ONE split and of TWO as it came must be the same</summary>
public static class splitprobe {
    static List<string>? run(string text, string name, bool cut, bool other, bool join = false) {
        List<string>? L = null; var t = new rctrace.Tracer();
        t.on(0x10066390, (q, c) => {
            if (L is not null) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return 1; m.enter();
            try {
                if (cut && join) { var d = m.list().First(x => ColorWhy.joinable(m, x)); ColorWhy.joinAt(m, d); }
                else if (cut) { var d = m.list().First(x => x.instr && x.op != 0x13b && x.dst is { no: false, kind: 1 } o && o.sym.@base == o.sym && o.sym.cls == 4 && x.src is { no: false, kind: 1 } a && a.sym == o.sym && (m.glob(0x10009fd8 + 8 * x.op) & 0x40) != 0); ColorWhy.splitAt(m, d, other); }
                var B = prelist.lines(m); NColor.run(m); ToBytes.from(m, 3, 8); L = [.. B.Select(x => "in  " + x), .. prelist.lines(m).Select(x => "out " + x)];
            } catch (Exception e) when (e is not SystemExit) { L = ["failed: " + e.GetType().Name + " " + e.Message]; } finally { m.leave(); }
            q.enough = true; return 1;
        }, (q, c, s) => { });
        t.run(text, new Lst<string>(["/O2", "/GS-", "/MD", "/EHsc", "/GR"]), timeout: 60); return L;
    }
    public static void main(Lst<string> argv) {
        string text = read(argv[0]); bool other = argv.Contains("other"), join = argv.Contains("join"); var A = run(text, argv[1], true, other, join) ?? ["no list"]; var B = run(text, argv[2], false, false) ?? ["no list"];
        int same = 0; for (int i = 0; i < Math.Max(A.Count, B.Count); i++) { string a = i < A.Count ? A[i] : "", b = i < B.Count ? B[i] : ""; if (a == b) same++; print($"{(a == b ? "  " : "! ")}{a,-60} | {b}"); }
        print($"{same} of {Math.Max(A.Count, B.Count)} lines the same");
    }
}
