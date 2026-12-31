using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>listgap OUT @LIST FOLDER: TEST SET, ranking only.  The list in front of the register allocator (NColor 10066390) of every text of a folder (ADDR.cpp) and of the known source: which kinds of tuples one side has more often.  Counts also what the finished code does not show: addresses that are folded
/// into their readers, copies that are joined, blocks that fall together.  PL_AT=ADDRESS takes the lists in front of another routine.  Result {addr, size, olist, tlist}</summary>
public static class listgap {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            if (rctruth.whole(a) is not { } W) { res["err"] = "no source"; return res; } if (prelist.list(new rcread.Src(read($"{from}/{a}.cpp")).text(), game.flags(a), "rt_fn") is not { } O) { res["err"] = "no list of ours"; return res; } var ol = prelist.at;
            if (prelist.list(System.IO.File.ReadAllText(W.file), W.flags + ["/w"], W.name) is not { } T) { res["err"] = "no true list"; return res; } res["oline"] = Val.Of(new Lst<Val>(ol!.Select(x => (Val)x))); res["tline"] = Val.Of(new Lst<Val>(prelist.at!.Select(x => (Val)x))); res["file"] = W.file; res["name"] = W.name; res["rows"] = 0L; res["olist"] = Val.Of(new Lst<Val>(O.Select(l => (Val)l))); res["tlist"] = Val.Of(new Lst<Val>(T.Select(l => (Val)l)));
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).Distinct().ToList(); string from = System.IO.Path.GetFullPath(argv[2]); var R = new Lst<Val>();
        foreach (var z in Pool.map("scripts.listgap.f", A.Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(Val.Of(o));
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(R)); foreach (var g in R.Select(o => o.As<Obj>()!).GroupBy(o => o.Has("err") ? o.Str("err").Cut(0, 60) : "both lists").OrderByDescending(g => g.Count())) print($"{g.Count(),4} {g.Key}");
    }
}
