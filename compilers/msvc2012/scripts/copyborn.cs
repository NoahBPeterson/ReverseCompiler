using System; using System.Linq; using System.Collections.Generic;
namespace scripts;
using model;

/// <summary>copyborn OUT SAMPLE|ADDR|@LIST ..: known functions: the copies between two variables that stand in front of the register allocator (NColor 10066390), for the true source and for our first text: which pass made each one (births), how often its two
/// variables are written, whether the source is written or read again behind it, and the line of the text it belongs to.  TEST SET, ranking only: it says which copies our texts lack or have too many</summary>
public static class copyborn {
    static readonly (long at, string name)[] POINTS = [(0x1009c270, "front"), (0x100971a0, "optimizer"), (0x10081d70, "lowering"), (0x10066390, "late")];
    internal static List<(string kind, string born, long line)>? copies(string text, IEnumerable<string> flags, string name) {
        List<(string, string, long)>? R = null; var seen = new Dictionary<long, int>(); var last = new HashSet<int>(); var t = new rctrace.Tracer();
        for (int k = 0; k < POINTS.Length; k++) { int at = k; t.on(POINTS[k].at, (q, c) => {
            var m = new Mem(q, c); if (last.Contains(at) || q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return 1; last.Add(at); var here = new HashSet<long>(); var L = m.list().ToList();
            foreach (var x in L) if (x.instr) { here.Add(x.p); seen.TryAdd(x.p, at); } foreach (long p in seen.Keys.Where(p => !here.Contains(p)).ToList()) seen.Remove(p); if (at < POINTS.Length - 1) return 1;
            bool v(Tu o) => !o.no && o.kind == 1 && !o.sym.no && (o.phys.no || o.phys.cls == 2); long b(Tu o) => o.sym.@base.p; IEnumerable<Tu> reads(Tu x) { foreach (var o in x.srcs().Concat(x.dsts().Where(d => d.kind == 6))) { if (v(o)) yield return o; if (o.kind is 5 or 6) { if (v(o.@base)) yield return o.@base; if (v(o.index)) yield return o.index; } } }
            var writes = new Dictionary<long, List<int>>(); var uses = new Dictionary<long, List<int>>(); for (int i = 0; i < L.Count; i++) if (L[i].instr) { foreach (var o in L[i].dsts()) if (v(o)) { if (!writes.TryGetValue(b(o), out var w)) writes[b(o)] = w = []; w.Add(i); } foreach (var o in reads(L[i])) { if (!uses.TryGetValue(b(o), out var w)) uses[b(o)] = w = []; w.Add(i); } }
            R = []; for (int i = 0; i < L.Count; i++) { var x = L[i]; if (!x.instr || x.dst.no || !x.dst.next.no || x.src.no || !x.src.next.no || !v(x.dst) || !v(x.src) || b(x.dst) == b(x.src) || !Grg.copy(x)) continue; long d = b(x.dst), s = b(x.src);
                int nd = writes[d].Count, ns = writes.TryGetValue(s, out var W) ? W.Count : 0; bool wl = W?.Any(j => j > i) ?? false, rl = uses.TryGetValue(s, out var U) && U.Any(j => j > i);
                R.Add(($"to {(nd == 1 ? "1" : "n")} from {(ns == 0 ? "0" : ns == 1 ? "1" : "n")}{(wl ? ", source written later" : "")}{(rl ? ", source read later" : "")}", POINTS[seen.GetValueOrDefault(x.p, 3)].name, x.line)); }
            return 1; }, (q, c, s) => { }); }
        t.run(text, new Lst<string>(flags), timeout: 60); return R;
    }
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a)]);
        try {
            var d = rcprint.truth_cap(a); if (d?.name is null) return null; long va = Convert.ToInt64(a[2..], 16); res["size"] = game.functions().First(z => z.va == va).size; string text = rcread.start(a); if (copies(d.text, d.flags, d.name) is not { } T || copies(text, game.flags(a), "rt_fn") is not { } M) { res["state"] = "no list"; return res; }
            Val pack(List<(string kind, string born, long line)> L) => Val.Of(new Lst<Val>(L.Select(q => Val.Of(new Lst<Val> { q.kind, q.born, q.line })))); res["true"] = pack(T); res["mine"] = pack(M); res["source"] = d.text; res["name"] = d.name; res["text"] = text;
        } catch (Exception e) { res["state"] = "error"; res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = argv.Skip(1).SelectMany(n => n.StartsWith("0x") ? [n] : n.StartsWith("@") ? read(n[1..]).Words().Where(x => x.StartsWith("0x")).ToList() : rcprint.sample(n)).Distinct().ToList(); var all = new List<Obj>(); foreach (var z in Pool.map("scripts.copyborn.f", S.Select(x => (object?)x), game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o))))); print($"{all.Count} functions, {all.Count(o => o.Has("true"))} with both lists");
    }
}
