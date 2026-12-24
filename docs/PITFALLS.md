# Pitfalls

Things that were believed and turned out wrong, or that cost time more than once. Read the headings before you start, and the matching part before you change
something there.

## About the compiler: conclusions that were wrong

Calls and arguments
- A complete scan of a callee's code is not the number of arguments of a call to it. An extra unused parameter is invisible.
- Storing an incoming register to its home cell does not mean the parameter was written to memory by the source. Only a store in FRONT of the prologue says so.
- `ecx` at entry is not always the first argument. Stores to the stack in front of an unknown call may be its fifth and later arguments.
- A complete return in `rax` on every way does not mean the function returns a value; scratch registers near the return are no reliable sign either (use the
  allocator's walk, options `keep` and `rpast`).
- An extra unused fourth parameter does not move a small local to the fourth home cell.
- An adjustor thunk needs the function in BOTH bases.

Values and types
- "A write of al alone means a byte result" is wrong over a register that was cleared before. A byte result does not fit every `movzx eax,r8; ret`.
- `mov eax,1` does not prove a 4-byte variable. `movzx r32,m8; test r32,r32` is a variable with a second reader.
- 2-byte constants 0x8000..0xffff in a 32-bit `mov` are unsigned. `(u4)x` on a 2-byte index loses the conversion. `*(s4*)p = 4294967295u` turns back into -1: the
  type of the store has to be u4. Two stores of -1 stay immediates.
- A bit test through a shift is a 2-byte bit field.
- `cmov` does not prove `?:`. Float `a > b ? a : b` never becomes `maxss`.
- "comis without a parity jump means /fp:fast" is wrong in both directions.
- "The lowest address of a float value is the literal" is wrong. The public symbols `__real@..` say which one is.
- Position of a copied exit does not decide between one return and several.

Memory
- `&x;` does not make a variable address-taken. A read counts at the statement that consumes it. A dead load is a volatile read (into the pointer's own register
  only as a STRUCT read).
- "A local object never overlaps what is reached through a pointer" is wrong. Two accesses through pointers with different offsets are known apart only with the same
  base number. A plain pointer copy, a placement-new constructor, and integer, loaded or returned pointers do NOT keep the order of stores.
- Writing a kept address out at every use is worse (29 against 80 exact). Naming a load does not keep it in front of another load.
- 16-byte zero stores at the frame are saves of xmm6 and xmm7 outside the entry block. `prefetchw` is added by the compiler.
- Frame slots shared by two variables come from SCOPES. An object below the return address follows the 16-byte rule. The threshold for a frame is the sum of the sizes
  rounded up to 16. `__chkstk` leaves the argument registers alone.
- A home cell the register saves pass over is occupied, also by a result that is stored and never read (341 of 607 skipped cells come from an interlocked operation).

Flow
- `FgThreadDFOAndFreeDeadCode` does not thread jumps. Neither `FgSimpleFoldCmps` nor `GoptRangeCmpFold` nor `FgCompareMerge` joins two equality tests; btopt does.
- `FgDoCommonHeadMerge` 10177ff0 merges equal code in FRONT of jumps to a label nothing falls into.
- A constant returned on several ways is ONE return, copied by `FgEarlyTailDup` (a constant counts as one instruction).
- `FgTryLoopInversion` 100b48c0 and `FgReturnValueMerge` run only with the speed flag off. `LgFindTryInLoop` keeps loops with a state change unrotated.
- No spelling of a WRITTEN loop guard brings the entry test in front of the prologue. Giving every counted loop its index back is not a better default.
- "Values in front of a compare that only both arms need were merged from the arms" is wrong as a default.
- The block of a conditional tail jump must stand directly behind the branch.
- The SCHEDULER moves loads across additions. Source order of a tuple's operands is not the order of evaluation.
- The gate for `lea` is not `PpSsaALUToLea`. `MscProcessSwitches` 100f8ea0 is the parser of the command line.

Exceptions and thread-local storage
- An EMPTY destructor body drops the exception state. A text with `extern "C"` callees loses every exception state (`rcbatch._EXT.sub`, `final1` take that away).
- `rceh.funclet(va)` returns a tuple for ANY function. Use `rceh.owner` or `data/ehparent.json` to ask whether something is a piece.
- Functions with thread-local storage need `/O1`. The flag set of a file may contain `/TC` (C, not C++).

What does NOT limit the reader
- Register choices, numbers of arguments, helper functions, gotos, the width or depth of the search. What is missing are ALTERNATIVES, source forms the reader cannot
  write yet.
- The callee record is not a common cause. Symbol numbers are no lever of weight for float functions.
- Debug information does not mark all expanded helpers, and only 39,166 of 262,337 functions have a debug record.

## About the tools

- `rcread.start(addr, opts)` is the reader's start text; `rclow.text(addr, {})` is not the same.
- Exact means `best_rows == 0` with status ok or thunk. An early table counted exact thunks as misses.
- The class `Lift` has several hundred fields and methods in six files. The compiler reports a name that is defined twice; it does not report two rules that write the same field (`self.slots`, `based`, `handed`, `held` and
  `livein` were all confused at merges).
- In `rclow.leftover` the loop over uses exists TWICE (also in `floats`).
- After `webs()` the nodes `s.d` and `r` hold INT numbers of variables, and `n.d` can be None. `b.succ` can contain an id beyond the list.
- Alternatives have to raise the printer's own `Unsupported`, nothing else.
- A text that grew to 1.45 MB hung the reader: `rcbatch.grown`, `LONG = 12000`.
- `P __restrict a1` is a syntax error, the typedef `PR` is the way. Calls of the function itself have to be printed as `rt_fn`.
- Texts for probes need `{` on its own line. A one-line `if (C) return;` is parsed as one block. `rcread.pretest` wants the OPENING line of the guard.
- `rcfork A B --lists late` ignores `--lists`. `rcun.undo` renumbers `r["i"]`. The ordinals rcil gives to functions do not identify them: `rcil --fn N` can show another
  function in every run, because the compiler works in several threads.
- `rctruth.has_truth` True does not guarantee a captured list (36 of 137).
- `pdbfull` gives parameter types WITHOUT the struct or class prefix.
- A float operand from read-only data is not always a literal: it can be a variable with a name (`data/flt_fvars.json` lists those of the game).
- In a call leaf of kind 4 the target is a front-end record (pointer to the name at +4). The relation of a compare sits at +0x3c of the QUESTION and at +0xf of the branch tuple.
- The decompiled text of c2.dll loses return values in `eax` and arguments in registers. Take `c2asm` or the tracer for those.
- `rcstack` gets its flags through the shell: `export MSYS_NO_PATHCONV=1` first.

## About measuring

- Rows say little when only the order of registers moves. Look at `*_skel.json` (instructions without registers, frame places and order) before calling a rule worse.
- A table of one option on the functions the rule was built on hides its faults. Before and after on functions nobody looked at shows them.
- Stored differences of `first` are cut to 14 regions of 12 rows. `deaddef` reports "xorps written again" wrongly.
- Random draws of `first` may contain holdout functions: use them as counts.
- A result must not depend on what the same process did before. Until 2026-12-23 two runs of the same code over 8,000 functions differed in 2 to 6 functions (a cache whose key lacked the depth of the search, sets walked in
  the order of memory addresses). Since then two runs are identical, so every difference between two versions comes from the change.
- A queued run cut by `timeout` behind `| tail` looks like a success: write to a log file. A killed run can leave its `cl.exe` child alive.
- A list of addresses with CR line ends silently leaves only the last function.
- Before and after with one working copy: `agents/NAME/bin/rc first ..` is the changed program, `bin/rc first ..` the project's; when `src/` has moved on since the copy was made, build `agents/NAME/base` instead (`dotnet publish agents/NAME/base -o agents/NAME/basebin`).
- While a run is going on, the files of its program are locked: `dotnet publish src` fails. Build a changed program in a working copy, or wait for the run.
- Very long shell commands are refused on Windows; regular expressions over the 7,500 lines of `rclow` can hang. Save code with an editor tool.
