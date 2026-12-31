namespace scripts;

/// <summary>passwhy OUT SPECS.json @LIST FOLDER [MAX]: which routine of the compiler makes the wrong places of our texts.  Every text of FOLDER is compiled again with one routine switched off (SPECS as for `ablate`: NAME:VA=HEX+..);
/// where a cause (rcrun.cuts, starts) is gone, that routine made it on our side, and what stands in its conditions tells which source form would have kept it from doing so.  Only texts with 1 to MAX causes (default 8).  A test: it ranks what to read next, nothing of it is used by the reader</summary>
public static class passwhy {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; var W = H[2].As<Lst<Val>>()!; long max = (long)H[3], va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string t = read($"{from}/{a}.cpp"); var fl = game.flags(a); var A = new rcrun.Against(va, size, t);
            (Dictionary<string, string>, long, byte[])? count(string spec, byte[]? same) {
                var e = new Lst<(long, Bytes)>(spec.Split('+', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).Select(x => (int64(x[0], 16), Bytes.FromHex(x[1]))));
                var r = rccl.compile_text(t, fl, extra: e.Count == 0 ? null : e, want_obj: true, timeout: e.Count == 0 ? 60 : 10); if (r.rc != 0 || r.obj is null) return null;
                var o = new rccoff.Obj(r.obj); if (o.func("rt_fn") is not var (s, at)) return null; var code = s.data.b.AsSpan((int)at).ToArray(); if (same is not null && code.AsSpan().SequenceEqual(same)) return (new(), -1, code);
                if (A.cuts(o, "rt_fn") is not { } C) return null; var K = new Dictionary<string, string>(); long w = 0;
                foreach (var c in C) { w += c.weight; if (!A.starts(c)) continue; string k = c.there.Count > 0 ? "T" + c.there[0] + (c.what == "t" ? "" : c.what) : "O" + A.shown(c), q = k; for (int i = 2; K.ContainsKey(q); i++) q = k + "#" + i; K[q] = A.kind(c) + " | " + A.shown(c); }
                return (K, w, code);
            }
            if (count("", null) is not var (B, w0, code0)) { res["err"] = "text gives no answer: " + A.why; return res; }
            res["causes"] = B.Count; res["places"] = w0; if (B.Count == 0 || B.Count > max) return res;
            var by = new Obj(); foreach (var x in W) {
                string w = (string)x, n = w.Split(':')[0]; if (w.Length == n.Length + 1) continue;
                try { if (count(w[(n.Length + 1)..], code0) is not var (K, p, _) || p < 0) continue; var gone = B.Keys.Where(k => !K.ContainsKey(k)).ToList(); if (gone.Count == 0) continue; by[n] = Val.Of(new Obj([("causes", K.Count), ("places", p), ("gone", Val.Of(new Lst<Val>(gone.Select(k => Val.Of(B[k])))))])); } catch (Exception) { }
            }
            res["by"] = Val.Of(by);
        } catch (Exception x) { res["err"] = errname(x) + ": " + x.Message.Cut(0, 200); if (env("PV_STACK") == "1") res["at"] = x.StackTrace; }
        return res;
    }
    public static void main(Lst<string> argv) {
        var W = Json.load(rcpath.in_project(argv[1])).As<Lst<Val>>()!; string from = argv[3]; long max = argv.Count > 4 ? int64(argv[4]) : 8;
        var A = argv[2].StartsWith("0x") ? [argv[2]] : read(argv[2].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); A = [.. A.Where(a => System.IO.File.Exists(rcpath.in_project($"{from}/{a}.cpp")))];
        var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.passwhy.f", A.Select(a => (object?)new Lst<Val> { a, from, Val.Of(W), max }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(Val.Of(o)); if (o.TryGet("by", out var y)) print(o["addr"], o["size"], "B, causes", o["causes"], "routines", y.As<Obj>()!.Count); Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json")); }
        print(R.Count, "texts");
    }
}
