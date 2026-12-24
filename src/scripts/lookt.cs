namespace scripts;

/// <summary>lookt ADDR..: game instructions, the first text, and our instructions, short</summary>
public static class lookt {
    public static void main(Lst<string> argv) {
        var im = rcpe.image();
        foreach (var a in argv) {
            long va = int64(a, 16), z = rctruth.size_of(a) ?? throw new TypeError("the size of " + a + " is not known"); string t;
            print("=====", a, z, " ; ".Join(rccmp.MD.disasm(im.read(va, z), va).Select(x => $"{x.mnemonic} {x.op_str}")).Cut(0, 420));
            try { t = rcread.start(a); } catch (Exception e) { print("   no text:", errname(e), e.Message.Cut(0, 150)); continue; }
            long i = t.Find("rt_fn("); i = t.RFind("\n", 0, i) + 1;
            print("\n".Join(t.Cut(i).SplitBy("\n").Where(x => on(x.Strip())).Select(x => "   " + x.Cut(0, 180))).Cut(0, 900));
            var r = rcbatch.run([(a, t, va, z)], game.flags(a))[a];
            print("   ->", new Obj { { "ok", r.ok is bool ok ? ok : Val.None }, { "rows", r.ok == true ? r.rows : Val.None }, { "err", r.err } }, " ; ".Join((r.O ?? []).Select(g => $"{g.mn} {g.ops}")).Cut(0, 300));
        }
    }
}
