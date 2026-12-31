using model;
namespace scripts;

/// <summary>callsets ADDR text=FILE: which objects of the frame the compiler counts as reachable by each call (the alias sets of the call, asked in front of the register allocator NColor 10066390 and again where the last call may become a jump, LoCheckCallRetToJmp 1016cfe0: with such an object it stays a call)</summary>
public static class callsets {
    public static void main(Lst<string> argv) {
        string a = argv[0], t = read(argv[1][5..]); var tr = new rctrace.Tracer(); rctrace.Tracer? Z = null; bool ours(Mem m) => Z!.cstr(Z.u32(Z.u32(m.func) + 4), 400) == "rt_fn";
        void show(Mem m, string at) {
            print("== " + at); foreach (var c in m.list().Where(x => x.kind == 0xe)) {
                var S = c.srcs().Concat(c.dsts()).Where(o => o.kind == 0xb).SelectMany(o => m.inside(m.u32(o.p + 0x24))).Where(v => v.cls is >= 3 and <= 6).Select(v => $"{v.cls}:{(m.u32(v.p + 4) == 0 ? "?" : Z!.cstr(m.u32(m.u32(v.p + 4) + 4), 40))}").Distinct().ToList();
                print($"line {c.line}: {S.Count} {string.Join(" ", S.Take(12))}");
            }
        }
        tr.on(0x10066390, (q, c) => { Z = q; var m = new Mem(q, c); if (ours(m)) show(m, "NColor"); return 1; }, (q, c, s) => { });
        tr.on(0x1016cba0, (q, c) => { Z = q; var m = new Mem(q, c); if (ours(m)) show(m, "LoFinalTryCallRetToJmp"); return 1; }, (q, c, s) => { });
        tr.run(t, new Lst<string>(game.flags(a)), timeout: 100);
    }
}
