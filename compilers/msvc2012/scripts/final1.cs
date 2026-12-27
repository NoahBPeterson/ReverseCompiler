namespace scripts;

/// <summary>final1 ADDR OUT.cpp: the reader's first text of a function as the batch compiler sees it (raised, C++ linkage)</summary>
public static class final1 {
    public static void main(Lst<string> argv) {
        string a = argv[0], x = rcobj.raised(rcread.start(a), int64(a, 16));
        string y = x; x = rcbatch._EXT.sub(m => y.Cut(m.end()).SplitBy("\n", 1)[0].Contains(';') ? "extern " : "", y);
        save(argv[1], x); print(new Tup([.. rcread.L0_flags(a)[0].Select(f => (Val)f)]));
    }
}
