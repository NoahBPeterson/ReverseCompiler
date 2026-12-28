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
| Whole reader with search (12 s/function, `g41a-e`, 360 functions) | **89.6%** of functions (±2.2%), **51.3%** of code bytes (±3.8%); 313 / 360 exact |
| Whole reader by size (< 32, 32–60, 60–120, 120–300, 300–900 B) | 79/80, 80/80, 78/80, 50/60, 26/60 |
| First text, no search (8,000 random 24–900 B functions, seed 31) | **71.7%** exact |
| Validation samples (`v42c`, `v42d`, `v42e`; counts only) | 59/60, 48/60, 19/60 |
| Functions with exception tables (first text, seed 7) | 262 / 400 functions; 224 / 300 cleanup/catch pieces |
| External projects (11 open-source projects, 3,504 functions, first text) | 47.9% exact |

By powers-of-two byte band (`g41a–e`, with search; `rc rcbench table --pow2`; bands >= 1K not yet sampled):

| Size band | Game functions (share) | Share of code bytes | Exact / tried (95% Wilson CI) | Median / Q1 instr agreement | Stop: no text / no compile / differs |
|---|---:|---:|---|---|---|
| `< 32 B` | 72,710 (26.6%) | 2.4% | 79 / 80 (98.8%, 93–100%) | 100.0% / 100.0% | 0 / 0 / 1 |
| `32–64 B` | 57,706 (21.1%) | 6.9% | 88 / 88 (100.0%, 96–100%) | 100.0% / 100.0% | 0 / 0 / 0 |
| `64–128 B` | 72,000 (26.4%) | 16.6% | 75 / 77 (97.4%, 91–99%) | 100.0% / 100.0% | 0 / 0 / 2 |
| `128–256 B` | 38,664 (14.2%) | 17.2% | 45 / 54 (83.3%, 71–91%) | 100.0% / 100.0% | 0 / 0 / 9 |
| `256–512 B` | 19,199 (7.0%) | 17.1% | 23 / 42 (54.8%, 40–69%) | 100.0% / 88.3% | 1 / 0 / 18 |
| `512–1K` | 8,469 (3.1%) | 15.1% | 3 / 19 (15.8%, 6–38%) | 90.3% / 78.4% | 0 / 0 / 16 |
| `1K–2K` | 2,954 (1.1%) | 10.3% | not tried | — | — |
| `2K–4K` | 1,015 (0.4%) | 7.0% | not tried | — | — |
| `4K–8K` | 279 (0.1%) | 3.8% | not tried | — | — |
| `8K–16K` | 112 (0.0%) | 3.0% | not tried | — | — |
| `16K–32K` | 8 (0.0%) | 0.4% | not tried | — | — |
| `> 32K` | 2 (0.0%) | 0.2% | not tried | — | — |

## Repository layout

- `compilers/msvc2012/` — self-contained baseline for Visual C++ 2012 x64 (`model/`, `rc/`, `scripts/`, `docs/`, `data/`).
- `src/` — shared C# entry point (`Main.cs`, `Commands.cs`, `rc.csproj`), `base/` runtime library, and `test/` reference tests.
- `docs/` — project-wide documentation; `data/` — target-binary samples and game-specific tables.
- `rc/`, `scripts/` — frozen Python reference used by `src/test/`.

## Next steps

1. **Backward path (`docs/BACKWARD.md`):** Measure every C++-emitting step by compiling with real `cl` and comparing bytes (`rc backproof`), and close gaps from least-implemented to most-implemented: `BytesToCBack` (0/423 compiled byte-exact), `FullBackToC` (6/423), `BackToC` (227/423), `CodegenToBytesBack` (51.8% pass-inverse), `GlobalOptimizeBack` (61.2%), `RegToBytesBack`/`PostLowerToBytesBack` (62.6%), `FrameToBytesBack` (65.0%), and `TailBehindFrameBack` (85.6%).
2. **Additional compiler versions:** Add new compiler baselines alongside `compilers/msvc2012/` under `compilers/<version>/`.
3. **Unreached forward branches:** Model any refused branch in `compilers/msvc2012/model/` when a real function hits it (never silently skip).
