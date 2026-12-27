# The forward path: what is still missing

Owner's order, 2026-12-26: "please fully finish the forward path first. No shortcuts . It is pointless to start the backwards path if the forwards path is not fully modeled".

"Finished" means: from the stream the front end hands to the back end (c2.dll) to the finished bytes, exception data included, every branch is read, modelled in `src/model/` and right against the running compiler (`rc prove`), and no model refuses
anything that code built with the usual switches reaches. A branch no sample reaches gets a probe; when no probe reaches it, it is modelled from the code and marked "never seen".

Counted on 2026-12-27 (`BytesFromStream deep=1`, one single build from the front end's IL stream to finished bytes and unwind/exception tables): known functions 417 of 417 (100.0 %), `ref_j2` (`j1.lst`) 480 of 480 (100.0 %), `j2.lst` 1,428 of 1,428 (100.0 %), exception/SEH/inline/intrinsic/reader probes (`eh/*`, `in/*`, `it/*`, `rd/*`) 193 of 193 (100.0 %), `more1` 2,574 of 2,574 (100.0 %, 0 failed), `t13` 21,129 of 21,130 (99.995 %, 0 diffs, only the 1 pre-existing `BytesFromFront` crash on `z14_398_9`); total 26,221 of 26,222 (99.996 %). Section D deliberate mistakes closed (54/54 detected across 48 model files, `runs/low/codexQ/README.md`).
Counted on 2026-12-26, 17:35: 417 of 417, `ref_j2` 480 of 480, `more1` 2,573 of 2,573, `j2` 1,428 of 1,428, exception probes all right, t13 20,772 of 21,130 (what is left is `/arch:AVX`; the twelve others are corrected); 1,604 of 3,303 routines proven.
Earlier, 14:12: 417 known functions 416 right, 1 refused, 0 wrong; `ref_j2` 476 of 480; `more1` 2,543 of 2,573; `j2` 1,417 of 1,428; functions with exceptions 26 of 26; 1,494 of 3,303 routines proven. Of the 33 refused ones in more1 and j2, 30 are loops that may be vectorized (09 B). At 10:25 the same sets had 394, 2,369 and 1,268 right.
Routines of chapters 02 to 21 that run for the 417: 3,303; proven 1,408 (57 % by bytes), read 1,240 (31 %), 655 less than read.

## Checkpoint: the forward model is done

Owner's order, 2026-12-26, 17:20: "and set a checkpoint for when the whle forward model is done and make an update for github and push". Reached when all of this is true:

1. Every point of A to D below is closed: no part without a model, no refused branch that the usual switches reach, no known wrong answer, deliberate mistakes tried in every model. What stays out (B3, front end proper) is named with its reason.
2. Parts 02, 03 and 04 are connected to the chain, and the chain from the front end's stream to the bytes is right on the 417 known functions, `ref_j2`, `j2`, `more1`, the exception probes, the intrinsic probes and t13 with one and the same program.
3. Then: `docs/compiler/map/tests.tsv` and `bin/rc ccmap` (writes the module table in `README.md`), `README.md`, `docs/STATUS.md`, `docs/MODULES.md`, `docs/compiler/rc_passes.md` brought up to date; the checks of `docs/PUBLISHING.md` over every file that
   goes in (no `git add -A`: the copies in `agents/` are not ignored; nothing from `local/`, `runs/` or made from the game; no text of the decompiled compiler or of the outside GPL source in `src/model/`); one commit; push to `origin master`.

Before this point nothing is committed or pushed.

## A. Parts without a model

| part | read | what is there | work |
|---|---|---|---|
| **02** stream of the front end to the first list | complete | nothing | model of the reader: `ch02.md` step by step; compared at the end of the reading and behind every routine |
| **03** set-up of a function | complete (Codex, `runs/low/read2/ch03.md`, not yet checked by a second reader) | functions for destructors (`EhMdGenFunclet`) | returned objects (`MscRVOProcessFunc` 10095540), exceptions, buffer checks (/GS), warnings (only what they change in the list): model from behind the reader to the inliner |
| **04** inliner | complete | the body in place of the call | which calls are expanded (`InlCallGraphDecision` 1010af70, block counts 10065100), `PrepareInlinee`, returned structs, struct arguments built in place, 0x54e |
| **06** flow graph, rest | 45 not read | the graph of ordinary functions | the rest, with try and catch |
| **09 B** real vectorization | complete | `Vector*.cs`, `Banerjee.cs`: right on every probe down to the bytes | only 256-bit rows (`/arch:AVX`) and profile builds are refused |
| **18, 21** frame and end with exception handling | done | right on all samples | epilogue unwind codes and code in several sections only with special switches |
| **22** object file, unwind data | unwind and exception tables done (`ch22.md`) | `Tables.cs` | the order of the pieces, relocations; debug data last |
| **01** start-up, switches, tables | 23 of 1,606 | tables are taken from the running compiler | only what decides something in a function |

The front end proper (c1xx.dll: C++ text to the stream) is a DLL of its own (`local/c1decomp`). It has no chapter and no model. It belongs to the path from the text on; its place is behind part 02.

## B. Refused branches in the models: 235 places (`runs/low/main/refused.txt`, made by script from `NotImplementedException`)

**B1, reached by ordinary optimized code** (first; most frequent first, from the refusals in the logs): the intrinsic 20b and other vector intrinsics; float groups of `PpSsaBlockSIMD`; alias sets of exception instructions, setjmp, known callees with variable
arguments, huge functions; a7, aa, bb6, e8, 219, 53e; `CgiXmmCmpPeep`; block moves in loops; rotations of 8 bytes; `PpSsaPackedFloatOp`, `PpSsaExtract`; `NColAdjustTransferSpills`; frames aligned to more than 16 bytes; functions with 500 ways into a block; inline
expansion of real constants in another type; loops with an 8-byte absolute value; tail recursion with a struct.
**B2, reached with other switches of normal builds:** /arch:AVX and SSE4 forms (`PpSsaShuffleTo..`, `PpSsaCanSwapFMA3Srcs`), /GS, /fp variants.
**B3, other builds** (last): profile-guided builds, managed code, without optimization, run-time checks, /kernel, Atom, inline assembler (does not exist on x64).

## C. Wrong answers known

more1, j2, ref_j2, 417, t13 without `/arch:AVX`: none known. Single passes that differ although the bytes are right: see `docs/STATUS.md`, State 17:35, no. 2; `LurUnroll` 1 of 387; r21b (`b5.cpp`); `CopyOneUnique` in j2 (4).

## D. Mistakes put in on purpose

A model counts as tested only when deliberate mistakes in it are noticed. Not tried yet: Dag, Joins, Encode, ColorWrite, ColorTwins, FlowOpts, Motion, Prologue, Sched, Last, Clean, FinalLower, Exits, all Late*, Lur, Vectorize, LoopTests, MinMax, Widen, Unroll,
Copies, Interfere*, FrontSteps, Front, Summary.

## Order of work

1. B1 by frequency on more1, j2, t13 (they block whole functions, and the chain exists around them), with C in passing.
2. Part 02: then the chain begins at the front end's stream.
3. 04 and 03: decisions of the inliner, returned objects, set-up.
4. Exceptions: done from the optimizer's input to the tables; in front of it part 03 (states, regions, clean-ups).
5. 09 B.
6. B2, D, then B3 and the front end proper.

## Branches no function reaches (owner's order, 26 December 2026, about 19:45)

"For those cases I'd say leave them noted to be picked up as soon as they become relevant during the latter stages. Whenever we then have a function that runs through them, model them out instead of wasting time making up a function that reaches that case, wait until we have a function that does"

- A refused branch stays a loud refusal that names the routine and its address. It is never passed over silently.
- No probe is made up only to reach such a branch. When a function of a sample or of later work stops at one, the routine is read, modelled and proven on that function.
- This replaces "no refused branch the usual switches reach" as a condition of the checkpoint: noted branches do not hold it up. What a function at hand reaches still has to be right.
- The list: `python runs/low/main/refused.py ALL` writes `runs/low/main/refused.txt` (205 places at 19:36).
- Next in order: parts 02, 03 and 04 checked and connected to the chain.
