# Status and next steps

State of 2026-12-24. This is the living checkpoint: keep it current, and write down every result with its number and its file.
The complete log up to this day is `docs/history/rc_checkpoint.md` (old paths, see `docs/history/README.md`).

## Numbers

| Measure | Result | File |
|---|---|---|
| First text, no search, 8,000 random functions of 24-900 B, seed 31 | 68.5 % exact (5,481) | `runs/low/first8.json` (Python), `cs11.json` (C#) |
| the same by size: < 32 B, 32-60, 60-120, 120-300, 300-900 | 91.5, 92.2, 83.0, 42.3, 9.0 % | |
| the same with today's work in `src/` (all nine reading areas merged; not committed, `bin/` holds it) | 70.7 % (5,655): 177 won, 3 lost; by size 92.0, 92.9, 85.3, 46.5, 10.6 %. Second sample, seed 4711: 67.9 -> 70.0 % (171 won, 4 lost) | `runs/low/first_go1.json`, `first_go1_4711.json` |
| the same at 20:17 on 2026-12-24 (rules `bycell`, `idxv`, `callto`, corrected `sext` / `aft`; rc_passes 60 to 62; build `runs/low/main/bin15`, `bin/` not rebuilt while the checkers work) | 71.1 % (5,685): 30 won, 0 lost; by size 92.0, 93.1, 85.6, 47.4, 10.8 %. Round trips unchanged 349 / 306 of 417. Results `first_se2`, `se2runs`, `se2fix` |
| the same at 21:08 on 2026-12-24 (rules `pun`, `unr`: unrolled and vectorized loops back to the loop of the source, `dep` for an index; rc_passes 63, 64, 25.1; build `runs/low/main/bin17`) | 71.1 % (5,689): 4 won, 0 lost, 30 closer, 8 further away; 300-900 B 11.0 %. Round trips unchanged. Results `first_se3`, `se3runs`, `se3fix` |
| the same at 21:30 (`se4`: checker chk2's corrections merged; this is `bin/`, copy `runs/low/main/bin19`) | 71.1 % (5,691): 2 won, 0 lost; by size 92.0, 93.1, 85.7, 47.5, 11.1 %. Round trips unchanged. Results `first_se4`, `se4runs`, `se4fix` |
| Rule `front` (inverse of `MdmEarlyExits` 10252c60: the first test stands in front of the prologue; rc_passes 34.6), option test on the 8,000 of seed 31, build `bin21` | 26 texts changed, 20 more exact, 0 lost, 24 closer, 0 further away. In `src/`, not in `bin/` yet | `runs/low/main/opt_front.log` |
| Whole reader, the 490 known functions (20:26, build `bin15`) | 314 exact: 60-120 B 145 of 150, 120-300 112 of 150, 300-900 56 of 148, 900+ 1 of 38 | `runs/low/t42_se2.jsonl` |
| Whole reader, 600 functions whose first text is not exact (21:40, `bin19`, 12 s) | 282 exact: 60-120 B 75 of 125, 120-300 149 of 262, 300-900 58 of 210. Of the others 51 within 2 rows, 95 within 6, 94 within 20 | `runs/low/bad600_a.jsonl` |
| Where the known functions with a recorded list are lost (true first list printed / true optimizer list undone and printed / whole reader), `se4` | 60-120 B 146 / 144 / 144 of 146; 120-300 126 / 104 / 105 of 135; 300-900 69 / 56 / 46 of 102; 900+ 4 / 1 / 0 of 22. So for 300 bytes and more the PRINTER is the largest single cause | `runs/low/main/se4runs`, `se4fix` |
| Round trip of the 417 known functions, from the compiler's true first list / from its true optimized list | committed 328 / 301 exact, now 349 / 306; none lost. By size (60-120, 120-300, 300-900, 900+ B): 146, 126, 72, 4 and 144, 104, 56, 1 of 147, 137, 108, 24 | `runs/low/main/go1runs`, `go1fix`, `levels.py` |
| Whole reader with search, 12 s per function, samples g41a-e (nr7, 2026-12-24 17:29, today's work) | 89.6 % of functions (+-2.2), 51.3 % of code bytes (+-3.8); 313 of 360 exact | `runs/rcbench_g41*_nr7.jsonl` |
| the same by size: < 32 B, 32-60, 60-120, 120-300, 300-900 | 79 of 80, 80 of 80, 78 of 80, 50 of 60, 26 of 60 | |
| the same before: committed program `nr6` / 2026-12-23 `nr5` | 89.0 and 50.2 %, 310 of 360 / 87.6 and 47.1 %, 302 of 360 | `runs/rcbench_g41*_nr6.jsonl`, `_nr5.jsonl` |
| Validation samples v42c, v42d, v42e (60-120, 120-300, 300-900 B), counts only | nr7 59, 48, 19 of 60 each; nr6 59, 49, 18; nr3 56, 34, 13; older reader v14f 52, 24, 9 | `runs/rcbench_v42*_nr7.jsonl` |
| Older reader v14f, same samples | 67.4 % and 32.2 % | `runs/rcbench_g41*_v14f*.jsonl` |
| Older reader v14f, holdout h97a-e | 67.2 % and 27.3 % | |
| Random misses of the first text, 120-900 B, whole reader | 103 of 240 exact; of the other 137 now 35 (16 with the first text; 120-300 B 30 of 71, 300-900 B 5 of 66) | `runs/low/far1.jsonl`, `far2.jsonl`, `far3_cs.jsonl` |
| Samples of large functions, whole reader, one round each (12 s set, 20 to 190 s used) | 911-1,768 B 0 of 30 exact, 8 under 30 rows, 27.8 rows per 100 instructions; 2,034-4,149 B 0 of 20, 51.9 rows | `runs/rcbench_g41f_nr6.jsonl`, `g41g` |
| Functions of 900 B and more | three exact: 0x142889ff0 (985 B), 0x14026b220 (1,363 B), 0x140e6a160 (1,521 B) | |
| Functions with exception tables, first text (seed 7) | 262 of 400; cleanup and catch pieces 224 of 300 (257 and 223 before the merge) | `runs/low/eh7_cs_funs.json`, `eh7_cs_pieces.json` |
| Other projects with the same compiler (11 projects), first text | 47.9 % of 3,504 functions with debug records | `runs/low/ext_f2.json` |
| the same before the last merge | 44.8 % with debug records, 42.6 % without | `runs/low/ext_f1.json`, `ext_f1_norec.json` |

First text over the day of 2026-12-23: 54.4, 57.8, 60.1, 64.0, 65.3, 67.1, 67.7 (`first7`), 67.8 (`first7b`), 67.8 (`first7c`: causes of varying results corrected), 68.5 % (`first8`: the float rules of agent flt and the struct copies of agent agg merged; 59 gained, 1 lost).

Float functions with arithmetic are far behind: at 300-900 B 1 % exact in the first text, against 11 % for functions without float (measured before the float rules were merged).
The last merge let the whole reader solve 7 of 47 functions whose missing form was an exit or a loop, 5 of 47 with a call form, 3 of 28 with a type form (0, 0 and 1 before).

Run nr6 against nr5: won 10 (0x1409a3590, 0x140c2a7f0, 0x141ab6e80, 0x141bd8be0, 0x140258150, 0x141417380, 0x14168e930, 0x1416ad2e0, 0x1417eebf0, 0x14218dc10), lost 2 (0x140a7ff20 1 row: the search takes `lock` and no longer the axis value `root=object`; 0x14221d430 2 rows: type of one frame cell, found on 2026-12-23 with `van=0`).
It ran in the C# program with 8 processes, so the 12 s hold about twice the texts of nr5.

Where the lost share lies (run nr6): 60-120 B 1.0 points of all functions and 0.6 of the bytes, 120-300 B 3.0 and 3.7, 300-900 B 4.7 and 15.7, 900 B and more 2.0 and 27 (none of 50 sampled functions is exact).

What limits it: of 100 functions the search had missed only one could be written with the source forms the reader knew then (`vocab`).
Most misses need several small missing forms at the same time. More search time does not help, more forms do.
Checked again on 2026-12-24 with nr7: the failures of the benchmark with 40 s instead of 12 s per function, 1 of the first 38 more exact, one a row better (`runs/low/left7_40.jsonl`).

## The program is C# since 2026-12-24

`src/` holds the whole program, `bin/rc NAME` runs a module or script (`README.md`, `src/README.md`). The Python version in `rc/` and `scripts/` is frozen and serves as the reference of the tests.
Checked on 2026-12-24 with the finished program against stored results of Python (`runs/port/final/`):

| Comparison | Result |
|---|---|
| state of the lifter behind every pass, first text, all alternatives of it (`rc stages`, sets s1n s2n o1 m1 b2 b3) | 8,243 lifts of 2,964 functions of 1 to 6,000 bytes, 0 different |
| first texts with the real compiler (`first 8000 31`, `first 2000 9`) | 10,000 functions, all entries the same; 5,481 of 8,000 exact in both |
| first texts of the other projects (`firstx all 40 77`) | 404 functions of 11 projects, the same; 202 exact in both |
| functions with exception tables (`ehrun`, seed 5) | 400 functions and 300 pieces, the same; 245 and 210 exact in both |
| whole reader, ended by number of texts (`rc stages one`, sets s1 s2 b2) | 932 functions, the same: text, rows, steps, number of texts; 728 exact in both |
| recorded calls (`rc replay runs/port/cases/a`) | 33,105 of 33,276 right in 1,025 functions; the others are time stamps, handles, seconds, and states that cannot occur |
| 90 commands of the tools (`runs/port/bothcmd.py`) | the same but for times, addresses inside the running compiler, the order of its threads, and places corrected on purpose |
| base library (`rc basetest`, `rc systest`) | 281,969 generated cases and 33 checks of programs, workers, files, database, 0 different |

How much that proves: of 26 small mistakes put into copies of the reader at random places the lifts, 300 whole runs and the recorded calls noticed 18 (`runs/port/final/mut_2.jsonl`). The places of the other 8 were compared
with the Python text by reading, all are the same; every line that none of the comparisons reaches had been read a second time before. Not checked: searches that end by the clock (`secs=` without `texts=`), functions over 6,000 bytes, `whots` outside a program built by `stages.py tap`.

Speed on this machine, the same work with two processes (whole runs and single commands: one):

| Work | Python | C# |
|---|---|---|
| `first 400 5` | 17.0 s | 8.3 s |
| `first 2000 9` | 60.3 s | 23.5 s |
| 60 whole runs, at most 60 texts each | 95.9 s | 43.9 s |
| `rcreg 0x1420830f0` | 4.7 s | 1.6 s |
| lifter and printer alone, per first text, once warm | 45.8 ms | 4 to 5 ms |

About 70 % of a whole run in C# is `cl.exe`, 12 % the lifter. A worker process needs up to 1.2 GB (Python 0.7 GB). Not done: a small 32-bit program that loads the compiler's `c1xx.dll` and `c2.dll` once instead of starting
`cl.exe` every time; the prototype (`runs/port/host`) saves 25 to 40 ms per compiler start with the same objects.

The complete account, with the measurements for the choice of the language: `docs/history/port_to_csharp.md`.

## Next steps

**Checkpoint ordered by the owner on 2026-12-26, 17:20:** "and set a checkpoint for when the whle forward model is done and make an update for github and push". What "done" means and what has to be checked before the push stands in `docs/FORWARD.md`, "Checkpoint". Also ordered: the module table in `README.md`
("include that table in the readme and keep it updated"): run `bin/rc ccmap` after every change of `docs/compiler/map/status.tsv` or `tests.tsv`.

**The order of work since 23:35 on 2026-12-24.** The owner: "I think I would really like some focus on the compiler code as the next step. Knowing it and understanding it should be the fundamental base of the entire project. If we
don't understand it, everything is just guesswork and ultimately wasted time and effort". So: (1) the map of the compiler, `docs/compiler/map/` (22 chapters in the compiler's own order, 5,165 routines that run for 417 known sources, each with
a reading status; `bin/rc passmap`, `bin/rc ccmap`); (2) chapter by chapter every routine read from its first to its last line, every branch written down (`runs/low/read2/BRIEF_READ.md`, notes in `runs/low/read2/`); (3) proof: a forward model
of each pass, written by a second reader, that makes the compiler's own list behind the pass out of the list in front of it, counted over the known functions. New rules of the reader come only from passes read completely; measurements of
texts confirm. "Named in the notes" is not "understood": of the 5,165 routines the older notes name about 840.

State 23:58: the proof works. `src/model/` holds the frame (`Mem.cs`: the stopped compiler's memory, `Prove.cs`: `bin/rc prove PASS SAMPLE..`) and the first finished pass, `Mul2Shift.cs`: 188 of 188 functions whose list it changes and 229 of 229
others, flags and marks included; its 44 routines are the first with the status "checked". Readers at work: chapters 05 (alias sets), 07 (optimizer, first part), 15 and 14 (register candidates). Then a second reader per chapter writes the models
(`runs/low/read2/BRIEF_MODEL.md`). `bin/rc passdiff` says in how many of the 417 functions a pass changes the list (`runs/low/main/passdiff.log`): GrgIdentifyCandidates, Lower, NColor, Inline, HshBuildTable in nearly all, `Opeq` 179, `Mul2Shift` 188.
## State 16:25 on 2026-12-27: full forward chain at 26,221 / 26,222 (99.996%, matching `BytesFromFront` 100%)

Modules 02 (reader), 03 (function set-up, C++ EH, SEH, `/GS`, RVO, warnings), and 04 (inliner) are connected to `BytesFromFront` as one end-to-end chain (`BytesFromStream`, from `RdrGetTuples` `10129be0` to `SymbolEmission::CreateEHTables:leave`).

Single-build `BytesFromStream deep=1` results across all six sets (**26,221 / 26,222 = 99.996%**, 0 diffs anywhere, matching `BytesFromFront` on every suite):
- Known functions (`t42c..f`): **417 / 417 (100.0%, 0 failed)**
- `ref_j2` (`j1.lst`): **480 / 480 (100.0%, 0 failed)**
- `j2.lst`: **1,428 / 1,428 (100.0%, 0 failed)**
- Exception, SEH, inline, intrinsic, and reader probes (`eh/*`, `in/*`, `it/*`, `rd/*`): **193 / 193 (100.0%, 0 failed)**
- Test program functions (`more1.lst`): **2,574 / 2,574 (100.0%, 0 failed)**
- Randomly generated functions (`t13.lst`, 512 files): **21,129 / 21,130 (99.995%, 0 diffs; only the 1 pre-existing `BytesFromFront` crash on `z14_398_9`)**

Closed since 13:30:
- `ReaderOps.cs:HoistCalls` (`RdrTopStackHoistCalls` `10176650` + `SduHoistTuple` `1015d730`): removed bogus `moveTree`, added `SymMakeEquiv` via `m.part`, handled standalone leaf uses and `e.last == x` (closed all 7 `t13` diffs -> 21,129/21,130).
- `SetupGs.cs`: implemented `GSVisitAllAppearancesFwd` (`10051150`) recursion into `0x579` funclet lists and `0x555`/`0x58d` sub-lists (fixed `0x1414964a0`), and `GSOptCheckUseIsSafe` `0x50d` (`GSOptCheckIntrinUseIsSafe` `101aee60`, `GSOptCheckCallUseIsSafe` `1009a610`, `CanReadRealValue` `1010ae90`, `get_ipReturnedParamsBv` `1009b360`, `scale >= 1`) (fixed `0x142386ad0` -> `more1` 2,574/2,574).

Also closed Section D of `docs/FORWARD.md` (54/54 deliberate mistakes detected across all 48 model files, `runs/low/codexQ/README.md`).

## State 17:35 on 2026-12-26: every set without /arch:AVX right to the bytes

`bin/rc prove BytesFromFront` (from behind the inliner to the bytes and the exception tables), program of 16:37: 417 of 417 known functions, `ref_j2` 480 of 480, `j2` 1,428 of 1,428, `more1` 2,573 of 2,573, all exception probes, t13 20,772 of 21,130.
Since then the twelve wrong functions of t13 that had nothing to do with `/arch:AVX` are right too (`runs/low/main/bad12.lst`: 466 of 475, the other 9 are `/arch:AVX`). The regression with the newest program (`runs/low/main/binx4`, results `runs/low/rg11_*.json`) was started at 17:35.

New since 14:12, each read in c2.dll and right against the running compiler:
- Vectorizer (09 B) complete: dependence tests, choice, splitting, sums, run-time checks, vector intrinsics bf4 to bfc, calls into the vector library (`Vector*.cs`, `Banerjee.cs`, `Vectorize.cs`). Refused there: 256-bit rows (`/arch:AVX`), profile builds.
- `PpGenBitTest` 10080fb0, volatile operands of `LoMdLoadOprToReg` 100c0550, the mark +0x4b of a fill that was a loop (`GoptCleanUp` 100a3260), `SymGarbageCollection` 10090610.
- `libentry` 10118780 (one record per library name in the file: `Mem.entry`), `LoptFindNextIV` 1015b470 (a constant that a variable holds counts), `FindSrcSym` 10060880 in `MscAddWithCarry` 101a2330, `CgiAbs` 101ad480 (signed type), `MscTrackParameterAndFunctionUsage` 100975f0 with `MscCleanupParameterAppearances`
  101975c0 (class `Parameters` in `Codegen.cs`), the 8-byte mask in `LoFinalLower` 100b00b0.

Next, in this order: (1) `/arch:AVX`: `PpSsaBlockSIMD` with the VEX forms (LateSimd.cs 167), `PpSsaIsBroadcast` (LateShuffles.cs 34), vector intrinsics with `wideCode` (LowerVector.cs), sums of 256 bits 10254700 (VectorSum.cs 27); 303 of the 348 functions t13 refused are of this kind; (2) single passes that differ although the bytes are right
(z14_365: `LgoTrackZero`/`LmdBegin` definition of a flags variable, `SsaOptimize` next dominator, `SsaPeeps` block flag 0x100000, `LgoDeadCode` calls 26 and 30, call mark +0x41 = 0x20, line of a `lea`; order of temporaries in the lowering); (3) check the models of parts 02, 03 and 04 made by the other agent and connect them to the
chain; (4) the refused places of `docs/FORWARD.md` B; (5) deliberate mistakes. Not run again since the last changes: the probes of string, vector and number intrinsics, `BuildQuestion` alone, the passes of `Regions.cs`.

## State 14:12 on 2026-12-26: 4,000 more functions through the whole forward chain

- `rc prove BytesFromFront` (behind the inliner to bytes and tables): 417 known functions **416 right, 1 refused, 0 wrong** (`rg9_t42*.log`); all 108 exception probes right; `ref_j2` 476 of 480, 4 refused.
- `j2` (generated functions, program of 13:26) 1,417 of 1,428 right, 5 refused, 6 wrong; all six corrected since. `more1` **2,543 of 2,573 right (98.8 %, before 2,369)**, 28 refused, 2 wrong, both corrected since (`rg7_*.log`).
- **What is still refused in these sets is one thing: loops that may be vectorized** (30 of the 33); 2 real intrinsics in a loop, 1 FgReturnValueMerge (modelled since).
- Rules found through the wrong answers and read in the compiler: the counter for new records and labels (`newkey` 10116780), the function's own "does not come back" (`MscCheckNoReturn` 10084fd0), the test of a loop length of 0 (`LoptCalcLoopLength`), which of two labels moves (`FgDoLateFlowOptsOnce`), what counts as a vector move in `PpSsaIndirLoad` 10073630. Newly modelled: `FgReturnValueMerge` 1019d8f0, the `Sdu` family.
- The comparison of lists is stricter: branches by position, order of the numbers of all variables.

## State 13:22 on 2026-12-26: exceptions modelled from the optimizer's input to the bytes and tables

- **Chain from behind the inliner to the bytes** (`rc prove BytesFromFront`): 417 known functions 416 right, 1 refused (a loop that may be vectorized), 0 wrong (state 13:15; the run that also compares the tables is `runs/low/main/rg6.log`). Mixed list `ref_j2` 469 of 480 (5 refused, 6 wrong), 26 of 26 functions
  with exceptions, 91 of 91 probes (`runs/low/main/eh/`: destructors, try/catch, `__try`, /EHa, ends inside a guarded stretch).
- **New:** all machine, vector, string and block intrinsics of the lowering; exception regions through alias sets, optimizer (`WriteThrough.cs`), frame (`Frame.cs`, `StackPack.cs`, `EntryExit.cs`), handlers as functions of their own (`Funclets.cs`, `RegionTree.cs`), records that change when tuples vanish (`Records.cs`).
- **New: the tables next to the code** (`Tables.cs`, pass `EHTables`): unwind data also for registers saved inside a function, function entries, `__try` data, C++ func info / states / tries / handlers / places, /GS handlers. 417 of 417, 480 of 480, 26 of 26. Every chain compares them now. Notes: `runs/low/read2/ch22.md`.
- **New: functions made for destructors** (`EhMdGenFunclet`, the only code of an optimized build that goes through the allocator without the optimizer): 165 of 165 calls (probes 57, real functions 108).
- **Count** (chapters 02 to 21): 1,494 of 3,303 routines proven. Not looked at: 03 123 by the map (read by Codex since, `runs/low/read2/ch03.md`, to be entered after a check), 06 41, 09 81, 18 27, 21 145; 22 233, 01 373.
- **Not reached by any probe, written from the code only:** intrinsics d7, d9, da; the fold of float tests (PpTestFold); `__GSHandlerCheck_SEH` and the cookie of an aligned frame; code in several sections (refused).
- **Other agents** work along (hub, `local/COWORK.md`): Gemini the reader of part 02, Codex has read part 03.

## State 10:25 on 2026-12-26: new order of work, forward path first

- **Owner's orders of today:** "Targeted fixes are useless until we have 100% coverage as a full path from back to front potentially already solves them"; then "please fully finish the forward path first. No shortcuts . It is pointless to start the backwards path if the forwards path
  is not fully modeled". So: 1. the forward model complete, 2. the way back pass by pass (`docs/BACKWARD.md`, parked), 3. single cases.
- **Benchmark w28** with the steps of 10:05 (`rcmut`, `rcways.dots`): 313 of 360 exact as before, won 1, lost 1. They help near misses of one sample and nothing on another; no more of them.
- **Count** (chapters 02 to 21, 3,303 routines that run for the 417 known functions): read 2,648 (87 % by bytes), proven forwards 1,408 (57 %), named by a rule of the reader 262 (21 %, an upper limit for what is used backwards).
- **Missing forwards:** the first list out of the front end's trees (02, read, no model), set-up (03, mostly unread), the inliner's decisions and returned structs (04), real vectorization (09 B), exception handling (06, 18, 21, 22), the refused branches inside the existing models.

## State 10:05 on 2026-12-26: near misses of game functions, the search got single steps it lacked

- **`rcmut`** (new, `RC_MUT`, default 8: acts on texts up to 8 rows off): every single type of a text exchanged for a neighbour (variables, parameters, results, declarations of called functions, types of functions called through a pointer, casts, loads), `!= 0` as unsigned `> 0`,
  a store of 0 as two of half the size, a bound one further with the other relation. **`rcways.dots`**: the function itself with `...`. Which routine decides each: rc_passes 75.
- **Measured on the 151 near misses** (1 to 8 rows off after the search, out of 600 random game functions with a wrong first text): 14 exact, 2 before (both by "type of a variable and its parameters", `RC_FOLLOW`); none lost. The time per function grew by about a third. Eight of the 14 were first
  solved by hand and the steps were taken from those; the other six (of 143) are the fair number.
- No effect, left switched off: weighing the structure in the last phase (`RC_SKEL=2`: 99 functions, nothing better), starting from texts with different machine code (`RC_NEAR=8`: 9 functions, nothing better, 2.4 times the time).
- `ja` / `jbe` against 0 and stack stores nobody reads: now read in the compiler's code (rc_passes 74), the remark "not verified" of 08:18 is settled.
- First texts: `a[(int)i + 1]` for the next value of a loop variable in a register of its own (`lp_chain`): 1 of 8,000 changed, none lost.
- Corrected: an endless recursion in `rcscope.pinned` (a text with another cast in front of the address of a frame object) that filled the memory of a worker.
- Counted over 8,000 random functions and dropped as too rare: `test r,r` behind an instruction that set the flags 38, a jump to its own compare 5, an unreachable `jmp` 11. Left as they are: differences of two addresses inside a condition in a loop (3 of 600).

## State 08:18 on 2026-12-26: wide search measured, near misses of game functions sorted by decision

- Wide search (all changes of a round instead of the nearest 200, `RC_WIDER=5`, 150 texts per compiler run): 195 known functions that need the search 67 -> 75 exact (won 9, five of them one family, lost 1). Benchmark w27 on 360 game functions: 313 exact as before, nothing won or lost. So the width is not what the game's functions lack.
- Corrected: `cv<u4>(v)` was cut at the `>` (one compiler run in four failed), texts behind a syntax error counted as failing.
- Of 600 random game functions with a wrong first text 299 stay wrong after the search, 129 of them within 6 rows. The rows are sorted by the compiler decision behind them (tools and groups: `runs/port/NEXT.md`, entry 08:18). First two rules: unsigned compares with 0 behind `and` / `test` keep `ja` / `jbe` (routine not found yet, not verified in the code); a frame store nobody reads belongs to the object in front of it (GdfRemoveDeadStores 1009ea20). Their effect on 8,000 first texts is being measured.
- Many first texts are right in structure and differ only in registers; the search then breaks the structure to save rows. Not changed yet.

## State 07:02 on 2026-12-26: the inliner's replacement of a call is modelled, benchmark repeated

- **Chapter 04, the body put in place of the call** (`InlineInlinee` 100ba7b0 and its parts, `src/model/Inline.cs`, `InlineBody.cs`, rc_passes 73): right at all 5,228 expansions of the 417 known functions (24 with a destructor's private list were refused in that run; the form
  was added and two of the functions concerned are right, the 417 were not run again) and at 254 in probes. Of 13 deliberate mistakes 7 were noticed; the other 6 sit in branches that were read but whose effect no sample shows. Not modelled: which calls are expanded, returned structs, struct arguments built in place.
- **Benchmark** (360 functions, today's reader): 313 exact, 89.6 % of the game's functions (+- 2.2), 51.3 % of its code bytes (+- 3.8), the same as the last time, nothing won or lost.
- **Known functions, final result of the reader:** 120-300 bytes 115 of 150 exact, 300-900 bytes 59 of 148, above 900 bytes 0 of 39.
- **Lists of the reader's text against the source's, behind the optimizer** (`whatif read=.. dump=DIR`, `runs/low/main/sig2.py`; 87 failing, 183 exact functions of 100-900 bytes): no single dominating difference. Dropped as levers: second reads that `PpSsaIndirLoad` turns into a register copy (3 of 423
  functions, script `reloads`), the class "expression written again" (another effect in every function).
- **Rule `exb` extended** (rc_passes 73.6): 9 of 8,000 first texts change, 8 exact with it, 7 without.

## State 06:07 on 2026-12-26: what the texts lose at each stage, measured with today's printer

| 412 known functions | same code before | now |
|---|---|---|
| A: the compiler's true first list printed | 350 | **359** |
| B: the optimizer's true result list undone and printed | 306 | **314** |

- New printer rules, each from a routine that was read (`docs/compiler/rc_passes.md` 72): `noalias`, `__restrict`, how far a block reaches, `const T&` for values that were never moved, `new T(x)` as `p ? h(p) : 0`. None lost a function. One new alternative for the reader: `__declspec(noalias)` on callees (`vowed`).
- `rc whatif ADDR quick trail`: source and printed text side by side through the model; names the first step behind which their lists differ (`ids` adds the numbers of the variables, `where` the first step whose name differs).
- `rc whatif read=FILE.jsonl ADDR.. [at=STAGE]`: the reader's own text against the source, lists behind the optimizer.
- `rc leftover FILE.jsonl [MAXROWS] [show]`: what still differs in the texts of a reader run. On the known functions (`t42_w`, 165 texts not exact): **147 have other instructions, 10 only other registers, 8 another order**. Of the 147, 57 differ in 5 instructions or fewer (jump targets and fill bytes counted), nearly every one in another way. So un-scheduling and registers are not where the reader loses.
- `rc whatif fix [at=first] ADDR..`: the text of the optimizer's undone list against the source, the lists behind each stage; `at=first` names the first stage that differs. Looked at 25 functions lost between A and B: in 6 the lists behind the optimizer are equal and a later stage differs (2 the stack frame: the text's local objects are smaller than the source's; 3 the scheduler or the last flow step, so which accesses depend on each other; 1 a store of the exception state). In the others the undo is wrong in one place each: `movsxd` and a compare with 0 in 8 bytes, where the text's form is folded to 4 bytes (2), an extra copy of a pointer (2), a byte variable for an `int` read from a byte (1), a load that goes straight into the subtraction (1), a `?:` in place of an `if` (1).
- **Tried and dropped:** directed repair of first texts (`rc echo`): compile the text, take the compiler's list, print again with the values it no longer keeps in a variable (`rcfix.lost`). 60 functions of 60 to 900 bytes: 38 exact at once, of the other 22 none became exact, 1 got fewer rows.
- **Hidden state:** operands of equal rank are ordered by the numbers of variables and temporaries, and these depend on how many callees the source expanded. Six known functions have the true list and still other bytes. `(void)x;` orders the variables among themselves, not against temporaries and globals. One line here, not followed further.

## State 04:22 on 2026-12-26: chapters 02 and 04 read, the chain from behind the inliner measured on larger sets

- `rc prove BytesFromFront` (first step behind the inliner to the finished bytes): known functions 394 of 417 byte for byte, 23 refused, 0 wrong; `more1` 2,369 of 2,573, 203 refused, 1 wrong; `j2` 1,268 of 1,428, 156 refused, 4 wrong (not looked at).
- **Chapter 04 (inliner)** read: `runs/low/read2/ch04.md`, 115 of 126 predictions right. Part of it was read in the outside source only; its reader is checking that part in our own c2.dll. Not modelled.
- **Chapter 02 (trees of the front end to the first list)** read: `ch02.md`, 124 of 139 predictions right; table of the C++ forms that give the same list, and of those that do not (02.9, Q1 to Q4). Not modelled.
- `rc whatif ADDR..` (new, `src/scripts/whatif.cs`): the true first list beside the list of our printed text; when both have the same shape, single facts are copied over and the model says which of them decide the bytes. Of the 62 known functions whose printed first list does not come out exact, 30 have a list of another shape, 11 are refused by the model.

**Added 04:45: what the printed first list gets wrong (level A, 62 of 417 known functions).** 11 are refused by the model, 30 have a list of another shape, 21 have an equal list and other bytes. In 9 of these 21 the alias relation ALONE decides
(tables of the alias pass transferred from the true source with `rc whatif ADDR.. quick pairs`, self test: right for 2 of 3 functions, the third differs), in 1 the order of the variables' numbers together with it, in 1 the alignment of a place; 10 open.
What makes the relation wrong: a callee that touches less than everything (5 copies of one function, `__declspec(noalias)`), the scope of a local, an access through a pointer of its own. 79 % of the failing sources use inline functions, 43 % of the right ones.
Chapter 04 is checked in our own c2.dll (8 corrections; 90 read, 25 none). New printer rule (measured 04:50, round trip `rtu4`: 350 of 412 exact as before, none won, none lost; the lists are nearer to the true ones): RdrSetUnionAccess 100b8920, flag 0x40000: a member of a union behind a calculated address (`Zu<N>`); a sum without the mark 0x1e behind a calculated address is the way to a member of a base class (`Dd<N>`), which always carries the flag. Switch `RCPR_unionacc=0`.

## State 03:53 on 2026-12-26: from the first step behind the inliner to the bytes as one chain

FgSimpleFoldCmps 100b31b0 .. SymGarbageCollection, the optimizer, code generation, registers, encoder (`src/model/Front.cs`, `rc prove BytesFromFront`):
390 of the 417 known functions byte for byte in the first run, 26 refused, 1 wrong; that one (a scope mark at the very start of a block was skipped by the walk) and the 3 calls of a function to itself are corrected since. The list the optimizer starts with, graph, loops and alias tables: 1,193 of 1,193 probe functions right.
The single steps on the 417: FgSimpleFoldCmps 417, ItfBuildInterference 414 (3 refused: exceptions), MscRemoveDeadArguments, FgEliminateTailRecursions, MdmFlagUnsafeForStackPackParams 417 each; none wrong. New: ItfFuncInterf2 1004fff0 (`Summary.cs`): 1,470 of 1,470 probe functions right, with calls to itself.
Two readers are at work: chapter 04 (inliner) and chapter 02 (trees of the front end to the first list); orders in `runs/low/read2/orders/`.

## State 03:32 on 2026-12-26: the alias pass is modelled as a whole

`ItfBuildInterference` 10052840 (chapter 05) in five parts: `src/model/Interfere.cs` (restrict, scopes, addresses, numbers), `InterfereWalk.cs` (definitions, the number of every memory operand), `InterfereSets.cs` (sets), `InterfereMap.cs` (summary for callers, final numbers, table of touching numbers, end of scopes), `InterfereRuns.cs` (ItfCSERefineInfo).

- Against the running compiler (`rc prove ItfBuildInterference`): 1,193 of 1,193 functions of the 53 probe files; 256 of 265 of the chapter's own 42 probe files, 9 refused, 0 wrong. Compared: list, all tables of T+eb.. to T+ec.., touch lists, summaries, symbol flags. The sets (parts 1-3) on the 417 known functions: 414 right, 3 refused (exceptions; 416/1 in an earlier version of this line was read wrongly).
- Refused: setjmp, operations 57d, 56d, 579 (exceptions), huge functions (conservative mode).
- A written `goto` label is only a mark (0x59e) until the very end; `EncProcessSymbols` 1011ccc0 turns it into a label again, which changes the bytes: a 2-byte nop when it stands first in the function, padding elsewhere. Added to `Emit.cs`: on the 1,428 random functions of j2 (with `goto`) wrong ones went from 146 to 4 (1,299 right, 125 refused).
- `BytesFromOptimizer` on larger sets (build of 02:52): more1 2,355 of 2,573 calls right, 217 refused; t13 18,340 of 21,130 right, 2,774 refused, 16 wrong (not looked at).

## State 02:55 on 2026-12-26: the whole global optimizer to the finished bytes as one chain, loops included

- **Chain from GlobalOptimize 1009c270 (first step) to the bytes (`rc prove BytesFromOptimizer`): 391 of the 417 known functions byte for byte, 26 refused, 0 wrong.** Before: 243, functions without loops only. On the 1,193 probe functions 1,113 right, 79 refused, 1 wrong (`v08`, order of a parameter's store and load, known).
- The unroller LurUnroll 100866b0 is complete (`src/model/Copies.cs`: complete, fixed and modulo unrolling, sums in parts, loops with one `if`, alias sets of the copies). 417: all 166 calls right; LurClassifyNests 450 of 450, LgBuildLoopGraph 1,837 of 1,837. Probes: 436 of 437, the last one (`y8`) had a constant of the wrong type; corrected by the machine code of LurInsertIntermediateIv 1008ab40, not run again alone.
- Not modelled in the unroller: sums of reals (throws).
- The next dominator of a block (+0x74) is made by every SSA round (SsaDeriveDomTree 10084cf0); the unroller reads it. 3,762 SSA calls on the probes compared with it, all right.
- The 26 refusals: vector intrinsic 20b 7, exception frames 3, ItfFuncInterf2 with a self call 3, float groups 2, a7 2, one each: 219, aa, e8, bb6, abs of 8 bytes, 53e, CgiXmmCmpPeep, PpSsaPackedFloatOp, a loop that may be vectorized.
- Larger sets, from the value table on: more1 2,373 of 2,573 calls right, 199 refused, 1 wrong; random functions t13 18,892 of 21,130 right, 2,222 refused, 16 wrong (not looked at).
- Corrections: "394 of 417" from the value table was 394 of 419 calls = 392 of 417 functions. `prove` refuses two passes that begin at the same routine in one call: their results mixed up.

## State 02:00 on 2026-12-26: the optimizer's first steps with loops, up to the unroller

- `Vectorize` 101637f0 (`src/model/Vectorize.cs`, `Lur.cs`): its effect on ordinary loops. 417 set (vz1): 166 calls, 165 right, 1 refused ("a loop that may be vectorized"), 0 wrong. Probes 176 of 183, 7 refused.
- `LgBuildLoopGraph` 100b63f0 with its options (`LoopTests.cs`): the loop inversion `LgZtripTest1` 100496c0 (`while (c)` becomes `if (c) do .. while (c)`). 417 set (lg1b): 1,837 calls, all right. Probes 3,962, all right.
- `GoptCanonicalizeMinMaxOpquestion`, `GoptRevertMinMaxOpquestion`, `SsaPruneAliasedPhis` (`MinMax.cs`). Probes with `min`/`max` through references: right. Corrected in the notes: the alignment byte is put back.
- `ItfChangePasSymEquivBase` 10180440: the alias lists follow a variable that gets a new base (it was missing: 2 probe functions without loops failed).
- `ChainToUnroll`: GlobalOptimize from its start to `LurUnroll` 100866b0 as one chain: probes 176 of 183 functions with loops, 7 refused, 0 wrong. The 417 set runs (cu7).
- Missing between the start of the optimizer and the value table: `LurUnroll` only (notes ch11b.md).

## State 01:20 on 2026-12-26: from the optimizer's value table to the finished bytes as one chain

`src/model/Emit.cs`, `bin/rc prove BytesFromValueTable`. The model starts in front of `HshBuildTable` 100a4b80 (loops included) and runs every later step on what the one before left; the bytes are compared.

| Start of the chain | functions | right | refused | wrong |
|---|---|---|---|---|
| value table | 417 known | 392 | 25 | 0 |
| code generation | 417 known | 395 | 22 | 0 |
| code generation | 2,575 of the game (`more1`), build of 00:52 | 2,386 (92.7 %) | 183 | 6 |
| code generation | 21,130 random (`t13`), build of 00:52 | 16,532 (78.2 %) | 4,578 | 20 |

- Of the 6 and 20 wrong ones, 5 and 9 were the 15-byte padding (table 10002760): corrected. The 2,356 refusals of `t13` in the zero tracking are gone: `LgoEvaluateUpperBits` 1021e6e0 (vzeroupper) and the AVX groups of `LgoEvaluateZero` 1006d150 are modelled, `LateGlobalOptimize` right for all 1,607 functions of 40 `/arch:AVX` files. The large sets are not run again yet (value table on `more1`, `t13`: running, `bv1`).
- Still refused, by frequency in `t13`: block move in a loop 583, unsigned 8 bytes to real 556, vector intrinsics 32d 367, 348 257, 32e 135, intrinsic 97 178, abs of 8 bytes 51, converting a constant 49; in `more1`: vector intrinsic 20b 38, float groups of `PpSsaBlockSIMD` 26, exception frames 19, `CgiXmmCmpPeep` 19, `PpSsaPackedFloatOp` 18, intrinsic a7 13. Forms with three factors (FMA) in the zero tracking.
- Found on the way: the opcode of an address or variable operand says local or static and later steps read it (tables 100025b8, 10002610); `ItfFuncInterf2` 1004fff0 builds no alias sets, it writes the summary for callers and takes sets off calls of the function to itself (this second part is refused).
- Correction of two numbers told before: `DagBuildGraph` 414,268 calls (not 415,268), `LateGlobalOptimize` 414 of 417 (not 415).
- Next: the stretch in front of the value table (chapter 09 A as a program, unrolling 11 B, alias sets of chapter 05), so that the chain begins at the first list.

## State 00:55 on 2026-12-26: from the code generation to the finished bytes as one chain

The model runs the compiler's steps one after the other, each on what the last one left, and the bytes are compared (`src/model/Emit.cs`, `bin/rc prove BytesFrom..`).

| Start of the chain | 417 known functions | refused | wrong |
|---|---|---|---|
| first steps behind lowering (10081d70) | 411 | 6 | 0 |
| code generation (`dop2_Codegen` 100971a0) | 395 | 22 | 0 |

- Refused: 16 in lowering (vector intrinsics, `strlen`, `memcmp` ..), 3 with exception handling, 2 groups of floats, 1 packed float operation. On the 1,193 probe functions 1,119 right, 73 refused, 1 wrong (`v08`: order of a parameter's store and load, not looked at).
- Chapter 21 (encoding of whole functions) is read for functions without exception handling: `runs/low/read2/ch21.md`. All steps modelled; `UWCreateUnwindInfo` only for what it does to the code.
- What the chain needed that no list comparison had shown: Lower forgets the definition of every overlapping part of a value (SymSetSyDef 101137a0); a conditional jump keeps a list of the instructions that set its condition (Tuple::MakeBranch 10111740), without it later steps take it for an unconditional one; a real constant is a read-only variable with a front-end record and an entry in the compiler's list (MscFloatConst 100f4f70, 100f40b0); every parameter gets its home place in LoProcessFormalParams; every call reserves at least 0x20 bytes for arguments; the register for the high half of an unsigned division is made before the one for the low half.
- `PV_STATE=1` compares everything a pass leaves behind word by word (`src/model/State.cs`); so far used behind `dop2_Codegen` only.
- `dop2_Codegen` alone with all symbol fields: 396 of 417, 16 refused, 5 differ only in the "visited" flag of blocks.
- Large sets, stack frame (fd1): t13 (21,130 functions) all right except 2 refused; more1 (2,575): 2,545 right, 26 refused, 4 with a wrong place of a parameter (frame aligned to more than 16 bytes?, not looked at). Byte chain on more1 and t13: running (bt1).
- Deliberate mistakes (mut3, mut4): not noticed were the limit `shift < 0` in EncLengthenBranches and three border cases of the frame; the rest was.

## State 00:05 on 2026-12-26: the stack frame is modelled, `dop2_CodegenUpdate` runs as one chain

Compared with the running compiler on the 417 known functions, data included; the refused ones use exception handling:

- `StkStackAlloc` (places of locals and spills) 414 right, 3 refused. `MdmCalculateFrameInfo` (frame size, saved registers, shrink wrapping) and `MdmInsertEntryExit` (prologue, epilogue, final places) 414 right, 7 refused calls, none different.
- `dop2_CodegenUpdate` 10092120 as one chain: 414 right, 3 refused. With optimization the register allocator runs before it, in `dop2_GlobalRegAlloc` 1016a620.
- `NColor` 417 of 417 also when all symbol fields are compared (class, marks, size, place, alignment).
- Correction: `LateGlobalOptimize` is right on 414 of 417, 3 refused. The number 415 of an earlier run was not supported by its log.
- Files: `src/model/StackPack.cs`, `Frame.cs`, `EntryExit.cs`, `LateChain.cs`. Not run on the large sets yet; no deliberate mistake tried in Frame and EntryExit yet.
- Throwing on purpose: exception handling, setjmp, run-time checks, frame chain, the form with pushed flags.
- Left between the register allocator and the bytes for functions without loops: switch tables, jump lengths and padding (chapter 21).

## State 23:20 on 2026-12-25: everything behind the stack frame runs as four chains

Compared with the running compiler on the 417 known functions: `dop2_PostCodegenFlowOpts` 417, `dop2_CodegenFinish` (final lowering and the whole late optimizer) 414 (3 refused: two groups of float constants, one packed float
operation), `dop2_FinalFlowOpts` 417, `dop2_PreEncode` 417. Not run on the large sets yet. Corrected on the way: a jump's condition field is a pointer, all four bytes count (that explains the single random wrong calls on t12/t13).
Between register allocator and bytes only two pieces are missing for functions without loops: the stack frame (chapter 18, being read and modelled; notes `runs/low/read2/ch18.md`) and padding, jump lengths and switch tables (21).

## State 23:05 on 2026-12-25: the late optimizer runs as one piece

- `src/model/LateDead.cs`: `LateGlobalOptimize` 1007bac0 as a whole (zero tracking, associate SSA, peephole rounds, joined stores, CleanSsa, dead stores, dead code). On the 46 probe files 964 of 970 functions come out right (389 of 395 changed ones); the other 6 stop at float groups (PpSsaBlockSIMD, ch19a 19a.43). The 417 known functions: run `lg2` (`runs/low/main/lg2_t42*.log`) started 23:03, not read yet.
- New files today: `LateCompares.cs`, `LateWidths.cs`, `LateRounds.cs`, `LateStores.cs`, `LateClean.cs`, `LateDead.cs`. Right on the probe files at every call; on the 417 so far: compares, tests, moves, additions, addresses.
- Modelled but never seen changing anything: PpSsaCmp, the SSA half of PpExtraCompare, PpSsaRemoveMovSxdBeforeBt, PpSsaForwardHighZero, PpSsaTrySignExtendA, PpSsaShl, PpSsaMovZero, PpSsaFoldMemOpEq, PpSsaIntExtractToStore.
- Refused (throw): float groups, vector peepholes (ch19b 19b.42-19b.45), /arch:AVX in LgoTrackZero, functions with an argument save area in LmdIsSpecialInstr.
- Notes to correct in ch19a: 19a.55 "address not taken" means: taken AND marked by LmdBegin (+0xa bit 0x80) is refused; the `__assume` mark counts only when T+0x114c8 is 0.
- Still missing between the register allocator and the bytes for functions without loops: stack frame (chapter 18, not read), padding and jump lengths (21).

## State 22:32 on 2026-12-25: late optimizer, 22 of about 80 peepholes modelled

- Modelled since 21:53 (`src/model/LatePeeps.cs`, `LateMoves.cs`, `LateAdds.cs`, `LateSums.cs`): PpSsaMov, all peepholes for moves, and all for additions and addresses (ch19a 19a.24-19a.33, ch19b 19b.1-19b.10, 19b.14).
- Right at every call on 40 probe files. On the 417 known functions PpSsaMov is right at 22,522 of 22,522 calls; the others are being compared (tags mi1, tr1, ad1).
- PpSsaMovZero, PpSsaFoldMemOpEq and PpSsaAddReg never changed anything on the probes: not proven yet.
- Another habit of the compiler that the model copies: with three known parts of a register only the first older part is tested when a rho reads it.
- Next: compares and tests, extensions, shifts, vector peepholes, then the peephole rounds as a whole. Details: last lines of `runs/port/NEXT.md`.

**State 21:53 on 2026-12-25: the late optimizer (chapter 19) is being modelled in the compiler's order, each step proven on the 417 known functions and on 40 probe files of the reader.
Right at every call: LgoTrackZero 417, LmdBegin 417, SsaOptimize with registers and their parts ("associate mode") 1,417, SsaPrunePhis 749, LgoOptimizeBackward 417 (changes only in the probes: 1), LmdEnd 417, and the first peepholes PpSsaRegCopy 8,085,
PpSsaIndirLoad 3,883 (5 changes), PpSsaIndirStore 2,273 (no change; 12 in the probes). Files: `src/model/LateZero.cs, LateSsa.cs, LateUses.cs, LatePeeps.cs, Ssa.cs`. The nine passes behind the late optimizer on 42,126 random functions (t12, t13): right apart from one call of
LoFinalLower and two of LoFinalRunAtEnd; the scheduler refuses 107. Missing in chapter 19: about 76 peepholes with their driver, PpSsaCombineStores, CleanSsa, PpSsaDeadStores, the dead code group. After that only the stack frame (18) and padding / jump lengths (21) are missing between the registers and the bytes of functions without loops.
Dropped: the marks 0x59e and labels in another order (6 random calls, same code).

**State 21:17 on 2026-12-25 (nothing committed since `f3c48e3`): everything behind the register allocator except the late optimizer and the stack frame is modelled.**
- Right at every call on the 417 known functions: dependence graph (`Dag.cs`; on all sets 414,268 calls, no wrong answer, 107 refused), late flow (`FlowOpts.cs`, `LateFlow.cs`, `Joins.cs`), final block order (`Motion.cs`), prologue step (`Prologue.cs`), clean-up in front of the scheduler (`Clean.cs`), scheduler (`Sched.cs`), last pass (`Last.cs`), final lowering (`FinalLower.cs`), early exits and retype step (`Exits.cs`), encoder of single instructions (`Encode.cs`).
- On 4,475 more functions (j1, j2, more1): clean-up, scheduler, block order and prologue without a wrong result. Late flow differed at 51 calls: the loop inversion for size (100b48c0) was missing. It is written now, 48 of 48 changes right.
- FgTryLoopInversion counts a merged instruction in the wrong direction (FgDagUseHeadNode instead of FgDagUseTailNode). So only instructions nothing else depends on are merged, usually just the comparison.
- Dropped (one line): in 6 calls on random files a mark 0x59e and a label stand in the other order; the code is the same.
- Left on the way to the bytes for functions without loops: LateGlobalOptimize 1007bac0 (chapter 19), stack frame (18, not read), padding and jump lengths (21).

**State 19:37 on 2026-12-25 (nothing committed since `f3c48e3`).**
- **Register allocator on the large sets, after the four corrections (nc6): not one difference in 46,609 functions**: j1 480 of 480, j2 1,428 of 1,428, t13 21,130 of 21,130, t12 (with AVX files) 20,996 of 20,996, more1 2,571 of 2,575, 4 refused (frame aligned to more than 16 bytes).
- **Late flow passes begun (`src/model/FlowOpts.cs`):** FgSimpleBranchPredict 1018e9a0 right on 137 of 137 functions of t42d; FgDoLateFlowOptsOnce 100b3600 in mode 0 right at all 234 calls there. In mode 2 (behind the late optimizer) equal pieces of code are joined; how often each
  routine does something in the 417 known functions: FgTryTailMerge 234 times in 131 functions, FgTryHeadMerge 52 in 35, FgCompareMerge 25 in 18, FgTryCommonTailMerge 23 in 18, FgCrossJumpRemove 16 in 15; FgTryLoopInversion, FgTryCommonHeadMerge, FgAdjustJumpToExitGoto never.
  Without the joins 1,146 of the 1,327 calls of all modes are right (lf2). The joins ask the scheduler's dependence graph (DagBuildGraph 100e29e0), so that graph is modelled next: it serves both chapters.

**State 19:28 on 2026-12-25 (nothing committed since `f3c48e3`).**
- **Another agent takes over?** Start with `local/CHECKPOINT.md` (written on the owner's order, kept current, final version at 99 % of the weekly usage).
- 19:29: with the owner's permission a full copy of the outside source stands in `local/outside/MSVC-2012-Decomp` (commit a4096fa, private like all of `local/`). `bash runs/low/main/nd.sh NAME|ADDRESS` reads a routine, `nd.sh -g PATTERN` searches all of it. Reading only; every branch is still checked in our own c2.dll.
- **Chapter 16, the whole register allocator (`NColor` 10066390) as one piece: right for 417 of 417 known functions** (nc5), 249 of 249 probe functions, 1,115 of 1,115 functions of the readers' 45 probe files. List, registers, blocks, new variables, stores and
  loads all agree. New files: `src/model/ColorWrite.cs` (the result is written into the list, spills, stores leave loops), `src/model/ColorTwins.cs` (duplicate spills, the whole pass). 163 routines are entered as `proved` in the map.
- On functions it was not built on (nc4): 1,428 generated ones 1,387, 480 generated ones 472, 2,575 other known sources 2,568 (4 refused: a frame aligned to more than 16 bytes), 21,130 random ones 21,127. The causes, all corrected from the code (run nc6 repeats the sets):
  - functions that never return (48): the block finished first runs on into another one, and the jump block made for it is the last block of the function (FgChangeNextToDFOEx 10107f80, FgSplitBlock 101068b0);
  - NColMdNoFoldBenefit 100cb140: the flag 0x400 is the one of the ADDRESS in the definition (100cb6a5), not of the variable;
  - MscCheckSymAlignmentConstraint 100ccf80: the AVX rule holds for values under 16 bytes only (100ccf99);
  - NColSearchForRegionWithGap 10071950: behind a loop the walk goes on through blocks of the loops AROUND it, not inside (1007200e). The reader's note had it the other way round.
- **Only read, never reached by any function so far, so not proven:** NColMakePhysregAvail 10222350, NColSelectPhysregToMakeAvail 10222580, NColSplitRegion 10222880, NColInsertPhysregSpills with entries, a load at the start of the block on a way. NColAdjustTransferSpills and
  profile mode are not written (the model refuses). No deliberate mistake tried yet on `ColorWrite.cs` and `ColorTwins.cs`.

**State 18:55 on 2026-12-25 (nothing committed since `f3c48e3`).**
- **Chapter 16, the choice of the register: right at every call on the 417 known functions** (cp4: NColDeterminePhysregAvail 9,419, NColBestCoverage 256, NColSeparateProcessedRegion 173, NColIsLousyCoverage 134, NColUpdatePhysregAvail 8,783;
  cu2: NColSearchForRegionWithGap 50, NColAdjustWindow 47, NColSubtractWindowFromRegion 13, NColExtraLoad 13, NColTryToImproveAllocation 50, NColDetermineStores 65, NColRestoreExtraPhysAvail 9,304, NColInsertUse 178, NColAddComponentUses 81).
  Files `src/model/ColorCost.cs`, `ColorPick.cs`, `ColorCover.cs`, `ColorSplit.cs`, `ColorSteal.cs`, `ColorUse.cs`, `ColorProcess.cs`.
- NColProcessCandidate (one value from start to end, `ColorProcess.cs`) is written; right on three probe files (229 calls). The comparison on the 417 is the run cw2.
- Not reached by any known function or probe so far, so only read and not proven: NColMakePhysregAvail, NColSplitRegion, NColCleanupLoad. No deliberate mistake tried yet on the files above.

**State 18:09 on 2026-12-25 (nothing committed since `f3c48e3`).**
- **Chapter 16 (register allocator): the first 11 steps are right for 417 of 417 known functions each**, up to the finished order in which the values get their registers: NColZeroSymScratch, NColBlockInfo, NColCanon, NColMdPerFuncInit, NColInitializeSyms,
  NColDoLiveness, NColBuildInfo (`src/model/Color.cs`), NColSubsumption (`ColorJoin.cs`), NColFoldTooCheap (`ColorFold.cs`), NColBuildSpillAvoid, NColPrioritizeCandidates (`ColorOrder.cs`). The questions behind the folds were compared at every call:
  28,507 answers of 6 routines, all right. Next: NColProcessCandidate (one value: whole life in a register, cutting, memory), then the writing of the result.
- 18:16: inside NColProcessCandidate four routines are right at every call on the 417 (`src/model/ColorHome.cs`): NColCheckCanUseLoadedMemOpr 8,248 of 8,248, NColAttemptToReuseParamHome 8,147 of 8,147, NColSourceOfLoadCanBeFolded 5,587 of 5,587, NColCanReplaceWithMem 164 of 164.
  Their branches were checked in our own c2.dll. 18:25: NColIdentifyExtraPhysAvail 9,304 of 9,304 (`ColorFree.cs`); the real case (a fixed register holds a copy of the value) comes 3 times in 6,817 calls on two of the known sets, 14 times on the probe
  `runs/low/main/lw/x1.cpp`; a deliberate mistake was noticed there. NColMdCanReplaceCandWithMem: the rule for AVX opcodes was found in the outside source and then confirmed in our machine code (102d0fcc to 102d104a); by running only 2 cases were met,
  the forms for pairs, opcode 475 and four operands have no probe yet. Still to write there: 16.35, 16.37 to 16.49 and the choice of the register (ch16b).
- `rc prove` compares answers too: a model whose `run` returns a number is checked against the number the routine returns.
- Found on the way: NColAddRegPrefRange 101850c0 loses every window that starts before the first one entered (a mistake of the compiler, kept in the model; 32 of the 417 functions have such windows).
- Random functions (`runs/low/main/gr6_*.log`): GoptCleanUp right everywhere; Globregs 20,506 of 20,996 and 20,689 of 21,130; dop2_Codegen 16,726 of 20,996 (2,842 refused) and 17,595 of 21,130 (2,218 refused). Nearly all Globregs differences were AVX opcodes:
  every opcode of a made instruction goes through MapOpcode 100c0750 when AVX is on; after that rule 1,006 of 1,009 functions of 23 AVX files are right, 3 refused. The two big sets were not run again.
- **Outside source for reading:** https://github.com/NoahBPeterson/MSVC-2012-Decomp rebuilds the same c2.dll as C++. By its own lists (25 December) 4,169 routines are byte-exact and 5,830 more with choices forced by `c2force` (a c2scope tool; not reproduced here), of 10,269.
  952 of our 1,008 unread routines of chapters 02 to 21 have source there (92 % of the bytes). GPL-2.0: for reading only, nothing is copied into `src/`. **Owner's order: "Still verify even if it is easier to read".** So for every routine: each branch is checked in our own c2.dll (decompiled text or machine code), and a rule counts only when our model matches the running compiler at every call. Not cloned: that is a download the owner has to allow.

**State 17:32 on 2026-12-25 (work on the compiler's code goes on; nothing committed since `f3c48e3`).**
- Map (`rc ccmap`): 72.9 % of the code-making part (chapters 02 to 21, by bytes) is read or proven. Still to read: 02, 03, 04, the rest of 06, 09b, 18, 21.
- Proven by running it in C# against the compiler, on the 417 known functions / on random functions:
  chapter 14 first part `Peeps` 417 of 417 / 21,128 of 21,130 (`src/model/Peeps.cs`); `FgEarlyTailDup` 239 of 239 calls on two of the four known sets (`TailDup.cs`);
  **chapter 15 complete, `Globregs` 1016a6e0 with each of its 17 steps: 417 of 417** (`Globregs.cs`, `Enterloads.cs`, `Lifetimes.cs`); random functions running (`runs/low/main/gr6_*.log`).
  Refused there: a part taken out of a vector register (`ExtractSubreg` 100cc9a0) and three rare forms, each with a clear error.
- So for functions without loops the chain from the first list to the input of the register allocator is complete, except the constructs code generation still refuses (21 of the 417). Next: the allocator (chapter 16), then 19, 18, 20, 17, 21.
- No reader rule changed; benchmark, seed 4711 and holdout not measured for this state.

**16:36 on 2026-12-25: optimizer with loops 99.9 %, code generation phase 396 of 417.**
- `ChainFromTable` (functions with loops, from the value table to the end of the optimizer; run ft8, six sets): 46,991 of 47,024 functions give the compiler's own list. The other 33 are not looked at one by one; some of them differ only in one function flag (EhFreeLabel 1019f110).
- `dop2_Codegen` 100971a0 as one routine (run cg1, 417 known functions): 396 right, 16 refused (seven of them a store of one vector element, number 20b), 5 different (three looked at: only block flags).
- New in the lowering: library calls made from intrinsics (CgiChangeToCall 10151710), square roots under /fp:fast, `__rdtsc`, `switch` as a chain or a jump through one or two tables (LoSwitch 10155030), vector intrinsics (CgiExpandMMIntrin 10151250). Six probe files: 154 of 157 functions.
- Chapters 20 (scheduler) and 17 (flow behind the registers) are read; the reader's scheduler model gives 1,136 of 1,136 recorded lists (its own count). Chapter 17 is being corrected and checked.

**16:09 on 2026-12-25: the whole lowering on the known functions; chapter 09 part A read.**
- `Lower` 10144c70 as one routine (run lo1, 417 known functions): 349 right, 56 stop at a construct that is not written (sqrt as a call 12, `_mm_` intrinsics about 28, switch 5, `__rdtsc` 3, strlen/memcmp/memset calls 5), 12 differ. The cause of the 12: a real constant used twice in a function is one variable; corrected, not repeated.
- `src/model/Codegen.cs`: the steps around it (`MscPreLowerPeeps` 10097a90 with add-with-carry, `FgInsertPragmas`, `LoProcessFormalParams` 100645c0) and `dop2_Codegen` 100971a0 as a whole. First run on a probe of 20 functions: marks right 20 of 20; two wrong details (line of a moved copy, type of the register mark) are corrected, not repeated.
- Chapter 09 part A (`runs/low/read2/ch09a.md`, 155 routines, 197 predictions, 164 right before the run): what the vectorizer's pass does to EVERY function with a loop: all statement trees are sorted (100b7390), a bound that is an expression gets a variable (10079580), 579 of 1,432 known loops get the do-loop form after ten questions
  (10087d90) and are written back with renewed conversions and temporaries (09.70 is the pass as a program). Really vectorized: 1 of 1,432. This is the stretch missing in the model between the start of the optimizer and the value table for functions with loops. The reader's claims are not checked by a second reader yet.

**16:05 on 2026-12-25: loops of the optimizer closed on the probes, walks 2 and 3 of the lowering measured.**
- `ChainFromTable` (run ft7, six sets, 47,024 functions): 46,442 right (98.8 %). Of the 582 others, 543 stopped at `MscHandleBlockIntrinsic` 1016dba0 (how a fill or move is written: elements of 1, 2, 4 or 8 bytes, length in elements; a fill with
  elements of another size writes the first one and copies the block onto itself one element further), 6 at `LoptGetCommonBase` 10159c60. Both are read and written now (`src/model/CleanUp.cs`, `LoptJoin.cs`): all 26 functions of the probe `lp/bm1.cpp` right (17 before). Repeated on the six sets: run ft8, not finished.
- Walk 2 (`LoLegalize`) on the 417 known functions: 5,289 of 5,403 changed steps right, 114 different or refused; the one cause of the differences (overlap test of a register set at a call) and the missing rows of the register tables are corrected, not repeated yet. Walk 3 (`CCSetUse`): 7,423 of 7,423.
- The three walks as one routine (`Lower` 10144c70): 113 of 113 functions of seven probe files; the 417 known functions: run lo1, not finished.

**15:40 on 2026-12-25: lowering, walks 1 and 2.** Walk 1 (`LoLowerTuple`, `src/model/Lower.cs`, `LowerIntrin.cs`) on the 417 known functions (run lw8): of 21,551 calls that change the list 19,795 are right, 58 were different, 1,698 are refused, nearly all of them `_mm_` intrinsics from about 20 functions. The four causes of the 58 were read in the code and are
corrected (struct copies in float pieces, `prefetchw` in front of a compare-exchange loop, the constant of a negation, variables without a front-end symbol); that is checked on the 33 functions concerned, not yet on all 417. Walk 2 (`LoLegalize`, `src/model/Legal.cs`: which operand has to be a register, which register is fixed, two-operand form) is
right on six of seven probe files; the seventh had one wrong type, corrected and not repeated; the 417 functions were not run yet. Walk 3 (`CCSetUse`) is read, not modelled. The optimizer run was repeated because a list helper had changed (ft7, `ChainFromTable`): 416 of 417 known functions, 2,543 of 2,573, 478 of 480 and 1,421 of 1,428 others; two sets still running.

**15:05 on 2026-12-25: lowering, single instructions.** `LoLowerTuple` (one instruction of the optimizer becomes machine instructions; `src/model/Lower.cs`) on the 417 known functions, 21,551 calls that change the list: 19,450 right, 1 different,
2,100 refused because the construct is not written yet (intrinsics about 1,850, struct copies 128, negation of real numbers 38, 16-byte moves 34, division 31, switch 8). Written since 14:40: calls, `?:` (three patterns with their prices), equality of real numbers. Next: intrinsics, struct copies, then the two walks behind it.
**14:40 on 2026-12-25: loops that become a block fill or move are rebuilt, loop unrolling is read, lowering has begun.**
- `ChainFromTable` (value table to the end of `GlobalOptimize`, loops included) on six sets of functions, 47,024 calls: 46,337 right (98.5 %), 565 refused, 122 different (run `ft3`). 556 of the refusals were one missing piece, the step that turns a loop into a block fill or move (`LoptBlockMoveInit` 10158ea0, `LoptGenerateBlockMoveInit` 10157e20). It is
  written now (`src/model/LoptLast.cs`): 31 of 31 calls right on a probe with 26 loops (fills, moves, structs, two and three nested loops). Of the 117 functions with a difference, repeated with the new version, 32 of 2,909 calls still differ. Not measured again on all six sets.
- Chapter 11 part B (unrolling) is read: `runs/low/read2/ch11b.md`, 130 routines, 355 predictions (302 right before the run). 64.8 % of the code-making part of the compiler is read or proven. Being read: chapter 09 part A (what every loop goes through in the vectorizer), chapters 20 and 17 (scheduler, final flow).
- `src/model/Lower.cs`: one instruction at a time against `LoLowerTuple` 10146070. Copies, arithmetic, compares, jumps, conversions, returns and calls are written; selects, struct copies, intrinsics, division and switches are not.

**13:27 on 2026-12-25: the loop phase of the global optimizer is read, rebuilt and runs as a chain; from the value table to its end the optimizer is right for functions with loops too.** (Notes `runs/low/read2/ch11a.md`, 170 routines; models `src/model/Lopt*.cs`, `Loops.cs`, `Regions.cs`, `LoopFlow.cs`.)
About 35 steps, each compared with the compiler alone and then together: data flow of a loop, sweep over it, dead stores, code that moves in front, counters (LoptFindInductionVariables), number of passes (LoptCalcLoopCount), counters joined, places kept in a variable, strength reduction, the end test on another counter, stepped addresses put back into
`[a + i*4]` (LoptBuildAddressModes, the step that changes most: 132 of 269 loops), counting down, final values, empty loops, clean-up. `rc prove GoptOptimizeLoop` (all steps, nested loops): the compiler's own list in all 276 calls of the 417 known functions. `rc prove ChainFromTable` (HshBuildTable to the end of GlobalOptimize):
**416 of 417 known functions right with every flag and number**; left as one line: 0x141f818f0 differs in numbers of variables (trial pairs in LoptMarkHoistableConverts). Not rebuilt: making the intrinsic when a loop becomes a block fill or move (LoptBlockMoveInit; never in the 417), the common base of two objects (LoptGetCommonBase; never).
What is still missing for whole functions with loops: the stretch in front of the value table, that is `Vectorize` with the do-loop form (chapter 09, being read) and unrolling (chapter 11 part B, being read). Mistakes found in the notes by the models: 11.41 step 1, 11.59, 11.122 (corrected or told to the reader). The run over the large sets started at 13:27 (logs `runs/low/main/ft3_*.log`).

**10:18 on 2026-12-25: the missing step of the chain, the round that knows for every value where it was set, is rebuilt.** (`src/model/Ssa.cs`: SsaSearchCmovs 1009bd50, SsaOptimize 10065b40, SsaOptimizeEnd 10065d10; notes `runs/low/read2/ch08.md`.)
The chain of 08:30 was finished on all six sets with 35,587 of 35,832 functions without loops right (99.3 %), 245 different, 11,193 with loops refused. The cause of nearly all 245 was one step: a place `[i*size + x]` that is read again gets a new variable of the
compiler (SsaAliasedRewrite 10158960). With it 241 of the 245 are right. Left: three functions with `__try` (an extra round of the same pass in front of GoptReverseCopyProp, not rebuilt) and one with other numbers of variables. The pass alone is right on all 417 known functions, with loops too: 1,000 of 1,000 calls
(numbers and links of every operand compared); 417 further calls belong to the late optimizer on machine code (associate mode) and are refused. Repeated over all six sets at 10:45 (run g4): **35,828 of 35,832 functions without loops right (99.99 %)**, 4 different, 11,193 with loops refused. For functions with loops the first parts are there: the data flow at loop heads (`src/model/LoopFlow.cs`, 559 of 559 calls) and behind the bottom of a loop (279 of 279), the marks for what stays the same in a loop (`src/model/Regions.cs`), and all steps from the value table to the entry of the loop phase as one chain (`ChainToLoops` in `src/model/Loops.cs`, steps 20 to 25): right on 416 of the 417 known functions, loops included; one differs by one symbol number.
Chapter 16 (register allocation) and chapter 19 part B (late arithmetic and final lowering) are read. `rc ccmap`: 58.1 % of the bytes of chapters 02 to 21 are read or proven (33.4 % in the first count, 53.7 % at 09:35). Four routines of the linear allocator (LsraSpillAtInterval, LsraSpillConflictingInterval, LsraBuildGlobalIntervals,
LsraColorInterval) are not on the map and unread.

**08:30 on 2026-12-25: the whole global optimizer runs forward as one chain, for functions without loops.** `rc prove GlobalOptimize ..` (`src/model/Whole.cs`) starts from the list in front of
`GlobalOptimize` 1009c270, does all 30 steps with our own models, each on what the last one left, and compares where the compiler's routine returns.
- 417 known functions: **251 of 251 without loops are exact**, 166 have loops and are refused (chapters 09 and 11 have to be read first). Larger sets (2,575 known, 638 + 968 files of random functions) run since 08:30: `runs/low/main/g1_*.log`.
- The sweep `GoptOptimizeBlock`: the repeated run d4 has 978,522 calls on all six sets, none different (run d3 had 36 of 974,096; seven causes, all corrected).
- New models, each proven alone: availability data flow (`Avail.cs`, 145,000 calls), `GoptRemoveAssumes` (`Assumes.cs`), `GoptRebuildSdsu` (`Sdsu.cs`), `GoptRebuildHashTable` (`Rebuild.cs`), `GoptLocalCopyPropagation` (`Finish.cs`), `GoptCleanUp` and `GoptTermFunc`
  (`CleanUp.cs`): run e1, on 2,992 known functions and 1,127 files of random ones no difference but one: `GoptCleanUp` reads a double as an 8-byte vector in `z14_202_1` (set t13) through a part of the variable, the model does not; cause not found yet. `GoptCleanUp` stops in 543 functions at `MscHandleBlockIntrinsic` 1016dba0, which nobody has read yet (memcpy/memset forms).
- `btopt` 10102b70 (`BtOpt.cs`: several tests of one variable become one): 17 of 17 changed known functions, 59 of 59 in the probe `runs/low/main/bt/b1.cpp` at /O2, /O1 and /arch:AVX.
- Learned on the way: the switch T+0xde5e is never set in this compiler, so `GoptConstantReturnBlk` 101c3140 never runs. The mark 0x80 at +0xa of a variable ("its address stands in the list") is set by every SSA round and never taken back.
- Not modelled in the global optimizer: everything with loops (GoptOptimizeLoop and the unroller), GoptUpdateDataFlow, GoptLimitCsesFromLoop, the array element that is read again (`SsaAliasedRewrite`), MscHandleBlockIntrinsic, managed code, functions with more than 9,999 blocks.
- Chapter 19 part B (late optimizer: arithmetic, zero tracking, final lowering): 79 of 79 routines read, 225 of 232 predictions right; its reader still writes the way back (`runs/low/read2/ch19b.md`, `ch19b/report1.md`).

**07:30 on 2026-12-25: the sweep, the heart of the global optimizer, runs forward block by block like the compiler.** (Chapter 10 of the map, notes in `runs/low/read2/ch10.md`.)
- `src/model/Values.cs` builds the table of values (`HshBuildTable`), `Facts.cs` puts in and takes out the artificial copies and the facts of the branches, `FlowGraph.cs` builds the graph anew behind cut ways, `Sweep.cs` with `SameTest.cs` and `ConstFold.cs` is
  `GoptOptimizeBlock` 1005a0d0 with all it calls: one name per value, second loads and calculations, copies passed on, comparisons decided by facts, two tests joined to one range test, ways cut and redirected.
- Proof (`rc prove`, list and value table compared after every call; build of 07:00, run `d3_*`): `GoptOptimizeBlock` right on 144,752 of 144,759 calls of 2,919 known functions (57 more of the 417 set gave no result: a fault of the comparison, corrected), on 95,937 of
  95,958 calls of 1,908 random functions with many jumps, and on 733,371 of 733,379 calls in 968 random files. The 36 differences had seven causes, all found in the compiler's text and corrected (the run `d4_*` with the corrected build is on its way): no load is written
  again when the block's own test is repeated; a block that ends in a switch; marks of removed labels while a block is emptied; the set of the compiler's variables known to stay in front of a loop IS the running set of available values; a calculated real constant is as exact
  as the better one of its operands; equal real constants under `/fp:strict` are decided by the next rule.
- The other models of the chapter had no difference at all: the table of values 46,879 calls (run `d1_*`), the four passes for copies and facts, the quick test for equal comparisons, the rebuilt graph.
- `ChainToHash` (first half as one chain, functions without loops, build of 05:30): 251 of 251 on the 417 set, 1,472 of 1,474 on 2,575 more known functions, 15,641 of 15,741 and 17,948 of 18,089 on the random sets. The differences looked at (20) are all the one pass that is not
  modelled: an array element read again (`SsaAliasedRewrite`, ch08.md 08.34-08.37).
- **Read by two more readers:** chapter 16 part B (choice of the register, splitting, spilling: 59 routines, `runs/low/read2/ch16b.md`, 101,266 predicted steps without a mistake at the end) and chapter 19 part A (late optimizer on memory and copies: 151 routines,
  `ch19a.md`, 178 of 185 predictions right, the 7 misses explained). Reports with the errors in older notes: `ch16b/report1.md`, `ch19a/report1.md`, `ch19a/report2.md`. Running now: chapter 16 part A (last steps) and chapter 19 part B.
- Right number for an older line to the owner: 549,374 calls of the expression optimizer on random functions, four differences: three unsigned divisions or remainders and one unsigned shift whose 64-bit result did not fit the model's signed number (the model's arithmetic, not a misread rule).

**04:42 on 2026-12-25: the first half of the global optimizer runs forward as one proven chain, for functions without loops.**
- `src/model/Global.cs`: `ChainToHash` begins where `GlobalOptimize` 1009c270 begins and ends in front of its table of values (`HshBuildTable` 100a4b80): the set-up steps (`GoptInitFunc` 10187d50, `HshInit` 101268a0, `GdfInitFlowGraph` 1009cb50, all new and right on every call), constant folder,
  GoptCanonicalize, GoptReverseCopyProp, dead stores, single uses, Vectorize_Finish, `MscAvoidStoreForwardStalls` 10179940 (new, `src/model/Stalls.cs`), the test for equal compares, the new flow graph. Each model works on what the last one left. All 251 known functions without loops come out
  as in the compiler, with flags, symbols, alias sets and the live and dead variables of every block. The 166 with loops need the loop passes (chapters 09 and 11).
- The first SSA round changes nothing in functions without loops (251 of 251 and 1,472 of 1,474 known functions); the exception is an array element with a variable index that is read again (`SsaAliasedRewrite`).
- `MscAvoidStoreForwardStalls`: a part of a variable that was just written as a whole is not read from memory but shifted out of it. Right on 417 + 2,575 known, 42,126 random functions and 42 probes written for its branches.
- The chain found what single proofs cannot see: `SymAlloc` 100a8c60 enters every new part of a variable into the sets of its class (the models did not), and the registers of an address stand behind everything else in the operand list of an instruction (`AppendSrcInstrMemRefRegs` 100bcd90).
  `prove` compares the order of all operands now; all 24 models are right on every call of the 417 functions with that.
- Proofs repeated on larger sets with the corrected copying of expressions (a plain copy keeps the temporaries, `OptDupPureTree` 101aed70 makes new ones): OptFuncExpr 90,236 calls, Vectorize_Finish 45,118 calls on 2,992 known and 42,126 random functions, no difference.
- Chapter 13 (lowering) is read by its first reader (`runs/low/read2/ch13.md`). Read or proven now: 40.7 % of the bytes of chapters 02-21.

**03:50 on 2026-12-25: the flow graph is read and proven.** `src/model/FlowGraph.cs` builds blocks, ways, dominators and loops the way the compiler does (`FgBuildFlowGraph` 10108b80, `FgLoopRecog` 10081e10) and
tidies up the jumps (`FgFlowOpts` 100b6600). Right on every call in the 417 known functions: 2,088 of 2,088 and 837 of 837. With it the constant folder is complete (834 of 834) and `Vectorize_Finish` 1009b380,
the step behind the vectorizer, is right on 417 of 417. Rules and conditions: `runs/low/read2/ch06.md`. What the reader learns: the arm of a `break` or `return` does not stand where the source has it, but behind the loop,
in front of the next block with a higher number, with its condition turned round (06.8, 06.10). Not modelled: the tables of copies that `GoptRebuildFlowGraph` fills in its second form (109 of 388 calls).
Never seen running: loops with two entries, exceptions, a `continue` of the outer loop inside an inner one (06.13). Read or proven are now 34.4 % of the bytes of chapters 02-21.

**03:23 on 2026-12-25: everything the compiler does between the end of its global optimizer and lowering is one proven chain.**
- `src/model/Chain.cs` runs our models one after the other, each on what the last one left: OpeqBitAssigns, OptFuncExpr, RdrConstantVectorInitToIntrin up to the second alias sets (`ChainToAlias`), then GrgIdentifyCandidates, Opeq, SizeOpt, Mul2Shift,
  MscConvertVolatileOps, AddrModes, FgDoEarlyLateFlowOptsOnce, MscBuildQuestion up to the first question of lowering (`ChainToLower`). On all 417 known functions the list at the end is the compiler's own, with flags, alias sets and symbol numbers.
- Both halves of the chain are also right on 2,575 further known functions and on 42,126 random ones, without one difference (`runs/low/main/ch2_more1.log`, `fuzz/ch2_t12.log`, `ch2_t13.log`). These larger runs found two gaps, now closed: a load that gets smaller can get an alias
  number of its own (ItfNewPAS 101724a0), and what is removed together with a jump can contain machine operations (QuerySideEffectHelper 1005b660, SduRemoveNoEffectDef 10184c00).
- The six models of chapter 07 (second reader) are merged: with the four older passes 46,701 calls on the 2,575 functions with one difference (corrected), 549,374 calls on the random sets t12 and t13 with four differences: all four a fault in our own arithmetic
  (unsigned 64-bit results in division, remainder and right shift), no misread rule. One random case is left in OptFuncExpr (`z14_398_9`, numbering of temporaries).
- Read: chapter 08 (optimizer on SSA form, all 88 routines, five claims checked in the code) and the rest of chapter 12. Map: 33.4 % of the bytes of chapters 02 to 21 read completely, 337 routines proven, 629 read. Being read: chapter 13 (lowering).
- Next: the same chain for the global optimizer itself (chapters 08 and 10 as models), so that everything from the first list to lowering runs forward in our own program. New readers start after 05:10 (usage).
- Not measured with this version: round trips, first texts, benchmark (since bin33 only `src/model/`, `src/scripts/` and `src/base/Sys.cs` changed).

**02:37 on 2026-12-25: the four proven models are exact on 2,992 known and 91,360 random functions; a quarter of the compiler's bytes that make the code is read.**
- A program (`runs/low/main/fuzz/gen.py`) writes C++ functions with random expressions, eight kinds of switches, up to depth 6. All 182,720 calls of OptFuncExpr in them, and those of SizeOpt, Mul2Shift, AddrModes, come out as in the compiler.
  Every known function was right before; the random ones still found 11 errors in the models: a volatile read whose value is not wanted, two reads of one place with different alias numbers, overflow in the divisor numbers and in real-to-integer
  conversions, which bytes of a real constant are compared, `(a & b) | c`, objects that get wider, `&V + c` with c above 32 bits, shift counts above 63 and below 0 (the compiler looks at the low byte only), one operand object shared by two nodes.
- Some expressions with an 8-byte rotate make `cl.exe` itself run for ever or stop with C1063 / C1001; the model does the same. `prove` therefore has a limit of 60 s for each file (`limit=N`), and `Pool.map` starts a new worker behind a lost one.
- `docs/compiler/expressions.md` is new: the whole expression optimizer in words, with what it erases and what stays visible.
- Map: 24.9 % of the bytes of chapters 02 to 21 read completely (chapters 05, 07, 10, 14, 15; parts of 02, 06, 12). Chapter 10 (common expressions, copies, facts) checked at four places in the code, all right. Being read: chapter 08.
- Second reader, chapter 07: six passes proven in its own copy (`agents/mod07`): GoptSimpleConstantFoldFunc, GoptCanonicalize, GoptReverseCopyProp, GoptSingleUseCopyProp, GoptDeadStores, GoptQuickConstantFoldCompare; not merged yet.
- Not measured with this version: round trips, first texts, benchmark (only `src/model/`, `src/base/Sys.cs`, `src/scripts/path.cs` changed since bin33).

01:30 on 2026-12-25: the four proven models run on 2,575 further known functions that played no part in building them: `SizeOpt` 1,419 of 1,419 changed lists, `Mul2Shift` 1,138 of 1,138, `AddrModes` 2,321 of 2,321, `OptFuncExpr` 3,093 of 3,134 at first; after four corrections 7 functions are left
(list `runs/low/main/oe_bad1.lst`). On the 417 functions the numbers of all symbols the passes create are the compiler's own too (`PV_IDS=1`). How far the proof reaches: a counter for the conditions of the models (`runs/low/main/cov/cov.py`) shows that the 417 functions take about 1,000 of 2,174 conditions in both directions; the probe for the rest is still to be written.
01:12 on 2026-12-25: fourth pass proved, `OptFuncExpr`: 811 of 811 calls that change the list and 23 of 23 others are the compiler's own, all operand flags included (417 known functions; without the flags 483 and 351). The three older proofs repeated with the changed tools: still 188, 367 and 260, all right.
Not done yet for this pass: a probe for the branches that none of these functions takes (a counter for the branches of the models is being built).
01:05 on 2026-12-25: the fourth and largest model, the expression optimizer (`OptFuncExpr` with `OptPureExpr`, `OptPeeps`, `Factoring`, `OptConstFold`, `OptRebuildTuples`; `src/model/Expr*.cs`), gives the compiler's own list in 477 of 483 calls that change it and in 350 of 351 others
(417 known functions, flags not compared yet, no probe yet). Open: `MscIsQuestionable` (5 calls) and a conversion without a definition (2). Chapters 05 (alias sets), 07 (optimizer, first part), 14 and 15 (register candidates) of the compiler are read completely: 18.2 % of the bytes of
chapters 02 to 21 against 3.3 % the day before (`docs/compiler/map/README.md`). Notes: `runs/low/read2/ch05.md`, `ch07.md`, `ch14.md`, `ch15.md`; each has a list of errors in the older notes that is NOT yet carried into `docs/compiler/`. Second reader for chapter 07 is running (models of its passes).
00:18 on 2026-12-25: third pass proved, `SizeOpt` (width of every operation): 261 of 261 changed lists and 168 of 168 others, probe with 102 functions 50 of 50 and 52 of 52. Notes: `runs/low/read2/sizeopt.md`.
00:08 on 2026-12-25: second pass proved, `AddrModes` (sums to memory operands and `lea`): 379 of 379 changed lists, 50 of 50 others, flags included; `Mul2Shift` 195 of 195. Read but not yet proved: `Opeq` (needs a model of `OptExpr`), `MscBuildQuestion`,
`MscConvertVolatileOps`. Notes: `runs/low/read2/ch12.md`. `rcil` printed the factor of every index as 1 (wrong bits read): corrected in `src/rc/rcil.cs`; whether the comparison of late lists (`rcfork`) had missed differences by it is not checked.
Version `bin31` (all nine checks merged): first texts 5,733 of 8,000 (71.7 %), 3 won and 0 lost against `bin28`; sections 68 to 71 of `rc_passes.md` are the checked ones. `bin/` still holds the older `bin19`.

0. **Where the work stands (2026-12-24, 23:10).** Details and file names: `runs/port/NEXT.md`, last lines.
   - *Version* `runs/low/main/bin27` = `src/` (`bin/` is still an older one, bin19). First texts of 8,000 functions (seed 31): 5,714 exact = 71.4 % (bin19: 5,691), none lost. Whole reader on 490 known functions (bin24): 320 exact
     (bin19: 314): 146 of 150 at 60 to 120 bytes, 113 of 150 at 120 to 300, 60 of 148 at 300 to 900, 1 of 38 above. On 600 hard functions: 298 (bin26, with the assertion form in the search; bin19: 282). Benchmark and the other samples: not measured for this version.
   - *Printer stage, finished as far as it pays.* Marks on constants (`RdrOpField` 100b86e0, `RdrOpIndex` 10176030), casts to a base class, pointer arguments, pointer flag of temporaries, natural alignment are printed as the compiler has
     them; none of the 417 known functions became exact by it (349 as before). A member access against a plain sum makes no difference for texts read from the bytes. 18 of the 37 known functions with an equal first list and other code
     differ by the numbers of the symbols (operand order); measured earlier as no lever for the reader.
   - *Assertions* (rc_passes 67): the game's assertions are `__assume(..)`. In the list they are a wall for `GoptSingleUseCopyProp` 1010c770: every value assigned in front of one in the same block keeps its variable. Ring indexes are read
     back in this form, and the search puts `__assume(1);` where it wrote `v = v ? v : v;`.
   - *What the first text gets wrong* (new script `shrink`: 249 functions the search solved, only the changes that are really needed; `runs/low/main/needcls.py`): the largest clear class is a value read several times that is no variable but
     the expression written again: 117 functions. Then the address `p + C` as a variable of its own 59, a kept variable 29, `?:` against `if` 23. Next: the rule "variable or repeated expression", from the routines that make one value
     out of a repeated expression.
   - *Checks of the nine areas by second agents:* inl, ncol, ssa, expr, rdr, frame, low done and merged (the last two at 23:15, build `bin28`, not yet measured on the merged sources); loop, gopt done and merged at 23:35 (build `bin31`). All nine areas are checked.
1. The one function `first8` lost against `first7b` (0x141d65b80) is lost by the axis `vec` (`bin/rc whichopt`: `vec=0` gives 0 rows), like 0x141249b50 before; which kind of vector operator to take first was being tested when
   agent flt was stopped (`agents/flt/run/veckind.py`). Agent agg made no test on functions nobody had looked at.
   Options measured one by one on 4,000 functions (`runs/low/opttest_4000_77.log`; changed / exact with / without): `slot` 165 / 95 / 75, `vec` 52 / 16 / 1, `cmov1` 6, `mixw` 4, `cshare` 3, `ret1` 3, `again` 3, `cmp8` 2 / 2 / 0,
   `twob` 2, `two` 1, `bsign` 0. Only `vec` loses an exact one (0x141ba8b70 13 rows).
   Known worse first texts: `cmov1` 0x140e09360 (13 -> 26 rows); `mixw` 0x1418e4110, 0x141fc6440; `cshare` 0x1400c1310 (in 0x142034640 and 0x142033f20 only
   the register order moves, the structure is nearer); `slot` 0x14285f730, 0x141f18300; `two` 0x141cf5830, 0x14124e410.
   The last merge won 129 functions of the other projects and lost these 20, whose lost row comes from a rule that fires too often or from another process order:
   angelscript:0x14000d7f0, assimp:0x1400c98f0, box2d:0x14000dfa0, box2d:0x140018b10, box2d:0x140019a80, box2d:0x14001c4d0, box2d:0x14001d1b0,
   box2d:0x140022750, bullet:0x1400297f0, irrlicht:0x14002b110, newton:0x1400c9450, ogre:0x1400373d0, recast:0x14000e8d0, squirrel:0x140002630,
   squirrel:0x14000ef80, squirrel:0x140010360, squirrel:0x1400111b0, squirrel:0x140011390, squirrel:0x140011740, squirrel:0x1400125c0.
2. Whole reader on the 137 misses: done on 2026-12-24 (table above; rows of the 102 left: 1-3 20, 4-10 24, 11-30 37, 31-80 17, more 4). Then the vocabulary test again on
   the functions of `voc1` (`ifN` = an `if` under /fp:fast).
3. Benchmark: done on 2026-12-24 (table above, log `runs/low/bench_nr6.log`). Next version: `bin/rc rcread bench g41a g41b g41c g41d g41e tag=nr7 procs=8 secs=12 tops=2` (3 minutes), `bin/rc cmpb nr6 nr7 g41a ..`,
   then v42c, v42d, v42e (counts only). The holdout h97a-e once, for the finished version.
4. Vocabulary test, done on 2026-12-24 13:25 (`runs/low/voc2.jsonl`, `voc2.log`, list `voc2.lst.json`): the 102 misses left of the 137, 65 with a true list. The alternatives reach the true list in 3 (the code differs all the same); lines still
   missing: 0 to 4 in 10 functions, 5 to 9 in 17, 10 to 14 in 7, 15 to 19 in 12, more in 19. Kinds of missing lines (functions): `if` 34, load 26, constant 25, variable 23, goto 23, copy 21, type 20, address 17, store 16, call 14,
   arguments 14, base 14, sse 11, float 11. Hardly any function lacks one kind alone.
5. Where the reader loses, measured on 417 functions with a known source (t42c-f; `runs/low/loss.py`): exact from the compiler's TRUE first list printed flat (A) 146 of 147, 121 of 137, 58 of 108, 2 of 24 (60-120, 120-300, 300-900, 900+ B);
   from its true optimized list (B) 144, 103, 52, 1; whole reader 144, 103, 46, 0. Of the 62 misses of 300-900 B 42 stay wrong at both levels: there the text forms the printer can write are the limit, not the lifter.
   Forms that go with it (`formcen.py`, 300-900 B, A exact with / without): conditional temporaries 33 / 70 %, result variable of an expanded call 36 / 75 %, vector values 6 / 61 %, float compares 4 / 67 % (mostly two families of math code).
6. **Reading the compiler by coverage** (owner's order of 2026-12-24: "ACTUALLY look at the decompiler compiler code to ACTUALLY look at the paths, not just guess and experiment"). `bin/rc ran` records which routines run when the known
   sources are compiled: 5,165 of 11,297; 4,687 without library, listing and object file code; the notes name 1,222 of these, `rc_passes.md` 475. The reading list by area: `runs/low/read/*.txt` (made by `runs/low/areas.py`).
   Nine agents (`agents/rdr inl expr loop gopt ssa ncol frame low`, brief `agents/BRIEF.md`) read them, one area each: branch table with conditions and line numbers, inverse of every branch, the missing ones ranked and built; a second
   agent checks each table against the decompiled code. Then: merge copy by copy (`rccopy apply`), `rcprint rt` and `rcfix rt` (nothing lost), `first 8000 31`, `opttest`, benchmark nr7, tables into `rc_passes.md`, copies removed.
   State 17:18: the reading run was stopped in order at the usage limit (16:55); the main session then merged the copies of all readers, one by one. First texts of 8,000 functions (seed 31) after each: main with `mask` 5,541, frame 5,592,
   low 5,621, rdr 5,621, expr 5,629, loop 5,647, gopt 5,655 = 70.7 % (two lost with loop, none with the others).
   Second sample (seed 4711), the committed program against all of it: 5,431 -> 5,598 of 8,000 = 70.0 %, 171 gained, 4 lost (0x141faa410 1 row, 0x1425e8b20 2, 0x140147b40 12, 0x1418dd190 15).
   Whole reader with all of it (benchmark nr7, 8 processes, 12 s; `runs/low/accept_nr7.txt`): 313 of 360 exact (nr6 310), none lost; 89.6 % of functions (+- 2.2), 51.3 % of code bytes (+- 3.8); by size 79/80, 80/80, 78/80, 50/60, 26/60.
   Validation samples v42c, d, e: 59, 48, 19 of 60 (before 59, 49, 18). `bin/` holds this program since 17:20.
   Where the first text fails now (3,000 functions, own text compiled again and compared with the lifted list, `selfrt`): 1,170 not exact; in 301 the optimizer's list is the same, statement by statement (123 differ in registers only, 38 in order only).
   Of those 161 the full search makes 135 exact, 60 of them by one decision: a pointer variable of its own for an address `p + C`, which changes what the scheduler may swap. The test is read
   (rc_passes 37.1, `DagBuildGraph` 100e29e0); its inverse exists (rc_passes 37.4, `rcsched.locks`: the first text is compiled once, the pairs of accesses that stand in another order name the pointer); it is why the search finds them. Round trip of the 417 known functions: from the true first list 349 exact (rdr brought 10), from the true optimized list 306.
   Checks of the merged rules against the decompiled code by a second reader: ssa, inl, ncol done (56, 260 and 325 statements compared; the findings of the last two lie in `runs/low/checks/inl_summary.md`, `ncol_summary.md`, not yet carried into the
   agents' notes). Since 19:14: `chk1` (frame, low) and `chk2` (expr, rdr) check the RULES first, in copies of their own, and repair them (brief `runs/low/checks/BRIEF_CHECK.md`); `chk3` (loop, gopt) comes after them (copy made).
   Corrected from the checks: `sext` (gave a wrong text for a wide variable read through casts: the condition is narrower now, the other reading is an axis), `aft` (its reason was wrong, it is a choice). Still open from them: `rcopy` is called a proof and
   is only a strong sign; `homelocal` is corrected since 23:15 (rc_passes 68.2); the printer rules RC_REASON, RC_GROUP, RC_NAMELESS, RC_NEST, RC_MIXED (they act on known lists only). Build with these two: `runs/low/main/bin13`.
   29 of the known functions have an equal first list and other code (`rcprint fields`, `symord`, `rcfork`; `runs/low/main/forksum.py`): no single cause; in 22 the numbers of the variables stand in another order (75 of 339 exact ones), the lists part first in
   GoptCanonicalize, GoptReverseCopyProp, GoptSingleUseCopyProp, GoptOptimizeBlock or behind the optimizer (5).
   New since 16:30: rule `mask` (`rcun.masked`, rc_passes 59; 24,000 functions: 55 texts changed, exact 14 with / 0 without). `rcclean` compares absolute addresses, so read-modify-write of globals is read too (own probes: 4 of 8 exact before,
   8 of 8 after; none lost on 8,000 functions). `bin/rc selfrt N SEED NAME`: compiles the reader's own text and compares its optimized list with the lifted one, no known source needed; `selfrt truth NAME SAMPLE..` takes the true source instead.
   Checker of ssa: tables right in substance, 21 statements wrong, 21 incomplete, corrected in `agents/ssa/notes.md`.
   Merged rules, each against itself switched off on 8,000 functions (changed / exact with / without): `rcopy` 24 / 13 / 1, `aref` 58 / 11 / 0, `pfirst` 19 / 17 / 16, `rmw` 1 / 1 / 0, `sext` 47 / 5 / 1, `homelocal` 5 / 5 / 0,
   `aft` 149 / 27 / 7 (15 of its 20 wins are copies of one function; it is a choice set by counts, both forms are tried by the search). Rules of the printer for expanded calls: `RC_NAMELESS NEST GIVEN GROUP REASON MIXED` (0 = off).
   Built by the main session: flow (rc_passes 56), scope marks and protected copies (57). Written down only: destructors at the ways out of a scope (58).
   Read so far by the main session: `RdrQuestionOp` 10112720, `RdrShortCircuit` 1008bca0, `MscIsQuestionable` 100ce380, `QuesNoJumpsNeeded` 10045050 (a `?:` becomes branches with a compiler temporary only when an arm can have
   effects or is an indirect load, the condition holds `&&` / `||`, the type is float, struct or vector, or none of the patterns sbb, setcc, cmov fits; else it is one select operation); inliner: see below.
   Why functions fail whose printed first list is right or nearly right (417 known functions, scripts in `runs/low/main/`, all followed to the routine that decides):
   - **Compiler temporaries printed as variables of the source** (`tpat.py`): 132 functions have such a variable, 65 of them fail; without one 24 of 285 fail. Deciding routines: GoptReverseCopyProp 1015dd70 (13 of the 22 functions whose first lists
     are equal and whose code differs part there), GoptCanCopyValue 1010f280, UseCallDst 10197c30 (rc_passes 55). Agent rdr's copy brings it to 82 (44 fail); left there: null-checked pointer casts, value of an expanded call, unused values.
   - **Switch**: all 17 functions with a switch got a second temporary and a second bounds test, 16 fail (RdrGetTuples 10129be0 lines 1360-1381, SwGenSwitch 101655d0, SwJumpTable 101662b0). Agent low's copy undoes it.
   - **Written `goto`** (`gotos.py`, `benchgoto.py`): 35 of the 50 texts with one fail, 47 of 362 without. In the benchmark 59 of 110 functions of 300 bytes and more have one; none of the 15 with a backward one is exact. See rc_passes 56.
   - **Operand order**: decided by symbol numbers (OptLeftWeightTree 100abf60, OptCmpHashVal 100aabb0). Upper limit for the reader: with every order forced right (`rcflip single`) none of the 49 benchmark functions that are not exact becomes
     exact, 3 lose rows. No rule for it now.
   - A round trip that is cut by a time limit stores "not exact" for the functions in work: never use the results of a cut run.
   Then the open list below, in the order of what the benchmark says costs most. Every item inverts a routine or a form many functions share.

## Open list

- **Owner's wish, 2026-12-25: a PDB as an optional input.** "Maybe leave open the possibility of giving a pdb along with the reverse compiler call to restore names as far as it is possible." Looked at in the code the same day: a part is there already. `pdbfull` reads a PDB; `rcdec` takes prototypes and locals from it (`pdbfull.get`, `devcalls.callees`) wherever a function has a record,
  so the hit rates of the game are measured WITH the records of its development build. `rcext.use(project, record)` runs the reader on another DLL with its own PDB (`PORTING.md`: eleven projects, an earlier version 44.8 % with and 42.6 % without the records). Missing: a plain way to hand over any exe with its PDB in one call; the line numbers
  (which instructions came from one source line) are not used for the cut into statements as far as looked at. Not checked: how many of the original names reach the finished text. To keep open: names, types and signatures come from one place each.

Refusals and structure
- Refusals left: carry of an addition 3, high product 3, type class 1 size 0 2, `prefetcht1` 2, single ones; "no such piece in the object" 8; a plain move
  between the two parity jumps (0x1428b3560, 0x1423822a0).
- Large functions: zero stored as an immediate against a register, cmov, vectors through the frame, a frame struct copied from memory (0x1416918b0),
  `MdmSetFramePointerRegs` 100929c0 (28 of 8,000 functions).
- A second judge for the search: lift our own compiled code with the same lifter and compare the lifted forms (try it on 10 functions first); changes at
  separate places tested in one text.
- Rules that overlap, keep one of each: `keep`/`rpast`, `meets`/`still`, `wide` of rckeep/`truth` of rcvar/`wide` of rclow, `van`/rcsub, `field`/`carry`/`rep`,
  `iv`/`indvar`/`idx`, `szo`/`squeezed`, `uword`+`word`/the 2-byte rule in `simp`, `ret1`/`retbyte`, `two`/`again`.

Families
- Exception functions: object that outlives a temporary (205 functions), member of a frame object under construction (about 90), form body, object without a
  name. Lost since: 0x1428a4f50.
- Loops: `pred` as an axis, store behind the loop, zero arm of two conditional values, "stretch over 20 bytes = separate statements" (0x140743a00); loops
  with a state change kept out of `rcloop.counted` / `rcread.pretest`; do-while with a guard (0x1401a1d50, 0x1402bdd50, 0x142767b00).
- External projects: the nine traced forms, placement new with an empty delete, 13 wrong and 14 missing entries of `data/variadic.json`, parity compares again.
- The function itself variadic (0x1426d98d0, 0x14211adc0); the 15 initializers with a `{function, 0}` pair (0x142b18f20 ..); atomic exchange (register of the
  16-bit count update, lock release); `rknown` for the family 0x1404f9190.
- Struct passed on by value (`ItfArgIsStructurePassedByValue`, 0x1403a6d40); `t = A ? E : 0; if (t)` (0x141d70df0, 0x1400ebb00); pairs of member function
  pointers (0x140b8cb90, 0x140ef19b0); dead struct read (0x142502540, 0x141b2c360).
- From the last merge: result variable of one byte with cmov (0x141b355a0); `mov ecx,1; movzx eax,cl` of an expanded bool helper (0x141720750); 2-byte frame cell
  = two 1-byte fields (0x140a93040, 0x140ebc080); copies of a parameter an expanded helper takes by value (0x1408c9cb0, 0x1424d4880); a kept condition
  `b = false; if (..) b = true; if (b)` (0x14111dea0, 0x1408b0690, 0x14127da30, 0x141c601d0, 0x141c68f80); expanded search loops with a result variable
  each (0x140d1f820 and three more); 0x140cb6ee0 needs three changes together; `sete al; test al,al` (0x14068f550, 0x1413a47c0, 0x142768000).

Not verified in the compiler's code
- Options `bsign`, `cmov1`, `mixw`, `cmp8`, part of `again`, alternatives `comma`, `held`; of the audit table (rc_passes 43) `exw exm exn inc swaps tags gs` and
  `wide` of rckeep.
- The 15-tuple preference window of the register allocator: `regalloc_sched.md` R1 and rc_passes 6.1 contradict each other.

Tools
- The compiler without `cl.exe` (section above): 70 % of the time of a whole run is `cl.exe`.
- The first differing decision of the register allocator as a guide for the search was never in effect: `rcreg.lines` needs source lines that the compiler runs of the search do not carry, so `rcread.focus` (RC_FOCUS=1) always
  gives None; the second hint of `rcsched.wants` works only with RC_SCHED=1 for the same reason. Give the runs source lines, then measure again (rc_passes 33.7).
- `rcreg.PNAME` is empty: the compiler's numbers of xmm registers (320 to 335 double, 336 and up float) have no name, so a difference of float registers never has a first decision (5 of 73 texts).
- Stage A printer: a conditional expression's temporary read once as `C ? A : B` (111 of 417 lists contain one), member of a frame object through a flagged
  address sum, struct copy through a temporary; then the 417 test functions again.
- `rcfix.truth` gives no list for 36 of the 137 misses although a known source exists; the cause was not looked for.
- Which of the compiler's decisions near misses need (`rcforce`, 106 functions): `LgoCanDeleteTup` about 9, `CleanSsaProveDef1Eq*` about 7, `OptTryNeg` 4,
  `LoMdGetOpeqPairs` 3, `CmpLeafs`/`SymCmpSym` 3 to 4, `NColDetermineCovered` 3, `ItfArgIsStructurePassedByValue` 2, others 2.

Compiler routines nobody has read yet (checked against `docs/compiler/rc_passes.md` on 2026-12-24: the late flow routines that stood here are read, sections 20.2 and 51.1, and `AddrModes`, section 18)
- (By coverage the list is much longer: `runs/low/unread.json`, 3,465 routines that run and are named nowhere in the notes; the largest per area stand in `runs/low/read/`.)
- Inliner (72 % of the misses measured on 2026-12-22 had an expanded call in the true source, rc_passes 21; read are `InlineInlinee`, `BuildArgMap`, `RewriteFormals`, part of `ActualsToFormals`): `ExamineInlinee`, `UseCallDst`,
  `CleanupInlinee`, `CanAvoidTempCopy`, `SubstituteReturnExpr`, `MoveBlkends`, `SubstituteActualAddresses`, `CreateOpInlineArg`, `MergeSymTab`, `ComputeAddressTaken` 1010be60, `InlCallGraphDecision` 1010af70,
  `FgConvertTailRecursionToLoop` 10189530.
- Allocator: `NColProcessCandidate`, `NColTryToImproveAllocation`, `NColMakePhysregAvail`, `NColCanRecalc`, `NColMdAddToPreferences` 10069010; `NColMdNoFoldBenefit` in part.
- Loops: `LgFixupTails` 10199f20, `LgMakeLandingPad` 10106400, `LgMakeSinkPad` 10106ab0.
- Frame: `ComputeLocalLiveness` 100d4540 (begun), `ComputeLiveOnDef` 100d3980, `align_base`, `StkAllocateTemp`.
- Others: `PpEliminateMoves` 10080b40, `GoptConvertConstant` 10192ca0, `GoptCanonicalize` 10110030 outside chains, `CgiMemcmpLoop` 1014f900, `RdrConstMemcmpIntrinsic` 101a9ad0, `LoFinalTryCallRetToJmp` 1016cba0,
  `MdmFlagUnsafeForStackPackParams` 10072750.

## Leftover functions, to rank what to read next (not to be solved one by one)

- Misses of g41d with the rows that differ: 0x140e8bda0 2, 0x14268ce10 2, 0x1400e1500 3, 0x1428b8290 3, 0x141ab6e80 5, 0x1409a3590 8, 0x141b6b030 8, 0x141bd8be0 9,
  0x141fc6eb0 9, 0x140fd25a0 12, 0x142625850 17, 0x142938200 18, 0x1417ea560 31.
- Misses of g41e: 0x141417380 1, 0x1401ccd50 3, 0x140258150 3, 0x14168e930 3, 0x141d82560 3, 0x14226d840 3, 0x1407fbd50 4, 0x141c0fcc0 4, 0x140fba2f0 5, 0x141a6e960 5 ..
- Large near misses: 0x141b2c360 3, 0x1424cca70 3, 0x141abde70 4, 0x140f1f460 5, 0x140b89530 5, 0x141b11d20 6, 0x1418986f0 12, 0x140217df0 17, 0x1428901d0 24.
- Families of near misses: place of `mov r,r` (0x1425f0ad0 ..), swapped index registers (0x1401c6f90 ..), "no such piece in the object" (0x14297e260 ..), 753 B x 13
  (0x14010af40 ..), 871 B x 12 (0x1408d1780 ..), 648 B x 13 (0x140942b60 ..), 194 B (0x140055b10 ..), and 366 B, 102 B, 82 B families that differ only in registers.
