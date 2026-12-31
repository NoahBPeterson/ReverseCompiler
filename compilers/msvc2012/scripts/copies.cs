using System; using System.Linq; using System.Collections.Generic;
namespace scripts;
/// <summary>copies OUT @LIST FOLDER: for the texts of a folder, how many steps there are, how many of them make the same change at several places, and how long the listing takes; writes the joined texts nowhere (a question about reach)</summary>
public static class copies {
    public static void main(Lst<string> argv) {
        foreach (string a in System.IO.File.ReadLines(((string)argv[1])[1..]).Select(l => l.Split()[0]).Where(l => l != "")) {
            var w = System.Diagnostics.Stopwatch.StartNew(); long va = int64(a, 16); string t = System.IO.File.ReadAllText($"{argv[2]}/{a}.cpp"); var s = new rcread.Src(t); t = s.text(); var T = rcread.reached(s); double t1 = w.Elapsed.TotalSeconds; var G = rcplace.copies(t, T); double t2 = w.Elapsed.TotalSeconds;
            var A = t.Split('\n'); int bad = 0, far = 0; foreach (var q in T.Where((_, i) => i % 7 == 0)) { if (rcplace.hunks(A, q.text.Split('\n')) is not { } H) { far++; continue; } var o = new List<string>(); int i = 0; foreach (var h in H) { for (; i < h.from; i++) o.Add(A[i]); o.AddRange(h.now); i = h.to; } for (; i < A.Length; i++) o.Add(A[i]); if (string.Join("\n", o) != q.text) bad++; } if (bad + far > 0) print($"   one step in seven put together again: {bad} wrong, {far} with too many changed lines");
            print($"{a} {t.Count(c => c == '\n')} lines, {T.Count} steps in {t1:0.0} s; {G.Count} groups with {G.Sum(g => g.what.Count)} steps in {t2 - t1:0.0} s; largest {string.Join(", ", G.Take(3).Select(g => g.what.Count + " x " + g.name.Cut(0, 60)))}"); Py.flush();
        }
    }
}
