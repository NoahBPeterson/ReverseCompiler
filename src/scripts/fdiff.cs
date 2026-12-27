namespace scripts;

/// <summary>fdiff ADDR ..: rows of a known source's first list whose records differ from the printed text's list (statements equal): row, operand, field</summary>
public static class fdiff {
    static IEnumerable<string> words(string? a, string? b, params int[] skip) {
        if (a is null || b is null) yield break;
        for (int i = 0; i + 8 <= Math.Min(a.Length, b.Length); i += 8)
            if (!skip.Contains(i / 2) && a.Substring(i, 8) != b.Substring(i, 8))
                yield return F("+%02x %x|%x", i / 2, Bytes.FromHex(a.Substring(i, 8)).U32(0), Bytes.FromHex(b.Substring(i, 8)).U32(0));
    }
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            var d = rcprint.truth_cap(a)!; string text = new rcil2c.Printer(d.F!).text();
            var F2 = rcil0.capture(text, d.flags).funcs.Get("rt_fn");
            if (F2 is null) { print(a, "no list"); continue; }
            var (A, B) = (d.F!.rows.Where(r => (r.fl & 1) != 0).ToList(), F2.rows.Where(r => (r.fl & 1) != 0).ToList());
            print("==", a, "rows", A.Count, B.Count);
            var seen = new Set<(long, long)>();
            foreach (var (x, y) in A.Zip(B)) {
                var L = new Lst<string>();
                foreach (var w in words(x.hex, y.hex, 0, 4, 0x18, 0x14, 0x2c, 0x30, 0x34, 0x20, 0x38, 0x24, 0x28)) L.Add("row " + w);
                foreach (var (nm, la, lb) in new[] { ("src", x.src!, y.src!), ("dst", x.dst!, y.dst!) })
                    for (int i = 0; i < Math.Min(la.Count, lb.Count); i++) {
                        var (m, n) = (la[i], lb[i]);
                        int end = m.k is 5 or 6 ? 0x40 : 0x2c;
                        var ws = words(m.hex?.Cut(0, 2 * end), n.hex?.Cut(0, 2 * end), 0, 4, 0x14, 0x20, 0x24, 0x28, 0x2c, 0x30, 0x34, 0x38).ToList();
                        if (ws.Count > 0) L.Add($"{nm}{i} k{m.k} " + string.Join(" ", ws));
                        if (on(m.sym) && on(n.sym) && !seen.Has((m.sym!.Value, n.sym!.Value))) {
                            seen.Add((m.sym.Value, n.sym.Value));
                            var (s, t) = (d.F.syms.Get(m.sym.Value), F2.syms.Get(n.sym.Value));
                            var q = words(s?.hex, t?.hex, 0, 4, 0xc, 0x10, 0x14, 0x18, 0x1c, 0x20, 0x34, 0x38, 0x3c, 0x40).ToList();
                            if (q.Count > 0) L.Add($"{nm}{i} symbol {s?.name}/{t?.name} kind {s?.kind}|{t?.kind} " + string.Join(" ", q));
                        }
                    }
                if (L.Count > 0) print(F("%4d op %03x ", x.i!.Value, x.op), " ; ".Join(L));
            }
        }
    }
}
