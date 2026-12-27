namespace scripts;

/// <summary>hk FILE.cpp|0xADDR FUNCTION|- ROUTINE|0xVA[,ROUTINE..] [EXPR ..] [f=FLAG,FLAG]: every call of the compiler's routines while FUNCTION is compiled: the values of the expressions at the
/// entry and eax at the way out (al for a byte).  EXPR = register (ecx edx eax ebx esi edi ebp a0 a1 ..) and offsets in hex that are read one after the other: ecx.34.30.24.18, last part with :b :w :s
/// for a byte, 2 bytes, a text.  0xVA: a place inside a routine, no way out.  0xADDR as the file: the true source of a function of the game</summary>
public static class hk {
    public static void main(Lst<string> argv) {
        string text; Lst<string> flags = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"]; string want = argv[1];
        if (argv[0].StartsWith("0x")) { var c = rcprint.truth_cap(argv[0])!; text = c.text; flags = c.flags; if (want == "+") want = c.name!; } else text = read(argv[0]);
        foreach (var x in argv.Cut(3).Where(x => x.StartsWith("f="))) flags = x.Cut(2).SplitBy(",");
        var E = new Lst<string>(argv.Cut(3).Where(x => !x.StartsWith("f=")));
        var t = new rctrace.Tracer(); long depth = 0;
        string fname() { try { return t.cstr(t.u32(t.u32(t.u32(t.tls() + 0xdccc)) + 4), 300); } catch (Exception) { return "?"; } }
        string val(rctrace.Ctx c, string e) {
            string how = ""; if (e.Contains(':')) { var q = e.SplitBy(":"); e = q[0]; how = q[1]; }
            var p = e.SplitBy(".");
            long v = p[0][0] == 'a' && p[0].Length == 2 && char.IsDigit(p[0][1]) ? t.arg(c, p[0][1] - '0') : c.__getattr__(p[0]);
            try {
                for (int i = 1; i < p.Count; i++) {
                    long a = v + int64(p[i], 16);
                    v = i < p.Count - 1 || how == "" ? t.u32(a) : how == "b" ? t.u8(a) : how == "w" ? t.u16(a) : 0;
                    if (i == p.Count - 1 && how == "s") return t.cstr(t.u32(a), 80);
                }
                if (p.Count == 1 && how == "b") v &= 0xff;
                return F("%x", v);
            } catch (Exception) { return "??"; }
        }
        foreach (var r in argv[2].SplitBy(",")) {
            Func<rctrace.Tracer, rctrace.Ctx, Val> enter = (_, c) => {
                if (want != "-" && fname() != want) return 0;
                print(new string(' ', (int)depth * 2) + r + "  " + " ".Join(E.Select(e => e + "=" + val(c, e))));
                if (!r.StartsWith("0x")) depth += 1;
                return 1;
            };
            if (r.StartsWith("0x")) t.on(int64(r, 16), enter);
            else t.on(r, enter, (_, c, s) => { if ((long)s == 1) { depth -= 1; print(new string(' ', (int)depth * 2) + r + F(" -> %x", c.eax)); } });
        }
        var R = t.run(text, flags);
        if ((long)R["rc"] != 0) print(((string)R["out"]).Cut(-600));
    }
}
