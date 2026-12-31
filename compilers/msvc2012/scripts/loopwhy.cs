namespace scripts;

/// <summary>loopwhy @LIST FOLDER: every do loop of the texts of a folder given to the inverse of the loop phase (rcloop.natural) once more: how many turn back, and the reason of each that stays, with examples.
/// Says which part of the loop phase (LgZtripTest1 100496c0, LoptCountedLoop 10157900, LoptStrengthReduce 1015e900 ..) is not undone yet</summary>
public static class loopwhy {
    public static void main(Lst<string> argv) {
        var A = read(argv[0].TrimStart('@')).Words().Distinct().ToList(); string from = argv[1]; var N = new Dictionary<string, List<string>>(); int texts = 0;
        foreach (string a in A) {
            string f = System.IO.Path.Combine(from, a + ".cpp"); if (!System.IO.File.Exists(f)) f = System.IO.Path.Combine(from, a + ".txt"); if (!System.IO.File.Exists(f)) continue;
            texts++; var log = new Lst<(string, string)>(); var s = new rcread.Src(System.IO.File.ReadAllText(f)); if (!s.text().Contains("do {")) continue;
            try { rcloop.natural(s, w => w != "vec", log); } catch (Exception e) when (e is not SystemExit) { log.Add(("", "error " + e.GetType().Name)); }
            foreach (var (k, why) in log) { if (!N.TryGetValue(why, out var L)) N[why] = L = []; L.Add($"{a} {rctruth.size(a)} B {(k.Length > 90 ? k[..90] : k)}"); }
        }
        print($"{texts} texts, {N.Values.Sum(L => L.Count)} do loops");
        foreach (var (w, L) in N.OrderByDescending(q => q.Value.Count)) { print($"{L.Count,4} in {L.Select(x => x.Split(' ')[0]).Distinct().Count(),3} functions  {w}"); foreach (string x in L.Take(argv.Count > 2 ? int.Parse(argv[2]) : 2)) print("        " + x); }
    }
}
