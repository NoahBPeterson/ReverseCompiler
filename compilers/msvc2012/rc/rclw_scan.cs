/// <summary>rclw_scan - the sorted INTRINSIC nodes of a recorded function (rcchain --lw records): per source line the
/// operand keys, whether the compiler moved the operands, and whether the order is a tie on rank and count (then the
/// 16-bit hash, i.e. symbol numbers and displacements, decides).   usage: rclw_scan ADDR|- --src FILE [--fn S]</summary>
public static partial class rclw_scan {
    // rclw_scan.py:10
    public static void main(Lst<string> argv) {
        string addr = argv[0]; string? src = null, fn = null; Lst<string>? flags = null;
        long k = 1;
        while (k < argv.Count) {
            if (argv[k] == "--src") {
                src = read(argv[k + 1]); k += 1;
            } else if (argv[k] == "--fn") {
                fn = argv[k + 1]; k += 1;
            } else if (argv[k] == "--flags") {
                flags = argv[k + 1].Words(); k += 1;
            }
            k += 1;
        }
        if (addr != "-") {
            var (dsrc, dfl) = rcwhy.draft_of("0x" + x(int64(addr, 16)));
            (src, flags) = (on(src) ? src : dsrc, on(flags) ? flags : dfl);
        }
        var (_, recs, _) = rcchain.records(src!, on(flags) ? flags! : ["/O2"], fn, false, "lw");
        rcchain.build(recs, "lw");
        Dict<long, long> seen = new();
        foreach (var (i, r) in enumerate(recs)) {
            if (r.kind != 0x12 || !rcchain.is_sorted(r) || r.ops.Count != 2) continue;
            seen[r.node] = i;                         // the last visit of a node
        }
        Lst<(long ln, long i, string inum, string keys, string tie, string moved, string text)> rows = [];
        foreach (var (node, i) in seen.Items) {
            var r = recs[i];
            Lst<long> ks = new(r.ops.Select(o => o.key!.Value));
            bool tie = ks[0] >> 16 == ks[1] >> 16;
            bool moved = r.before != new Lst<long>(r.ops.Select(o => o.p));
            rows.Add((r.ln, i, F("i%d", r.inum!.Value), F("%08x %08x", ks[0], ks[1]), tie ? "TIE" : "   ",
                moved ? "moved" : "kept ", rcchain.rtext(r).Cut(null, 90)));
        }
        Dict<long, long> last = new();
        foreach (var (i, r) in enumerate(recs)) last[r.node] = i;

        // an operand down to its leaves: symbols as v<number> (variable), e<number> (register class), t = temp
        string expr(rcchain.Leaf o, long depth = 0) {
            long k = o.kind;
            if (depth > 6) return "...";
            if (k is 1 or 2 && on(o.defd) && last.Has(o.defd!.Value)) {
                var r = recs[last[o.defd.Value]];
                string nm = r.inum is not null ? F("i%d", r.inum.Value) : F("op%x", r.op);
                return F("%s(%s)", nm, ", ".Join(r.ops.Select(q => expr(q, depth + 1))));
            }
            if (k is 5 or 6) {
                var (b, ix) = (o.@base, o.index);
                return F("[%s%s%+d]", b is not null ? expr(b, depth + 1) : "", ix is not null ? "+" + expr(ix, depth + 1) : "", o.disp ?? 0);
            }
            if (k >= 12 && last.Has(o.p)) {
                var r = recs[last[o.p]];
                return F("op%x(%s)", r.op, ", ".Join(r.ops.Select(q => expr(q, depth + 1))));
            }
            return rcchain.otext(o);
        }

        bool full = argv.Contains("--full");
        foreach (var q in sorted(rows)) {
            if (full && q.tie != "TIE") continue;
            print(F("%5d #%-6d %s %s %s %s %s", q.ln, q.i, q.inum, q.keys, q.tie, q.moved, full ? "" : q.text));
            if (full)
                foreach (var o in recs[q.i].ops) print(F("          %04x  %s", o.key!.Value & 0xffff, expr(o).Cut(null, 230)));
        }
        print(F("%d sorted two-operand intrinsic nodes, %d ties on rank and count", rows.Count, count(rows, q => q.tie == "TIE")));
    }
}
