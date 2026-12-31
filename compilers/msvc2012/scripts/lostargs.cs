using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>lostargs OUT @LIST: census from the bytes alone.  The compiler writes no dead code (LgoDeadCode 1007bb90, GdfRemoveDeadStores 1009ea20), so a value put into an argument register that nothing reads before the next call is an argument of that call.  Which calls do we give fewer arguments than that?
/// One row per call: {addr, call, reg, args, src: where the number of arguments came from, across: the value was made in another block}</summary>
public static class lostargs {
    static readonly string[] MOVES = ["mov", "lea", "movzx", "movsx", "movsxd", "movaps", "movss", "movsd", "movups", "movd", "movq", "movdqa", "movapd"];
    public static object? f(Val H) {
        string a = (string)H; var res = new Obj([("addr", a), ("size", rctruth.size(a))]); var R = new Lst<Val>();
        try {
            var L = new rclow.Lift(a, new Obj()); var fn = L.dec.fn; var by = fn.blocks.ToDictionary(b => b.idx); var C = new Dictionary<long, (int n, string src)>(); foreach (var c in L.dec.calls) C[(long)c.ins!] = ((int)c.call.args.Count, c.call.sig is null ? "none" : c.call.sig.src ?? "?"); res["calls"] = (long)C.Count; var lost = new HashSet<(long, string)>();
            foreach (var b in fn.blocks) for (long k = b.start; k < b.end; k++) {
                var x = fn.ins[(int)k]; if (x.ops.Count == 0 || x.ops[0].k != "r" || x.ops[0].reg is not { } r) continue; int i = rcfn.ARG_G.IndexOf(r) is var g && g >= 0 ? g : rcfn.ARG_X.IndexOf(r); if (i < 0) continue;
                bool zero = x.mn is "xor" or "xorps" && x.ops.Count == 2 && x.ops[1].k == "r" && x.ops[1].reg == r; if (!zero && !MOVES.Contains(x.mn)) continue;
                var todo = new Stack<(long b, long k)>(); todo.Push((b.idx, k + 1)); var met = new HashSet<long>(); bool live = false; var at = new List<(long k, bool far)>();
                while (todo.Count > 0 && !live) {
                    var (bi, p) = todo.Pop(); var q = by[bi]; bool end = false;
                    for (; p < q.end; p++) {
                        var y = fn.ins[(int)p]; if (C.TryGetValue(p, out var c)) { if (i < c.n) live = true; else at.Add((p, bi != b.idx)); if (y.ops.Count > 0 && (y.ops[0].reg == r || y.ops[0].@base == r || y.ops[0].index == r)) live = true; end = true; break; } if (y.mn == "call" || y.mn == "jmp" && q.term == "tail") { live = true; break; }
                        bool same = y.mn is "xor" or "xorps" or "pxor" && y.ops.Count == 2 && y.ops[0].k == "r" && y.ops[1].k == "r" && y.ops[0].reg == y.ops[1].reg; bool set = !same && !(MOVES.Contains(y.mn) || y.mn.StartsWith("set") || y.mn.StartsWith("cvt") || y.mn.StartsWith("sqrt") || y.mn is "pop");
                        for (int j = 0; j < y.ops.Count; j++) { var o = y.ops[j]; if (o.k == "m" ? o.@base == r || o.index == r : o.k == "r" && o.reg == r && !same && (j > 0 || set || y.ops[0].w < 4)) live = true; }
                        if (y.rep || y.mn is "div" or "idiv" or "mul" or "cpuid" || y.mn.Contains("cmpxchg")) live = true; if (live) break; if (y.mn is "cdq" or "cqo" && r == "rdx") { end = true; break; } if (y.ops.Count > 0 && y.ops[0].k == "r" && y.ops[0].reg == r) { end = true; break; }
                    }
                    if (!live && !end) { if (q.succ.Count == 0) { live = r == "xmm0"; continue; } foreach (long s in q.succ) if (met.Add(s) && by.ContainsKey(s)) todo.Push((s, by[s].start)); }
                }
                if (!live) foreach (var (p, far) in at) if (lost.Add((p, r))) R.Add(Val.Of(new Obj([("call", hex(fn.ins[(int)p].addr)), ("def", hex(x.addr)), ("reg", r), ("args", (long)C[p].n), ("src", C[p].src), ("across", far ? 1L : 0L), ("to", fn.ins[(int)p].text)])));
            }
            res["lost"] = Val.Of(R);
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).Distinct().ToList(); var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.lostargs.f", A.Select(a => (object?)a).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(Val.Of(o));
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(Val.Of(R))); var X = R.Select(o => o.As<Obj>()!).ToList(); var Y = X.Where(o => o.Has("lost") && o["lost"].As<Lst<Val>>()!.Count > 0).ToList();
        print($"{X.Count} functions, {X.Count(o => o.Has("err"))} not lifted, {X.Where(o => o.Has("calls")).Sum(o => (long)o["calls"])} calls; {Y.Count} functions with a lost argument, {Y.Sum(o => o["lost"].As<Lst<Val>>()!.Count)} values");
        foreach (var g in Y.SelectMany(o => o["lost"].As<Lst<Val>>()!.Select(v => v.As<Obj>()!)).GroupBy(v => $"{v.Str("src")}, {((long)v["across"] == 1 ? "other block" : "same block")}").OrderByDescending(g => g.Count())) print($"  {g.Count(),5}  {g.Key}");
    }
}
