namespace scripts;
using model;
/// <summary>colorder FILE.cpp NAME [NAME ..]: the values of a probe function in the order the register allocator takes them (NColProcessCandidate 10068300, at its first call): priority, first and last instruction, symbol words, whether its address is taken</summary>
public static class colorder {
    public static void main(Lst<string> argv) {
        foreach (string f in argv.Cut(1)) {
            var t = new rctrace.Tracer(); bool done = false;
            t.on(0x10068300, (q, c) => {
                if (done) return 1; var m = new Mem(q, c); if (!q.cstr(q.u32(q.u32(m.func) + 4), 400).Contains(f)) return 1; done = true; print("==", f, "instructions", m.T(0xf67c));
                foreach (var l in Life.all(m)) if (l.seen.Count > 0) print($"  {l.no,3} prio {m.i32(l.p + 0x48),6} {l.first}-{l.last} defs {string.Join(",", l.defs)} uses {string.Join(",", l.uses)} block {Life.block(m, l.first)}-{Life.block(m, l.last)} memory refs {m.u32(l.sym.p + 0x40)} partner {(l.partner == 0 ? "-" : $"{m.u32(l.partner + 0x20):x}")} life fl {l.fl:x} type {l.sym.type:x} sym {l.sym.id:x} +8 {m.u32(l.sym.p + 8):x} +30 {m.u32(l.sym.p + 0x30):x} home {m.u32(l.p + 0x30):x} +24 {m.u32(l.p + 0x24):x}");
                return 1;
            }, (q, c, s) => { });
            t.on(0x10066cc0, (q, c) => q.cstr(q.u32(q.u32(new Mem(q, c).func) + 4), 400).Contains(f) ? (Val)1L : (Val)0L, (q, c, s) => { if ((long)s == 0) return; var m = new Mem(q, c); foreach (var l in Life.all(m)) if (l.seen.Count > 0) print($"    after home search {l.no}: home {m.u32(l.p + 0x30):x} fl {l.fl:x} defs {string.Join(",", l.defs)} first {l.first}"); });
            t.on(0x10068680, (q, c) => q.cstr(q.u32(q.u32(new Mem(q, c).func) + 4), 400).Contains(f) ? (Val)1L : (Val)0L, (q, c, s) => { if ((long)s == 0) return; var m = new Mem(q, c); foreach (var l in Life.all(m)) if (l.seen.Count > 0) foreach (var r in NColBuildInfo.chain(m, l.p + 8).Select(y => new Region(m, y))) print($"    regions of {l.no}: {r.text()}"); });
            t.run(read(argv[0]), new Lst<string>(rcil0.DEFAULT_FLAGS), timeout: 60); if (!done) print("not met", f);
        }
    }
}
