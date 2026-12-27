namespace scripts;

/// <summary>shape FILE.cpp [flags]: the address shape GetShapeAndOffset 10055b00 writes for every memory access MapPointsAtSets 100541f0 numbers,
/// with the access' set number</summary>
public static class shape {
    sealed record Args(long b, long st, long n, long off, long cnt);

    public static (Lst<string>, Obj) run(string text, Lst<string>? flags = null) {
        var t = new rctrace.Tracer(); var o = new Lst<string>(); bool inside = false;
        Val me(rctrace.Tracer t, rctrace.Ctx c) { inside = true; o.Add("-- function"); return 1; }
        void ml(rctrace.Tracer t, rctrace.Ctx c, Val s) => inside = false;
        Val ge(rctrace.Tracer t, rctrace.Ctx c) => inside ? Val.Of(new Args(c.ecx, c.edx, t.arg(c, 0), t.arg(c, 1), t.arg(c, 2))) : Val.None;
        void gl(rctrace.Tracer t, rctrace.Ctx c, Val s) {
            if (s.As<Args>() is not var (b, st, n, off, cnt)) return;
            long k = t.u8(b + 0xc), op = t.u32(b + 8);
            long sym = k is 1 or 2 ? t.u32(b + 0x24) : 0;
            string name = c.eax != 0 ? string.Concat(range(min(60, t.u32(n))).Select(i => chr(t.u8(st + i)))) : "-";
            o.Add(F("  base kind %d op %x sym %x (+18 %x flags %02x %02x)  -> %d %r off %d parts %d", k, op, sym, sym != 0 ? t.u32(sym + 0x18) : 0, sym != 0 ? t.u8(sym + 9) : 0, sym != 0 ? t.u8(sym + 10) : 0,
                c.eax & 0xff, name, t.i32(off), t.u32(cnt)));
        }
        t.on("MapPointsAtSets", me, ml); t.on("GetShapeAndOffset", ge, gl);
        var r = t.run(text, flags ?? ["/O2"]);
        return (o, r);
    }
    public static void main(Lst<string> argv) {
        var (o, r) = run(read(argv[0]), argv.Count > 1 ? argv[1].SplitBy(",") : ["/O2"]); print("\n".Join(o));
    }
}
