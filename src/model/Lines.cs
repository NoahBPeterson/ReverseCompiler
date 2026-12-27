namespace model;

/// <summary>Line numbers of the back end (vlines.c): every function counts its lines itself, pieces of source files get the next free numbers.
/// Record of a piece: +0 next, +4 previous, +8 first and +0xc last number, +0x10 line in the file, +0x14 file name, +0x18, +0x1c inlined body, +0x20 candidate whose body is being read.
/// Thread: +0x11538 first piece, +0x1153c last, +0x11540 the one found last, +0x11544 begin a new piece, +0x11548 numbers given out, +0x1154c file name, +0x11550, +0x11554 candidate</summary>
public static class Lines {
    static void set(Mem m, long off, long v) => m.w32(m.tls + off, v);
    /// <summary>LinSetLinenum 10198a60: the number of a line of the current file. At most 1,000 lines further on it still belongs to the last piece</summary>
    public static long number(Mem m, long line) {
        if (line == 0) return 0; long last = m.T(0x1153c);
        if (last != 0 && m.T(0x11544) == 0 && m.u32(last + 0x14) == m.T(0x1154c) && m.u32(last + 0x20) == m.T(0x11554)) {
            long first = m.u32(last + 8), shift = m.u32(last + 0x10) - first, reached = m.u32(last + 0xc) + shift;
            if (reached <= line && line <= reached + 1000) { long n = line - shift; if (n > m.T(0x11548)) { m.w32(last + 0xc, n); set(m, 0x11548, n); } return n; }
        }
        long next = m.T(0x11548) + 1, r = m.alloc(0x24); set(m, 0x11544, 0); set(m, 0x11548, next); if (last == 0) set(m, 0x11538, r); else m.w32(last, r);
        m.w32(r + 4, last); m.w32(r + 8, next); m.w32(r + 0xc, next); m.w32(r + 0x10, line); m.w32(r + 0x14, m.T(0x1154c)); m.w32(r + 0x18, m.T(0x11550)); m.w32(r + 0x20, m.T(0x11554)); set(m, 0x1153c, r); return next;
    }
    /// <summary>RdrPragma 100bdf30, kinds 1 and 0x24: from here on the instructions carry this line</summary>
    public static void at(Mem m, long func, long line) { if (line == 0) return; long n = number(m, line); set(m, 0xdcb0, n); n -= m.u32(func + 0x48); m.line = n is >= 0 and < 0x10000 ? n : 0xffff; }
    /// <summary>node 0x56 of RdrGetTuples 10129be0: another source file</summary>
    public static void file(Mem m, long record) { set(m, 0x1154c, m.u32(record + 8)); set(m, 0x11550, m.u32(record + 0xc)); set(m, 0xdcb0, 0); m.line = 0; }
    /// <summary>LinVirtualToPhysicalExtended 10194250 and LinSetFilename 101ee040: the file the current line belongs to becomes the current one</summary>
    public static void back(Mem m) { long r = piece(m, m.T(0xdcb0)); set(m, 0x1154c, r == 0 ? 0 : m.u32(r + 0x14)); set(m, 0x11550, r == 0 ? 0 : m.u32(r + 0x18)); }
    /// <summary>MscSetSkipLinenumber 10198a10: the line 0xfeefee, which a debugger steps over</summary>
    public static void skip(Mem m, long func) { if (m.T(0x1154c) == 0) return; at(m, func, 0xfeefee); }
    /// <summary>LinResetInfo 10194ed0: a function begins; the body of an inlined one goes on with the numbers of the function around it</summary>
    public static void begin(Mem m) { if (m.T(0xdd30) == 0 && m.T(0x6a8) == 0) { set(m, 0x1153c, 0); set(m, 0x11538, 0); set(m, 0x11548, 0); set(m, 0x11554, 0); } set(m, 0x11540, 0); set(m, 0x1154c, 0); set(m, 0x11544, 1); }
    /// <summary>LinVirtualToLineRange 100c0220</summary>
    static long piece(Mem m, long n) { if (n == 0 || n > m.T(0x11548)) return 0; long r = m.T(0x11540) is var h && h != 0 ? h : m.T(0x1153c); while (!(m.u32(r + 8) <= n && n <= m.u32(r + 0xc))) r = m.u32(r + (m.u32(r + 8) <= n ? 0 : 4)); set(m, 0x11540, r); return r; }
    /// <summary>LinReleaseInlineeLineNumber 101977d0: the numbers given out since `count` are free again</summary>
    public static void release(Mem m, long count, long name) { long r = piece(m, count); if (r == 0) set(m, 0x11538, 0); else m.w32(r, 0); set(m, 0x1153c, r); set(m, 0x11540, r); set(m, 0x1154c, name); set(m, 0x11544, 1); set(m, 0x11548, count); set(m, 0x11554, 0); }
    /// <summary>LinSetInlineeLineNumber 10196b30 as called by ConsiderCandidate 1010b9a0: with debug data the numbers of an inlined body stay, without they are given back</summary>
    public static void joined(Mem m, long callee, long count, long name) {
        if ((m.u32(m.u32(m.u32(callee) + 8) + 0x394) & 0x1000) != 0 && m.T(0x1154c) != 0) throw new NotImplementedException("MergeInlineeLexicalScope 1016eb60: records of inlined bodies for debug data");
        release(m, count, name);
    }
}
