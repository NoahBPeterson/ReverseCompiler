namespace scripts;

/// <summary>ehwhy1 ADDR ..: why the text of this function could not be written with objects (rcobj.WHY)</summary>
public static class ehwhy1 {
    public static void main(Lst<string> argv) {
        foreach (string a in argv) {
            long va = int64(a, 16);
            rcobj.raised(rcread.start(a), va);
            print($"{a} {(rcobj.WHY.Has(va) ? rcobj.WHY.Get(va) is { Length: > 0 } y ? y : "RAISED" : "not asked")}");
        }
    }
}
