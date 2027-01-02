/// <summary>extbuild: the eleven open-source projects that serve as a second test set: where their sources lie, how they are compiled with the
/// game's compiler, and how one DLL with a debug file is linked from the objects of a project (rcext reads the result).
/// 
///   rc extbuild objects PROJECT.. [workers=2]     sources in local/ext_src -> local/ext_build/PROJECT/*.obj
///   rc extbuild link PROJECT..                    -> local/ext_build/PROJECT/link/PROJECT.dll and .pdb</summary>
public static partial class extbuild {
    const string DOC = """
        extbuild: the eleven open-source projects that serve as a second test set: where their sources lie, how they are compiled with the
        game's compiler, and how one DLL with a debug file is linked from the objects of a project (rcext reads the result).

          rc extbuild objects PROJECT.. [workers=2]     sources in local/ext_src -> local/ext_build/PROJECT/*.obj
          rc extbuild link PROJECT..                    -> local/ext_build/PROJECT/link/PROJECT.dll and .pdb

        """;
    public static readonly string EXT = winpath.P(rcpath.ROOT, "local", "ext_src", "refs", "ext_pilot");
    public static readonly string EXT2 = winpath.P(rcpath.ROOT, "local", "ext_src", "refs", "ext_b2");
    /// <summary>ext_build/PROJECT/(flat source path).obj</summary>
    public static string BUILD => rcext.BUILD;
    public static readonly Set<string> BUNDLED = new(["glew", "nvparse", "nedmalloc", "tinyxml", "glui", "zlib", "zzip", "libpng", "png", "jpeg", "jpg",
        "freetype", "stb", "glut", "contrib", "test", "tests", "unittests", "demo", "demos", "samples", "sample",
        "examples", "tools", "android", "flashcc", "glx", "nacl", "osx", "ios", "emscripten", "winrt", "makesdna",
        // batch 2: Irrlicht's bundled codecs / archives, Newton's pthreads, Torque3D's non-Windows platforms + tests
        "jpeglib", "bzip2", "lzma", "aesgladman", "macosx", "pthreads.2", "platformmac", "platformposix",
        "platformx86unix", "unit"]);
    public static readonly Lst<string> FLAGS = ["/O2", "/Gy", "/GS-", "/MD", "/W0", "/Z7", "/EHsc", "/GR"];
    public static readonly Dict<string, Lst<string>?> _SRC = new();
    public static readonly Rx UNRES = re.compile(@"unresolved external symbol (?:""[^""]*"" \((\S+)\)|(\S+))");
    public static readonly Rx BLANK = re.compile(@"//[^\n]*|/\*.*?\*/|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'", re.S);

    /// <summary>a source tree: its folder, the folders with sources below it, include folders, defines, folders with include folders of their own (render systems).
    /// Paths are written with backslashes, dirs and units as they stand in the list</summary>
    public sealed record Tree(string root, Lst<string> dirs, Lst<string> inc, Lst<string> defs, Lst<string>? units);

    // extbuild.py:30
    public static bool bundled(string rel) {
        Lst<string> parts = new(rel.Replace('/', '\\').Split('\\').Select(p => p.ToLowerInvariant()));
        return any(parts.Cut(null, -1), p => BUNDLED.Has(p)) || parts[-1].StartsWith("tinyxml", "glew");
    }
    // extbuild.py:35
    public static Dict<string, Tree> trees() {
        string b = winpath.P(EXT, "bullet", "bullet3-2.82");
        string a = winpath.P(EXT, "angelscript", "sdk");
        string r = next(Directory.EnumerateFileSystemEntries(winpath.P(EXT, "recast"), "recastnavigation-*"));
        string o = winpath.P(EXT, "ogre", "ogre-1-9-0");
        Lst<string> each(string dir) => winpath.order(Directory.EnumerateDirectories(dir).Select(p => winpath.P(p, "include")).Where(Path.Exists));
        Lst<string> ogre_common = [winpath.P(EXT, "ogre", "cfg"), winpath.P(o, "OgreMain", "include"), winpath.P(o, "OgreMain", "include", "WIN32")];
        ogre_common.Extend(each(winpath.P(o, "Components")));
        ogre_common.Extend(each(winpath.P(o, "PlugIns")));
        Dict<string, Tree> T = new() {
            ["bullet"] = new(b, ["src", "Extras/ConvexDecomposition", "Extras/GIMPACTUtils", "Extras/HACD",
                                 "Extras/Serialize"],
                [winpath.P(b, "src"), winpath.P(b, "Extras/Serialize/BulletFileLoader"), winpath.P(b, "Extras/Serialize/BulletWorldImporter"),
                 winpath.P(b, "Extras/GIMPACTUtils"), winpath.P(b, "Extras/ConvexDecomposition"), winpath.P(b, "Extras/HACD")],
                ["WIN32", "NDEBUG", "_CRT_SECURE_NO_WARNINGS"], null),
            ["angelscript"] = new(a, ["angelscript/source", "add_on"],
                [winpath.P(a, "angelscript/include"), winpath.P(a, "add_on")],
                ["WIN32", "NDEBUG", "_CRT_SECURE_NO_WARNINGS"], null),
            ["recast"] = new(r, ["Recast/Source", "Detour/Source", "DetourCrowd/Source", "DetourTileCache/Source",
                                 "DebugUtils/Source"],
                new(new[] { "Recast", "Detour", "DetourCrowd", "DetourTileCache", "DebugUtils" }.Select(d => winpath.P(r, d, "Include"))),
                ["WIN32", "NDEBUG", "_CRT_SECURE_NO_WARNINGS"], null),
            // units: per render system its own include dirs (GL and GL3Plus share header names)
            ["ogre"] = new(o, ["OgreMain/src", "Components", "PlugIns", "RenderSystems/GL",
                               "RenderSystems/Direct3D9", "RenderSystems/Direct3D11"],
                ogre_common, ["WIN32", "_WINDOWS", "NDEBUG", "_CRT_SECURE_NO_WARNINGS",
                              "OGRE_NONCLIENT_BUILD", "NOMINMAX"],
                ["RenderSystems/GL", "RenderSystems/Direct3D9", "RenderSystems/Direct3D11"])
        };
        T.Update(trees_b2());
        // Boost 1.70 out of the official archive: the libraries that need nothing from outside (no Python, MPI, ICU, zlib, assembler)
        string bo = winpath.P(rcpath.ROOT, "local", "samples", "boost_1_70_0", "boost_1_70_0");
        if (Path.Exists(bo))
            T["boost"] = new(bo, new(new[] { "atomic", "chrono", "container", "contract", "date_time", "exception", "filesystem", "graph", "log", "math", "program_options", "random",
                    "regex", "serialization", "system", "timer", "type_erasure", "wave" }.Select(l => $"libs/{l}/src")), [bo],
                ["WIN32", "NDEBUG", "_CRT_SECURE_NO_WARNINGS", "_SCL_SECURE_NO_WARNINGS", "BOOST_ALL_NO_LIB", "BOOST_ALL_STATIC_LINK", "_WIN32_WINNT=0x0601"], null);
        return T;
    }
    /// <summary>Batch 2. Setup: include paths and defines; Assimp one hand-written revision.h (refs/ext_b2/assimp/cfg);
    /// CEGUI's three cmake templates configured with cmake's defaults (refs/ext_b2/cegui/cfg, a deviation from the
    /// one-header limit, reported with the result).</summary>
    // extbuild.py:67
    public static Dict<string, Tree> trees_b2() {
        Lst<string> w = ["WIN32", "_WINDOWS", "NDEBUG", "_CRT_SECURE_NO_WARNINGS", "_SCL_SECURE_NO_WARNINGS"];
        string irr = winpath.P(EXT2, "irrlicht", "irrlicht-1.8.1");
        string irs = winpath.P(irr, "source", "Irrlicht");
        string nw = winpath.P(EXT2, "newton", "newton-dynamics-newton-3.13");
        string nwc = winpath.P(nw, "coreLibrary_300", "source");
        string bx = winpath.P(EXT2, "box2d", "box2d-2.3.1", "Box2D");
        string sq = winpath.P(EXT2, "squirrel", "SQUIRREL3");
        string asp = winpath.P(EXT2, "assimp", "assimp-3.1.1");
        string ce = winpath.P(EXT2, "cegui", "cegui-0-8-4", "cegui");
        string t3 = winpath.P(EXT2, "torque3d", "Torque3D-3.5.1");
        if (!Path.Exists(irr)) return new();
        return new() {
            ["irrlicht"] = new(irr, ["source/Irrlicht"],
                [winpath.P(irr, "include"), irs, winpath.P(irs, "zlib"), winpath.P(irs, "jpeglib"), winpath.P(irs, "libpng"), winpath.P(irs, "bzip2"),
                 winpath.P(irs, "lzma"), winpath.P(irs, "aesGladman")],
                w + ["_IRR_STATIC_LIB_", "NO_IRR_COMPILE_WITH_DIRECT3D_8_",
                     "NO_IRR_COMPILE_WITH_DIRECT3D_9_"], null),
            ["newton"] = new(nw, ["coreLibrary_300/source/core", "coreLibrary_300/source/physics",
                                  "coreLibrary_300/source/meshUtil", "coreLibrary_300/source/newton",
                                  "packages/dMath", "packages/dContainers", "packages/dCustomJoints"],
                [winpath.P(nwc, "core"), winpath.P(nwc, "physics"), winpath.P(nwc, "meshUtil"), winpath.P(nwc, "newton"), winpath.P(nwc, "pthreads.2"),
                 winpath.P(nw, "packages", "dMath"), winpath.P(nw, "packages", "dContainers"),
                 winpath.P(nw, "packages", "dCustomJoints")],
                w + ["_WIN_64_VER", "_NEWTON_STATIC_LIB", "_CUSTOM_JOINTS_STATIC_LIB", "PTW32_STATIC_LIB"],
                null),
            ["box2d"] = new(bx, ["Box2D"], [bx], w, null),
            ["squirrel"] = new(sq, ["squirrel", "sqstdlib"], [winpath.P(sq, "include")], w, null),
            ["assimp"] = new(asp, ["code"],
                [winpath.P(EXT2, "assimp", "cfg"), winpath.P(asp, "include"), winpath.P(asp, "code"), winpath.P(asp, "code", "BoostWorkaround"),
                 winpath.P(asp, "contrib", "zlib"), winpath.P(irs, "zlib"), winpath.P(asp, "contrib", "unzip"),
                 winpath.P(asp, "contrib", "irrXML"), winpath.P(asp, "contrib", "ConvertUTF"), winpath.P(asp, "contrib", "poly2tri"),
                 winpath.P(asp, "contrib", "clipper")],
                w + ["ASSIMP_BUILD_BOOST_WORKAROUND", "ASSIMP_BUILD_NO_C4D_IMPORTER"], null),
            ["cegui"] = new(ce, ["src"], [winpath.P(EXT2, "cegui", "cfg"), winpath.P(ce, "include")],
                w + ["CEGUI_STATIC", "NOMINMAX"], null),
            ["torque3d"] = new(t3, ["Engine/source"],
                [winpath.P(t3, "Engine", "source"), winpath.P(t3, "Templates", "Full", "source"),
                 .. winpath.order(Directory.EnumerateDirectories(winpath.P(t3, "Engine", "lib")))],
                w + ["UNICODE", "TORQUE_UNICODE", "TORQUE_SHADERGEN", "INITGUID", "PCRE_STATIC",
                     "TORQUE_OPCODE", "ICE_NO_DLL", "BAN_OPCODE_AUTOLINK", "TORQUE_SHARED"],
                null)
        };
    }
    /// <summary>-> [(name, size, first_file, first_line)]; first_file/line None when the line table has no entry.</summary>
    // extbuild.py:116
    public static Lst<(string name, long size, string? file, long? line)> parse_obj(Bytes b) {
        var (nsec, psym, nsym, opt) = (b.U16(2), b.U32(8), b.U32(12), b.U16(16));
        Lst<(string nm, long size, long ptr, long prel, long nrel, long ch)> secs = [];
        foreach (var n in range(nsec)) {
            long o = 20 + opt + 40 * n;
            string name = b.Cut(o, o + 8).Latin1().TrimEnd('\0');
            secs.Add((name, b.U32(o + 16), b.U32(o + 20), b.U32(o + 24), b.U16(o + 32), b.U32(o + 36)));
        }
        long strtab = psym + 18 * nsym;
        Dict<long, string> names = new(); Dict<long, Lst<(long, string)>> by = new(() => []);
        long i = 0;
        while (i < nsym) {
            long o = psym + 18 * i;
            var raw = b.Cut(o, o + 8);
            var (val, sec, typ, cls, naux) = (b.U32(o + 8), b.I16(o + 12), b.U16(o + 14), b.U8(o + 16), b.U8(o + 17));
            string nm;
            if (raw.U32(0) == 0) {
                long off = raw.U32(4);
                nm = b.Cut(strtab + off, b.Index([0], strtab + off)).Latin1();
            }
            else nm = raw.Latin1().TrimEnd('\0');
            names[i] = nm;
            if (sec > 0 && (typ & 0x30) == 0x20 && cls is 2 or 3 && (secs[sec - 1].ch & 0x20) != 0) by[sec].Add((val, nm));
            i += 1 + naux;
        }
        // CodeView: string table (F3), file checksums (F4), line blocks (F2) per function symbol
        Bytes? f3 = null, f4 = null;
        Dict<string, (long, long)> lines = new();                                    // function name -> (fileid, first line)
        foreach (var (nm, size, ptr, prel, nrel, _) in secs) {
            if (nm != ".debug$S" || size < 4) continue;
            Dict<long, long> rel = new();
            foreach (var k in range(nrel)) rel[b.U32(prel + 10 * k)] = b.U32(prel + 10 * k + 4);
            var data = b.Cut(ptr, ptr + size);
            if (data.U32(0) != 4) continue;
            long p = 4;
            while (p + 8 <= data.Count) {
                var (st, ln) = (data.U32(p), data.U32(p + 4));
                long body = p + 8;
                if (st == 0xF3) f3 = data.Cut(body, body + ln);
                else if (st == 0xF4) f4 = data.Cut(body, body + ln);
                else if (st == 0xF2 && ln >= 12) {
                    string? fn = rel.TryGet(body, out var sym) ? names.Get(sym) : null;
                    long q = body + 12, end = body + ln; (long off, long fid, long line)? best = null;
                    while (q + 12 <= end) {
                        var (fid, nl, cb) = (data.U32(q), data.U32(q + 4), data.U32(q + 8));
                        foreach (var k in range(nl)) {
                            var (off, fl) = (data.U32(q + 12 + 8 * k), data.U32(q + 16 + 8 * k));
                            long line = fl & 0xFFFFFF;
                            if (line < 0xF00000 && (best is null || off < best.Value.off)) best = (off, fid, line);
                        }
                        q += max(cb, 12);
                    }
                    if (on(fn) && best is var (_, bf, bl) && !lines.Has(fn!)) lines[fn!] = (bf, bl);
                }
                p = body + ((ln + 3) & ~3L);
            }
        }
        string? fname(long fid) {
            if (f3 is null || f4 is null || fid + 4 > f4.Count) return null;
            long o = f4.U32(fid);
            return f3.Cut(o, f3.Index([0], o)).Latin1();
        }
        Lst<(string, long, string?, long?)> @out = [];
        foreach (var (sec, fs) in by.Items) {
            fs.Sort();
            foreach (var (k, (v, nm)) in enumerate(fs)) {
                long end = k + 1 < fs.Count ? fs[k + 1].Item1 : secs[sec - 1].size;
                if (lines.TryGet(nm, out var fl)) @out.Add((nm, end - v, fname(fl.Item1), fl.Item2));
                else @out.Add((nm, end - v, null, null));
            }
        }
        return @out;
    }
    // extbuild.py:197
    public static string obj_path(string name, string root, string src) => winpath.P(BUILD, name, winpath.relative(src, root).Replace("/", "__") + ".obj");
    /// <summary>Compile one file to `obj` (kept; reused while newer than the source) and parse it; None if it fails.</summary>
    // extbuild.py:201
    public static Lst<(string name, long size, string? file, long? line)>? compile_one(string cl, Dict<string, string> cenv, string src, Lst<string> inc, Lst<string> defs, string obj) {
        if (Path.Exists(obj) && File.GetLastWriteTimeUtc(obj) > File.GetLastWriteTimeUtc(src)) return parse_obj(readBytes(obj));
        Directory.CreateDirectory(winpath.parent(obj));
        // RCEXT_FLAGS: another command line for the probes of readown as well, so that probe and text are compiled alike (a probe with /GS, review 20)
        Lst<string> fl = Environment.GetEnvironmentVariable("RCEXT_FLAGS") is { Length: > 0 } ef ? new(ef.Split(' ').Where(x => x != "")) : FLAGS;
        if (!fl.Contains("/Z7")) fl = [.. fl, "/Z7"];
        Lst<string> args = [cl, "/nologo", "/c", .. fl,
            winpath.suffix(src) == ".c" ? "/TC" : "/TP", "/I", winpath.parent(src)];
        foreach (string d in inc) args.Extend(["/I", d]);
        args.Extend([.. defs.Select(d => "/D" + d), "/Fo" + obj, src]);
        Done p;
        try { p = Py.run(args, env: cenv.Items, timeout: 300, enc: System.Text.Encoding.Latin1); }
        catch (TimeoutExpired) { return null; }
        if (p.returncode != 0 || !Path.Exists(obj)) {
            File.Delete(obj);
            return null;
        }
        return parse_obj(readBytes(obj));
    }
    /// <summary>Line of the brace closing the first '{' at or after line `first` (1-based); None if not found.</summary>
    // extbuild.py:225
    public static long? span_end(string path, long first) {
        if (!_SRC.Has(path))
            try { _SRC[path] = readBytes(path).Latin1().Replace("\r\n", "\n").Replace('\r', '\n').SplitBy("\n"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _SRC[path] = null; }
        var ls = _SRC[path];
        if (!on(ls) || first < 1 || first > ls!.Count) return null;
        long depth = 0; bool seen = false, blk = false;
        foreach (var n in range(first - 1, min(ls.Count, first - 1 + 20000))) {
            string s = ls[n]; long j = 0; char q = '\0';
            while (j < s.Length) {
                char c = s.At(j);
                if (blk) {
                    if (s.StartsAt("*/", j)) (blk, j) = (false, j + 1);
                }
                else if (q != '\0') {
                    if (c == '\\') j += 1;
                    else if (c == q) q = '\0';
                }
                else if (s.StartsAt("//", j)) break;
                else if (s.StartsAt("/*", j)) (blk, j) = (true, j + 1);
                else if (c is '"' or '\'') q = c;
                else if (c == '{') (depth, seen) = (depth + 1, true);
                else if (c == '}' && seen) {
                    depth -= 1;
                    if (depth == 0) return n + 1;
                }
                j += 1;
            }
        }
        return null;
    }
    /// <summary>(cl.exe, environment) of the compiler</summary>
    // extbuild.py:264
    public static (string, Dict<string, string>) env() {
        var (d, e) = rccl.stock();
        return (d + @"\cl.exe", e);
    }
    /// <summary>A COFF object that defines every name: __imp_* as 8-byte data slots (.data), the rest as 16-byte int3 code
    /// stubs (.text). Each unresolved external gets its own address and its PDB public name, so distinct callees stay
    /// distinct (the kit has no CRT / Windows import libraries).</summary>
    // extbuild.py:276
    /// <summary>names the objects reference as undefined data (external, section 0, type not "function"): a probe's `extern int A[64]` must become data, not a code stub, or the reader takes the array
    /// for a function (probe runs/low/claude/leafold/ul.cpp k3).  Objects in the big format are not read</summary>
    public static Set<string> data_externs(IEnumerable<string> objs) {
        Set<string> R = new();
        foreach (var f in objs) {
            byte[] b; try { b = File.ReadAllBytes(f); } catch (IOException) { continue; }
            if (b.Length < 20 || BitConverter.ToUInt16(b, 0) != 0x8664) continue;
            long ps = BitConverter.ToUInt32(b, 8), ns = BitConverter.ToUInt32(b, 12), st = ps + 18 * ns;
            if (ps <= 0 || st > b.Length) continue;
            for (long k = 0; k < ns; k++) {
                long o = ps + 18 * k; short sec = BitConverter.ToInt16(b, (int)o + 12); ushort ty = BitConverter.ToUInt16(b, (int)o + 14); byte cls = b[o + 16], aux = b[o + 17];
                uint val = BitConverter.ToUInt32(b, (int)o + 8);
                if (sec == 0 && cls == 2 && val == 0 && (ty & 0x20) == 0) {
                    string n; if (BitConverter.ToUInt32(b, (int)o) == 0) { long so = st + BitConverter.ToUInt32(b, (int)o + 4); int e = (int)so; while (e < b.Length && b[e] != 0) e++; n = System.Text.Encoding.Latin1.GetString(b, (int)so, e - (int)so); }
                    else { int e = 0; while (e < 8 && b[o + e] != 0) e++; n = System.Text.Encoding.Latin1.GetString(b, (int)o, e); }
                    R.Add(n);
                }
                k += aux;
            }
        }
        return R;
    }
    public static void stub_obj(string path, Set<string> names, Set<string>? dataNames = null) {
        var imp = sorted(names.Where(n => n.StartsWith("__imp_") || dataNames is not null && dataNames.Has(n)));
        var code = sorted(names.Where(n => !n.StartsWith("__imp_") && !(dataNames is not null && dataNames.Has(n))));
        long DSTEP = dataNames is not null && imp.Any(n => dataNames.Has(n)) ? 0x100000 : 8;  // data of a probe may be an array: room for it (review 13: 4 KB let an array of 1,500 ints run into the next stub; review 14: 64 KB one of 16,384)
        byte[] text = new byte[16 * code.Count], data = new byte[DSTEP * imp.Count];
        Array.Fill(text, (byte)0xcc);
        long hdr_end = 20 + 40 * 2;
        List<byte> syms = [], strtab = [0, 0, 0, 0];
        long nsyms = 0;
        foreach (var (sec, lst, step, typ) in new[] { (1L, code, 16L, 0x20L), (2L, imp, DSTEP, 0L) })
            foreach (var (i, n) in enumerate(lst)) {
                var nb = n.Encode("latin-1");
                if (nb.Count <= 8) syms.AddRange([.. nb.b, .. new byte[8 - nb.Count]]);
                else {
                    syms.AddRange([.. U32(0).b, .. U32(strtab.Count).b]);
                    strtab.AddRange([.. nb.b, 0]);
                }
                syms.AddRange([.. U32(i * step).b, .. U16(sec).b, .. U16(typ).b, 2, 0]);
                nsyms += 1;
            }
        U32(strtab.Count).b.CopyTo(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(strtab));
        long p_text = hdr_end;
        long p_data = p_text + text.Length;
        long p_sym = p_data + data.Length;
        List<byte> @out = [.. U16(0x8664).b, .. U16(2).b, .. U32(0).b, .. U32(p_sym).b, .. U32(nsyms).b, .. U16(0).b, .. U16(0).b];
        void head(string name, long size, long at, long flags) =>
            @out.AddRange([.. name.Encode().b, .. new byte[8 - name.Length], .. U32(0).b, .. U32(0).b, .. U32(size).b, .. U32(size != 0 ? at : 0).b, .. U32(0).b, .. U32(0).b, .. U16(0).b, .. U16(0).b, .. U32(flags).b]);
        head(".text", text.Length, p_text, 0x60500020);
        head(".data", data.Length, p_data, 0xC0500040);
        File.WriteAllBytes(path, [.. @out, .. text, .. data, .. syms, .. strtab]);
    }
    // extbuild.py:304
    public static (string dll, string pdb, long objs, (long, long) left, Set<string> unres) link(string name, string cl, Dict<string, string> cenv) {
        var objs = winpath.order(Directory.EnumerateFiles(winpath.P(BUILD, name), "*.obj"));
        string @out = winpath.P(BUILD, name, "link");
        Directory.CreateDirectory(@out);
        string dll = @out + "\\" + name + ".dll", pdb = @out + "\\" + name + ".pdb";
        string rsp = @out + "\\objs.rsp";
        string stub = @out + "\\stubs.obj";
        string lk = winpath.parent(cl) + "\\link.exe";
        Lst<string> @base = [lk, "/nologo", "/DLL", "/NOENTRY", "/DEBUG", "/INCREMENTAL:NO", "/OPT:NOREF", "/OPT:NOICF",
            "/NODEFAULTLIB", "/FORCE:MULTIPLE", "/FORCE:UNRESOLVED", "/MACHINE:X64", "/OUT:" + dll,
            "/PDB:" + pdb, "@" + rsp];
        Set<string> unres = new(), left = new();
        Done p = null!;
        foreach (var attempt in range(2)) {                     // pass 1 lists the unresolved externals, pass 2 links their stubs
            Lst<string> lst = on(unres) ? objs + [stub] : objs;
            save(rsp, "\n".Join(lst.Select(o => F("\"%s\"", o))));
            p = Py.run(@base, env: cenv.Items, timeout: 1800, enc: System.Text.Encoding.Latin1);
            var found = set(UNRES.findall2(p.stdout).Select(q => on(q.Item1) ? q.Item1 : q.Item2));
            if (attempt == 0) {
                unres = found;
                // thread-local variables: the image needs a directory of its own, which the CRT's tlssup makes (RdrTLSAccess 101e2430 reads gs:[0x58][_tls_index] + the variable's
                // place in .tls): without it the reader cannot tell the index load from any other (probe runs/low/claude/leafold/tl.cpp)
                bool tls = unres.Has("_tls_index");
                if (tls) { objs = objs + [tls_obj(@out, cl, cenv)]; unres.Discard("_tls_index"); }
                if (!on(unres) && !tls) break;
                if (on(unres)) stub_obj(stub, unres, data_externs(objs));
            }
            left = found;
        }
        if (!Path.Exists(dll)) throw new RuntimeError("link failed: " + p.stdout.Cut(-2000));
        return (dll, pdb, objs.Count, (unres.Count, on(unres) ? left.Count : 0), unres);
    }
    /// <summary>an object that gives a linked image the thread-local directory the CRT's tlssup gives it: the start and end of .tls, the index variable, the directory itself</summary>
    static string tls_obj(string dir, string cl, Dict<string, string> cenv) {
        string src = dir + "\\tlssup.c", obj = dir + "\\tlssup.obj";
        save(src, string.Join("\n", [
            "#pragma section(\".tls\", read, write)", "#pragma section(\".tls$ZZZ\", read, write)",
            "__declspec(allocate(\".tls\")) char _tls_start = 0;", "__declspec(allocate(\".tls$ZZZ\")) char _tls_end = 0;",
            "unsigned long _tls_index = 0;",
            "typedef struct { unsigned __int64 s, e, i, c; unsigned long z, ch; } TD;",
            "const TD _tls_used = { (unsigned __int64)&_tls_start, (unsigned __int64)&_tls_end, (unsigned __int64)&_tls_index, 0, 0, 0 };", ""]));
        var p = Py.run([cl, "/nologo", "/c", "/GS-", "/TC", "/Fo" + obj, src], env: cenv.Items, timeout: 300, enc: System.Text.Encoding.Latin1);
        if (p.returncode != 0 || !Path.Exists(obj)) throw new RuntimeError("tlssup failed: " + p.stdout.Cut(-1000));
        return obj;
    }
    /// <summary>Name to look for at the declarator: last scope component without template arguments.</summary>
    // extbuild.py:333
    public static string unqual(string pname) {
        string s = re.sub("<[^<>]*>", "", re.sub("<[^<>]*>", "", re.sub("<[^<>]*>", "", pname)));
        string last = s.SplitBy("::")[-1].Strip();
        if (last.StartsWith("operator")) return "operator";
        return last;
    }
    // extbuild.py:342
    public static long? decl_start(Lst<string> ls, long first, string pname) {
        string @base = unqual(pname);
        if (!on(@base) || re.match(@"~?[A-Za-z_]\w*$", @base) is null) return null;
        var pat = re.compile(@base != "operator" ? @"(?<![\w.>])" + re.escape(@base) + @"\s*\(" : @"\boperator\b");
        foreach (var n in range(first, max(0, first - 200), -1)) {                   // long parameter / initialiser lists: up to 200 lines
            string st = ls[n - 1].Strip();
            if (n < first && (st.EndsWith(";") || st is "}" or "};")) return null;   // a statement or the previous definition: not a declarator
            if (pat.Has(ls[n - 1])) {
                long d = n;
                while (d > 1 && d > n - 3) {
                    string prev = ls[d - 2].Strip();
                    if (!on(prev) || prev.EndsWith(";", "}", "{", "*/") || prev.StartsWith("#", "//", "/*", "*")) break;
                    d -= 1;
                }
                return d;
            }
        }
        return null;
    }
    /// <summary>(line of the first '{' at or after line a, whether a ';' outside parentheses comes before it).</summary>
    // extbuild.py:365
    public static (long?, bool) opening(Lst<string> ls, long a) {
        long d = 0; bool semi = false;
        foreach (var n in range(a, min(ls.Count, a + 200) + 1))
            foreach (char c in BLANK.sub("", ls[n - 1])) {
                if (c == '{') return (n, semi);
                if (c == '(') d += 1;
                else if (c == ')') d = max(0, d - 1);
                else if (c == ';' && d == 0) semi = true;
            }
        return (null, semi);
    }
    /// <summary>the include folders of a project's own unit u: every folder "include" below it, then its include and src</summary>
    public static Lst<string> unit_inc(string root, string u) =>
        winpath.order(winpath.below(winpath.P(root, u)).Where(x => Directory.Exists(x) && winpath.name(x).ToLowerInvariant() == "include" && !bundled(winpath.relative(x, root) + "/x")))
            + [winpath.P(root, u, "include"), winpath.P(root, u, "src")];

    /// <summary>[(source file, include folders)] of a project</summary>
    // extbuild.py:381
    public static Lst<(string src, Lst<string> inc)> units(string name, Tree t) {
        string root = t.root;
        Lst<(string, Lst<string>)> @out = [];
        foreach (string d in t.dirs)
            foreach (string p in winpath.order(winpath.below(winpath.P(root, d))))
                if (winpath.suffix(p) is ".c" or ".cpp" && !bundled(winpath.relative(p, root))) {
                    var inc = list(t.inc);
                    foreach (string u in t.units ?? [])
                        if (winpath.relative(p, root).StartsWith(u + "/")) inc.Extend(unit_inc(root, u));
                    @out.Add((p, inc));
                }
        return @out;
    }
    /// <summary>[f(x) for x in items] with n threads: the results in the order of the items, each as soon as it and those before it are there</summary>
    public static IEnumerable<R> threads<T, R>(IReadOnlyList<T> items, long n, Func<T, R> f) {
        var res = new TaskCompletionSource<R>[items.Count];
        for (int i = 0; i < res.Length; i++) res[i] = new();
        int next = -1;
        for (long k = 0; k < min(max(n, 1), items.Count); k++)
            new Thread(() => {
                for (int i; (i = Interlocked.Increment(ref next)) < res.Length;)
                    try { res[i].SetResult(f(items[i])); } catch (Exception e) { res[i].SetException(e); }
            }, 1 << 26) { IsBackground = true }.Start();
        foreach (var r in res) yield return r.Task.GetAwaiter().GetResult();
    }

    // extbuild.py:397
    public static void main(Lst<string> a) {
        if (a.Count < 2 || !a[0L].In("objects", "link")) {
            print(DOC);
            throw new SystemExit(1);
        }
        long w = next(a.Where(x => x.StartsWith("workers=")).Select(x => int64(x.Cut(8))), 2);
        var (cl, cenv) = env();
        foreach (string name in a.Cut(1).Where(x => !x.Contains('='))) {
            var t = trees()[name];
            if (a[0L] == "link") {
                var q = link(name, cl, cenv);
                print(name, F("(WindowsPath('%s'), WindowsPath('%s'), %d, (%d, %d))", q.dll.Replace('\\', '/'), q.pdb.Replace('\\', '/'), q.objs, q.left.Item1, q.left.Item2));
                continue;
            }
            var U = units(name, t);
            var R = list(threads(U, w, u => compile_one(cl, cenv, u.src, u.inc, t.defs, obj_path(name, t.root, u.src))));
            print(name, "files", U.Count, "compiled", count(R, r => r is not null), "functions", sum(R.Where(on), r => r!.Count));
        }
    }
}
