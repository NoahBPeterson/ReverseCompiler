namespace scripts;

/// <summary>outside ADDR.. : the frame offset a refusal 'frame address outside every object' is about, the objects next to it and the
/// instructions that touch its neighbourhood</summary>
public static class outside {
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            var seen = new Dict<long, rclow.Lift>();
            rclow.Lift.look = (L, off) => seen[off] = L;
            try {
                rcread.start(a);
                print(a, "has a text");
                continue;
            }
            catch (Exception e) { print("=====", a, e.Message.Cut(0, 80)); }
            finally { rclow.Lift.look = null; }
            if (seen.Count == 0) continue;
            show(seen.Items.Last().v, seen.Items.Last().k);
        }
    }
    static void show(rclow.Lift L, long off) {
        print(F("  offset %d, frame %d, near objects %s, acc %s, saves %s, params %s",
            off, L.fn.frame, dict(sorted(L.objs.Items).Where(q => abs(q.k - off) < 160)),
            dict(sorted(L.acc.Items, q => q.k).Where(q => abs(q.k - off) < 64).Select(q => (q.k, sorted(q.v)))), sorted(L.saves), L.@params.Select(p => p.Item1).ToLst()));
        long n = 0;
        foreach (var b in L.fn.blocks)
            foreach (var k in range(b.start, b.end))
                foreach (var o in L.ins[k].ops)
                    if (o.k == "m") {
                        long? s = L.soff(o, k);
                        if (s is null && on(o.index) && L.fn.rsp.Get(k) is long sp && o.@base == "rsp") s = sp + o.disp;
                        if (s is long at && abs(at - off) < 40 && n < 14) {
                            n++;
                            print(F("    %s  %s   [%d]", hex(L.ins[k].addr), L.ins[k].text.SplitBy(";")[0].Strip().Cut(0, 60), at));
                        }
                    }
    }
}
