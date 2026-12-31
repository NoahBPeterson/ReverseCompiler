/// <summary>16 bytes read or written by the intrinsic or directly: `_mm_load_ps(&p->x)` against `*(__m128*)p`, `_mm_store_ps(&p->x, v)` against `*(__m128*)p = v`.  The finished code is the same movaps or memory operand.  The value of an intrinsic goes into a temporary first and is copied from there
/// (IntrinOpcodeMap; the copies are seen in the list in front of the register allocator, 13d t <- [p]; 13d v <- t), a direct read is an operand of its reader from the beginning.  how: l = loads, s = stores, v = only a load that is given to a variable</summary>
public static partial class rcalt {
    static readonly Rx READ16 = re.compile(@"\*\(__m128\*\)"), STORE16 = re.compile(@"^\*\(__m128\*\)"), GIVEN16 = re.compile(@"^(?:v\d+(?:\.\w+)*) = \*\(__m128\*\)");
    public static Src load16(Src s, string how) {
        var o = s.copy(); bool any = false; for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i], had = l; if (l.StartsWith("#")) continue; bool store = false; string left = "", value = "";
            if (STORE16.Is(l)) { if (operand(l, STORE16.match(l)!.end()) is not long e || l.Cut(e, e + 3) != " = " || !l.EndsWith(";")) continue; left = l.Cut(STORE16.match(l)!.end(), e); value = l.Cut(e + 3, -1); store = true; l = value; }
            if (how.Contains('l') || how.Contains('v') && !store && GIVEN16.Is(l)) for (int from = 0, n = 0; n < 40; n++) { var m = READ16.search(l, from); if (m is null) break; if (operand(l, m.end()) is not long e) { from = (int)m.end(); continue; } string x = "_mm_load_ps((const float*)" + l.Cut(m.end(), e) + ")"; l = l.Cut(0, m.start()) + x + l.Cut(e); from = (int)m.start() + 26; }
            if (store) l = how.Contains('s') ? $"_mm_store_ps((float*){left}, {l});" : $"*(__m128*){left} = {l};"; if (l != had) { o.body[i] = l; any = true; }
        }
        return any ? o : s;
    }
}
