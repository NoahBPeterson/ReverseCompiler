# The way back, pass by pass

Every pass of the compiler, from the last to the first, gets a backward step verified directly against the proven forward model (`compilers/msvc2012/model/`). No single-function hacks: coverage of the full backward chain is the metric.

The forward model is complete (`docs/FORWARD.md`), so the backward path is ready to build out on top of it (`compilers/msvc2012/model/Back.cs`).

## What a backward step is

A pass `P` turns a list `A` into a list `B`. Its backward step takes `B`, produces a candidate list `A'` such that `P(A') = B`, and records what remains open (information `P` destroyed). The forward model of `P` decides whether `A'` is right. Three cases:

1. **Fixed point:** `P` leaves its own output unchanged (`A' = B`). Nothing to undo.
2. **Exact inverse:** `P` emits a form nothing else produces (e.g., a tail-call jump, `bt` for `test`, `rep ret`), which maps directly back.
3. **Open choices:** `P` made a decision from information no longer in `B` (variable numbers, operand order, coalesced copies). The backward step emits constraints that earlier passes must satisfy.

## Current backward progress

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
| Chained frame + tail + encode (`FrameToBytesBack`, steps 3–8 → bytes) | **271 / 417 (65.0%)** (`deep=1`, `t42c`: **143 / 147 = 97.3%**, 0 failed) | In `BackChain.cs`: chains `EncodeBack` → `TailBehindFrameBack` → pre-`0x597` `RestoreCallees` pull-back + epilogue body-instruction hoisting + `MdmEarlyExits` inverse + prologue-saved callee-reg & skipped home-slot pinning (when non-shrink-wrapped) + `LgoTrackZero` `mov reg, 0` restoration for both fallthrough (`jne`) and `je`-targeted tail epilogues → `FrameBack` (handling trailing noreturn labels before `exit`), re-runs `ToBytes.from(m, 3)` and verifies byte-for-byte |
| Chained regalloc + frame + tail + encode (`RegToBytesBack`, steps 2–8 → bytes) | **261 / 417 (62.6%)** (`deep=1`, `t42c`: **139 / 147 = 94.6%**) | In `BackChain.cs`: adds `RegistersBack` (with empty exit-block restoration before `FgEarlyTailDup`) |
| Chained post-lower through encode (`PostLowerToBytesBack`, steps 1–8 → bytes) | **261 / 417 (62.6%)** (`deep=1`, `t42c`: **139 / 147 = 94.6%**) | In `BackChain.cs`: adds `PeepsBack` (0 loss from `RegToBytesBack` across all 417 functions) |
| Full 9-pass backend chain (`CodegenToBytesBack`, steps 0–8 → bytes) | **216 / 417 (51.8%)** (`deep=1`, `t42c`: **127 / 147 = 86.4%**) | In `BackChain.cs`: chains `EncodeBack` → `TailBehindFrameBack` → `FrameBack` → `RegistersBack` → `PeepsBack` → `CodegenBack`; re-binds undefined `cls == 3/4` parameter-register temps (including attached memory base/index leaves on IR/`LEA` ops) back to `cls == 5` formal parameters in `undoAll` |
| `dop2_GlobalRegAlloc` (`1016a620`) | **404 / 417 (96.9%)** (`RegistersBack`, `RegistersFromResult`) | In `BackReg.cs` (`t42c` 147/147, `t42d` 137/137, `t42e` 103/109, `t42f` 17/24; 0 failures; 13 spill/split-lifetime diffs left) |
| `Peeps` (`100805c0`) | **417 / 417 (100.0%)** (`PeepsBack`) | Complete in `BackPeeps.cs` (`Peeps.compare` `TEST`+`MOV`, dead `MOV`, `Peeps.stores` `PpLocalCSE`) |
| `dop2_PostLowerPreRegAllocGlobalOpts` (`10081d70`) | **416 / 417 (99.8%)** (`PostLowerBack`) | 1 diff (`0x141d70df0`: removed acyclic `0x577` scope-entry kill) |
| `dop2_Codegen` (`100971a0`, lowering) | **417 / 417 (100.0%)** (`CodegenBack`, `LowerBack`, `FormalParamsBack`) | Complete in `BackLower.cs`: lifts machine ops to IR (`COPY`, `ADD`, `SUB`, `MUL`, `SHL`, `SHR`, `AND`, `OR`, `XOR`, `NOT`, `NEG`, `CONVERT`, `COMPARE`+`BRANCH` int/float, `GOTO`, `BT`, `RETURN`, `CALL`+`ARG`), strips `FLAGS`, TLS loads, switch jump tables, `0x595`/`0x597` pragmas, and formal-param prologue copies |
| `ListBeforeRegisters` (steps 0–1 chained: `Codegen` + `PostLower`) | **414 / 417 (99.3%)** (`BeforeRegistersBack`) | 3 diffs (`0x141d70df0`, `0x141a3e470`, `0x142973980`) |
| `ChainToLower` (`100de7e0`, pre-lower opts) | **386 / 417 (92.6%)** (`ChainToLowerBack`) | In `BackGlobal.cs` (reverses volatile `COPYV` + signed `Mul2Shift.divide`); 31 diffs left (mostly `SizeOpt` `COPY`/`AND` temp splits and `FgDoEarlyLateFlowOptsOnce` labels) |
| `ChainToAlias` (`1009a970`, post-opt `Expr` + bit assigns) | **414 / 417 (99.3%)** fixed point | 3 diffs (`0x1407d1400`, `0x14214bce0`, `0x14281e610`) |
| `GlobalOptimize` (`1009c270`) | **255 / 417 (61.2%)** (`GlobalOptimizeBack`, `t42c`: **142 / 147 = 96.6%**, 0 failed) | In `BackGlobal.cs`: reverses `BtOpt` "base with free bits" + CFG-aware `(block, dirty)` cross-block un-sharing of single-def pure ops, non-volatile `0x510` load multi-temps, and multi-def identical-expression CSE multi-temps (`163/417` → `255/417`, 0 failed); remaining diffs are loop/strength-reduced expressions, folded constants, and store-separated reloads |
| Recovered IR → C++ (`BackToC` + `rcil2c`) | **408 / 417 (97.8%)** (`BackToC`, `deep=1`) | Complete in `BackToC.cs`: converts `GlobalOptimizeBack` `Mem` state into `rcil.Fun` and emits C++ via `rcil2c.Printer` (`t42c` 146/147, `t42d` 135/137, `t42e` 104/109, `t42f` 23/24; 9 remaining are 3 EH `0x579`, 5 unmapped intrinsics, 1 branch condition) |
| Full end-to-end post-Encode → C++ (`FullBackToC`, all 11 backward passes + `rcil2c`) | **403 / 417 (96.6%)** (`deep=1`, `t42c`: **146 / 147 = 99.3%**, 0 failed) | In `BackToC.cs`: chains `BackChain.undoAll` (steps 8..0) → `ChainToLowerBack` → `GlobalOptimizeBack` → `normalizeForC` (residual machine-op and SSE intrinsic lifting, scalar/int division, fence stripping, tail-call `0x545`, per-branch/select `0x53d` normalization, dead `0x53d` removal, `SETcc`/`CMOVcc`/`LOCK`/1-op `IMUL`/attached-leaf preservation, SSA demotion) → `BackToC.emit` (`rcil2c.Printer`) |
| Full end-to-end raw x86-64 bytes → C++ (`BytesToCBack`, no source IR kept) | **396 / 417 (95.0%)** (`deep=1`, `t42c`: **147 / 147 = 100.0%**, 0 failed) | In `BackToC.cs`: wipes the tuple list and rebuilds purely from raw machine bytes via `DecodeBack.fromBytes` → `EncodeBack` → `LoFinalRunAtEndBack` → `LateGlobalOptimizeBack` → raw prologue/epilogue strip → `hydrateDecodedOps` (ALU/CMOV dst hydration, `Flow.hook` label wiring, flags wiring) → `PeepsBack` → `CodegenBack` → `ChainToLowerBack` → `GlobalOptimizeBack` → `normalizeForC` → `BackToC.emit` |

## Order of work

1. Reverse of `LoFinalRunAtEnd`, then the full tail chain on all 417 functions.
2. Reverse of the stack frame (`dop2_CodegenUpdate`): recover the post-allocator list from the final list.
3. Reverse of register allocation (`dop2_GlobalRegAlloc`): recover constraints from `NColor` priorities and choice reasons.
4. Reverse of lowering (`dop2_Codegen`), verified list-to-list.
5. Reverse of the optimizer (`GlobalOptimize`).
6. Emit C++ text from the recovered front-end list.
7. Drive the whole backward chain directly from raw function bytes without a source file.
