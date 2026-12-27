namespace scripts;

/// <summary>chktruth ADDR.. : which of the functions have a verified true source (address, name)</summary>
public static class chktruth {
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            var v = Val.Of(rctruth.verified(a)).As<Obj>();
            if (v is not null) print(a, v.Str("name").Cut(0, 150));
        }
    }
}
