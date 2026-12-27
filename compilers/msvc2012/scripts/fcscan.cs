namespace scripts;

/// <summary>fcscan [N] [SEED]: order compares of floats (comiss / comisd) in game functions by what reads the flags: jump, setcc, cmov; per condition and float mode</summary>
public static class fcscan {
    public static object? f(Val h) {
        Lst<Val> @out = [];
        foreach (var q in h.As<Lst<Val>>()!) {
            string a = hex((long)q[0]); Lst<rcfn.Ins> I;
            try { I = new rcfn.Fn((long)q[0], (long)q[1]).ins; } catch (Exception) { continue; }
            string mode = rcbench.fpmode(a) ?? "-";
            for (int i = 0; i < I.Count; i++) {
                if (!I[i].mn.StartsWith("comis")) continue;
                for (int j = i + 1; j < I.Count && j < i + 8; j++) {
                    string m = I[j].mn;
                    if (m.StartsWith("comis") || m.StartsWith("ucomis") || m is "cmp" or "test" or "ret" or "call" or "jmp") break;
                    string k = m.StartsWith("set") ? "setcc" : m.StartsWith("cmov") ? "cmov" : m[0] == 'j' ? "jump" : "";
                    if (k == "") continue;
                    @out.Add(new Tup($"{mode,-8} {k,-6} {m}", a));
                    if (k == "jump") break;
                }
            }
        }
        return @out;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1]));
        var R = flat(Pool.map("scripts.fcscan.f", game.chunks(A, 500).Select(c => (object?)Val.Of(c)), game.procs).Select(q => q.As<Lst<Val>>()!));
        foreach (var g in R.GroupBy(r => (string)r[0]).OrderBy(g => g.Key)) print(F("%s  %d compares in %d functions", g.Key, g.Count(), g.Select(r => (string)r[1]).Distinct().Count()));
        Json.dump(new Lst<Val>(R.Where(r => !((string)r[0]).Contains(" jump ")).Select(r => r[1]).Distinct()), rcpath.in_project("runs/low/chk2_fcvals.json"));
    }
}
