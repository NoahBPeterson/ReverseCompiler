namespace scripts;

/// <summary>headcen ADDR..: what FgDoHeadMerge 101a8480 moves when the TRUE source is compiled: the instructions of the range, in front of the compare or
/// between compare and jump</summary>
public static class headcen {
    public sealed record Head(bool between, string cmp, string jcc, Lst<string> moved, Lst<string> before);

    public static Lst<Head> heads(string text, Lst<string> flags, string? name) {
        var t = new rctrace.Tracer(); var il = new rcil.IL(t); var o = new Lst<Head>();

        void enter(rctrace.Tracer t, rctrace.Ctx c) {
            string nm;
            try { nm = t.cstr(t.u32(t.u32(il.func()) + 4), 400); } catch (MemoryError) { return; }
            if (nm != name) return;
            long a = c.ecx, jcc = t.arg(c, 0), at = t.arg(c, 2);
            var R = il.read(); var K = enumerate(R).ToDict(q => q.x.p!.Value, q => q.i);
            long last = t.u32(a + 0x38);
            Lst<string> tx(long lo, long hi) => new(il.text(R.Cut(lo, hi)).Select(x => x.SplitBy(";")[0].RStrip()));
            o.Add(new(at == jcc, string.Concat(tx(K[jcc] - 1, K[jcc])).Strip(), string.Concat(tx(K[jcc], K[jcc] + 1)).Strip(),
                tx(K[jcc] + 1, K[last] + 1), tx(max(0, K[jcc] - 6), K[jcc] - 1)));
        }
        t.on("FgDoHeadMerge", enter);
        t.run(text, flags);
        return o;
    }
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            var q = rcprint.truth_cap(a) ?? throw new AttributeError("'NoneType' object has no attribute 'get'");
            print("=====", a, q.name);
            foreach (var h in heads(q.text, q.flags, q.name)) {
                print("  ", h.between ? "between" : "in front", "|", h.cmp, "|", h.jcc);
                foreach (var x in h.moved) print("       ", x);
            }
        }
    }
}
