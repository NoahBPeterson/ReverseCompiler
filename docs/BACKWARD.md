# The way back, pass by pass

Every pass of the compiler, from the last to the first, gets a backward step verified directly against the proven forward model (`compilers/msvc2012/model/`). No single-function hacks: coverage of the full backward chain is the metric.

The forward model is complete (`docs/FORWARD.md`), so the backward path is ready to build out on top of it (`compilers/msvc2012/model/Back.cs`).

## Two tracks (audit of 29 December 2026)

There are two separate ways back, and only the second one turns raw bytes into C++ today:

1. **Pass inverses in memory** (`model/Back*.cs`, the table below). They run inside a copy of the compiler's memory that still holds its own symbols, types, frame and flow graph. That makes them tests of single passes. From raw bytes alone they give 0 of 423 functions, from the compiler's memory behind the encoder 6 of 423. The reader does not call them. Their percentages are not progress of the reverse compiler. Next needed there: symbols, frame and flow graph from the bytes (`BackDecode.cs` gives every outside address the same symbol).
2. **The reader** (`rc/`), which asks the forward models backwards: it compiles its own C++, takes the compiler's list for it and asks the model of a pass why the pass decided otherwise than the bytes show. Done for the scheduler (`model/ScheduleWhy.cs`, `rc/rcback.cs`) and the register allocator (`model/ColorWhy.cs`, `rc/rcobjs.cs`). All rates of the reverse compiler are measured here.

The next passes to be asked this way are the ones where large functions are lost: the optimizer (values read again or kept, copies, structs) and the inliner (variables without a name).

## What a backward step is

A pass `P` turns a list `A` into a list `B`. Its backward step takes `B`, produces a candidate list `A'` such that `P(A') = B`, and records what remains open (information `P` destroyed). The forward model of `P` decides whether `A'` is right. Three cases:

1. **Fixed point:** `P` leaves its own output unchanged (`A' = B`). Nothing to undo.
2. **Exact inverse:** `P` emits a form nothing else produces (e.g., a tail-call jump, `bt` for `test`, `rep ret`), which maps directly back.
3. **Open choices:** `P` made a decision from information no longer in `B` (variable numbers, operand order, coalesced copies). The backward step emits constraints that earlier passes must satisfy.

## Pass inverses in memory (track 1)

Measured on `t42c..f` (417 functions: `t42c` = 147, `t42d` = 137, `t42e` = 109, `t42f` = 24), either with `PV_TWICE=1 rc prove PASS` (fixed-point baseline) or the corresponding `*Back` pass in `compilers/msvc2012/model/Back.cs` / `BackFrame.cs`:

| Pass (last to first) | Result on `t42c..f` | Status / what is missing |
|---|---|---|
| Raw bytes → post-Encode `Mem` (`Encode` `100c0a30`) | **417 / 417 (100.0%)** (`DecodeBack`, `deep=1`) | Complete in `BackDecode.cs`: decodes raw x86-64 bytes via Capstone into fresh `Mem` tuples and re-encodes byte-for-byte identically via `EncodeFunction.bytes` (including dynamic opcode-table search fallback) |
| `dop2_EncodeAndRelated` (`1011b150`) | **414 / 417 (99.3%)** (`EncodeBack`) | Reverses branch shortening, label/hot-patch/int3 padding, `EncCondCodes`, and `SymSetOffsets` (3 EH funclet diffs left) |
| `LoFinalRunAtEnd` (`100e0760`) | **417 / 417 (100.0%)** (`LoFinalRunAtEndBack`) | Reverses tail-call `jmp`, `bt`/`btr`/`bts`/`btc`, `rep ret`, `cdqe`/`cwde`, `0x161`, and widened short `mov` (`0x160`/`0x162`) |
| `Schedule` (`100bf7e0`) | **399 / 414 (96.4%)** (`ScheduleBack`) | 15 stretches remaining (iterative `SchmdBreakDep` unbreaking + tie-break search implemented) |
| `MscClean` (`1013fa90`) | **417 / 417 (100.0%)** fixed point | `MscCleanBack` handles post-`Schedule` order interactions |
| `dop2_PreEncode` (`MscClean` + `Schedule` + `LoFinalRunAtEnd`) | **393 / 417 (94.2%)** (`PreEncodeBack`) | 15 `ScheduleBack` stretches + 9 `MscClean` cross-stretch/tie-break cases |
| `dop2_FinalFlowOpts` (`100486d0`) | **415 / 417 (99.5%)** fixed point | 2 label-coalescing cases |
| `TailFromFlow` (steps 6–7) | **387 / 417 (92.8%)** (`TailFromFlowBack`) | `LoFinalRunAtEndBack` + `ScheduleBack` + `MscCleanBack` |
| `LateGlobalOptimize` (`1007bac0`) | 391 / 417 (3 failed) fixed point | 23 that move + 3 failures |
| `LoFinalLower` (`100b00b0`) | 415 / 417 fixed point | — |
| `dop2_PostCodegenFlowOpts` (`10091c10`) | 417 / 417 fixed point | — |
| Tail chain behind frame (`TailBehindFrame`, steps 4–7) | **357 / 417 (85.6%)** (`TailBehindFrameBack`) | Adds `MdmOptimizePrologBack` + `LateGlobalOptimizeBack` (`LgoTrackZero.zeroed`); 32 non-`TailFromFlow` diffs left |
| `dop2_CodegenUpdate` (`10092120`, frame/prologue/epilogue) | **417 / 417 (100.0%)** (`FrameBack`, `FrameFromResult`) | Complete in `BackFrame.cs` |
| Chained frame + tail + encode (`FrameToBytesBack`, steps 3–8 → bytes, pass-inverse in memory) | **271 / 417 (65.0%)** (`deep=1`, `t42c`: **143 / 147 = 97.3%**, 0 failed) | In `BackChain.cs`: checks `forward(back(B)) = B` in memory still holding original symbols (pass-inverse, not from raw bytes alone); chains `EncodeBack` → `TailBehindFrameBack` → epilogue/prologue normalization → `FrameBack` |
| Chained regalloc + frame + tail + encode (`RegToBytesBack`, steps 2–8 → bytes, pass-inverse in memory) | **261 / 417 (62.6%)** (`deep=1`, `t42c`: **139 / 147 = 94.6%**) | In `BackChain.cs`: adds `RegistersBack` (with empty exit-block restoration before `FgEarlyTailDup`) |
| Chained post-lower through encode (`PostLowerToBytesBack`, steps 1–8 → bytes, pass-inverse in memory) | **261 / 417 (62.6%)** (`deep=1`, `t42c`: **139 / 147 = 94.6%**) | In `BackChain.cs`: adds `PeepsBack` (0 loss from `RegToBytesBack` across all 417 functions) |
| Full 9-pass backend chain (`CodegenToBytesBack`, steps 0–8 → bytes, pass-inverse in memory) | **216 / 417 (51.8%)** (`deep=1`, `t42c`: **127 / 147 = 86.4%**) | In `BackChain.cs`: chains `EncodeBack` → `TailBehindFrameBack` → `FrameBack` → `RegistersBack` → `PeepsBack` → `CodegenBack`; re-binds undefined `cls == 3/4` parameter-register temps back to `cls == 5` formal parameters in `undoAll` |
| `dop2_GlobalRegAlloc` (`1016a620`) | **404 / 417 (96.9%)** (`RegistersBack`, `RegistersFromResult`) | In `BackReg.cs` (`t42c` 147/147, `t42d` 137/137, `t42e` 103/109, `t42f` 17/24; 0 failures; 13 spill/split-lifetime diffs left) |
| `Peeps` (`100805c0`) | **417 / 417 (100.0%)** (`PeepsBack`) | Complete in `BackPeeps.cs` (`Peeps.compare` `TEST`+`MOV`, dead `MOV`, `Peeps.stores` `PpLocalCSE`) |
| `dop2_PostLowerPreRegAllocGlobalOpts` (`10081d70`) | **416 / 417 (99.8%)** (`PostLowerBack`) | 1 diff (`0x141d70df0`: removed acyclic `0x577` scope-entry kill) |
| `dop2_Codegen` (`100971a0`, lowering) | **417 / 417 (100.0%)** (`CodegenBack`, `LowerBack`, `FormalParamsBack`) | Complete in `BackLower.cs`: lifts machine ops to IR (`COPY`, `ADD`, `SUB`, `MUL`, `SHL`, `SHR`, `AND`, `OR`, `XOR`, `NOT`, `NEG`, `CONVERT`, `COMPARE`+`BRANCH` int/float, `GOTO`, `BT`, `RETURN`, `CALL`+`ARG`), strips `FLAGS`, TLS loads, switch jump tables, `0x595`/`0x597` pragmas, and formal-param prologue copies |
| `ListBeforeRegisters` (steps 0–1 chained: `Codegen` + `PostLower`) | **414 / 417 (99.3%)** (`BeforeRegistersBack`) | 3 diffs (`0x141d70df0`, `0x141a3e470`, `0x142973980`) |
| `ChainToLower` (`100de7e0`, pre-lower opts) | **386 / 417 (92.6%)** (`ChainToLowerBack`) | In `BackGlobal.cs` (reverses volatile `COPYV` + signed `Mul2Shift.divide`); 31 diffs left (mostly `SizeOpt` `COPY`/`AND` temp splits and `FgDoEarlyLateFlowOptsOnce` labels) |
| `ChainToAlias` (`1009a970`, post-opt `Expr` + bit assigns) | **414 / 417 (99.3%)** fixed point | 3 diffs (`0x1407d1400`, `0x14214bce0`, `0x14281e610`) |
| `GlobalOptimize` (`1009c270`) | **255 / 417 (61.2%)** (`GlobalOptimizeBack`, `t42c`: **142 / 147 = 96.6%**, 0 failed) | In `BackGlobal.cs`: reverses `BtOpt` "base with free bits" + CFG-aware `(block, dirty)` cross-block un-sharing of single-def pure ops, non-volatile `0x510` load multi-temps, and multi-def identical-expression CSE multi-temps (`163/417` → `255/417`, 0 failed); remaining diffs are loop/strength-reduced expressions, folded constants, and store-separated reloads |
| Recovered IR → C++ compiled byte-exact (`BackToC` + `cl`) | **227 / 423 (53.7%)** compiled byte-exact (control from true first list: 351 / 423; 408 / 417 print text) | In `BackToC.cs`: converts `GlobalOptimizeBack` `Mem` state into `rcil.Fun` and emits C++ via `rcil2c.Printer`, verified by compiling with real `cl` and comparing bytes (`rc backproof`) |
| Post-Encode → C++ compiled byte-exact (`FullBackToC` + `cl`) | **6 / 423 (1.4%)** compiled byte-exact (403 / 417 print text) | In `BackToC.cs`: chains `BackChain.undoAll` (steps 8..0) → `ChainToLowerBack` → `GlobalOptimizeBack` → `normalizeForC` → `BackToC.emit`; most printed functions do not yet compile to matching bytes |
| Raw x86-64 bytes → C++ compiled byte-exact (`BytesToCBack` + `cl`) | **0 / 423 (0.0%)** compiled byte-exact (396 / 417 print text) | In `BackToC.cs`: wipes the tuple list and rebuilds from raw bytes via `DecodeBack.fromBytes` → backward passes → `normalizeForC` → `BackToC.emit`; prints C++ text without exception but does not yet compile to matching bytes |
| Inliner, variables without a name (`ActualsToFormals` `10060930`) | known functions of 300 B and more, exact from the true first list: 56 → **60 of 94** | `rc/rcname.cs`, only with the compiler's own names; from the raw bytes not decided yet (`rc_passes.md` 81) |

**How much a row proves (review of 29 December 2026).** These tests ask whether the pass, run forwards on what the backward step returned, gives the same list again. A step that changes nothing passes wherever the pass finds nothing to do. Measured for a step that does nothing, on `t42c` (147 functions): `Peeps` 140, `MscClean` 147; on all 417 `GlobalOptimize` 163. The gain of a step is its number minus that one. For the other rows the number of a step that does nothing is not measured.

## Layer by layer from the bytes (31 December 2026, the owner's method)

Each layer of the forward model, from the last to the first; every decision path of its routines (notes `runs/low/read2/chNN.md`) gets a verdict: **reversed** (where in the reader), **not reversed**, or **no trace** (the bytes leave no choice of the source open). No counting of single functions.

| Layer | Path (routine) | Verdict | Where / what is missing |
|---|---|---|---|
| 21 encoding | switch to a jump table: values, gaps to the default or 0, byte tables in order of first appearance (FgLowerSwitches 1011b380, SwMdLowerJumpTable) | reversed | `rc/rcfn.cs` 394 (tables behind the code), `rc/rcdec.cs` 574 (bound check belongs to the switch) |
| 21 encoding | `int 3` behind a call that never returns (MdmEnsureNotIllegalEnd 101046e0) | reversed | `rc/rcfn.cs` 39-50 (calls that never return: declared or known from a compiled body) |
| 21 encoding | two-byte nop in front of a function (MdmEnsureFuncHotPatchable 1011a7f0) | no trace | follows from the first instruction |
| 21 encoding | short or long jumps, padding to 16 of marked loop heads, table padding (MdPrepAdjustBranchLength 100c0780, EncLengthenBranches 1011b560, AlignmentWins 101965f0) | no trace | a padded label marks a loop head at speed; the reader finds loops by their back edges |
| 21 encoding | `rep ret` (branch predictor) | reversed | `rc/rcfn.cs` 137 |
| 21 encoding | instruction forms, displacement and immediate sizes, REX, AVX (Encode 100c0a30, get_mod 100c3c80, immed 100c36d0) | no trace | decoding gives the one instruction |
| 21 encoding | pseudo opcodes made real, prolog mark (UWCleanup 10113bb0, UWExtendProlog 10114d30) | no trace | |
| 20 scheduler | is the function scheduled: not with C++ or structured exception handling (Schedule 100bf7e0, ch20 20.1 step 15) | reversed | the reader writes the objects with destructors and the `try` that set the flags (`rc/rcobj*`) |
| 20 scheduler | where a stretch ends; saves and restores mixed into the first block and the epilogue (20.3, 20.4, 20.7) | no trace | follows from the code and the frame |
| 20 scheduler | which of two independent instructions goes first: priorities, then the order of the list at a tie (20.14, 20.18, 20.21, 20.22) | partly reversed | no unique inverse: only at ties the source's list order shows. The reader asks the scheduler's model backwards (`model/ScheduleWhy.cs`, `rc/rcback.cs`) and moves statements per place (`rc/rcsched.cs`); a calculation inside one statement cannot be moved this way (101.31) |
| 20 scheduler | a pointer step and its use change places; `lea` folded into the address behind it (20.16, 20.23) | partly reversed | `rc/rcsched.cs` / ScheduleWhy (not checked path by path) |
| 20 MscClean | a move whose register already holds the value is removed; a source replaced by a register with the same value; zero moves, loaded constants (MscClean 1013fa90, MdmOptimizeRedundantMoveZero 10140f50, 20.30-20.34) | no trace | depends only on its input: the way back must give the list in front of it; the compiler repeats it on the reader's text (in memory: MscCleanBack 417 of 417) |
| 20 LoFinalRunAtEnd | shorter forms: 4-byte `mov` of a constant or of a zero-extended register, `movzx` for 1- and 2-byte moves, `cdqe`/`cwde`, `xorps` for 0.0, same-register moves removed (LoFinalRunAtEnd 100e0760, 20.40) | no trace | decoding and the lifter read every form back (in memory: LoFinalRunAtEndBack 417 of 417) |
| 20 LoFinalRunAtEnd | a last call becomes a jump (LoFinalTryCallRetToJmp 1016cba0, LoCheckCallRetToJmp 1016cfe0: not when a local frame object is in the call's alias sets) | partly reversed | the reader writes call and return; whether an object's block ends in front of the call is the step kind "close" (101.30), offered in the search, not derived |

## Layer A pass by pass: the printer as the inverse of the front part (31 December 2026)

Measured on 630 big known functions (true first list printed, compiled, bytes compared): 285 exact. What each pass in front of the optimizer decides, and how far the printer inverts it:

| Pass (routine) | What it decides | Inverse in the printer | Missing |
|---|---|---|---|
| Reader, flow (RdrGetTuples 10129be0, 02.4; forms in ch02 Q1/Q2) | labels and jumps of `if`, `while`, `do`, `for`, `switch`, `&&`, `?:` | three global forms (blocks, loops, flat); the form chosen by the printer's own compiled list: 289 instead of 285 (measurement option); inverse per construct: agent at work | a choice per loop / `if`; `if (a) if (b)` against `a && b`; `while (1)` against `for (;;)`; arms the other way round; chains of ends (`L: goto L`). 58 of the misses have label/jump differences |
| Reader, member access (RdrOpField 100b86e0, RdrSetUnionAccess 100b8920, 02.3.8) | the union mark of each access | rule 102.1: `v.m` marked, `at0(v).m` unmarked, from the true list's marks (front end's part from probes) | marks on memory leaves behind calculated addresses; a form without an inlined helper |
| Inliner and the front end's temporaries (ActualsToFormals 10060930, 04.24; ExamineInlinee 100bb180, 04.22; InlineInlinee 100ba7b0) | which parameters and results become nameless locals, which arguments are copied | nameless variables (rcname), helpers per bound parameter (rcil2c `outlined`); rule 102.3 (option, off) | **completeness: our first lists hold 75 % of the source's nameless locals** (574 of the 630: 31,839 of 42,524; object copies 1,341 of 1,487). **The reader from the bytes: 54 % of the nameless locals, 2 % of the object copies** (starting texts of 207 big functions: 7,283 of 13,439; 10 of 619); worst for object temporaries that are only address-used (165 of 490 on 35 functions with missing object copies) and copies of variables |
| Alias sets of calls (ItfBuildCallInterf 100d0d40, 05.7.14) | known callees: what escapes, what a call touches | none: every callee is extern | rule 102.2 (3 of 40 equal-list misses explained) |
| Scopes (ItfRepairScopes 10099610, ItfRemoveScopes 100cc6d0, 05.3) | which locals live in inner blocks; 0x577 marks for address-taken objects over 16 bytes | rule 102.4: blocks nest as the front end's scopes (285 to 287) | scopes whose used lines cross others |
| Symbol numbers (SymGarbageCollection 10090610, 12.10 step 3) | order of commutative operands at a tie | none | numbers follow our text's order of declarations and helpers |

## Order of work: two levels (since 30 December 2026)

One search over C++ texts that is judged by the finished code does not get far with big functions: one wrong decision moves registers everywhere, so nobody sees which step was right. The way back is therefore cut where the register allocator begins, and each half is solved and checked where its decisions are made.

**Level 1, structure.** Which calculations, loads, stores, compares and jumps does the list in front of the allocator hold? Told from the bytes by the values each instruction calculates (`rc/rcrun.values.cs`), never by registers. Several texts are kept; of two with the same values the one with fewer changes wins.

**Level 2, hidden properties.** The type class of a variable, which values are one variable, the order of statements in front of the scheduler, copies that are joined, the block a variable lives in: the optimizer leaves no trace of them, only registers, order and frame show them. They are solved together in memory, on the compiler's own list
for our text: allocator (NColor 10066390), frame (StackPack::colorElemental 10052ec0, MdmCalculateFrameInfo 1006c4c0), scheduler (Schedule 100bf7e0).

- The run of the model names the first wrong decision and what decided it. Only changes that turn this decision are tried, then the next one, with a step back when they contradict.
- Only changes C++ can express: each has a name, an action on the list and a step on the text. It counts only when the compiled text really has it.
- When no change gives the registers, level 1 gets the value and the reason back.

**The first link.** The true first list holds everything the back end gets, so C++ printed from it has to give the same bytes always. On 31 December it does for 276 of 631 look functions above 900 bytes, without a search (`rc levels`, layer A; the known source counts when its bytes are the program's, see `scripts/levels.cs`). In 143 of the misses the two lists differ: a nameless value written as a variable (64), the order of the parts of a sum (50), a jump of the front end's own (15), a value stored and tested in one expression (10), the unused result of `new` (10). In 76 the lists are equal and the code is not: 43 of them part because of the numbers the variables get.

The three links on the 149 functions of the first set whose forms the printer has: from the true first list 149 exact, from the true optimized list 23, from the bytes 8, all without a search. The optimizer undone (`rc/rcun.cs`) is therefore the weakest link.

First evidence (`rc colorcause`, from the bytes alone, 38 look texts of 900 to 2,000 bytes without a wrong decision in level 1, run after the solver was corrected on 30 December): one hidden change brings the registers nearer in 9 of them and solves none. An earlier count (6 of 52 solved by one change) was made with a solver that asked for the wrong registers and is void. Level 2 as a whole made 4 of 62 further look functions exact for the first time (and one that was exact before), three of them through the stack frame.

The pass inverses in the table above stay as tests of single passes.
