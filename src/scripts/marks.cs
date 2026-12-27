namespace scripts;

/// <summary>marks ADDR .. [op=52c]: known functions: every constant that is a source of an instruction of the true first list and of the printed text's: opcode, byte +0xf (0x1e = offset of a member access, RdrOpField
/// 100b86e0; 0x1f = size of an element), how often; with op= the pairs that differ, one by one</summary>
public static class marks {
    static string m(rcil.Leaf o) => o.hex is null ? "no record" : o.hex.Cut(0x1e, 0x20);
    public static void main(Lst<string> argv) {
        long op = argv.FirstOrDefault(x => x.StartsWith("op=")) is { } z ? int64(z[3..], 16) : 0;
        foreach (var a in argv.Where(x => !x.Contains('='))) {
            rcprint.roundtrip(a);
            var (F1, F2) = (rcprint.truth_cap(a)?.F, rcprint.stored<rcil.Fun>($"{rcprint.RT}/{a}.il0"));
            foreach (var (n, F) in new[] { ("true", F1), ("ours", F2) }) {
                if (F is null) continue;
                var C = new Counter<string>();
                foreach (var r in F.rows) foreach (var o in (r.fl & 1) != 0 ? r.src! : []) if (o.k == 7) C[$"{r.op:x} {m(o)}"] += 1;
                print(a, n, string.Join("  ", C.Items.OrderByDescending(x => x.v).Take(14).Select(x => $"{x.k}:{x.v}")));
            }
            if (op == 0 || F1 is null || F2 is null) continue;
            var (A, B) = (new Lst<rcil.Row>(F1.rows.Where(x => (x.fl & 1) != 0 && x.op == op)), new Lst<rcil.Row>(F2.rows.Where(x => (x.fl & 1) != 0 && x.op == op)));
            foreach (var (i, (x, y)) in enumerate(zip(A, B)))
                foreach (var (p, q) in zip(x.src!, y.src!)) if (p.k == 7 && q.k == 7 && (m(p) != m(q) || p.val != q.val)) print($"   {i,4} line {x.line}: #{p.val} {m(p)} | #{q.val} {m(q)}   first source kind {x.src![0].k}|{y.src![0].k}");
        }
    }
}
