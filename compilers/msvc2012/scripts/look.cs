namespace scripts;
using model;

/// <summary>look FILE.cpp [name=FUNCTION] [in=ROUTINE] [flags=/O2,..] [max=60] ADDRESS[:WHAT[,WHAT]] ..: what the compiler holds in its registers each time it comes by an address inside one of its routines, for one function of the file and,
/// with in=, only while that routine runs.  WHAT: a register, `t.REG` the tuple it points to as text, `t.REG+OFF` the tuple whose address stands there, `d.REG+OFF` a 32 bit number.  For the question why a routine decides as it does</summary>
public static class look {
    public static string show(Tu a, int deep = 3) {
        if (a.no) return "-"; string ty = $":{a.size}/{a.cls}"; var m = a.m;
        if (!a.leaf) return $"{a.op:x}{ty}({string.Join(", ", a.dsts().Select(x => show(x, 0)))} <- {string.Join(", ", a.srcs().Select(x => show(x, 0)))})";
        string v(Sy s) => s.no ? "" : (s.cls == 3 ? "t" : "v") + s.id;
        return a.kind switch { 1 or 2 => v(a.sym) + ty, 3 => "&" + v(a.sym), 7 => "#" + a.val + ty, 5 or 6 => $"[{v(a.msym)}+{show(a.@base, 0)}+{show(a.index, 0)}+{a.disp}]{ty}{{a{a.aset}}}", 0xb => "set" + m.u32(a.p + 0x24), _ => "k" + a.kind } + (a.fl != 0 ? $"{{{a.fl:x}}}" : "");
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.FirstOrDefault(x => x.StartsWith(k + "="))?[(k.Length + 1)..]; var P = argv.Where(x => !x.Contains('=')).ToList(); string? fn = opt("name"), rout = opt("in"); long most = int64(opt("max") ?? "60"), n = 0; var t = new rctrace.Tracer(); var on = new HashSet<long>();
        bool mine(rctrace.Tracer q) => fn is null || q.cstr(q.u32(q.u32(new Mem(q).func) + 4), 400).Contains(fn);
        if (rout is not null) t.on(t.addr(rout), (q, c) => { if (mine(q)) { on.Add(q.tid); Console.WriteLine("-- " + rout); } return 1; }, (q, c, s) => { on.Remove(q.tid); });
        foreach (string p in P.Skip(1)) {
            string[] z = p.Split(':'); t.on(int64(z[0], 16), (q, c) => {
                if (rout is not null ? !on.Contains(q.tid) : !mine(q)) return 1; if (++n > most) return 1; var m = new Mem(q); var o = new List<string>();
                foreach (string w in (z.Length > 1 ? z[1] : "eax,ecx,edx").Split(',')) {
                    try {
                        string r = w.StartsWith("t.") || w.StartsWith("d.") ? w[2..] : w; long off = 0; bool far = r.Contains('+') || r.Contains('-'); if (far) { int i = r.IndexOfAny(['+', '-']); off = Convert.ToInt64(r[(i + 1)..], 16) * (r[i] == '-' ? -1 : 1); r = r[..i]; }
                        long v = c.__getattr__(r); if (far) v = m.u32(v + off); o.Add(w + "=" + (w.StartsWith("t.") ? show(m.tu(v)) : v.ToString("x")));
                    } catch (Exception e) { o.Add(w + "=?" + e.GetType().Name); }
                }
                Console.WriteLine($"{z[0]} {string.Join("  ", o)}"); return 1;
            });
        }
        var R = t.run(read(P[0]), new Lst<string>((opt("flags") ?? "/O2").Split(','))); Console.WriteLine($"rc {R["rc"]}, {n} times");
    }
}
