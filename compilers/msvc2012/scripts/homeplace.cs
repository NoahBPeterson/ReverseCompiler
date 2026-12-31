using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>homeplace OUT @LIST FOLDER: TEST SET.  The step "a frame variable is read from its place" (rcalt.homed; CmdInsertExit 10186800) alone at every place of every text: does the list in front of the register allocator come nearer to the one of the known source?
/// With the statement, the definitions of the value and how many of its readers stay, so that right and wrong places can be told apart</summary>
public static class homeplace {
    static readonly Rx AT = re.compile(@"^(v\d+(?:\.\w+)*) = ((?:\(\w+\))*)([av]\d+);$");
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); string t = s.text(); var fl = game.flags(a); if (rctruth.whole(a) is not { } W || silent.truth(W) is not { } B || silent.far(t, fl, B) is not { } d0) { res["err"] = "no list"; return res; } var O = new Lst<Val>();
            foreach (var x in s.body.Where(x => AT.match(x) is not null).Distinct()) {
                var m = AT.match(x)!; string S = m.g(1), v = m.g(3); if (rcalt.homed(s, false, S) is not { } o || o.text() == t || silent.far(o.text(), fl, B) is not { } d1) continue; var w = new Rx($@"\b{v}\b"); int i = s.body.FindIndex(y => y == x);
                var defs = s.body.Select((y, k) => (y, k)).Where(q => q.y.StartsWith(v + " = ")).ToList(); int left = o.body.Count(y => w.Has(y)) - o.body.Count(y => y.StartsWith(v + " = ")), near = defs.Count == 1 ? i - defs[0].k : -1;
                O.Add(Val.Of(new Lst<Val> { x, d1 - d0, left, near, defs.Count, defs.Count > 0 ? defs[0].y.Cut(0, 120) : "", s.body.Count(y => y.StartsWith(S + " = ")), s.body.Count(y => w.Has(y)) }));
            }
            res["d"] = d0; res["places"] = Val.Of(O);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).Distinct().ToList(); string from = System.IO.Path.GetFullPath(argv[2]); var R = Pool.map("scripts.homeplace.f", A.Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs).Select(z => z.As<Obj>()!).ToList();
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o))))); var P = R.Where(o => o.Has("places")).SelectMany(o => o["places"].As<Lst<Val>>()!).ToList(); print($"{R.Count} texts, {P.Count} places: nearer {P.Count(p => (long)p[1] < 0)}, same {P.Count(p => (long)p[1] == 0)}, further {P.Count(p => (long)p[1] > 0)}");
    }
}
