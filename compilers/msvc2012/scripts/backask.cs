namespace scripts;

/// <summary>backask FILE.txt:ADDR | ADDR ..: the scheduler asked backwards (rcback.order, Schedule 100bf7e0) for finished texts or first ones: every stretch in another order, the changes that would settle it with the statements they name, and whether the
/// reader can write them</summary>
public static class backask {
    public static void main(Lst<string> argv) {
        foreach (string w in argv) {
            int k = w.LastIndexOf(':'); string a = w[(k + 1)..], text = k < 0 ? rcread.start(a) : read(w[..k]); long va = Convert.ToInt64(a[2..], 16), size = rctruth.size_of(a)!.Value; var fl = game.flags(a);
            if (!text.Contains("extern \"C\"")) { print(a + ": not a complete text"); continue; }
            var s = new rcread.Src(text); text = s.text(); var r = rcbatch.run([((Val)0L, text, va, size)], fl)[0L]; print($"== {a} {size} B, rows {rcread.dist(r)}"); if (r.ok != true) continue;
            if (k >= 0) foreach (var q in r.diff) print($"     {string.Join(" / ", q.O.Select(g => g.mn + " " + g.ops))}   =>   {string.Join(" / ", q.G.Select(g => $"{g.addr:x} {g.mn} {g.ops}"))}".Cut(0, 230));
            if (rcback.order(text, fl, r, va) is not { } S) { print("  no list: " + rcback.WHY); continue; }
            string st(rcback.At x) => x.line - 2 - s.decl.Count is var i && i >= 0 && i < s.body.Count ? $"{x.line}: {s.body[i]}".Cut(0, 90) : $"{x.line}: -";
            foreach (var z in S) {
                print($"  stretch of {z.size} at {z.from:x}..{z.to:x}, why {z.why}, right order asked of the registers {z.before.Count}, still {z.still}");
                foreach (var (n, L) in new[] { ("before", z.before), ("one of", z.any), ("all of", z.all) }) foreach (var c in L.Take(6)) print($"    {n} {c.what}{(rcback.write(s, c) is null ? " (cannot be written)" : "")}: {st(c.a)}  |  {st(c.b)}");
            }
        }
    }
}
