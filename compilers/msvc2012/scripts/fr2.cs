namespace scripts;

/// <summary>fr2 ADDR..: rows of the reader's first text</summary>
public static class fr2 {
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            long va = int64(a, 16), size = rctruth.size_of(a)!.Value; string t = rcread.start(a);
            var x = rcbatch.run([(1, t, va, size)], game.flags(a))[1];
            write($"{a} {size} rows {rcread.dist(x)} ; ");
        }
        print();
    }
}
