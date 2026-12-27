namespace scripts;

/// <summary>frobj ADDR.. : the frame of a function as the lifter sees it: parameters (size, is one read as a plain operand on every way), objects and cells with their place (h0.. home cells, else relative
/// to the entry), size, accesses; the text</summary>
public static class frobj {
    public static string place(long e) => 8 <= e && e < 40 ? "h" + fdiv(e - 8, 8) + (mod(e, 8) != 0 ? "+" + mod(e, 8) : "") : str(e);
    public static void main(Lst<string> argv) {
        bool text = !argv.Contains("-t");
        foreach (var a in argv.Where(x => x[0] != '-')) {
            var L = new rclow.Lift(a, new Obj());
            print("==", a, "frame", L.fn.frame, "params", " ".Join(L.pweb.Cut(0, 8).Select((w, i) => $"{L.size.Get(w, 0)}{(L.plainly(w) ? "!" : "")}")), "homed", " ".Join(L.homed.Select(place)), "saves", " ".Join(sorted(L.saves).Select(place)));
            var (floor, area, C) = rcframe.cells(L);
            foreach (var (e, z) in sorted(L.objs.Items)) print("   object", place(e), "size", z, L.said.Has(e) ? "said" : "", "accesses", " ".Join(sorted(L.acc.Items).Where(q => e <= q.k && q.k < e + z).Select(q => $"{q.k - e}:{string.Join("/", q.v)}")), "floor", e - floor, L.hsz.Has(e) ? "-> " + L.hsz[e] : "");
            print("   cells", " ".Join(sorted(L.slots).Select(e => place(e) + ":" + string.Join("/", L.acc.Get(e, [])))));
            if (text) { string t = rcread.start(a); print(t.Cut(t.RIndex("\n", 0, t.Index("rt_fn(")) + 1)); }
        }
    }
}
