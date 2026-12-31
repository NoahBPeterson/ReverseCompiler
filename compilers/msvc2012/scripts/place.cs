namespace scripts;

/// <summary>place OUT @LIST SECONDS [FOLDER] [more=SECONDS for level 2]: the first texts (or the ones of FOLDER, ADDR.cpp) through level 1, place by place (rcplace); SECONDS below 0: only the text it begins with; SECONDS 0: only level 2, judged by the register allocator (rcplace.registers); the texts it ends with go to runs/low/pl_OUT, one line per function to runs/low/OUT.jsonl as soon as it is done.  From the bytes alone</summary>
public static class place {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[2], to = (string)H[3]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size_of(a) ?? game.functions().FirstOrDefault(z => z.va == va).size; var res = new Obj([("addr", a), ("size", size)]);
        try {
            if ((long)H[1] == 0) { var s0 = new rcread.Src(read($"{from}/{a}.cpp")); var f0 = game.flags(a); long was = rcread.dist(rcbatch.run([(0L, s0.text(), va, size)], f0)[0L]!); var (u, z, l) = rcplace.registers(s0, va, size, f0, (double)(long)H[4]); res["rows"] = was; res["after"] = z.rows; res["left"] = (long)z.all; res["log"] = Val.Of(new Lst<Val>(l.Select(x => (Val)x))); res["kinds"] = l[^1]; System.IO.File.WriteAllText($"{to}/{a}.cpp", u.text()); return res; }
            var fl = game.flags(a); string t = from == "" ? rcplace.begin(a, va, size, fl) : read($"{from}/{a}.cpp"); if ((long)H[1] < 0) { System.IO.File.WriteAllText($"{to}/{a}.cpp", new rcread.Src(t).text()); return res; } var (s, b, e, log, n) = rcplace.solve(new rcread.Src(t), va, size, fl, (double)(long)H[1], (double)(long)H[4]); res["n"] = (long)n; if (b is null || e is null) { res["err"] = "text"; return res; }
            res["rows"] = b.rows; res["after"] = e.rows; res["places"] = (long)b.all; res["left"] = (long)e.all; res["log"] = Val.Of(new Lst<Val>(log.Select(x => (Val)x))); res["kinds"] = string.Join(" ", e.cuts.GroupBy(c => c.Key[0]).Select(g => $"{g.Key}{g.Sum(c => c.Value)}")); System.IO.File.WriteAllText($"{to}/{a}.cpp", s.text());
        } catch (Exception x) { res["err"] = errname(x) + ": " + x.Message.Cut(0, 200); if (env("PV_STACK") == "1") res["at"] = x.StackTrace; }
        return res;
    }
    public static void main(Lst<string> argv) {
        var A = argv[1].StartsWith("0x") ? [argv[1]] : read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); long more = argv.FirstOrDefault(x => x.StartsWith("more=")) is { } mo ? int64(mo[5..]) : 0; argv = argv.Where(x => !x.StartsWith("more=")).ToLst(); string from = argv.Count > 3 ? System.IO.Path.GetFullPath(argv[3]) : "", to = rcpath.in_project($"runs/low/pl_{argv[0]}"); System.IO.Directory.CreateDirectory(to); var R = new Lst<Val>(); if (A.Count == 1) { print(Json.dumps(((Obj)f(Val.Of(new Lst<Val> { A[0], int64(argv[2]), from, to, more }))!)).Cut(0, 1500)); return; }
        foreach (var z in Pool.map("scripts.place.f", A.Select(a => (object?)new Lst<Val> { a, int64(argv[2]), from, to, more }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(Val.Of(o)); System.IO.File.AppendAllText(rcpath.in_project($"runs/low/{argv[0]}.jsonl"), Json.dumps(Val.Of(o)) + "\n"); print($"{o["addr"]} {o.Get("size")} B, places {o.Get("places")} -> {o.Get("left")} ({o.Get("kinds")}), rows {o.Get("rows")} -> {o.Get("after")}, {o.Get("n")} texts {o.Get("err")}"); }
        Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json"));
    }
}
