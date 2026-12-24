# Reference: commands, data structures, numbers

All commands run from the project folder. `dotnet publish src` builds the program (`README.md`); the compiler, the checker and the game files lie in `local/`. `bin/rc NAME` runs the module or script NAME.

## Everyday commands

    bin/rc rcread show 0x142107c80                 whole reader on one function: best text and rows (this one is exact: 0 rows)
    bin/rc rcread rt SAMPLE.. tag=x [n=N] [procs=2] [secs=12] [tops=2]        a sample, results to runs/low/<tag>.jsonl
    bin/rc rcread bench SAMPLE.. tag=X procs=2 secs=12 tops=2                 a benchmark, results to runs/rcbench_<sample>_<tag>.jsonl
    bin/rc rcbench table NAME..                    whole-game estimate by size class

    bin/rc first N SEED OUT [MIN MAX]         first text (no search) of N random functions -> runs/low/OUT.json, OUT_skel.json (about 5 minutes for 8,000)
    bin/rc cmpf OLD NEW                       two such runs compared: exact, gained, lost, by size
    bin/rc optcmp OPT=VALUE[,..] ADDR..|@LIST.json|N SEED [MIN MAX] [text=1]      an option against the default
    bin/rc opttest N SEED opt1,opt2           which functions a rule changes, rows with and without it
    bin/rc whichopt ADDR..                    which option changes the first text of a function
    bin/rc oneall LIST.json OUT SECS [PROCS]  whole reader on a list
    bin/rc vocab ADDR..|@LIST from=FILE.jsonl [out=] [rounds=10] [procs=1] [full=1]    can the reader write the true form at all?
    bin/rc cmpb OLDTAG NEWTAG SAMPLE..        two benchmarks compared
    bin/rc ft ADDR+                           first text with the differing rows side by side
    bin/rc restv ADDR..                       whole reader: differing rows of the best text, and the text
    bin/rc doccheck                           files that the documents name but that do not exist

The eleven open-source projects as a second test set (every source is known):

    bin/rc firstx PROJECT[,..]|all N SEED OUT [rec=0|1|both]     first text of N functions per project (rec=0: without debug records) -> runs/low/OUT.json
    bin/rc xmiss PROJECT ADDR [opt]           one miss: source, first text, rows, and the compiler's own list of the true source against ours
    bin/rc xcensus OUT MAXROWS MAXN SEED RUN ..   the same differences for many misses
    bin/rc feat GAMERUN RUN ..                what the functions contain, share and exact share, game next to projects (names of runs without path)

`runs/low/OUT.json` of `first` holds `[addr, size, rows or None, error, [[tag, [game rows], [our rows]], ..]]`, cut to 14 regions of 12 rows.

## Reading the compiler

    bin/rc c2read NAME --full          a routine of the back end, decompiled (also by address); --who NAME callers; --grep REGEX; --c1 the front end
    bin/rc c2asm NAME                  the same routine disassembled (needed for values in eax and arguments in registers, which the decompiled text loses)

`local/c2decomp/functions.tsv` lists address, size, name, number of callers, addresses of callees; `local/c2decomp/fn/<address>_<name>.c` holds one routine each (11,293 files). When searching names leave
out `std::`. Pieces moved out of line (102cxxxx, 102dxxxx) exist only as machine code: `c2asm.read(va, n)`.

## Asking the running compiler

    bin/rc cppprobe show "cmp|int|<"                              what small constructs become: source and code of 2,684 own probes (key contains the text)
    bin/rc cppprobe lookup "cmp ecx, edx | cmovl edx, ecx | mov eax, edx | ret 0"      every construct that gives exactly this code
    bin/rc rcfork ADDR --lists opt|late                           first pass after which the true source's and the reader's lists differ
    bin/rc rcfork A.cpp B.cpp --name SUBSTR [--name2 S]           the same for two sources
    bin/rc rcfix show ADDR [--point P]                            fixed-point test of stage B for one function
    bin/rc rcreg ADDR [k=v ..] [all]                              first register decision that differs from the game, with its reason
    bin/rc rcord ADDR                                             first scheduling decision per block that differs
    bin/rc rcncol FILE.cpp [--tuples] [--raw] --flags "/O2 .."    what the register allocator saw and decided
    bin/rc rcstack - --src FILE --flags "/O2 .." --fn NAME show   frame slots (also check, swap)
    bin/rc rcfire FILE.cpp [--vs B.cpp] [--fam REGEX] [--all]     which routines act on a source
    bin/rc rcforce build | record FILE.cpp | sweep TAG ADDR..     single decisions turned round
    bin/rc rcopen run TAG ADDR|SAMPLE.. [out=] [secs=5] [procs=2] which decisions the reader still reads wrongly (TAG: a result file of `rcread rt` or `oneall`)

Tracer: `var t = new rctrace.Tracer()`, `t.on(NAME, enter: (t, c) => .., leave: (t, c, saved) => ..)`, `c.ecx`, `c.edx`, `c.eax`, `c.esp`, `t.arg(c, i)`, `t.u32/i32/u16/u8(address)`, `t.tls()`, `t.va(x)` (image address to
runtime address), `t.run(text, flags)`. Name of the function being compiled: `var il = new rcil.IL(t); t.cstr(t.u32(t.u32(il.func()) + 4), 400)`. The instruction list as text inside a hook: `var F = il.read(); il.text(F.Cut(lo, hi))`.

## Interfaces

A module is a static class with the module's name (`src/rc/rcread.cs`, class `rcread`), called exactly as written here; a missing value is `null`. Conventions, the library in `src/base/` and how a new command is
added: `src/README.md`.

- `rcpath.ROOT`, `rcpath.in_project("runs/low/x.json")`; `rcbase.flags_for(addr)`, `rcbase.true_source(addr)`.
- `rccl.compile_text(text, flags)` -> `Res` with `rc out listing funcs`; `r.funcs[name].ins` have `.text .off .line`.
- `rccmp.game(va, size)`; `rccmp.compare(G, O, obj)`; rows have `.mn` and `.ops` (one string).
- `rcfn.Fn(va, size)`: `.ins` (`.text`, `.size`, `.mn`, `.ops`), blocks with `idx start end succ pred term addr` (start and end are INDICES, `term` is jcc, jmp, fall, ret or tail, `succ[0]` the jump target, `succ[-1]` the next
  block); `Fn.rsp` is a dict; an operand has `k reg w(bits) hi val base index scale disp seg target`. `rcfn.CC`, `rcfn.NEG`.
- `rcread.L0_flags(addr)` list of flag sets; `rcread.start(addr, opts)`; `rcread.lifted(addr)`; `rcread.one((addr, opts))`;
  `rcread.search(s, va, size, flags, cap: 200, rounds: 6, secs: 12.0, log: null, width: 3, first: 3, deep: false)`; `rcread.dist(result)`; `new rcread.Src(text)`.
- `new rclow.Lift(addr, opts)` with `opts` an `Obj` of options, `Lift.dump()` returns text; `rcmem.of(statement)`, `rcmem.clash(a, b, ctx)`.
- `rcbatch.run([(key, text, va, size)], flags, per: 60)` -> per key a `rccmp.Res`: ok, rows, diff, G, O (or err).
- `rcbench.flag_sets_of(addr, G)`, `rcbench.guess_sets(addr, G)`, `rcbench.sample(name)`; `rctruth.size_of`, `has_truth`, `verified`, `truths`; `rcprint.truth_cap(addr)["text"]` a verified source.
- `rceh.info`, `depth`, `cells`, `owner`, `pieces`; `rcobj.raised(text, va)`, `rcobj.WHY[va]`.
- `rcreg.study([(key, text, va, size)], flags)`, `rcreg.reason(report)`.
- `rcil0.capture(text, flags, point: "GlobalOptimize:enter", timeout: 300, seq: null, span: null, only: null)` -> `Cap` with `rc out funcs seq`, rows in `F.rows`; `new rcprint.Canon(F).lines`.
- `rcfork.steps(text, flags, name, routines, (first, last))`, `rcfork.firstlist(X, Y, n)`, `rcfork.callees(NAME)`; `rcfix.truth(addr, "opt")`, `rcfix.trip`.
- `pdbfull.get(addr)`: name static size return class this_const params locals reglocals sites file obj lines blocks types tier dev_rva (39,166 functions have a record).
- `rcpe.image()`: `.secs` tuples, `.base`, `.read(va, n)`. Another project in the place of the game: `rcext.use(project, record)`.
- Lists: `local/f4check/function_index.json` ["functions"] 273,118 entries (kinds pdata, leaf, leaf_split, leaf_lea, import_stubs); `size_opt_functions.json` 4,984 functions built for size.

## The compiler's instruction list (tuples)

Tuple kinds: 1 REG, 2 SYM, 3 DATAADDR, 4 CODEADDR, 5 EA, 6 INDIR, 7 INTCONST (value at +0x28, +0x2c), 8 FLOATCONST, 0xa REGSET, 0xb points-to, 0xc INSTR, 0xe call, 0xf return, 0x10 QUESTION, 0x11 branch, 0x13 switch,
0x16 pragma, 0x17 entry, 0x19 block, 0x1a scope, line, label. Fields: +4 next, +0xd bit 0 = instruction, +0x10 type, +0x18 previous, +0x30 sources, +0x34 destinations.
Symbol kinds: 3 compiler temporary, 4 local, 5 parameter, 0xc part symbol, 0xd a constant's register; base symbol at +0xc, symbol number at +0x20.

Operations of the first and the optimizer's list: 0x50d argument assignment, 0x510 assign, 0x511 volatile store, 0x512 volatile load, 0x514 convert, 0x515 NOT, 0x516 NEG, 0x517 written parentheses around a float, 0x524 struct by
value, 0x525 struct copy, 0x527 struct value (first list), 0x528 return, 0x52c ADD, 0x52d SUB, 0x52e MUL, 0x530 SHL, 0x531 AND, 0x532 OR, 0x533 XOR, 0x534 DIV, 0x535 REM, 0x537 SHR, 0x53d compare, 0x53f to 0x544 assertions,
0x545 call, 0x546 branch, 0x547, 0x103, 0x104 jumps, 0x54d arc jump, 0x550 switch, 0x552 QUESTION, 0x553 intrinsic (number at +0x48), 0x577, 0x579, 0x581 markers, 0x590, 0x594 label, 0x595, 0x596 prologue, 0x597 epilogue marker,
0x598, 0x599 scopes, 0x5a3, 0x5a4 inline markers.
Machine operations: 3 add, 0xa and, 0x32 cmp, 0x57 comis, 0x7e save to home, 0x81 push, 0x82 ret, 0xf7 inc, 0xff conditional jump, 0x110 zero, 0x114 lea, 0x13b mov, 0x141 restore, 0x159 movss, 0x161 mov32, 0x16d or(-1), 0x213 repz ret,
0x29e sub, 0x2a4 test, 0x2a5 ucomis.
Relations: 1 equal, 2 not equal, 3 to 6 signed, 7 to 10 unsigned.
Registers (`rcil.regname(i)`): 1 rax, 2 rcx, 3 rdx, 4 rbx, 5 rsp, 6 rbp, 7 rsi, 8 rdi, 9 to 16 r8 to r15, then the 32-, 16- and 8-bit names.

## Order of the passes

ReadFunction (GlobalOptimize 1009c270) -> dop2_Codegen (Lower ..) -> Peeps -> FgEarlyTailDup, Globregs, NColor (register allocator) -> stack, prologue, epilogue -> FgSimpleBranchPredict, FgDoLateFlowOpts(f, 0) -> LoFinalLower 100b00b0,
FgThreadDFOAndFreeDeadCode, LateGlobalOptimize 1007bac0, MdmEarlyExits -> dop2_FinalFlowOpts 100486d0: FgDoLateFlowOpts(f, 2), FgCodeMotion, MdmOptimizeProlog, FgCoalesceLabels -> MscClean, Schedule 100bf7e0, LoFinalRunAtEnd ->
encoding. Registers are assigned BEFORE the scheduler moves instructions.

Register allocator in short (details in `docs/compiler/rc_passes.md` section 6): six classes; in a single block the priority is number of tuples minus length of life; order rax, rcx, rdx and callee-saved ones already in use, then r8 to r11, then rbx,
rdi, rsi, rbp, then r14, r15, r12, r13; the partner list comes first.
