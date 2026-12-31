namespace scripts;

/// <summary>markprobe FILE.cpp [FLAGS..]: for every function of a probe, at GlobalOptimize:enter, the leaves carrying the union mark (leaf flag 0x40000, RdrSetUnionAccess 100b8920) by symbol</summary>
public static class markprobe {
    public static void main(Lst<string> argv) {
        string text = read(argv[0]); var fl = argv.Count > 1 ? new Lst<string>(argv.Cut(1)) : new Lst<string>(["/O2", "/GS-", "/MD", "/GR"]); var c = rcil0.capture(text, fl, point: "GlobalOptimize:enter");
        foreach (var (name, F) in c.funcs.Items) {
            var D = new Dictionary<string, (int m, int a)>(); int m = 0, all = 0;
            foreach (var r in F.rows) { if ((r.fl & 1) == 0) continue; foreach (var o in (r.src ?? []).Concat(r.dst ?? [])) { all++; bool k = ((o.lfl ?? 0) & 0x40000) != 0; m += k ? 1 : 0; long? s = o.sym ?? o.msym; string n = s is long sv && F.syms.Has(sv) ? (F.syms[sv].name ?? $"t{sv}") + $"/k{F.syms[sv].kind}/o{o.k}" : $"leaf k{o.k}"; var (q, w) = D.GetValueOrDefault(n); D[n] = (q + (k ? 1 : 0), w + 1); } }
            var tk = F.syms.Values.Where(z => z.kind == 4 && z.hex is { Length: >= 20 } && (Convert.ToInt32(z.hex.Substring(18, 2), 16) & 2) != 0).Select(z => z.name ?? "?").ToList(); print($"{name}: {m} of {all} leaves marked; {string.Join(", ", D.Where(q => q.Value.m > 0).Select(q => $"{q.Key} {q.Value.m}/{q.Value.a}"))}; address taken: {string.Join(" ", tk)}");
        }
    }
}
