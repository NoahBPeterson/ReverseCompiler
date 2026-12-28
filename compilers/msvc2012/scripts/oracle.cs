namespace scripts;

/// <summary>oracle LIST.json OUT [SECS [PROCS]]: the search of the reader on known functions, guided by the true list in front of the register allocator (rcoracle). A test of the search: what it cannot reach has no step</summary>
public static class oracle {
    public static object? f(Val q) {
        string a = (string)q[0]; double secs = float64((string)q[1]); var res = new Obj([("addr", a)]);
        try {
            long va = int64(a, 16), size = game.functions().First(f => f.va == va).size; res["size"] = size; var flags = game.flags(a); string t = rcread.start(a);
            if ((q.IsTup ? q.As<Tup>()!.Count : q.As<Lst<Val>>() is { } ql ? ql.Count : 0) > 2) { t = (string)q[2]; if (!rcoracle.towards(a, (string)q[3])) { res["err"] = "no list"; return res; } }
            else if (!rcoracle.begin(a)) { res["err"] = "no true list"; return res; }
            double t0 = time(); var lg = new Lst<(long, long, Lst<string>)>(); var (rows, s, n) = rcread.search(new Src(t), va, size, flags, secs: secs, rounds: 60, log: lg);
            var (want, have) = rcoracle.both(s.text()); res["rows"] = rows; res["dist"] = rcoracle.dist(s.text()); res["first"] = rcoracle.dist(new Src(t).text()); res["n"] = n; res["sec"] = time() - t0; res["true"] = Val.Of(new Lst<object?>(want)); res["mine"] = Val.Of(new Lst<object?>(have));
            res["steps"] = Val.Of(new Lst<object?>(s.log ?? [])); res["text"] = s.text();
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); if (env("PV_STACK") is { Length: > 0 }) print(e.ToString()); } finally { rcoracle.on = rcoracle.bridge = false; rcbatch.compiler = null; rcbatch.named = null; }
        return res;
    }
    public static void main(Lst<string> argv) {
        if (argv[0].EndsWith("bridge.json")) {                    // [{addr, from: exact text, to: another text}, ..]: from the one towards the other, over exact texts only
            using var w2 = writer(rcpath.in_project($"runs/low/{argv[1]}.jsonl"), more: true, crlf: false); string s2 = argv.Count > 2 ? argv[2] : "120";
            foreach (var z in Pool.map("scripts.oracle.f", Json.load(argv[0]).As<Lst<Val>>()!.Select(b => (object?)new Tup(b.As<Obj>()!.Str("addr"), s2, b.As<Obj>()!.Str("from"), b.As<Obj>()!.Str("to"))), argv.Count > 3 ? int64(argv[3]) : 2)) { var r = z.As<Obj>()!; w2.WriteLine(Json.dumps(r)); w2.Flush(); print($"{r.Str("addr")} {r.Get("size")} distance {r.Get("first")} -> {r.Get("dist")}, rows {r.Get("rows")}, {r.Get("n")} texts, {r.Get("sec")} s {r.Get("err")}"); }
            return;
        }
        var A = argv[0].StartsWith("0x") ? argv[0].Split(',').ToLst() : new Lst<string>(Json.load(argv[0]).As<Lst<Val>>()!.Select(a => (string)a)); string secs = argv.Count > 2 ? argv[2] : "120"; using var w = writer(rcpath.in_project($"runs/low/{argv[1]}.jsonl"), more: true, crlf: false);
        foreach (var z in Pool.map("scripts.oracle.f", A.Select(a => (object?)new Tup(a, secs)), argv.Count > 3 ? int64(argv[3]) : 2)) {
            var r = z.As<Obj>()!; w.WriteLine(Json.dumps(r)); w.Flush(); print($"{r.Str("addr")} {r.Get("size")} distance {r.Get("first")} -> {r.Get("dist")}, rows {r.Get("rows")}, {r.Get("n")} texts, {r.Get("sec")} s {r.Get("err")}");
        }
    }
}
