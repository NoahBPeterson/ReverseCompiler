namespace scripts;

/// <summary>placekinds OUT @LIST FOLDER: the texts of FOLDER (ADDR.cpp) against the machine code: every place that was decided in front of the allocator and differs, with what the bytes show there (rcrun.kinds).  For ranking which decisions to read next; no known source is used</summary>
public static class placekinds {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string t = read($"{from}/{a}.cpp"); var A = new rcrun.Against(va, size, t); var r = rcbatch.run([(0L, t, va, size)], game.flags(a))[0L]; if (r.obj is null) { res["err"] = "does not compile"; return res; } if (A.cuts(r.obj, r.name!) is not { } C) { res["err"] = "no answer: " + A.why; return res; }
            var (share, runs) = A.reached(); res["reached"] = Math.Round(share, 3); res["runs"] = (long)runs; res["rows"] = rcread.dist(r); res["kinds"] = Val.Of(new Lst<Val>(C.Select(c => Val.Of(new Lst<Val> { (A.starts(c) ? "" : "(follows) ") + A.kind(c), (long)c.weight, c.at.Count > 0 ? (long)c.at[0] : -1L, c.there.Count > 0 ? (long)c.there[0] : 0L, A.loadwhy(c), A.shown(c), A.operands(c) }))));
        } catch (Exception x) { res["err"] = errname(x) + ": " + x.Message.Cut(0, 200); if (env("PV_STACK") == "1") res["at"] = x.StackTrace; }
        return res;
    }
    public static void main(Lst<string> argv) {
        var A = argv[1].StartsWith("0x") ? [argv[1]] : read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); string from = argv[2]; A = [.. A.Where(a => System.IO.File.Exists(rcpath.in_project($"{from}/{a}.cpp")))]; var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.placekinds.f", A.Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(Val.Of(o));
        Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json")); print(R.Count, "texts");
    }
}
