namespace scripts;
using model;

/// <summary>frames OUT @LIST FOLDER (FOLDER "-": only the cells and the layouts the reader finds, nothing is compiled): what stands in the stack frame in front of StackPack::StackPacking 10091a70, of our text and of the known source: objects (in memory already in front of NColor 10066390) and values the allocator put on the stack, each with its size and number of places; and the size of the whole frame.  A test set: it says which kind of difference makes the frames differ</summary>
public static class frames {
    static IEnumerable<(Sy s, bool address)> held(Mem m) {
        IEnumerable<(Sy, bool)> of(Tu x) { foreach (var o in x.srcs().Concat(x.dsts())) { if (o.kind is 2 or 3 && !o.sym.no) yield return (o.sym.@base, o.kind == 3); else if (o.kind is 5 or 6 && !o.msym.no) yield return (o.msym.@base, false); } }
        foreach (var x in m.list()) if (x.instr) foreach (var z in of(x)) if (z.Item1.cls is 3 or 4) yield return z;
    }
    public sealed class Seen { public Dictionary<long, (long size, long align, int places, bool address, bool spill, long cls)> E = []; public Dictionary<long, long> at = []; public long area = -1, before = -1; public bool aligned; }
    internal static Seen? of(string text, IEnumerable<string> flags, string name) {
        var S = new Seen(); HashSet<long>? early = null; bool done = false; var t = new rctrace.Tracer();
        bool mine(rctrace.Tracer q, Mem m) => q.cstr(q.u32(q.u32(m.func) + 4), 400) == name;
        t.on(0x10066390, (q, c) => { if (early is not null) return 1; var m = new Mem(q, c); if (mine(q, m)) early = [.. held(m).Select(z => z.s.p)]; return 1; }, (q, c, s) => { });
        t.on(0x10091a70, (q, c) => { if (done) return 1; var m = new Mem(q, c); if (!mine(q, m)) return 1; done = true; S.before = m.T(0xdd14); S.aligned = (m.u8(m.func + 0x5c) & 1) != 0; foreach (var (s, a) in held(m)) { S.E.TryGetValue(s.p, out var e); S.E[s.p] = (s.size, s.align, e.places + 1, e.address || a, early is not null && !early.Contains(s.p), s.cls); } return 1; }, (q, c, s) => { });
        t.on(0x1006c4c0, (q, c) => { if (!done || S.area >= 0) return 1; var m = new Mem(q, c); if (!mine(q, m)) return 1; S.area = m.T(0xdd14); foreach (long v in S.E.Keys) { var y = m.sy(v); long f = y.cls == 3 ? 0 : m.u32(v + 4); S.at[v] = y.cls == 3 || f == 0 ? m.i32(v + 0x2c) : m.i32(f + 0x18); } return 1; }, (q, c, s) => { });
        t.run(text, new Lst<string>(flags), timeout: 60); return done ? S : null;
    }
    static Obj pack(Seen S) => new([("area", S.area), ("before", S.before), ("aligned", S.aligned), ("held", Val.Of(new Lst<Val>(S.E.OrderByDescending(e => e.Value.size).Select(p => (p.Value, at: S.at.GetValueOrDefault(p.Key, -1))).Select(p => (Val)$"{(p.Value.spill ? "spill" : p.Value.address ? "object" : "value")} {p.Value.size} {p.Value.align} {p.Value.places} {p.Value.cls} {p.at}"))))]);
    /// <summary>FR_TRUE=NAME: a result of this command with the true frames; is the true cut one the reader could find at all?</summary>
    static readonly Lazy<Dictionary<string, Obj>> TRUE = new(() => env("FR_TRUE") is { Length: > 0 } p ? Json.loads(read(rcpath.in_project($"runs/low/{p}.json"))).As<Lst<Val>>()!.Select(o => o.As<Obj>()!).Where(o => o.Has("true")).ToDictionary(o => o.Str("addr")) : []);
    static void possible(string a, Obj res, long area, Lst<rcframe.Cell> C, Dict<long, long> said, Func<long, long, (long, long)> most) {
        if (!TRUE.Value.TryGetValue(a, out var o)) return; var S = o["true"].As<Obj>()!["held"].As<Lst<Val>>()!.Select(h => ((string)h).Split(' ')).Select(h => (at: long.Parse(h[5]), size: long.Parse(h[1]))).Where(h => h.at >= 0 && h.at < area).Distinct().OrderBy(h => h.at).ThenByDescending(h => h.size).ToList(); var L = new List<(long at, long size)>(); long end = -1; foreach (var h in S) if (h.at >= end) { L.Add(h); end = h.at + h.size; }
        long inside(long off) => L.FindIndex(h => h.at <= off && off < h.at + h.size); var B = new Dict<long, bool>(); for (int i = 1; i < C.Count; i++) B[C[i].off] = inside(C[i].off) != inside(C[i - 1].off) || inside(C[i].off) < 0;
        var F = rcframe.fit(area, C, said, best: 1, most: most, border: B); res["possible"] = F.Count > 0 ? F[0].Item1 : -1; res["lone"] = C.Count(c => inside(c.off) < 0);
    }
    /// <summary>the cells of the local area and the layouts the reader finds for them</summary>
    static void cut(string a, Obj res) {
        try { var L = new rclow.Lift(a, new Obj()); var (floor, area, C) = rcframe.cells(L); res["farea"] = area; res["cells"] = Val.Of(new Lst<Val>(C.Select(c => (Val)$"{c.off}:{c.w}x{c.n}{(c.esc ? "&" : "")}"))); var F = rcframe.fit(area, C, dict(L.said.Items.Where(t => t.k < 0).Select(t => (t.k - floor, t.v))), best: 60, most: L.most(C)); possible(a, res, area, C, dict(L.said.Items.Where(t => t.k < 0).Select(t => (t.k - floor, t.v))), L.most(C)); res["fit"] = Val.Of(new Lst<Val>(F.Select(z => (Val)(z.Item1.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + string.Join(" ", z.Item2.Select(o => $"{o.Item3}:{o.Item4}")))))); } catch (Exception e) { res["fiterr"] = errname(e); }
    }
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            if (from == "-") { cut(a, res); return res; }
            if (rctruth.whole(a) is not { } W) { res["err"] = "no source"; return res; } string text = new rcread.Src(read($"{from}/{a}.cpp")).text(); var fl = game.flags(a); long va = Convert.ToInt64(a[2..], 16); var r = rccmp.compile_and_compare(text, fl, va, game.functions().First(z => z.va == va).size, "rt_fn");
            if (r.ok != true) { res["err"] = "text"; return res; } long sub(IEnumerable<rccmp.GI> L) => L.FirstOrDefault(g => g.mn == "sub" && g.ops.StartsWith("rsp, ")) is { mn: not null } g ? Convert.ToInt64(g.ops[5..].Replace("0x", ""), g.ops.Contains("0x") ? 16 : 10) : 0;
            res["rows"] = r.diff.Count; res["osub"] = sub(r.O!); res["gsub"] = sub(r.G!); res["opush"] = r.O!.Count(g => g.mn == "push"); res["gpush"] = r.G!.Count(g => g.mn == "push");
            cut(a, res);
            if (of(text, fl, "rt_fn") is not { } O) { res["err"] = "no frame of ours"; return res; } if (of(System.IO.File.ReadAllText(W.file), W.flags + ["/w"], W.name) is not { } T) { res["err"] = "no true frame"; return res; } res["ours"] = Val.Of(pack(O)); res["true"] = Val.Of(pack(T));
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).Distinct().ToList(); string from = argv[2] == "-" ? "-" : System.IO.Path.GetFullPath(argv[2]); var R = new Lst<Val>();
        foreach (var z in Pool.map("scripts.frames.f", A.Where(a => from == "-" || System.IO.File.Exists($"{from}/{a}.cpp")).Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(Val.Of(o));
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(R)); foreach (var g in R.Select(o => o.As<Obj>()!).GroupBy(o => o.Has("err") ? o.Str("err").Cut(0, 60) : "both frames").OrderByDescending(g => g.Count())) print($"{g.Count(),4} {g.Key}");
    }
}
