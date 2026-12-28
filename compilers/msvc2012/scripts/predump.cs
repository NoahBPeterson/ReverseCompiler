namespace scripts;
using model;
/// <summary>predump ADDR [VA]: the raw operands of the list at a routine (default: in front of NColor) in the compile of the first text</summary>
public static class predump {
    public static void main(Lst<string> argv) {
        string a = argv[0]; long at = argv.Count > 1 ? Convert.ToInt64(argv[1], 16) : 0x10066390;
        schedwhy.stop(rcread.start(a), game.flags(a), at, m => {
            string s(Sy y) => y.no ? "-" : $"{y.id:x}/c{y.cls}/t{y.type:x}/b{y.@base.id:x}+{y.off}"; string o(Tu t) => t.no ? "-" : t.kind switch { 1 => $"R[{s(t.sym)} ph {s(t.phys)} fl {t.fl:x} t{t.type:x} op {t.op:x}]", 5 or 6 => $"{(t.kind == 5 ? "EA" : "M")}(op {t.op:x} t{t.type:x} fl {t.fl:x} v {s(t.msym)} set {t.aset:x} b {(t.@base.no ? "-" : t.@base.p.ToString("x"))} i {(t.index.no ? "-" : t.index.p.ToString("x"))} d {t.disp})", 7 => $"#{t.val} t{t.type:x} fl {t.fl:x}", 0xa => "SET", _ => $"k{t.kind:x} op {t.op:x} t{t.type:x}" };
            foreach (var x in m.list()) { print($"{x.p:x} k{x.kind:x} op {x.op:x} t{x.type:x} line {x.line} fl {x.fl:x}"); if (x.instr) { foreach (var d in x.dsts()) print($"      d {d.p:x} {o(d)}"); foreach (var d in x.srcs()) print($"      s {d.p:x} {o(d)}"); } }
        });
    }
}
