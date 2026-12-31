/// <summary>A frame variable divided into the objects of the source (rcalt.parted), as far as the frame stays what it is.  Two objects share a place only while they never live together (StackPack::ComputeLocalLiveness 100d4540, colorElemental 10052ec0), and the optimizer moves reads: in
/// `{ T a; f(&a); x = a.m; } { T b; f(&b); y = b.m; }` the read of a.m, used once, goes behind the second call, because the block of a is over and the call cannot touch it; then both live at the same time and get two places (probes pq1, pq2).  So a place that is read in front of the call that fills it again,
/// for a value used once, is one variable filled twice; with several uses, or read through the pointer the call gives back, two objects are possible.  The compiler answers that for each variable: the division is kept when the places of our code are as right as before</summary>
public static partial class rcplace {
    static readonly bool DIVIDED = env("RC_DIVIDED") != "0";
    static readonly System.Text.RegularExpressions.Regex SLOT = new(@"\[rsp(?: \+ (?:0x)?([0-9a-f]+))?\]");
    /// <summary>how many uses of a frame place only one of the two codes has, and the difference in the size of the frame</summary>
    static int placed(rccmp.Res r) {
        if (r.ok != true || r.O is null || r.G is null) return 1 << 20; var n = new Dictionary<string, int>(); void add(IEnumerable<rccmp.GI> L, int d) { foreach (var g in L) { string k = g.mn == "sub" && g.ops.StartsWith("rsp, ") ? "sub " + g.ops : g.ops.Contains("[rsp") ? (g.mn == "lea" ? "&" : "") + SLOT.Match(g.ops).Value : ""; if (k != "") n[k] = n.GetValueOrDefault(k) + d; } }
        add(r.O, 1); add(r.G, -1); return n.Sum(q => Math.Abs(q.Value) * (q.Key.StartsWith("sub") ? 4 : 1));
    }
    /// <summary>nearer: only divisions after which no more lines differ than before (else: the frame alone counts); null: nothing to divide</summary>
    public static (Src s, List<string> log)? divided(Src s, long va, long size, Lst<string> fl, bool nearer, double secs = 20) {
        var clock = System.Diagnostics.Stopwatch.StartNew(); var log = new List<string>(); var cur = s; if (rcbatch.run([(0L, s.text(), va, size)], fl)[0L] is not { ok: true } r0) return null; int p0 = placed(r0); long n0 = rcread.dist(r0);
        // "": every object in its own block at once (rcread.scope, own), then each variable alone
        foreach (string v in rcread.frame(s).Items.Where(q => q.k[0] == 'v').Select(q => q.k).Prepend("").ToList()) {
            if (clock.Elapsed.TotalSeconds > secs) break; var T = new List<(string name, Src s, string t)>(); var been = new HashSet<string> { cur.text() }; void offer(string name, Func<Src?> f) { try { if (f() is { } x && x.text() is var t && been.Add(t)) T.Add((name, x, t)); } catch (Exception e) when (e is not SystemExit) { missed("division", e); } }
            if (v == "") offer("own scopes", () => rcread.inblocks(cur, true)); else offer($"{v} own scope", () => rcread.scope([v], true)(cur));
            if (v != "") for (int how = 4; how >= 0; how--) foreach (bool narrow in new[] { false, true }) { int h = how; offer($"{v} {h}{(narrow ? " narrow" : "")}", () => rcalt.parted(cur, v, h, narrow)); } if (T.Count == 0) continue;
            if (T.Any(q => !q.name.EndsWith("own scope") && q.name != "own scopes")) for (int k = 0; k < 8; k++) foreach (int how in new[] { 4, 3 }) foreach (bool narrow in new[] { false, true }) { int at = k, h = how; offer($"{v} {h}#{at}{(narrow ? " narrow" : "")}", () => rcalt.parted(cur, v, h, narrow, at)); }
            var R = rcbatch.run(new(T.Select((q, i) => ((Val)(long)i, q.t, va, size))), fl); int best = -1; (int, long, int) bk = (p0, n0, 0);
            for (int i = 0; i < T.Count; i++) { if (!R.TryGet((Val)(long)i, out var r) || r is not { ok: true }) continue; int p = placed(r); long n = rcread.dist(r); if (p > p0 || nearer && n > n0) continue; var key = (p, nearer ? n : 0, -T[i].t.Length); if (best < 0 || key.CompareTo(bk) < 0) (best, bk) = (i, key); }
            if (best < 0) continue; cur = T[best].s; log.Add(T[best].name); var rb = R[(long)best]!; (p0, n0) = (placed(rb), rcread.dist(rb));
        }
        return log.Count == 0 ? null : (cur, log);
    }
}
