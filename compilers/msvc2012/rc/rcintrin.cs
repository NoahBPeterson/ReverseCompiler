/// <summary>rcintrin: which number c2 gives each compiler intrinsic (tuple opcode 0x553, number at +0x48).
///
/// Every prototype of the compiler's own headers is compiled as one call; the number is read from the first instruction list
/// (IL0).  Result: data/intrin.json  {number: {"name", "ret", "args": [types], "const": [argument positions]}}
///
///   rcintrin build | show [SUBSTR]</summary>
public static partial class rcintrin {
    const string DOC = """
        rcintrin: which number c2 gives each compiler intrinsic (tuple opcode 0x553, number at +0x48).

        Every prototype of the compiler's own headers is compiled as one call; the number is read from the first instruction list
        (IL0).  Result: data/intrin.json  {number: {"name", "ret", "args": [types], "const": [argument positions]}}

          rcintrin build | show [SUBSTR]

        """;
    // rcintrin.py:14
    public static readonly string INCD = rcpath.in_project("local/vs2012/Program Files/Microsoft Visual Studio 11.0/VC/include");
    public static string OUT = rcpath.in_compiler("data/intrin.json");
    public const string HEAD = "#include <intrin.h>\n#include <math.h>\n#include <string.h>\n#include <stdlib.h>\n#include <wchar.h>\n";
    static readonly Lst<string> FLAGS = ["/O2", "/GS-", "/MD", "/EHsc", "/w"];
    /// <summary>prototypes from outside those headers: result, name, types of the arguments</summary>
    public static readonly Lst<(string, string, Lst<string>)> EXTRA = [
        ("double", "fabs", ["double"]), ("double", "sqrt", ["double"]), ("double", "sin", ["double"]),
        ("double", "cos", ["double"]), ("double", "tan", ["double"]), ("double", "atan", ["double"]),
        ("double", "atan2", ["double", "double"]), ("double", "exp", ["double"]), ("double", "log", ["double"]),
        ("double", "log10", ["double"]), ("double", "fmod", ["double", "double"]), ("double", "pow", ["double", "double"]),
        ("double", "floor", ["double"]), ("double", "ceil", ["double"]), ("double", "acos", ["double"]),
        ("double", "asin", ["double"]),
        ("float", "sqrtf", ["float"]), ("float", "sinf", ["float"]), ("float", "cosf", ["float"]),
        ("float", "tanf", ["float"]), ("float", "atanf", ["float"]), ("float", "atan2f", ["float", "float"]),
        ("float", "expf", ["float"]), ("float", "logf", ["float"]), ("float", "log10f", ["float"]),
        ("float", "fmodf", ["float", "float"]), ("float", "powf", ["float", "float"]), ("float", "floorf", ["float"]),
        ("float", "ceilf", ["float"]), ("float", "acosf", ["float"]), ("float", "asinf", ["float"]),
        ("void*", "memcpy", ["void*", "const void*", "size_t"]), ("void*", "memset", ["void*", "int", "size_t"]),
        ("int", "memcmp", ["const void*", "const void*", "size_t"]), ("size_t", "strlen", ["const char*"]),
        ("int", "strcmp", ["const char*", "const char*"]), ("char*", "strcpy", ["char*", "const char*"]),
        ("char*", "strcat", ["char*", "const char*"]), ("size_t", "wcslen", ["const wchar_t*"]),
        ("int", "wcscmp", ["const wchar_t*", "const wchar_t*"]), ("wchar_t*", "wcscpy", ["wchar_t*", "const wchar_t*"]),
        ("int", "abs", ["int"]), ("long", "labs", ["long"]), ("__int64", "_abs64", ["__int64"]),
        ("unsigned int", "_rotl", ["unsigned int", "int"]), ("unsigned int", "_rotr", ["unsigned int", "int"]),
        ("unsigned __int64", "_rotl64", ["unsigned __int64", "int"]), ("unsigned __int64", "_rotr64", ["unsigned __int64", "int"]),
        ("unsigned short", "_byteswap_ushort", ["unsigned short"]), ("unsigned long", "_byteswap_ulong", ["unsigned long"]),
        ("unsigned __int64", "_byteswap_uint64", ["unsigned __int64"]), ("void*", "_alloca", ["size_t"])
    ];

    // rcintrin.py:40
    public static Lst<(string, string, Lst<string>)> protos() {
        Set<string> seen = [];
        Lst<(string, string, Lst<string>)> @out = [];
        foreach (var (r, n, a) in EXTRA) {
            seen.Add(n);
            @out.Add((r, n, a));
        }
        foreach (var h in (string[])["xmmintrin.h", "emmintrin.h", "pmmintrin.h", "tmmintrin.h", "smmintrin.h", "nmmintrin.h", "intrin.h"]) {
            string t = readBytes(path(INCD, h)).Latin1().Replace("\r\n", "\n").Replace("\r", "\n");
            t = re.sub(@"/\*.*?\*/", " ", t, flags: re.S);
            t = re.sub(@"//[^\n]*", "", t);
            t = re.sub(@"\n\s*#[^\n]*", "\n", t);
            t = re.sub(@"__MACHINE\w*\(", "(", t);
            foreach (var m in re.finditer(@"\(?\s*(?:extern\s+)?((?:unsigned |signed |const )?[\w]+(?:\s*\*)?(?: __int64| int| long| char| short)?(?:\s*\*)?)\s+(?:__cdecl\s+|__fastcall\s+)?(_\w+)\s*\(([^(){};]*)\)\s*\)?\s*;?", t)) {
                var (r, n, a) = (m.g(1).Strip(), m.g(2), m.g(3));
                if (seen.Has(n) || r is "return" or "typedef" or "else" or "define") continue;
                Lst<string> args = [];
                bool ok = true;
                foreach (var x_ in a.Strip() is "" or "void" ? [] : a.SplitBy(",")) {
                    string x = re.sub(@"\s+", " ", x_.Strip());
                    x = re.sub(@"\b_(In|Out|Inout)\w*_\b", "", x).Strip();
                    if (x == "...") {
                        ok = false;
                        break;
                    }
                    var y = re.match(@"^(.*?[\*\s])_?[A-Za-z_]\w*$", x);
                    string @base = (y is not null ? y.g(1) : x).Strip();
                    if (@base is "unsigned" or "const" or "volatile" or "signed" or "" || @base.EndsWith(" volatile", " const")) @base = x;
                    args.Add(@base);
                }
                if (ok) {
                    seen.Add(n);
                    @out.Add((r, n, args));
                }
            }
        }
        return @out;
    }

    // rcintrin.py:74
    public static string unit(Lst<(string, string, Lst<string>)> ps, Dict<string, Set<long>> @const) {
        Lst<string> L = [HEAD];
        foreach (var (i, (r, n, a)) in enumerate(ps)) {
            var c = @const.Get(n) ?? [];
            string pars = ", ".Join(enumerate(a).Where(q => !c.Has(q.i)).Select(q => F("%s p%d", q.x, q.i)));
            string call = F("%s(%s)", n, ", ".Join(range(a.Count).Select(k => !c.Has(k) ? F("p%d", k) : "3")));
            L.Add(F("%s f%d_(%s) { %s%s; }", r, i, pars, r == "void" ? "" : "return ", call));
        }
        return "\n".Join(L) + "\n";
    }

    /// <summary>the functions in a result of rcil0.capture: decorated name, instruction list</summary>
    static IEnumerable<(string, rcil.Fun)> funcs(Val c) => c.As<Obj>()!["funcs"].As<IDict>()!.Pairs().Select(q => ((string)Val.Of(q.Item1), Val.Of(q.Item2).As<rcil.Fun>()!));

    // rcintrin.py:84
    public static void build() {
        var ps = protos();
        print("prototypes", ps.Count);
        Dict<string, Set<long>> @const = new();
        Dict<string, Lst<Val>> table = new();
        long bad = 0;
        long first = HEAD.CountOf("\n") + 1;
        foreach (long b in range(0, ps.Count, 60)) {
            var part = ps.Cut(b, b + 60);
            foreach (long _try in range(12)) {
                var r = rccl.compile_text(unit(part, @const), FLAGS);
                if (r.rc == 0) break;
                Set<long> lines = new(re.findall(@"c\.cpp\((\d+)\)\s*:\s*(?:fatal )?error", r.@out ?? "").Select(m => int64(m)));
                Lst<long> drop = [];
                foreach (long ln in lines) {
                    long k = ln - first - 1;
                    if (0 <= k && k < part.Count) {
                        var (n, a) = (part[k].Item2, part[k].Item3);
                        Set<long> ints = new(enumerate(a).Where(q => re.sub(@"const ", "", q.x) is "int" or "unsigned int" or "unsigned" or "unsigned char" or "char").Select(q => q.i));
                        if (!@const.Has(n) && on(ints)) @const[n] = [max(ints)];
                        else if (@const.Has(n) && @const[n] != ints) @const[n] = ints;
                        else drop.Add(k);
                    }
                }
                if (!on(lines)) {
                    print("batch", b, (r.@out ?? "").Cut(-300));
                    part = [];
                    break;
                }
                foreach (long k in sorted(drop, reverse: true)) {
                    bad += 1;
                    part.Del(k);
                }
            }
            if (!on(part)) continue;
            var c = rcil0.capture(unit(part, @const), Val.Of(FLAGS));
            foreach (var (nm, Fn) in funcs(c)) {
                var m = re.match(@"\?f(\d+)_@", nm);
                if (m is null) continue;
                var q = part[int64(m.g(1))];
                Lst<long> ids = new(Fn.rows.Where(x => (x.fl & 1) != 0 && x.op == 0x553).Select(x => x.intr ?? throw new KeyError("'intr'")));
                if (ids.Count == 1)
                    table.SetDefault(ids[0].ToString(), () => []).Add(Val.Of(new Obj([("name", q.Item2), ("ret", q.Item1), ("args", Val.Of(q.Item3)), ("const", Val.Of(sorted(@const.Get(q.Item2) ?? [])))])));
            }
        }
        save(OUT, Json.dumps(table, indent: 0));
        print("numbers", table.Count, "names", sum(table.Values, v => v.Count), "dropped", bad);
    }

    // rcintrin.py:131
    public static void main(Lst<string> argv) {
        if (argv.Cut(0, 1) == ["build"]) build();
        else if (argv.Cut(0, 1) == ["show"]) {
            foreach (var (k, v) in Json.obj(OUT).Items) {
                string t = ", ".Join(v.As<Lst<Val>>()!.Select(x_ => {
                    var x = x_.As<Obj>()!;
                    return F("%s %s(%s)%s", x["ret"], x["name"], ", ".Join(x.List("args").Select(z => (string)z)), on(x["const"]) ? F(" const %s", x["const"]) : "");
                }));
                if (argv.Count < 2 || t.Contains(argv[1])) print(F("%x", int64(k)), t);
            }
        } else print(DOC);
    }
}
