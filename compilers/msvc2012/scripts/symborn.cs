namespace scripts;

/// <summary>symborn FILE.cpp [NAME ..]: which routine makes the symbols of the frame objects of a probe and which alignment it hands on: the records of the front end (SSR) at the return of getsym 10123ee0 and
/// newnametabwithname 10122d40, at SymPromoteTmpvar 1008f830 and SymMakeUserVar 100a8210</summary>
public static class symborn {
    public static void main(Lst<string> argv) {
        var t = new rctrace.Tracer(); var o = new Lst<string>();
        string rec(rctrace.Tracer t, long s) {
            try {
                long k = t.u8(s + 0x34), nm = t.u32(s + 4);
                string n = nm != 0 ? t.cstr(nm, 60) : "-";
                return Fmt.F("%-14s kind %d storage %d size %-4d align %-3d written %d type %x fl %x", n, k, t.u8(s + 0x3f) >> 1 & 7, t.u32(s + 0x1c), shl(1, t.u8(s + 0x40) >> 4), t.u8(s + 0x42) >> 5 & 1, t.u32(s + 0x3b) & 31, t.u32(s + 0x20));
            }
            catch (MemoryError) { return "?"; }
        }
        void sym(string who, long at, Func<rctrace.Ctx, long> which) => t.on(at, (Func<rctrace.Tracer, rctrace.Ctx, Val>?)null, (t, c, saved) => {
            long s = which(c);
            if (s != 0 && (t.u8(s + 0x34) == 1 && (t.u8(s + 0x3f) >> 1 & 7) is 1 or 3 || t.u32(s + 0x1c) is 12 or 20 or 72)) o.Add(Fmt.F("%-22s %s", who, rec(t, s)));
        });
        sym("readsym", 0x10124930, c => c.eax);
        t.on(0x100a8210, (t, c) => { long s = c.ecx; if (t.u8(s + 0x34) == 1 && (t.u8(s + 0x3f) >> 1 & 7) is 1) o.Add(Fmt.F("%-22s %s", "SymMakeUserVar", rec(t, s))); });
        sym("newnametabwithname", 0x10122d40, c => c.eax);
        t.on("SymPromoteTmpvar", (t, c) => { long s = t.u32(c.ecx + 0xc); o.Add(Fmt.F("%-22s from a temporary: size %d align %d type %x", "SymPromoteTmpvar", t.u32(s + 0x24), shl(1, t.u8(s + 0x30) - 1), t.u32(s) >> 12 & 31)); });
        t.on("GlobalOptimize", (t, c) => { o.Add("=== list ready: the lines above belong to " + t.cstr(t.u32(t.u32(new rcil.IL(t).func()) + 4), 100)); });
        t.run(read(argv[0]), ["/O2", "/Gy", "/GS-", "/EHsc", "/w"]);
        foreach (var l in o) print(l);
    }
}
