namespace scripts;
using model;

/// <summary>schedhead ADDR FOLDER [FROM] [N]: N instructions in front of Schedule 100bf7e0, ours (FOLDER/ADDR.cpp) and the known source's, with what the scheduler sees of their operands: symbol, class, flags, alias set.  A test: it shows why two lists that look alike are ordered differently</summary>
public static class schedhead {
    static string leaf(Mem m, Tu o) {
        string s(Sy y) => y.no ? "-" : $"s{y.id}(c{y.cls} z{y.size}+{y.off} {y.b9:x}/{y.ba:x}/{y.bb:x})"; string f = o.fl != 0 ? $" f{o.fl:x}" : "";
        return o.no ? "" : o.kind switch { 1 => ColorWhy.name(o.phys) + ":" + o.size, 2 => $"[{s(o.sym)}]:{o.size}{f}", 3 or 4 => "&" + s(o.sym) + f, 5 or 6 => $"{(o.kind == 5 ? "&" : "")}[{(o.@base.no ? "" : ColorWhy.name(o.@base.phys))}+{o.disp} {(o.msym.no ? "" : s(o.msym))}]:{o.size} set{o.aset}{f}", 7 => "#" + o.val, _ => "k" + o.kind };
    }
    static List<string> list(string text, IEnumerable<string> flags, string name) {
        List<string>? L = null; var t = new rctrace.Tracer(); t.on(0x100bf7e0, (q, c) => { if (L is not null) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return 1; L = [.. m.list().Select(x => !x.instr ? $"-- {x.kind:x} {x.op:x}" : $"{x.op:x} {string.Join(", ", x.dsts().Select(o => leaf(m, o)))} <- {string.Join(", ", x.srcs().Select(o => leaf(m, o)))}")]; return 1; }, (q, c, s) => { }); t.run(text, new Lst<string>(flags), timeout: 60); return L ?? [];
    }
    public static void main(Lst<string> argv) {
        string a = argv[0]; int from = argv.Count > 2 ? int.Parse(argv[2]) : 0, n = argv.Count > 3 ? int.Parse(argv[3]) : 20; if (rctruth.whole(a) is not { } W) { print("no source"); return; }
        foreach (var (who, L) in new[] { ("ours", list(new rcread.Src(read($"{argv[1]}/{a}.cpp")).text(), game.flags(a), "rt_fn")), ("source", list(System.IO.File.ReadAllText(W.file), W.flags + ["/w"], W.name)) }) { print("== " + who); foreach (var l in L.Skip(from).Take(n)) print("  " + l); }
    }
}
