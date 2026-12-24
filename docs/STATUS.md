# Status and next steps

State of 2026-12-24. This is the living checkpoint: keep it current, and write down every result with its number and its file.
The complete log up to this day is `docs/history/rc_checkpoint.md` (old paths, see `docs/history/README.md`).

## Numbers

| Measure | Result | File |
|---|---|---|
| First text, no search, 8,000 random functions of 24-900 B, seed 31 | 68.5 % exact (5,481) | `runs/low/first8.json` (Python), `cs11.json` (C#) |
| the same by size: < 32 B, 32-60, 60-120, 120-300, 300-900 | 91.5, 92.2, 83.0, 42.3, 9.0 % | |
| Whole reader with search, 12 s per function, samples g41a-e | 87.6 % of functions (+-2.4), 47.1 % of code bytes (+-3.6) | `runs/rcbench_g41*_nr5.jsonl` |
| Older reader v14f, same samples | 67.4 % and 32.2 % | `runs/rcbench_g41*_v14f*.jsonl` |
| Older reader v14f, holdout h97a-e | 67.2 % and 27.3 % | |
| Random misses of the first text, 120-900 B, whole reader | 103 of 240 exact | `runs/low/far1.jsonl`, `far2.jsonl` |
| Functions of 900 B and more | three exact: 0x142889ff0 (985 B), 0x14026b220 (1,363 B), 0x140e6a160 (1,521 B) | |
| Functions with exception tables, first text (seed 7) | 262 of 400; cleanup and catch pieces 224 of 300 (257 and 223 before the merge) | `runs/low/eh7_cs_funs.json`, `eh7_cs_pieces.json` |
| Other projects with the same compiler (11 projects), first text | 47.9 % of 3,504 functions with debug records | `runs/low/ext_f2.json` |
| the same before the last merge | 44.8 % with debug records, 42.6 % without | `runs/low/ext_f1.json`, `ext_f1_norec.json` |

First text over the day of 2026-12-23: 54.4, 57.8, 60.1, 64.0, 65.3, 67.1, 67.7 (`first7`), 67.8 (`first7b`), 67.8 (`first7c`: causes of varying results corrected), 68.5 % (`first8`: the float rules of agent flt and the struct copies of agent agg merged; 59 gained, 1 lost).

Float functions with arithmetic are far behind: at 300-900 B 1 % exact in the first text, against 11 % for functions without float (measured before the float rules were merged).
The last merge let the whole reader solve 7 of 47 functions whose missing form was an exit or a loop, 5 of 47 with a call form, 3 of 28 with a type form (0, 0 and 1 before).

Not measured: the whole reader since run `nr5` (about 15:30 on 2026-12-23). Everything merged later is missing in the 87.6 / 47.1 figure.

Where the lost share lies (run nr5): 120-300 B 4.1 points of all functions and 5 of the bytes, 300-900 B 5.3 and 18, 900 B and more 2.4 and about 26.

What limits it: of 100 functions the search had missed only one could be written with the source forms the reader knew then (`vocab`).
Most misses need several small missing forms at the same time. More search time does not help, more forms do.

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

1. The one function `first8` lost against `first7b` (0x141d65b80) is lost by the axis `vec` (`bin/rc whichopt`: `vec=0` gives 0 rows), like 0x141249b50 before; which kind of vector operator to take first was being tested when
   agent flt was stopped (`agents/flt/run/veckind.py`). Agent agg made no test on functions nobody had looked at.
   Options of the last merge were never measured one by one: `bin/rc opttest 4000 77 cmov1,cshare,mixw,cmp8,bsign,twob,ret1,again,two`.
   Known worse first texts: `cmov1` 0x140e09360 (13 -> 26 rows); `mixw` 0x1418e4110, 0x141fc6440; `cshare` 0x1400c1310 (in 0x142034640 and 0x142033f20 only
   the register order moves, the structure is nearer); `slot` 0x14285f730, 0x141f18300; `two` 0x141cf5830, 0x14124e410.
   The last merge won 129 functions of the other projects and lost these 20, whose lost row comes from a rule that fires too often or from another process order:
   angelscript:0x14000d7f0, assimp:0x1400c98f0, box2d:0x14000dfa0, box2d:0x140018b10, box2d:0x140019a80, box2d:0x14001c4d0, box2d:0x14001d1b0,
   box2d:0x140022750, bullet:0x1400297f0, irrlicht:0x14002b110, newton:0x1400c9450, ogre:0x1400373d0, recast:0x14000e8d0, squirrel:0x140002630,
   squirrel:0x14000ef80, squirrel:0x140010360, squirrel:0x1400111b0, squirrel:0x140011390, squirrel:0x140011740, squirrel:0x1400125c0.
2. Whole reader on the 137 misses: `bin/rc oneall runs/low/far3.lst.json far3 12 2 > runs/low/far3.log 2>&1`. Then the vocabulary test again on
   the functions of `voc1` (`ifN` = an `if` under /fp:fast).
3. Benchmark: `bin/rc rcread bench g41a g41b g41c g41d g41e tag=nr6 procs=2 secs=12 tops=2`, compare with nr5 (`bin/rc cmpb nr5 nr6 g41a ..`),
   then v42c, v42d, v42e (counts only). The holdout h97a-e once, for the finished version.
4. Then the open list below, in the order of what the benchmark says costs most. Every item inverts a routine or a form many functions share.

## Open list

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
