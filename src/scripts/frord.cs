namespace scripts;

/// <summary>frord ADDR..: stores of a register into an own object and the memory operands through the same register, with their places in the game's code</summary>
public static class frord {
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            var L = new rclow.Lift(a, new Obj()); var o = new Lst<string>();
            for (int k = 0; k < L.ins.Count; k++) {
                var x = L.ins[k];
                if (x.mn != "mov" || x.ops.Count != 2 || x.ops[0].k != "m" || x.ops[1].k != "r" || L.fr.Get(k) is null || L.soff(x.ops[0], k) is not long e || L.saves.Contains(e) || L.atobj(e) is null) continue;
                string r = x.ops[1].reg!; string t = "";
                for (int j = k - 1; j >= 0; j--) {                              // ahead of the store, since the register got its value
                    var y = L.ins[j];
                    if (L.written(y).Contains(r) || y.mn == "call" || y.mn.StartsWith('j')) break;
                    foreach (var p in y.ops) if (p.k == "m" && p.@base == r) t = $" ahead {j - k}:[+{p.disp}]" + t;
                }
                for (int j = k + 1; j < L.ins.Count; j++) {
                    var y = L.ins[j];
                    foreach (var p in y.ops) if (p.k == "m" && p.@base == r) t += $" behind +{j - k}:[+{p.disp}]";
                    if (L.written(y).Contains(r) || y.mn == "call" || y.mn.StartsWith('j') || y.mn == "ret") break;
                }
                if (t != "") o.Add($"{k}: [{e}] = {r}{t}");
            }
            print(a, "|", "; ".Join(o));
        }
    }
}
