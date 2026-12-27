namespace scripts;

/// <summary>whereop OP ADDR.. : statements of the lifted form that still hold a node of this kind, with the instruction they come from</summary>
public static class whereop {
    public static void main(Lst<string> argv) {
        foreach (var a in argv.Cut(1)) {
            rclow.Lift L;
            try { L = new rclow.Lift(a, new Obj()); }
            catch (Exception e) { print(a, errname(e), e.Message.Cut(null, 100)); continue; }
            long n = 0;
            foreach (var i in L.order)
                foreach (var s in L.B[i].S)
                    if (s.nodes().Any(q => q.op == argv[0])) {
                        n += 1;
                        if (n < 6) print(a, $"B{i}", repr(s).Cut(null, 170), "|", s.k < L.ins.Count ? L.ins[s.k].text.SplitBy(";")[0].Strip().Cut(null, 60) : "");
                    }
            print(a, n, "statements");
        }
    }
}
