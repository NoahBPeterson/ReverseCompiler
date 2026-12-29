# Status and next steps

Current state of the baseline compiler (**MSVC 2012 x64**, `cl 17.00.61030`, `compilers/msvc2012/`). Historical checkpoints and measurements live in git history.

## Forward model (`c2.dll` 17.00.61030)

The full forward chain (`BytesFromStream`, from the front-end IL stream at `RdrGetTuples` `10129be0` through modules 02–21 to finished machine bytes and unwind/exception tables at `SymbolEmission::CreateEHTables:leave`) is functionally complete.

Single-build verification (`rc prove BytesFromStream ... deep=1`):

| Test set | Exact | Total | Share | Notes |
|---|---:|---:|---:|---|
| Known functions (`t42c..f`) | 417 | 417 | 100.0% | 0 diffs, 0 failed |
| `ref_j2` (`j1.lst`) | 480 | 480 | 100.0% | 0 diffs, 0 failed |
| Extra files (`j2.lst`) | 1,428 | 1,428 | 100.0% | 0 diffs, 0 failed |
| Probes (C++ EH, SEH, inline, intrinsics, reader) | 193 | 193 | 100.0% | 0 diffs, 0 failed |
| Test program (`more1.lst`) | 2,574 | 2,574 | 100.0% | 0 diffs, 0 failed |
| Randomly generated (`t13.lst`, 512 files) | 21,129 | 21,130 | 99.995% | 0 diffs; 1 failure (`z14_398_9`) is a use-after-free bug in `c2.dll` itself |
| **Total** | **26,221** | **26,222** | **99.996%** | **100.0% on all non-corrupt functions** |

- **Code coverage across modules 02–21:** 95% read, 88% rebuilt by code size (of the 3,303 routines that run on the 417 known functions).
- **Single-branch probes (`BytesFromFront`):** 9,119 / 9,119 (100.0%).
- **Mutation testing:** 54 / 54 deliberate mistakes detected across all 48 model files.
- **Outside the `c2.dll` forward model:** Module 01 startup/table init (tables read from `c2.dll`), Module 21 `.asm` listing printing, Module 22 whole-file COFF/debug serialization, the C++ front end (`c1xx.dll`), and cold/unreached branches (e.g., `/arch:AVX`, `/Od`, `/GL`). See `docs/FORWARD.md`.

## Backward model (back-to-front, `t42c..f`, 417 functions)

Pass-by-pass inverses and chained backward pipelines verified against the forward model (`docs/BACKWARD.md`):

| Pass / chain (last to first) | Right | Of | Share | Notes |
|---|---:|---:|---:|---|
| Raw bytes → post-Encode `Mem` (`DecodeBack`) | 417 | 417 | 100.0% | `deep=1`, 0 diffs, 0 failed |
| `dop2_EncodeAndRelated` (`EncodeBack`) | 414 | 417 | 99.3% | 3 EH funclet diffs |
| `LoFinalRunAtEnd` (`LoFinalRunAtEndBack`) | 417 | 417 | 100.0% | 0 diffs |
| `Schedule` (`ScheduleBack`) | 399 | 414 | 96.4% | 15 stretches left |
| `dop2_PreEncode` (`PreEncodeBack`) | 393 | 417 | 94.2% | `MscClean` + `Schedule` + `LoFinalRunAtEnd` |
| Tail chain behind frame (`TailBehindFrameBack`, steps 4–7) | 357 | 417 | 85.6% | — |
| `dop2_CodegenUpdate` (`FrameBack`) | 417 | 417 | 100.0% | 0 diffs |
| Chained frame → bytes (`FrameToBytesBack`, steps 3–8) | 271 | 417 | 65.0% | Pass-inverse in memory (`t42c` 143/147, 0 failed) |
| Chained regalloc → bytes (`RegToBytesBack`, steps 2–8) | 261 | 417 | 62.6% | Pass-inverse in memory (`t42c` 139/147) |
| Chained post-lower → bytes (`PostLowerToBytesBack`, steps 1–8) | 261 | 417 | 62.6% | Pass-inverse in memory (`t42c` 139/147, 0 loss from `RegToBytesBack`) |
| Full 9-pass backend chain (`CodegenToBytesBack`, steps 0–8) | 216 | 417 | 51.8% | Pass-inverse in memory (`t42c` 127/147) |
| `dop2_GlobalRegAlloc` (`RegistersBack`) | 404 | 417 | 96.9% | `t42c` 147/147, `t42d` 137/137 |
| `Peeps` (`PeepsBack`) | 417 | 417 | 100.0% | 0 diffs |
| `dop2_PostLowerPreRegAllocGlobalOpts` (`PostLowerBack`) | 416 | 417 | 99.8% | 1 acyclic `0x577` diff |
| `dop2_Codegen` (`CodegenBack`) | 417 | 417 | 100.0% | 0 diffs |
| `ChainToLower` (`ChainToLowerBack`) | 386 | 417 | 92.6% | 0 failed |
| `GlobalOptimize` (`GlobalOptimizeBack`) | 255 | 417 | 61.2% | `t42c` 142/147 (96.6%), 0 failed |
| Recovered IR → C++ compiled byte-exact (`BackToC` + `cl`) | 227 | 423 | 53.7% | Control from true first list: 351/423 (408/417 print text) |
| Post-Encode → C++ compiled byte-exact (`FullBackToC` + `cl`) | 6 | 423 | 1.4% | 403/417 print text without exception |
| Raw x86-64 bytes → C++ compiled byte-exact (`BytesToCBack` + `cl`) | 0 | 423 | 0.0% | 396/417 print text without exception |

## Reverse reader

Current performance of the C# reverse compiler (`compilers/msvc2012/rc/`):

| Measure | Result |
|---|---|
| Whole reader with search (12 s/function, `g41a–e` 360 functions, `g41f–j` 84 functions above 900 B, 29 December) | **90.2%** of functions (±2.0%), **55.2%** of code bytes (±4.1%); 319 of 360 and 3 of 84 exact (320 was a counting error; of the 84 the 30 below 2,000 B were run again on 29 December: 1 exact, as before). The game's results use its debug file, see review 1 |
| Whole reader by size (< 32, 32–60, 60–120, 120–300, 300–900 B) | 79/80, 80/80, 78/80, 52/60, 30/60 (29 December) |
| First text, no search (8,000 random 24–900 B functions, seed 31) | **72.3%** exact |
| Validation samples (`v42c`, `v42d`, `v42e`; counts only) | 59/60, 48/60, 19/60 |
| Functions with exception tables (first text, seed 7) | 262 / 400 functions; 224 / 300 cleanup/catch pieces |
| External projects (11 open-source projects, 3,504 functions, first text) | 47.9% exact |

By powers-of-two byte band (`g41a–j`; `rc rcbench table --pow2`; above 4 KB (¹) first text only, at most 400 s, no search):

| Size band | Game functions (share) | Share of code bytes | Exact / tried (95% Wilson CI) | Median / Q1 instr agreement | Stop: no text / no compile / differs |
|---|---:|---:|---|---|---|
| `< 32 B` | 72,710 (26.6%) | 2.4% | 79 / 80 (98.8%, 93–100%) | 100.0% / 100.0% | 0 / 0 / 1 |
| `32–64 B` | 57,706 (21.1%) | 6.9% | 88 / 88 (100.0%, 96–100%) | 100.0% / 100.0% | 0 / 0 / 0 |
| `64–128 B` | 72,000 (26.4%) | 16.6% | 75 / 77 (97.4%, 91–99%) | 100.0% / 100.0% | 0 / 0 / 2 |
| `128–256 B` | 38,664 (14.2%) | 17.2% | 47 / 54 (87.0%, 76–94%) | 100.0% / 100.0% | 0 / 0 / 7 |
| `256–512 B` | 19,199 (7.0%) | 17.1% | 25 / 42 (59.5%, 44–73%) | 100.0% / 93.0% | 1 / 0 / 16 |
| `512–1K` | 8,469 (3.1%) | 15.1% | 5 / 29 (17.2%, 8–35%) | 82.9% / 54.0% | 0 / 0 / 24 |
| `1K–2K` | 2,954 (1.1%) | 10.3% | 1 / 21 (4.8%, 1–23%) | 83.4% / 61.1% | 0 / 1 / 19 |
| `2K–4K` | 1,015 (0.4%) | 7.0% | 0 / 18 (0.0%, 0–18%) | 56.1% / 20.0% | 0 / 0 / 18 |
| `4K–8K` ¹ | 279 (0.1%) | 3.8% | 0 / 14 (0.0%, 0–22%) | 12.7% / 0.0% | 2 / 1 / 11 |
| `8K–16K` ¹ | 112 (0.0%) | 3.0% | 2 / 11 (18.2%, 5–48%) | 0.0% / 0.0% | 4 / 0 / 5 |
| `16K–32K` ¹ | 8 (0.0%) | 0.4% | 0 / 8 (0.0%, 0–32%) | 78.1% / 77.9% (2 functions) | 6 / 0 / 2 |
| `> 32K` ¹ | 2 (0.0%) | 0.2% | 0 / 2 (0.0%, 0–66%) | — | 2 / 0 / 0 |

## Leading order of 29 December 2026: big functions, the whole way back, no targeted fixes

**Fixed step before every milestone commit (user, 29 December):** "let an agent make an adversarial review of the state so far at every milestone, so you don't miss stuff like that". One fresh agent, given the goal and the files but not the conclusions; its findings and what was done about them stand here.

The owner: "The goal is to get better solving rates on the big functions, focus on that, and prioritize gaps in the reverse compiler path. That will improve those numbers. Do not make any targeted fixes. Concentrate on finishing and completing the entire backwards path of the compiler."

Where big functions stand (random game functions, 29 December, build c193, not committed): first texts 400 to 2,000 bytes 94 of 788 exact (85 with the last push); full reader 900 to 2,000 bytes 1 of 30 (the same as on 28 December, 8 closer, 7 further).

`bin/rc levels` measures each stage of the way back on functions with known source: the compiler's own first list printed (A), its optimized list undone and printed (B), the bytes (C), and compares the compiler's lists of every text with the true ones. First results: the printer gives back the
first list itself in most big functions (12 of 19 the same list), but only few get the same bytes from it: variable numbers, alignment and what is known about callees are not in the list. Undoing the optimizer from the true list: 0 of 20 exact on `bullet`. Parked by this order: objects by value, more forms of exception states.

### Review 1 (29 December, 12:00 to 12:20; `runs/low/review1/report.md`)

One fresh agent, told to refute. Its findings, each checked before it was taken over:

| Finding | Checked | Done about it |
|---|---|---|
| 39 of the 94 exact functions of 400 to 2,000 B are copies of two templates; without copies 57 of 707 (8 %) instead of 12 %. Above 900 B nothing has moved | numbers repeated | one fixed set: the 177 different functions of 900 to 2,000 B, reported apart |
| The game's results use the game's debug file (own record, prototypes of callees). README and STATUS did not say so | right, `rcdec.cs`, `devcalls.cs` | switch `RC_NOPDB=1`. 800 functions of 400 to 2,000 B: 98 exact with the file, 98 without. 1,500 random functions of 24 to 900 bytes: 1,086 exact with it, 1,083 without. The compiler's flags per source file still come from it, not tested |
| The search refuses local repairs it knows: of 84 places a known step makes right, the whole function gets better in 19 and worse in 53 | numbers repeated | test `joint` |
| `decisions` cannot name a cause | right | ranking withdrawn |
| `needed` counts "does not compile alone" as needed (48 % of the pieces) | not repeated | no ranking from it until the groups are apart |
| "A is a ceiling" is wrong | right | corrected below |
| The second path (`Back*.cs`) adds nothing to a result yet; a step that does nothing passes its test in many functions | not repeated | baseline of "do nothing" to stand beside every row of BACKWARD.md |
| "More time does not help" rested on a wrong count of accepted steps; three functions tested with four times the time: no gain | not repeated | the count is withdrawn |

### Where big functions are lost (29 December, 12:00; `levels`, known game functions, copies of a template counted once)

Exact bytes when the way back starts at the compiler's own lists instead of the bytes:

| Size | From the true first list (A) | From the true optimized list (B) | From the bytes (C) |
|---|---:|---:|---:|
| 300 to 400 B | 14 of 16 | 8 of 15 | 6 of 16 |
| 400 to 700 B | 22 of 32 | 12 of 29 | 9 of 32 |
| 700 to 1,000 B | 7 of 17 | 4 of 12 | 0 of 18 |
| 1,000 B and more | 2 of 14 | 1 of 9 | 0 of 14 |

- Column A is ONE printing of the list without any search. It is not a ceiling (this was first written here and is wrong, review 1): the full reader solves 3 functions whose A text is wrong, and 15 with an exact A text stay open, so there the lifter or the search is at fault.
- 21 of the 34 misses of A have the same first list: something the list does not show decides. **Found: whether a variable has a name.** The compiler asks for it when it puts a known value in the place of a copy (`GoptCanCopyValue` 1010f280, `GoptCopyPropagation` 1005aca0), when it numbers places of memory for the alias test, and when it removes stores. A variable the source declares has a name. A parameter of an inlined function that is not replaced by its argument has none (`ActualsToFormals` 10060930, `ExamineInlinee` 100bb180), nor has a temporary of the front end (`do_allotemp` 10116630). Proof with the forward model: all 11 misses whose first lists are really equal become exact when every fact of the true list is copied; 8 of them need the name, 5 need only the name.
- The way back for it is `rc/rcname.cs` (rc_passes 81): the statements from the setting of such a variable to its last reading are written as an inline function with the variable as parameter. With the compiler's own names (switch `RC_name=1`) column A goes from 42 to **46 of 76** different functions, from 700 B on from 9 to **12 of 31**; none lost. From the true optimized list (column B) it changes nothing (33 of 94 before and after): these variables are gone there. **As a step of the reader's search it repairs 1 of the 226 wrong places no other step repairs, so it is no lever for the reader** and stays off.
- What the bytes depend on and the reader's text has wrong (`needed`, 52 different known functions, only the 581 corrections judged one by one; `ndpass.py`): **structs and their members 162 (36 functions)**, another expression 80 (30), lines only the source has 44 (23), the body of an inlined function 43 (23), an expression written again 36 (21), memory read again 40 (19) or only once 32 (15), loop form 22 (18), a variable of its own 31 (15), order of blocks 19 (14), `&&`, `||`, `?:` against branches 17 (11). No function lacks only one of them.
- Dropped as levers, one line each: numbers of the variables (89 exact texts stay exact with up to 21 unused variables and with other orders of declaration; the count matters in 7 of 66 open ones); all local repairs applied together (`joint`: 0 of 43 exact).
- The ranking of single optimizer decisions that stood here (joined code, redirected jumps) is **withdrawn**: over 190 branches the differences between wrong and exact texts are no larger than chance (review 1, `a21.py`).

### State of the reader (29 December, 14:00)

Big functions first. First texts of 800 random Fallout 4 functions of 400 to 2,000 bytes: 98 exact, 88 with the version pushed on 29 December, 07:10 (`fo4L`, `fo4M`; without repeated rows 94 and 85 of 788, without copies of templates about 57 of 707). Whole reader, 30 functions of 900 to 2,000 bytes: 1 exact, unchanged since 28 December.

First texts of 24 to 900 bytes, three samples per program, against the pushed version: 700 functions newly exact, 3 lost (bullet 0x1400c6cb0, mesa 0x14089bb60, game 0x142690f50).

| Program | Functions | Pushed | Now |
|---|---:|---:|---:|
| Fallout 4 | 4,500 | 72.9 % | 73.7 % |
| Ogre | 4,070 | 66.1 % | 71.6 % |
| Boost | 4,121 | 65.7 % | 69.0 % |
| Bullet | 4,308 | 58.5 % | 59.6 % |
| libfbxsdk | 4,442 | 53.5 % | 55.8 % |
| opengl32sw | 4,465 | 47.5 % | 50.9 % |

Whole reader on the benchmark (`g41a` to `g41e`): 319 of 360, the same functions as with the pushed version. One was missing at first: `Lift.ranked` (option `rko`) infers from the order of the lives that a register was given out of turn, and it was wrong there; the search can now take that inference back.

**Search depth is not what big functions lack.** At the texts the full search ended with (43 functions of 400 to 2,000 bytes, 310 wrong places) one known step repairs 84 places. For 77 of the others all pairs from the best 4 first steps were tried, only the rows of the place counting (`placedeep`): 6 become right, 14 nearer, 57 stay as they are. So the source has forms there the reader cannot write, and each function lacks several different ones.

## Plan: which gaps first (28 December 2026, evening)

Every number below was measured on 28 December. "Known functions" are the 414 with source, "programs" are 1,500 random functions each (Ogre and Bullet 1,000) of 24 to 900 bytes, first text without search.

First texts exact: Fallout 4 70.8 %, Boost 50.2 %, Ogre 48.6 %, libfbxsdk 46.7 %, Bullet 45.0 %, opengl32sw 40.6 %. The programs have fewer tiny functions; with the game's mix of sizes libfbxsdk is at 59.4 %, opengl32sw 48.2 %, Bullet 47.5 %, Ogre 42.9 %.

**Corrected on 29 December:** the 13 places per function first written here were a limit in the result file (`first` kept 14 pieces per function), not a measurement. Without the limit, open first texts have a median of 19 differing places at 400 to 700 bytes, 38 at 700 to 1,000 and 49 at 1,000 to 2,000, that is 40 to 44 per KB at every size. Some follow from an earlier one; how many is not measured. If places were independent, a function of 1.4 KB is exact half the time only at about 0.5 per KB. No single gap makes large functions exact; each step lowers the number of places. Progress is therefore counted in **wrong places per KB** beside the exact functions, always on the game and on the programs.

**Corrected at 21:00, after the full test.** The first ranking put the last passes first for all sizes. That holds only up to 500 bytes. In 38 known functions of 500 to 1,200 bytes, switching off PreEncode takes away 2 % of the wrong rows, FinalFlowOpts 4 % more, LateGlobalOptimize 2 % more (2,991 → 2,926; 2,802 → 2,680; 1,612 → 1,580; each pair on the same functions), and no text becomes exact. What is missing there are forms of the source. (The sentence that more time does not help stood here and is withdrawn: six functions of 968 to 1,612 bytes went from 724 to 609 differing rows with 48 instead of 12 seconds per start, none exact.)

| Order | Gap | What was measured | Routines |
|---|---|---|---|
| 1 | Forms of the source in front of the optimizer: a variable of its own or the expression written again, addresses with a variable of their own, inlined helpers | of 249 needed changes in known functions: expression written again 117, address with its own variable 59, variable kept 29, the same variable used again 28; 72 % of the failures contain inlined code, and the share grows with size | GoptLocalCopyPropagation 100623b0, OptFuncExpr 100a74b0, the inliner (chapter 04), the loop counters (chapter 11) |
| 2 | Branches and blocks | 28 % of the wrong places at 900 to 2,048 B, 32 % at 2 to 4 KB; `?:` against `if` 23 of the 249 changes | FgTryHeadMerge 100b4540, FgTryTailMerge 100b6d60, FgCompareMerge 100b4910, FgEarlyTailDup 1016b3f0 |
| 3 | Undo the last pass groups on the raw bytes | up to 500 B only: without these passes 42 % of the wrong rows are gone and 15 of 42 functions become exact (upper bound) | dop2_PreEncode 10092050, dop2_FinalFlowOpts 100486d0, LateGlobalOptimize 1007bac0 |
| 4 | Stack frame, values kept in memory | 15 % and 18 % of the places | dop2_CodegenUpdate 10092120 |
| 5 | Objects with destructors, `try` in other programs | the main causes were fixed addresses of the game (see below); left: body and copy of the destructor, value set in an expanded body, object without a name | RgnMdPadStateChange 10118d70, RdrFunction 1014a5a0 |

**Other programs: three causes found and removed (28 December, evening).** The reader knew `throw`, the security cookie with its test, and the stack probe only by their addresses in the game. They are now found in every program (`rc_passes.md` section 78). First texts, the same functions before and after, pieces of exception functions left out:

| Program | Functions | Exact before | Exact now | Lost |
|---|---:|---:|---:|---:|
| Boost | 1,372 | 54.8 % | 57.4 % | 0 |
| Ogre | 913 | 53.2 % | 57.7 % | 0 |
| libfbxsdk | 1,474 | 47.2 % | 47.9 % | 0 |
| Bullet | 957 | 46.6 % | 47.8 % | 0 |
| opengl32sw | 1,489 | 40.9 % | 42.3 % | 0 |
| Fallout 4 | 1,500 | 70.8 % | 70.8 % | 0 |

Part of the gain (34 functions) is the first rule of the kind below: two shifts that did not become one (`rc_passes.md` 78.5).

**Where the open large functions go wrong.** In 52 known functions of 400 bytes and more that stay open after the search, 215 of 332 wrong places hold other instructions, 90 only other registers, 17 the stack frame, 10 the order. What is missing is mostly visible in the bytes, so it can be ranked by frequency on every program without known sources. Seen so far: `abs` on 8 bytes, `switch` as a bit test, conditional moves written as `if`, 64-bit work written as 32-bit, stores into objects whose extent is too small, constants in a register against immediates. Each gets a probe, the routine that decides, and a rule in the lifter.


**Missing source forms, first round (28 December, night; `rc_passes.md` 78.6 to 78.15).** The differences were sorted by instruction pairs over all programs, each frequent pair was led back to its routine in the compiler, and the source form behind it was added to the reader. Exact first texts without search, the same functions before and after:

| Set | Functions | Before | Now | Lost |
|---|---:|---:|---:|---:|
| Ogre | 1,366 | 787 (57.6 %) | 893 (65.4 %) | 0 |
| Bullet | 1,434 | 703 (49.0 %) | 806 (56.2 %) | 0 |
| opengl32sw | 1,489 | 630 (42.3 %) | 686 (46.1 %) | 0 |
| Boost | 1,372 | 787 (57.4 %) | 821 (59.8 %) | 0 |
| libfbxsdk | 1,474 | 706 (47.9 %) | 736 (49.9 %) | 0 |
| Fallout 4, 24 to 900 bytes | 1,500 | 1,062 (70.8 %) | 1,071 (71.4 %) | 0 |
| Fallout 4, 400 to 2,000 bytes, set used for the search of causes | 400 | 18 (4.5 %) | 36 (9.0 %) | 0 |
| Fallout 4, 400 to 2,000 bytes, set not looked at for the first rules | 400 | 35 (8.8 %) | 52 (13.0 %) | 0 |

What brought most: loops and objects of expanded containers (Ogre, Bullet), shared ends of arms written in each arm and start values of both arms (large game functions). The six samples are the ones the causes were found on.

The check on functions nobody had looked at (random, seed 83, 24 to 900 bytes, same functions before and after):

| Set | Functions | Before | Now | Lost |
|---|---:|---:|---:|---:|
| Ogre | 1,349 | 797 (59.1 %) | 884 (65.5 %) | 0 |
| Bullet | 1,434 | 693 (48.3 %) | 784 (54.7 %) | 0 |
| opengl32sw | 1,487 | 657 (44.2 %) | 701 (47.1 %) | 0 |
| Boost | 1,385 | 795 (57.4 %) | 832 (60.1 %) | 0 |
| libfbxsdk | 1,484 | 715 (48.2 %) | 742 (50.0 %) | 0 |
| Fallout 4 | 1,500 | 1,114 (74.3 %) | 1,129 (75.3 %) | 0 |

This check found two faults first (8 functions lost), both repaired: a rule about `T()` handed over on the stack did not ask whether another value explains the register, and the parser all text steps share lost a closing bracket behind `{ B16 v;` (78.15).

**Missing source forms, second round (29 December, night; `rc_passes.md` 78.16, 78.17 and 79).** Exact first texts without search on three random samples of 1,500 functions per program (seeds 77, 83, 91; 24 to 900 bytes, pieces of exception functions counted as functions):

| Set | Functions | Before | Now | Lost |
|---|---:|---:|---:|---:|
| Boost | 4,500 | 2,598 (57.7 %) | 2,930 (65.1 %) | 0 |
| Bullet | 4,500 | 2,486 (55.2 %) | 2,627 (58.4 %) | 2 |
| libfbxsdk | 4,500 | 2,247 (49.9 %) | 2,386 (53.0 %) | 2 |
| Ogre | 4,500 | 2,867 (63.7 %) | 2,958 (65.7 %) | 0 |
| opengl32sw | 4,500 | 2,081 (46.2 %) | 2,123 (47.2 %) | 0 |
| Fallout 4 | 4,500 | 3,269 (72.6 %) | 3,281 (72.9 %) | 1 |
| together | 27,000 | 15,548 (57.6 %) | 16,305 (60.4 %) | 5 |

What was added: objects with virtual destructors and pointer conversions between classes, the scheduler asked backwards inside the reader (77.1), copied ends (`FgCodeMotion` 10048d90), values set several times by copies (`NColSpillGlobreg` 10186460), widened values with two readers, the order of argument set-up in functions the scheduler leaves alone, objects of empty classes, parameters of a class type, declarations of the C runtime, library code optimized for size (`GetSegmentAlign` 1011cbf0, `PpSsaMovZero` 10076230), arguments the called function ignores.

- **Whole reader:** of 120 random misses of the first text (24 to 900 bytes, all programs) the search solves 55 (50 before tonight's later rules, measured without the size mode). Benchmark `g41a–e`: 320 of 360 exact (79, 80, 79, 52, 30), 318 before.
- **Lost:** `bullet` 0x1400c5830 and 0x14013def0, `libfbxsdk` 0x14029aec0 (typing rule `sx4`), 0x1403d48a0 (argument count behind a jump to an import), Fallout 4 0x14078f150 (the text is nearer to a source, two registers are exchanged). Each is exact with the rule switched off, and the search tries that.
- **One line each, not followed:** `std::find` that returns an iterator (ogre 0x14054b4e0, 0x140384c40, 0x14047da40); two stores of 0 into argument places (ogre 0x1404be500 and four more); fbx 0x14003bc20; `and eax, 0xfffff000; or eax, 0x20` in 15 functions of one family in opengl32sw (0x140d06480), which no plain expression gives.

Not measured: how many wrong places are only consequences of an earlier one; the 84 functions above 900 bytes and the two samples of 400 to 2,000 bytes with the rules of the second round.

## Large functions (28 December, being worked on)

110 known functions of 300 bytes and more, whole reader with 12 seconds of search (`rc oneall`):

| Size | Exact / tried | First text exact |
|---|---:|---:|
| 300–500 B | 24 / 43 | 3 |
| 500–900 B | 14 / 46 | 1 |
| above 900 B | 0 / 21 | 0 |
| together | 38 / 110 | 4 |

- **The late passes asked backwards** (`rc_passes.md` section 77): from the bytes and our own text's list in front of the register allocator, the scheduler can be undone in 159 of 202 stretches of code without a jump, and 15 of 59 functions become exact from facts about registers alone. The search over texts solves 51 of the same 60, so these answers are not used by the reader yet.
- **A search steered by the true list** (`rc oracle`, a test only: it needs the known source) reaches the true list in 1 of 44 large functions, so kinds of steps are missing. New steps for copies and addresses (`rcvars`) bring the list closer in 27 functions, 8 get worse; exact 2 instead of 1.
- **The same steps in the real reader** (`RC_VARS=1`): 46 open functions, exact 1 before and after, rows 1,022 before, 1,027 after. No gain, so they are off. The same goes for a cost that also counts widths and decisions (`RC_WIDTH`, `RC_DECIDE`).

## Repository layout

- `compilers/msvc2012/` — self-contained baseline for Visual C++ 2012 x64 (`model/`, `rc/`, `scripts/`, `docs/`, `data/`).
- `src/` — shared C# entry point (`Main.cs`, `Commands.cs`, `rc.csproj`), `base/` runtime library, and `test/` reference tests.
- `docs/` — project-wide documentation; `data/` — target-binary samples and game-specific tables.
- `rc/`, `scripts/` — frozen Python reference used by `src/test/`.

## Next steps

1. **Backward path (`docs/BACKWARD.md`):** Measure every C++-emitting step by compiling with real `cl` and comparing bytes (`rc backproof`), and close gaps from least-implemented to most-implemented: `BytesToCBack` (0/423 compiled byte-exact), `FullBackToC` (6/423), `BackToC` (227/423), `CodegenToBytesBack` (51.8% pass-inverse), `GlobalOptimizeBack` (61.2%), `RegToBytesBack`/`PostLowerToBytesBack` (62.6%), `FrameToBytesBack` (65.0%), and `TailBehindFrameBack` (85.6%).
2. **Additional compiler versions:** Add new compiler baselines alongside `compilers/msvc2012/` under `compilers/<version>/`.
3. **Unreached forward branches:** Model any refused branch in `compilers/msvc2012/model/` when a real function hits it (never silently skip).
