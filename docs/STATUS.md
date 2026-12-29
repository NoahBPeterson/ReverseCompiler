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

## The two ways back

- **The reader** (`compilers/msvc2012/rc/`) is the only path from raw bytes to C++ that gives the same bytes. Where a pass can be asked backwards it does that with the forward model on the compiler's own list for its text: the scheduler (`model/ScheduleWhy.cs`, `rc/rcback.cs`), the
  register allocator (`model/ColorWhy.cs`, `rc/rcobjs.cs`). Next: the inliner (`model/InlineWhy.cs`, being written) and the optimizer (`model/OptWhy.cs`, not begun).
- **The pass inverses in memory** (`model/Back*.cs`, table in `docs/BACKWARD.md`) are tests of single passes. They start from a copy of the compiler's memory that still holds the original symbols. From raw bytes they give 0 of 423 functions, from the memory behind the encoder
  6 of 423. The reader does not use them. They are kept as tests and no longer count as progress (agreed on 29 December after an audit).

## Reverse reader (29 December 2026)

**Functions above 900 bytes come first.** Random Fallout 4 functions of 900 to 2,000 bytes:

| Sample | Exact on the first text | Exact with the search | Median of differing lines, first text |
|---|---:|---:|---:|
| 400 functions nobody looks at (seed 9917, counts only) | 7 (5 with the version before) | 23 of the 360 that are not in the other sample; only the 39 nearest were searched | 126 (152) |
| 400 functions the gaps are read from (seed 80) | 18 (18) | 41; about 60 were searched | 122 (149) |

The second sample is an easier draw, so only the first one says how well big functions do. What these numbers do not say:

- 5 and 7 of 400 cannot be told apart from chance.
- Most of the fall of the median comes from a changed way of counting: rows that only pair up differently are matched again before they are counted (`RC_ALIGN`). Counted the same way less than half of it is real, nearly all from the question to the register allocator (84.1).
  In operations (registers and order left out) the median went from 25 to 22.
- "First text" contains a small search over that question's answers (`rcobjs.best`).

| Other measures | Result |
|---|---|
| Benchmark with search (`g41a` to `g41e`, 360 functions up to 900 bytes) | 321 of 360 exact (319 before), none lost. 12 s per start as before, but the clock now starts again with every improvement (at most 120 s), so part of the gain is time |
| 8,635 functions of 24 to 900 bytes, six programs, first text | 5,532 exact; against the version before 92 new, 1 lost (exact again with the search), 1,127 nearer, 79 further. The rules were made while looking at these functions |
| Without the game's debug file (`RC_NOPDB=1`) | 1,083 of 1,500 instead of 1,086; 98 of 800 above 400 bytes both ways. The `cl` options per source file still come from it |
| Validation samples (`v42c`, `v42d`, `v42e`; counts only) | 139 of 180 exact (126 on 24 December; 17 new, 4 lost); by code size 61 % (48 %) |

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

Big means above 900 bytes. Before every milestone commit the state is reviewed by someone who did not write it and who tries to prove it wrong.

**Where big functions are lost.** Median about 45 wrong operations per open function besides registers and order; one wrong decision is enough to miss. Known game functions, exact bytes when the way back starts at the compiler's own lists instead of the bytes (one printing, no search):

| Size | From the true first list | From the true optimized list | From the bytes |
|---|---:|---:|---:|
| 300 to 400 B | 14 of 16 | 8 of 15 | 6 of 16 |
| 400 to 700 B | 22 of 32 | 12 of 29 | 9 of 32 |
| 700 to 1,000 B | 7 of 17 | 4 of 12 | 0 of 18 |
| 1,000 B and more | 2 of 14 | 1 of 9 | 0 of 14 |

What the bytes depend on and the text has wrong (52 known functions, 581 corrections judged one by one): structs and their members 162, another expression 80, lines only the source has 44, inlined bodies 43, memory read again 40 or only once 32, an expression written again 36, a variable of its
own 31, loop form 22, order of blocks 19, `&&` `||` `?:` against branches 17. No function lacks only one of them.

**Which pass makes the wrong instructions** (`rc births`, 366 open functions of 900 to 2,000 bytes): 15,378 instructions too many, 16,314 missing. Share of the instructions a list brings in that are too many: front end list 11 %, lowering 19 %, optimizer 21 %, registers and later 22 %. No pass
stands out. Compared by kind of instruction, 11,700 of the surplus ones have a counterpart of the same kind elsewhere in the function; about 3,700 are really too many and 4,600 really missing. Only 29 of 382 open functions have at most four operations that stand on one side only
(first texts): for the others no answer about registers or order can be enough.

**Review 1 (29 December, noon)**, taken over: copies of templates are counted once; the game's debug file is named as an input; the search refuses local repairs that shift registers elsewhere (19 whole functions better, 53 worse of 84), but applying all repairs together did not help either
(`joint`: 0 of 43 exact), and counting operations before lines brought nothing. **Audit (29 December, evening)**, taken over: the two ways back are named apart, starts with the same machine code are searched once, the clock starts again with every improvement.
**Review 2 (29 December, evening)** found two rules that were wrong and are corrected: a repeated sum written as a variable of its own could change the meaning of the text (6 of the reviewer's 86 test functions), and members handed over as arguments were on by default (7 lost). It also corrected
the reading of the median above, and marked limits in three rules that are counted on test functions and not read in the compiler (`quiet`, `ranked`, `subs`).

**Order of work**

1. The optimizer asked backwards (`model/OptWhy.cs`): a value kept or read again, copies between registers, a variable of its own or the expression again.
2. The inliner asked backwards (`model/InlineWhy.cs`): which variables have no name.
3. Structs: whole copies, members set by a constructor, objects handed to calls. Three floats as one object is there (`rc_passes.md` 83.2).
4. Vector code: 0 of 99 functions of 400 to 2,000 bytes with packed vectors were exact on the first text.
5. Functions above 4 KB without a text (14 of 35; some fail quickly, so it is not only the time limit).

**One line each, not followed:** eight functions of other programs without a text (ogre 0x1401181a0, 0x14016edc0, 0x140478fc0; assimp 0x1402738e0; newton 0x1400ab590, 0x14003cb10; irrlicht 0x140085bc0, 0x14007ef50); a `__m128` parameter in xmm0 to xmm3 is an `f4` (1 of 400); two 4-byte
constants stored as one of 8 bytes (PpSsaBlockSIMD 1007e0e0); swap of two members behind a call (Bullet 0x14015ff80).

## Repository layout

- `compilers/msvc2012/` — self-contained baseline for Visual C++ 2012 x64 (`model/`, `rc/`, `scripts/`, `docs/`, `data/`).
- `src/` — shared C# entry point (`Main.cs`, `Commands.cs`, `rc.csproj`), `base/` runtime library, and `test/` reference tests.
- `docs/` — project-wide documentation; `data/` — target-binary samples and game-specific tables.
- `rc/`, `scripts/` — frozen Python reference used by `src/test/`.

## Next steps

1. The order of work above.
2. **Additional compiler versions** next to `compilers/msvc2012/` under `compilers/<version>/` (`compilers/msvc2012x86/` holds first notes).
3. **Unreached forward branches:** model a refused branch in `compilers/msvc2012/model/` when a real function hits it (never silently skip).
