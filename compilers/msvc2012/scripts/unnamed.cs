namespace scripts;
using model;

/// <summary>unnamed OUT PROJECT:ADDR|PROJECT@FILE ..: which local variables of the known sources have a name when the optimizer starts (GlobalOptimize 1009c270), and what else is to be seen of them there.  The compiler asks for the name (front-end
/// record +4) when it passes values on (GoptCanCopyValue 1010f280, GoptCopyPropagation 1005aca0), numbers places (alias pass) and removes stores.  Variables without a name come from the inliner (parameters that are not replaced, results: newname 100a5c30)
/// and from the front end's own temporaries (do_allotemp 10116630).  runs/low/OUT.json: [[project:address, size, [variable ..], error] ..]</summary>
public static class unnamed {
    static List<Obj> look(Mem m) {
        var X = m.list().Where(x => x.instr).ToList(); var L = new Dictionary<long, Obj>(); var block = new Dictionary<long, int>(); int b = 0, i = 0;
        foreach (var x in m.list()) { if (x.kind is 0x1a or 0x11) b++; if (x.instr) block[x.p] = b; }
        Obj? of(Sy s) { var v = s.@base; if (v.cls != 4) return null; long f = m.u32(v.p + 4); if (f == 0) return null; if (!L.TryGetValue(v.p, out var o)) { L[v.p] = o = new Obj(); o["name"] = m.u32(f + 4) != 0 ? 1L : 0L; o["size"] = v.size; o["type"] = v.type; o["set"] = 0L; o["read"] = 0L; o["address"] = 0L; o["how"] = ""; o["blocks"] = 0L; o["at"] = -1L; o["last"] = -1L; o["uses"] = ""; o["part"] = 0L; } return o; }
        void add(Obj o, string k) => o[k] = (long)o[k] + 1;
        foreach (var x in X) {
            foreach (var a in x.srcs()) {
                IEnumerable<Tu> leaves = a.kind is 5 or 6 ? new[] { a.@base, a.index }.Where(z => !z.no) : [a];
                foreach (var z in leaves) if (z.kind is 1 or 2 or 3 && of(z.sym) is { } o) { if (z.kind == 3) { add(o, "address"); continue; } if ((long)o["read"] < 12) o["uses"] = (string)o["uses"] + (a.kind is 5 or 6 ? "*" : x.op == 0x510 ? "=" : x.op == 0x550 ? "r" : x.kind == 0xe || x.op == 0x50d ? "a" : ".") ; add(o, "read"); if (block[x.p] != (long)o["at"]) add(o, "blocks"); o["last"] = (long)i; if (z.sym != z.sym.@base) o["part"] = 1L; }
            }
            foreach (var d in x.dsts()) {
                if (d.kind is 5 or 6) foreach (var z in new[] { d.@base, d.index }.Where(z => !z.no)) if (z.kind is 1 or 2 && of(z.sym) is { } o2) { o2["uses"] = (string)o2["uses"] + "w"; add(o2, "read"); if (block[x.p] != (long)o2["at"]) add(o2, "blocks"); }
                if (d.kind is 1 or 2 && of(d.sym) is { } o) {
                    add(o, "set"); o["at"] = (long)block[x.p]; if (d.sym != d.sym.@base) o["part"] = 1L;
                    string leaf(Tu s) => s.no ? "none" : s.kind switch { 7 or 8 => "constant", 3 => s.sym.cls is 7 or 8 ? "address of a global" : "address of a local", 5 or 6 => "memory", 1 or 2 when s.sym.@base.cls == 3 && !s.def.no => s.def.kind == 0xe ? "call" : s.def.op == 0x512 ? "memory" : $"op {s.def.op:x}", 1 or 2 => s.sym.@base.cls switch { 4 => "local", 5 => "parameter", 7 or 8 => "global", _ => "other " + s.sym.@base.cls }, _ => "kind " + s.kind.ToString("x") };
                    string h = x.op == 0x510 ? leaf(x.src) : x.kind == 0xe ? "call" : $"op {x.op:x}"; if (!((string)o["how"]).Split('|').Contains(h) && ((string)o["how"]).Length < 60) o["how"] = (string)o["how"] == "" ? h : (string)o["how"] + "|" + h;
                }
            }
            i++;
        }
        return [.. L.Values];
    }
    public static object? f(Val q) {
        string p = (string)q[0]; long a = int64((string)q[1], 16); string at = p + ":" + hex(a); levels.turn(p); long z = levels.size(p, a);
        try {
            var t = levels.truths(p, [(Val)a])[a]; if (t.first is null || t.rows != 0) return new Tup(at, z, Val.None, "no list"); List<Obj>? got = null; string e = ""; var tr = new rctrace.Tracer();
            tr.on(0x1009c270, (k, c) => { var m = new Mem(k, c); if (got is not null || k.cstr(k.u32(k.u32(m.func) + 4), 400) != t.name) return 1; try { got = look(m); } catch (Exception x) { e = errname(x) + " " + x.Message.Cut(0, 120); got = []; } return 1; }, (k, c, s) => { });
            tr.run(t.text!, t.flags! + ["/w"], timeout: 40); return got is null || e != "" ? new Tup(at, z, Val.None, "source: " + e) : new Tup(at, z, Val.Of(new Lst<Val>(got.Select(o => Val.Of(o)))), "");
        } catch (Exception e) { return new Tup(at, z, Val.None, errname(e) + " " + e.Message.Cut(0, 160)); }
    }
    public static void main(Lst<string> argv) {
        var W = new List<object?>(); foreach (string x in argv.Cut(1)) if (x.Contains('@')) { var p = x.SplitBy("@", 1); foreach (string l in System.IO.File.ReadLines(p[1])) if (l.Trim() != "") W.Add(new Tup(p[0], l.Trim().Split()[0])); } else { var p = x.SplitBy(":"); W.Add(new Tup(p[0], p[1])); }
        heavy.turn(); double t0 = time(); var R = Pool.map("scripts.unnamed.f", W, game.procs, 90).ToLst(); Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json")); print($"{R.Count} functions, {R.Count(r => r.As<Lst<Val>>() is { Count: > 2 } l && !l[2].IsNone)} with a list, {time() - t0:0} s");
    }
}
