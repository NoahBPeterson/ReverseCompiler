namespace scripts;

/// <summary>prior OUT @LIST FOLDER [SAVE]: TEST SET.  Forms the source has more often than not, written all at once instead of one by one: the registers often turn right only when several forms are right together, and a search that takes one step at a time does not get there.  For each group of steps: every step of the group on top of the others as long as no calculation gets wrong
/// (halves when a set does), then the distance of the list in front of the register allocator (NColor 10066390) from the known source's, the wrong registers and the differing lines, before and after.  SAVE: folder, one below for each group</summary>
public static class prior {
    static readonly (string name, string kind, string rx)[] GROUPS = [("global", "direct", @"^direct (?:auto )?v\d+ = \(P\)(?:\(s8\))?&?(?:DAT|FUN)_\w+;?$"), ("address", "direct", @"^direct auto v\d+ = \(s8\)\w+ \+ -?\d+i64;?$"), ("inline", "inline", @"^inline v\d+$"), ("same", "same", "."), ("direct", "direct", "."), ("sure", "", "")];
    static bool fits(string g, string kind, string name) => g == "sure" ? GROUPS.Take(4).Any(q => fits(q.name, kind, name)) : GROUPS.First(q => q.name == g) is var (_, k, rx) && k == kind && System.Text.RegularExpressions.Regex.IsMatch(name, rx);
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1], to = (string)H[2]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); var fl = game.flags(a); string at = s.text(); var W = new rcplace.Work(va, size, fl, at); W.judge([at]); if (W.known[at] is not { } S) { res["err"] = "text"; return res; } var B = rctruth.whole(a) is { } T0 ? silent.truth(T0) : null;
            Val rate(string t) { var r = rcbatch.run([(0L, t, va, size)], fl)[0L]; var k = W.known[t]!; var v = r is { ok: true } ? rcplace.verdict(t, fl, r) : null; return Val.Of(new Lst<Val>([(Val)(long)(B is null ? -1 : silent.far(t, fl, B) ?? -1), (Val)(long)(v?.wrong ?? -1), (Val)k.rows, (Val)(long)k.all])); }
            res["was"] = rate(at); var A = rcread.alternatives(s).Select(q => (kind: q.Item1, name: q.Item2, f: q.Item3)).ToList();
            foreach (var (g, _, _) in GROUPS) {
                var M = A.Where(q => fits(g, q.kind, q.name)).ToList(); if (M.Count == 0) continue; var cur = s; int took = 0;
                void put(List<(string kind, string name, Alt f)> L) {
                    var o = cur; int n = 0; foreach (var q in L) { rcread.Src? x; try { x = q.f(o); } catch (Exception e) when (e is not SystemExit) { x = null; } if (x is not null && x.text() != o.text()) { o = x; n++; } } if (n == 0) return; string t = o.text(); W.judge([t]);
                    if (W.known.GetValueOrDefault(t) is { } k && k.all <= S.all) { cur = o; took += n; return; } if (L.Count == 1) return; int h = L.Count / 2; put(L[..h]); put(L[h..]);
                }
                put(M); if (took == 0) continue; res[g] = Val.Of(new Lst<Val>([(Val)(long)M.Count, (Val)(long)took, rate(cur.text())])); if (to != "") { System.IO.Directory.CreateDirectory($"{to}/{g}"); System.IO.File.WriteAllText($"{to}/{g}/{a}.cpp", cur.text()); }
            }
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        string full(string p) => System.IO.Path.GetFullPath(p).Replace('\\', '/'); string from = full(argv[2]), to = argv.Count > 3 ? full(argv[3]) : ""; var A = read(argv[1].TrimStart('@')).Words().Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.prior.f", A.Select(a => (object?)new Lst<Val> { a, from, to }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(o); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        print($"{A.Count} texts, {R.Count(o => o.Has("err"))} errors {string.Join("; ", R.Where(o => o.Has("err")).Take(3).Select(o => o.Str("err")))}"); print("group: functions, steps written | list nearer / same / further, sum | wrong registers fewer / same / more, sum (texts with every calculation right) | lines fewer / same / more; exact");
        foreach (var (g, _, _) in GROUPS) {
            var G = R.Where(o => o.Has(g) && o.Has("was")).Select(o => (w: o["was"].As<Lst<Val>>()!, n: o[g].As<Lst<Val>>()![2].As<Lst<Val>>()!, k: (long)o[g].As<Lst<Val>>()![1])).ToList(); if (G.Count == 0) continue;
            string cmp(int i, bool right) { var L = G.Where(q => (long)q.w[i] >= 0 && (long)q.n[i] >= 0 && (!right || (long)q.w[3] == 0)).ToList(); return $"{L.Count(q => (long)q.n[i] < (long)q.w[i])} / {L.Count(q => (long)q.n[i] == (long)q.w[i])} / {L.Count(q => (long)q.n[i] > (long)q.w[i])}, {L.Sum(q => (long)q.w[i])} -> {L.Sum(q => (long)q.n[i])}"; }
            print($"{g}: {G.Count}, {G.Sum(q => q.k)} | {cmp(0, false)} | {cmp(1, true)} | {cmp(2, false)}; exact {G.Count(q => (long)q.n[2] == 0)} (before {G.Count(q => (long)q.w[2] == 0)})");
        }
    }
}
