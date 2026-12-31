using System; using System.Linq; using System.Collections.Generic;

/// <summary>The lowest lane of a vector and memory.  `_mm_store_ss(p, v)` and `*p = _mm_cvtss_f32(v)` give the same movss, and so do `_mm_store_sd`, `_mm_load_sd(p)` against `_mm_set_sd(*p)`, `_mm_load_ss(p)` against `_mm_set_ss(*p)`; the lists differ: the first form is one
/// intrinsic on 16-byte values, the second a float of its own.  s, d = stores of 4 and 8 bytes, l = loads of 8, k = loads of 4</summary>
public static partial class rcalt {
    static readonly Rx LANEOUT = re.compile(@"^(\*\(f([48])\*\)|(?:[av]\d+(?:->|\.|\[))(?!.* = .* = ))(.*?) = _mm_cvts([sd])_f(?:32|64)\("), LANEIN = re.compile(@"_mm_set_s([sd])\((?=\*\(f[48]\*\)|[av]\d+(?:->|\.|\[))");
    static readonly Rx UNARY = re.compile(@"^(?:\((?:P|s8|u8|\w+\s*\*+)\))*(?:[av]\d+|DAT_\w+|\()");
    /// <summary>is e, a place in memory, one operand with nothing behind it</summary>
    static string? pointer(string e, char lane) {
        string t = lane == 's' ? "f4" : "f8"; if (e.StartsWith($"*({t}*)")) {
            string r = e[$"*({t}*)".Length..]; if (UNARY.match(r) is not { } m) return null; int at = m.g(0).Length; if (r[at - 1] == '(') { int c = closes(r, at - 1); if (c != r.Length - 1) return null; } else if (at != r.Length) return null; return $"({t}*){r}";
        }
        int d = 0; foreach (char c in e) { if (c is '(' or '[') d++; else if (c is ')' or ']') d--; else if (d == 0 && c is ' ' or ',') return null; } return "&" + e;
    }
    public static Src direct(Src s, string how) {
        var o = s.copy(); bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i]; if (LANEOUT.match(l) is { } m && how.Contains(m.g(4) == "s" ? 's' : 'd')) {
                int a = m.g(0).Length - 1, c = closes(l, a); string to = l[..l.IndexOf(" = _mm_cvts")]; if (c == l.Length - 2 && l.EndsWith(");") && pointer(to, m.g(4)[0]) is { } p) { l = $"_mm_store_s{m.g(4)}({p}, {l[(a + 1)..c]});"; any = true; }
            }
            for (int at = 0; LANEIN.search(l.Substring(at)) is { } q;) {
                int a = at + (int)q.start() + q.g(0).Length - 1, c = closes(l, a); at = a + 1; if (c < 0 || !how.Contains(q.g(1) == "s" ? 'k' : 'l') || pointer(l[(a + 1)..c], q.g(1)[0]) is not { } p) continue; l = l[..(a - 10)] + $"_mm_load_s{q.g(1)}({p})" + l[(c + 1)..]; any = true;
            }
            o.body[i] = l;
        }
        return any ? o : s;
    }
    /// <summary>A vector value of the source is a class object with one member (a class around `__m128`), hardly ever a plain `__m128`: the variable is an aggregate.  NColPrioritizeCandidates 10184d70 puts lives of a type class outside 1..4 into a list of its own, copies of
    /// it are block copies until LoMBAssign 10045f80.  how: o = every plain vector variable becomes such an object</summary>
    static readonly Rx VECVAR = re.compile(@"^(__m128[id]?) (v\d+);$");
    public static Src asobjects(Src s, Func<string, bool>? which = null) {
        var o = s.copy(); var T = new HashSet<string>(); for (int i = 0; i < o.decl.Count; i++) {
            if (VECVAR.match(o.decl[i].Trim()) is not { } m || which is not null && !which(m.g(2))) continue; string t = m.g(1), v = m.g(2), u = t switch { "__m128i" => "OI", "__m128d" => "OD", _ => "OV" }; T.Add($"struct __declspec(align(16)) {u} {{ {t} f; }};");
            o.decl[i] = o.decl[i].Replace($"{t} {v};", $"{u} {v};"); var rx = re.compile($@"\b{v}\b"); for (int k = 0; k < o.body.Count; k++) o.body[k] = rx.sub($"{v}.f", o.body[k]);
        }
        if (T.Count == 0) return s; o.head = o.head.Copy(); int at = 0; while (at < o.head.Count && !o.head[at].StartsWith("extern") && !o.head[at].Contains("rt_fn(")) at++; foreach (string l in T.Order()) if (!o.head.Contains(l)) o.head.Insert(at, l); return o;
    }
}
