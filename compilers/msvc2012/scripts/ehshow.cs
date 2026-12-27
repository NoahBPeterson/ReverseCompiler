namespace scripts;

/// <summary>ehshow ADDR..: bytes of the function, exception tables, pieces, first text</summary>
public static class ehshow {
    public static void main(Lst<string> argv) {
        var im = rcpe.image();
        foreach (var a in argv) {
            long va = int64(a, 16), size = rctruth.size_of(a)!.Value; var i = rceh.info(va);
            print("=====", a, size, "B");
            var ip = i is null ? new Dict<long, long>() : dict(i.ip);
            foreach (var r in rccmp.MD.disasm(im.read(va, size), va)) {
                if (ip.Has(r.address)) print("        -- state", ip[r.address]);
                print(F("  %x  %s %s", r.address, r.mnemonic, r.op_str.Replace(" ptr", "")));
            }
            if (i is not null) {
                print("  states", i.states.Select(s => (s.to, hex(s.act))).ToLst(), "tries", i.tries, "help", i.help, "prolog", i.prolog);
                foreach (var (k, (_, act)) in enumerate(i.states))
                    if (act != 0) {
                        var f = rceh.funclet(act); print("  piece", k, hex(act), (f.Item1, f.Item2, f.Item3)); print("     ", "; ".Join(f.Item4.Select(x => str(x).Words(1)[-1])).Cut(null, 330));
                    }
            }
            try { print(rcread.start(a).SplitBy("rt_fn(", 1)[1].Cut(null, 1500)); }
            catch (Exception e) { print(errname(e), e.Message); }
        }
    }
}
