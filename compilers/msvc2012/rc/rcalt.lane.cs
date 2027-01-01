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
    static readonly Rx VPARTI = re.compile(@"\(s4\)_mm_cvtsi128_si32\(_mm_srli_si128\((v\d+), \(int\)(4|8|12)\)\)|_mm_cvtsi128_si32\(_mm_srli_si128\((v\d+), \(int\)(4|8|12)\)\)|\(s4\)_mm_cvtsi128_si32\((v\d+)\)|_mm_cvtsi128_si32\((v\d+)\)"),
        VPARTF = re.compile(@"_mm_cvtss_f32\(_mm_shuffle_ps\((v\d+), \1, \(unsigned int\)(85|170|255)\)\)|_mm_cvtss_f32\((v\d+)\)");
    /// <summary>s: `_mm_set1_epi32(x)` for the two intrinsics the lifter reads: CgiMMReplicateArg 101af860 (ch13 13.82) puts x into the low part of the target and shuffles the target in place (`movd T, x; pshufd T, T, 0`), two intrinsics
    /// shuffle from a temporary of their own (probe runs/low/claude/leafold/x3.cpp: pu read with `_mm_shuffle_epi32(_mm_cvtsi32_si128(a0), 0)` gives `movd xmm0; pshufd xmm6, xmm0`)</summary>
    const string SET1 = "_mm_shuffle_epi32(_mm_cvtsi32_si128(";
    /// <summary>A part of a vector variable read where it lives: the extracts of ExtractSubreg 100cc9a0 (ch15 15.34), which Enterloads puts in for a variable that has a vector part and a narrower part (union members, `m128i_i32[k]`),
    /// in another order than the same extracts written as intrinsics: psrldq / movd (integers), shufps with k * 0x55 (floats).  how: i = whole numbers of an `__m128i` variable, f = floats of an `__m128` one.  Probe runs/low/claude/leafold/x3.cpp:
    /// `v.m128i_i32[1] + v.m128i_i32[2]` gives the code of the union source, the intrinsics in either order do not</summary>
    public static Src parts(Src s, string how) {
        var o = s.copy(); bool any = false; string T(string v) => s.type(v).Item1 ?? "";
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (how.Contains('i')) l = VPARTI.sub(m => { string v = m[1] ?? m[3] ?? m[5] ?? m[6]!; if (T(v) != "__m128i") return m.g(); long k = m[2] is { } a ? long.Parse(a) / 4 : m[4] is { } b ? long.Parse(b) / 4 : 0; any = true; return $"{v}.m128i_i32[{k}]"; }, l);
            if (how.Contains('f')) l = VPARTF.sub(m => { string v = m[1] ?? m[3]!; if (T(v) != "__m128") return m.g(); long k = m[2] is { } a ? long.Parse(a) / 85 : 0; any = true; return $"{v}.m128_f32[{k}]"; }, l);
            if (how.Contains('s')) for (int at = l.IndexOf(SET1); at >= 0; at = l.IndexOf(SET1, at + 1)) {
                int open = at + SET1.Length - 1, close = closes(l, open); if (close < 0 || !l[(close + 1)..].StartsWith(", (int)0)")) continue;
                l = l[..at] + "_mm_set1_epi32(" + l[(open + 1)..close] + ")" + l[(close + 1 + ", (int)0)".Length)..]; any = true;
            }
            o.body[i] = l;
        }
        return any ? o : s;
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
