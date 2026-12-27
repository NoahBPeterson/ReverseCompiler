# The forward path

The forward model (`compilers/msvc2012/model/`) reproduces the Visual C++ 2012 x64 back end (`c2.dll 17.00.61030`) from the front-end IL stream (`RdrGetTuples` `10129be0`) through modules 02–21 to finished machine bytes and unwind/exception tables (`SymbolEmission::CreateEHTables:leave`).

## Verification

Single-build `rc prove BytesFromStream ... deep=1` results across all six test suites:

| Test set | Exact | Total | Share | Notes |
|---|---:|---:|---:|---|
| Known functions (`t42c..f`) | 417 | 417 | 100.0% | 0 diffs, 0 failed |
| `ref_j2` (`j1.lst`) | 480 | 480 | 100.0% | 0 diffs, 0 failed |
| Extra files (`j2.lst`) | 1,428 | 1,428 | 100.0% | 0 diffs, 0 failed |
| Exception, SEH, inline, intrinsic, and reader probes (`eh/*`, `in/*`, `it/*`, `rd/*`) | 193 | 193 | 100.0% | 0 diffs, 0 failed |
| Test program (`more1.lst`) | 2,574 | 2,574 | 100.0% | 0 diffs, 0 failed |
| Randomly generated (`t13.lst`, 512 files) | 21,129 | 21,130 | 99.995% | 0 diffs; `z14_398_9` is a use-after-free bug in `c2.dll` itself |
| **Total** | **26,221** | **26,222** | **99.996%** | **100.0% on all non-corrupt functions** |

Additional checks:
- Single-branch probes (`BytesFromFront`): **9,119 / 9,119 (100.0%)**.
- Deliberate mutation tests: **54 / 54** detected across all 48 model files.
- `c2.dll` coverage (modules 02–21, 3,303 routines executed on the 417 known functions): **95% read**, **88% rebuilt** by code size.

### Note on `z14_398_9`

`z14_398_9` is a genuine use-after-free bug inside `c2.dll 17.00.61030`: folding duplicate `_rotl` expressions leaves a dangling `def` pointer on a 2-byte equivalence symbol (`t216`), which `c2.dll`'s allocator happens to reuse for an unrelated load, causing `SsaOptimize` to corrupt a binary `OR` into an invalid 1-operand `OR` referencing an out-of-scope loop variable. Because `c2.dll`'s output depends on a heap-reuse coincidence, the model does not emulate this corruption.

## Intentionally outside the `c2.dll` forward model

- **Module 01 (Start-up, switches, tables):** Mostly CRT/DLL startup and static table initializers (`Intrin_attrs`, `RegSymShared`, `cgintrin_data_init`, `Diff_arg_intrinsics`). The model reads those static tables directly from `c2.dll`'s memory image.
- **Module 21 (Encoding — remaining ~41%):** The x64 instruction encoder is complete and byte-exact; the unmodeled portion is `.asm` listing generation (`LiListFunction`, `LiPrintInstr`, `MdPrintSpecial`, etc.) and COFF buffer attachment.
- **Module 22 (Object file, unwind and debug data — remaining ~84%):** Per-function `.pdata`/`.xdata`, C++ EH `FuncInfo`, and SEH scope tables are modeled (`Tables.cs`). Whole-file COFF serialization, symbol/relocation emission, and debug records are not needed to match per-function bytes and unwind tables.
- **Front end (`c1xx.dll`):** Sits upstream of the IL stream and is separate from the `c2.dll` back end.
- **Unreached / alternate-build branches:** Features that never fired across the 26,222 tested functions (e.g., `/arch:AVX` 256-bit vectorization, `/Od`, `/GL` LTCG, PGO, managed code, `/RTC`, `/kernel`).

## Policy for unreached branches

- Every unmodeled branch stays a loud `NotImplementedException` naming the `c2.dll` routine and address; it is never skipped silently.
- Do not fabricate synthetic probes just to hit unreached branches. When a real function hits a refused branch, read the routine in `c2.dll`, model it, and verify it on that function.
