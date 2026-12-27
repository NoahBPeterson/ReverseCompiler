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

## Repository layout

- `compilers/msvc2012/` — self-contained baseline for Visual C++ 2012 x64 (`model/`, `rc/`, `scripts/`, `docs/`, `data/`).
- `src/` — shared C# entry point (`Main.cs`, `Commands.cs`, `rc.csproj`), `base/` runtime library, and `test/` reference tests.
- `docs/` — project-wide documentation; `data/` — target-binary samples and game-specific tables.
- `rc/`, `scripts/` — frozen Python reference used by `src/test/`.

## Next steps

1. **Backward path (`docs/BACKWARD.md`):** Now that the forward `c2.dll` model is complete, resume building pass-by-pass backward steps verified directly against the forward model (`LoFinalRunAtEnd` -> frame -> register allocator -> lowering -> optimizer -> source text).
2. **Additional compiler versions:** Add new compiler baselines alongside `compilers/msvc2012/` under `compilers/<version>/`.
3. **Unreached forward branches:** Model any refused branch in `compilers/msvc2012/model/` when a real function hits it (never silently skip).
