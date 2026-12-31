namespace scripts;

/// <summary>flowtrace ADDR POINT[,POINT..] [true]: our text printed from the true first list (or, with `true`, the known source) compiled, every call of the points in time order up to the
/// first GlobalOptimize, canonical lines (probe tool of the flow agent)</summary>
public static class flowtrace {
    public static void main(Lst<string> argv) {
        string a = argv[0]; bool own = argv.Contains("true");
        if (rcfix.truth(a, "first") is not { } d || d["F"].As<rcil.Fun>() is not { } T) { print("no true list"); return; }
        var fl = d["flags"].As<Lst<string>>()!; var cap = rcprint.truth_cap(a)!;
        string text = own ? cap.text : new rcil2c.Printer(T).text(); string name = own ? cap.name! : "rt_fn";
        var c = rcil0.capture(text, fl.Concat(["/w"]), seq: argv[1].SplitBy(","), only: n => n == name);
        bool labs = argv.Contains("labels");
        foreach (var (pt, nm, F) in c.seq) {
            var L = new rcprint.Canon(F).lines; print($"== {pt} {nm}: {L.Count} lines"); foreach (var l in L) print("   " + l);
            if (!labs) continue;
            long k = 0; print("   -- label rows in list order: number, class (+0x35), flags (+0x47), tuple +0x38");
            foreach (var r in F.rows) if (r.kind == 0x1a && on(r.lrec) && on(r.hex)) { var b = Bytes.FromHex(r.lrec!); var h = Bytes.FromHex(r.hex!); print($"   L#{k++} lab {F.labels.Get(r.p!.Value, -1)} cls {b[0x35]:x} fl {b[0x47] | b[0x48] << 8:x} t38 {h.U32(0x38):x}"); }
        }
    }
}
