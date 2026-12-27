# The way back, pass by pass

Owner's order, 2026-12-26: "Targeted fixes are useless until we have 100% coverage as a full path from back to front potentially already solves them". So: no steps taken from single functions. Every pass of the compiler, from the last to the
first, gets a backward step, and the coverage of this path is the number that is reported.

**Parked on 2026-12-26** on the owner's order: "please fully finish the forward path first. No shortcuts . It is pointless to start the backwards path if the forwards path is not fully modeled". The measurements below stay valid; `ScheduleBack` in
`src/model/Back.cs` (reverse step of the scheduler) is begun, its search for orders with other dependences was not measured.

## What a backward step is

A pass P turns a list A into a list B. The backward step takes B and gives a list A' with P(A') = B, and says what stays open (what P has destroyed). The proven forward model of P (`src/model/`) decides whether A' is right, not a comparison
of texts. Three kinds:

1. **The output is its own predecessor.** P leaves its own result alone: A' = B. Nothing to do; whatever P would have changed was not there or is gone for good, and the source needs no trace of it.
2. **An exact reverse step**: the pass writes a form nothing else writes (a call and a return as a jump).
3. **Open choices**: the pass decided by something that is not in B (numbers of variables, order, merged copies). The step gives conditions ("y was chosen before x"), and the pass in front of it has to fulfil them.

## Measured

`PV_TWICE=1 rc prove PASS SAMPLE` runs the model of a pass on its own output (`runs/low/main/tw.sh TAG PASSES [SETS]`); `src/model/Back.cs` holds the tests for several passes at once and for passes that need a reverse step in between.
"Unchanged" = the list with its flags is the same after the second run. Sets: t42c = 147 known functions (the smallest), t42d 137, t42e 109, t42f 24.

| pass, last one first | unchanged | what is missing |
|---|---|---|
| encoding 1011b150 | not tested | decoding exists (`rcdis`); not compared with the compiler's own list at the end |
| `LoFinalRunAtEnd` 100e0760 | 403 of 421 calls (417 functions) | on its own result it is quiet, but the passes in front of it are not: a call and a return as a jump, `bt` for `test`, `rep ret` need the exact reverse (chapter 20.40 to 20.47) |
| `Schedule` 100bf7e0 | 371 of 414 | the 43 that move: an order in front of it that gives the same result |
| `MscClean` 1013fa90 | 417 of 417 | |
| `dop2_FinalFlowOpts` 100486d0 | 415 of 417 | |
| `LateGlobalOptimize` 1007bac0 | 391 of 417 (3 failed) | the 23 that move |
| `LoFinalLower` 100b00b0 | 415 of 417 | |
| `dop2_PostCodegenFlowOpts` 10091c10 | 417 of 417 | |
| all of these at once, from behind the frame to the end (`TailBehindFrame`) | 102 of 147 (t42c) | the reverse of `LoFinalRunAtEnd` |
| `dop2_CodegenUpdate` 10092120 (stack frame, entry and exit code) | cannot be its own predecessor | take the entry and exit code off, places back to variables |
| `dop2_GlobalRegAlloc` 1016a620 (`RegistersAgain`: registers taken away, except those the list in front has already) | 134 of 147, 82 of 137, 19 of 109, 0 of 24 = 235 of 417 | half of the others: only other registers (merged copies change the order of choice); the rest: loads folded and values stored a second time |
| `Peeps` | 379 of 417 | the 38 that move |
| `dop2_PostLowerPreRegAllocGlobalOpts` 10081d70 | 139 of 147 (t42c) | |
| `dop2_Codegen` 100971a0 (machine operations) | cannot be its own predecessor | machine operation back to the list's operation (the reader's lifter does it in one go with everything else; never compared list against list) |
| `GlobalOptimize` 1009c270 | t42c: 31 of 147 exactly, 91 more differ only in numbers of variables, flags or order; t42e 6 of 109 without flags (kinds not sorted yet) | an address `p + c` gets a variable of its own in the second run |
| inliner, set-up, front end's trees (chapters 04, 03, 02) | no model of the whole | printing the first list as text is right for 359 of 412 known functions |

## Order of work

1. Reverse of `LoFinalRunAtEnd`, then the tail at once on all 417.
2. Reverse of the frame: the list behind the allocator out of the final list; compared with the compiler's own.
3. The allocator: from "registers taken away" to a list whose order of choice gives the same registers. The model knows every priority (16.27) and every reason for a register, so the first wrong choice names the condition.
4. The machine operations back to the list's operations, compared list against list.
5. The optimizer: the 25 of 147 that move, then the larger sets.
6. Only then text: the list in front of everything, printed.
7. The same path from the bytes of a function without a source: the lists have to be built in the memory of a stopped compiler that compiles any small function (`Mem` makes instructions, operands, variables).
