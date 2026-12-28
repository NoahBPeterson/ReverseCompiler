namespace scripts;

/// <summary>asmtext FILE.cpp [FLAGS..]: every function of a source file as the real compiler makes it</summary>
public static class asmtext {
    public static void main(Lst<string> argv) {
        var r = rccl.compile_text(read(argv[0]), argv.Count > 1 ? argv.Cut(1) : ["/O2", "/GS-", "/MD", "/EHsc", "/GR", "/w"], want_obj: true); if (r.rc != 0) { print(r.@out); return; }
        foreach (var (name, fn) in r.funcs.Items) { print("== " + name); foreach (var x in fn.ins) print("   " + (x.text ?? "")); }
    }
}
