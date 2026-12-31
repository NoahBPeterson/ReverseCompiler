using System; using System.Linq; using System.Collections.Generic; using System.Text.RegularExpressions;

/// <summary>The moves the allocator's model proposes (model/ColorNudge.cs) written as C++.  The model says: this instruction of line A stands in front of that one of line B.  Schedule 100bf7e0 hides such an order in the bytes, so the text has it wrong as often as right.
/// An order of calculations has few forms in a source: the statement stands there; a part of it has a variable of its own that is set there (GoptSingleUseCopyProp 1010c770 moves a value read once back to its use unless something stands between, hence the form with the wall);
/// or the other line's value is calculated inside this statement, where the order of the operands decides</summary>
public static class rcnudge {
    /// <summary>most moves that are written for one text</summary>
    const int MOST = 12;
    static readonly Regex DEFV = new(@"^\s*(v\d+) = (.*);$", RegexOptions.Compiled);
    /// <summary>the texts for one move; i: the line of the calculation, j: the line it passes, up: in front of j</summary>
    static IEnumerable<(string name, rcread.Src? s)> forms(rcread.Src s, long i, long j, bool up) {
        var B = s.body; if (i < 0 || j < 0 || i >= B.Count || j >= B.Count) yield break;
        if (i != j) yield return ("statement", safe(() => rcsched.moved(i, j)(s)));
        if (!up && i != j) { if (DEFV.Match(B[(int)i]) is { Success: true } d) yield return ("inside", safe(() => rcread.inline(d.Groups[1].Value)(s))); (i, j) = (j, i); }      // this one later is the other one earlier
        string ln = B[i]; long n = B.Take((int)i).Count(x => x == ln); var P = new List<string>(); foreach (var (l, a, b, k) in rcread.parts_of(s, true)) if (l == i && k != "at") { string x = ln.Cut(a, b); if (!P.Contains(x)) P.Add(x); }
        foreach (string x in P) foreach (bool wall in new[] { false, true }) yield return ((wall ? "kept " : "named ") + x.Cut(0, 40), safe(() => {
            if (rcread.name(ln, n, x)(s) is not { } o) return null; long at = Enumerable.Range(0, o.body.Count).First(k => o.body[k].StartsWith("auto ") && !s.body.Contains(o.body[k])); string made = o.body[at];
            if (i != j) { if (rcsched.moved(at, j)(o) is not { } q) return null; o = q; at = o.body.Index(made); } if (wall) { o = o.copy(); o.body.Insert(at + 1, rcread.WALL); } return o; }));
        // the value of a line above calculated inside this one
        foreach (string v in Regex.Matches(ln, @"\bv\d+\b").Select(m => m.Value).Distinct()) {
            var D = Enumerable.Range(0, (int)i).Where(k => DEFV.Match(B[k]) is { Success: true } m && m.Groups[1].Value == v).ToList(); if (D.Count == 0) continue; int d = D[^1]; if (i != j && d != j && D.Count != 1) continue;
            yield return ("inside " + v, safe(() => rcread.inline(v)(s)));
            if (i - d <= 3) yield return ("set inside " + v, safe(() => { var o = s; if (d + 1 < i && rcsched.moved(d, i - 1)(s) is not { } q) return null; else if (d + 1 < i) o = rcsched.moved(d, i - 1)(s)!; string e = DEFV.Match(B[d]).Groups[2].Value; var rx = new Regex($@"\b{v}\b"); int from = DEFV.Match(ln) is { Success: true } m ? m.Groups[2].Index : 0; if (rx.Match(ln, from) is not { Success: true } u || u.Index > 0 && ln[u.Index - 1] == '&') return null;
                o = o.copy(); o.body[i] = ln[..u.Index] + $"({v} = {e})" + ln[(u.Index + v.Length)..]; o.body.RemoveAt((int)i - 1); return o; }));
        }
    }
    static rcread.Src? safe(Func<rcread.Src?> f) { try { return f(); } catch (Exception e) when (e is not SystemExit) { return null; } }
    /// <summary>asks the model and writes its best moves; what: the move and the form</summary>
    public static List<(string name, string text)> texts(string t, Lst<string> fl, rccmp.Res r, double secs, int most = MOST) {
        var o = new List<(string, string)>(); if (r.ok != true || r.rows == 0 || r.G is null || r.O is null || rchidden.nudge(t, fl, r, secs) is not { } q) return o; var s = new rcread.Src(t); var seen = new HashSet<string> { t };
        foreach (var x in q.n.taken.Take(1).Concat(q.w.nudges).DistinctBy(x => (x.line, x.other, x.up)).Take(most)) foreach (var (form, u) in forms(s, rchidden.row(s, x.line), rchidden.row(s, x.other), x.up)) if (u is not null && u.text() is var w && seen.Add(w)) o.Add(($"line {x.line} {(x.up ? "in front of" : "behind")} {x.other}: {form}", w));
        return o;
    }
}
