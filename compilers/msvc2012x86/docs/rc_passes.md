# What is known about the compiler (cl 17.00.61030, x86 target)

Only what differs from `compilers/msvc2012/docs/rc_passes.md`, or was checked again here, is written down. "x64" means the notes and the model in that folder.

## 1. Register allocation (`NColor` 50e56830), 2026-12-28

### 1.1 How it was checked

The running compiler was recorded: every value with its range, its priority and the register it got, and every register the walk in
`NColDeterminePhysregAvail` 50e57de0 looked at. The recorder and the first description of the allocator are those of c2scope
(https://github.com/NoahBPeterson/c2scope, MIT, made for x64). The test functions are invented, most of them by a random generator. They hold nothing from a game.

| Check | Right | Of |
|---|---:|---:|
| Priority of a value inside one block | 13,333 | 13,333 |
| Priority of a value over several blocks | 8,112 | 8,130 |
| Integer register (bytes included), by the walk of 1.3 | 17,798 | 17,799 |
| `xmm` register, first free one in the order | 4,263 | 4,263 |

The first three come from 1,875 functions, the last from 480 others with `float` and `double`. Only choices where a register was free over the whole life of the value
are counted; how a value is split is not modelled (1.4). Of the 18 wrong priorities 13 belong to split values, 3 to values that lost a part of their range, 2 are not explained. The one wrong
register comes from the recording, which does not log a second reserved register.

These numbers say that the recorded decisions follow the rules. They were counted with scripts outside this repository. A check like `rc prove` for this compiler does not exist yet.
Where a rule turns into advice about source code, a pair of small functions was compiled as well, and its key is given (`ra|..`).

### 1.2 Which value is served first

`NColPrioritizeCandidates` 50eebe40. As on x64: `float` before integers, then values of one block, then values of several blocks, then values made from constants only.
Inside a class the higher priority goes first, on a tie the value that begins first.

- One block: the priority is the length of the function minus the length of the life. How often the value is used does not count.
- Several blocks: uses weighted by loop depth, less the cost of each block the value is live in. A value that is live in two pieces inside one block counts its uses once and pays for every further piece.
- In a function with a loop, the best value of several blocks goes in front of all one-block integers when its priority is more than 16 times the best of theirs.
  One-block priorities grow with the function, so code behind a loop can swap registers inside it: `ra|order|code_after_loop|a` and `|b`.

### 1.3 Which register it gets

A register the value is copied to or from comes first, if it is free over the whole life (`ra|pref|returned|a`: the returned value takes `eax`, the pointers move on). Otherwise the walk decides:

| Kind | Order |
|---|---|
| 32-bit | `eax ecx edx esi edi`, then `ebx`, then `ebp` |
| one byte | `al cl dl bl ah ch dh bh` |
| `float`, `double` | `xmm0` to `xmm7` |

Different from x64:

1. **`ebx` and `ebp` are fallbacks.** The table says `ebx ebp esi edi`, but the walk only remembers the first of these two that is free and looks on.
   So a value kept over a call goes to `esi` or `edi` first.
2. **Nothing is passed over because it was free a moment ago.** x64 leaves out a scratch register that was released right in front of the value. `p->next->next->next` stays in `eax` here
   (`ra|order|chain|a`); the x64 compiler takes `rax`, `rcx`, `rax`.
3. **The step "already used in this function"** in `NColMdGetPrefRegOrder` 50e58bb0, which moves saved registers forward on x64, looks at `eax`, `ecx` and `edx` only. Read in the code, not tried with a probe.
4. **Bytes.** An `int` that is also used as a byte can only be in `eax`, `ecx`, `edx` or `ebx`. Over a call that leaves `ebx` alone (`ra|byte|one|b`; stored as a `short`, `|a`, it is in `esi`), and of two such values one
   goes to the stack while `esi` and `edi` are free (`ra|byte|two_ints|b`). Two `char` locals share `ebx` as `bl` and `bh`, and with three one of them goes to the stack (`ra|byte|three_chars|b`).

### 1.4 When there are not enough registers

- In one block the value with the longest way from its definition to its last use is served last and goes to the stack, however often it is used: `ra|spill|longest|a` (a value with five uses), `|b`
  (only its last use moved up: another value goes).
- A value that is used in front of a loop and behind it, but not in it, gives its register up for the loop. It is stored where it is defined and loaded again behind the loop:
  `ra|spill|idle_in_loop|a`; with a use in the loop, `|b`, it stays, and another value is stored.
- `v = p + 1` kept over calls is computed once when `p` is not needed any more, and again at every use when it is: `ra|spill|recomputed|a` and `|b`.

Not read: how `NColBestCoverage` 50dc9230 weighs the parts of a split value.

### 1.5 `float` values

- Of two locals in one block the one that lives longer gets the higher `xmm` number: `ra|float|longest|a` and `|b`. Order of declaration and number of uses made no difference in 12 variants.
- No `xmm` register survives a call, so a value needed behind one is stored: `ra|float|over_call|a`.
- **Constant: register or memory operand.** With three or more uses in one stretch between calls it is loaded into a register, with fewer every use reads memory: `ra|float|third_use|a` (two uses, call, one use) and `|b`
  (three uses, then the call). In a loop one use is enough (`|one_in_loop`). A loop elsewhere in the function does not lower the limit (`|two_in_function_with_loop`), other than section 12 for x64 lets
  one expect, where the load is cheaper in a function with loops. Not explained: with two uses in an `if`, a call and two uses in a second `if`, the first two
  read a register and the others memory (`|two_and_two_in_ifs`). Compiled only; `NColProcessCandidate` was not read for this.

### 1.6 The stack slot of a parameter

A stored value or a local whose address is taken moves into the slot of a parameter that is no longer needed, but only when the parameter was read in an expression (`p + 1`, a member, a test, a copy).
Passing it on unchanged does not count: `ra|slot|parameter|a` against `|b`, where the local needs a slot of its own (`push ecx`). Compiled only; the routine that marks such parameters,
`MdmFlagUnsafeForStackPackParams` 50e5ffb0, was not read. Section 2.3 has the other conditions.

### 1.7 What the code says about the source

- `eax` and `ecx` swapped in a loop, everything else equal: something behind the loop is missing or too much (1.2).
- Another value on the stack than expected: the place of a definition or of a last use is different, not the number of uses (1.4).
- `ebx` although `esi` or `edi` is free: the value is used as a byte somewhere (1.3).
- Two `xmm` registers swapped: the other local is used last (1.5).
- A constant loaded into a register outside a loop: three or more uses in that stretch (1.5).
- A frame 4 bytes smaller than expected: a parameter was used in an expression before its slot was taken over (1.6).

### 1.8 Open

- Splitting (`NColBestCoverage`), and what `MeasureBytePressure` 50eb3c60 does.
- The x87 stack (`/arch:IA32`), vector code, `/O1` beyond single tests.
- Inlining.

## 2. Stack slots of locals (`StackPack`), 2026-12-29

### 2.1 How it was checked

The lists the packer works on were recorded (every local with size, uses and conflicts, every slot, the final offsets) and the rules below replayed on them, again with the recorder of c2scope, whose
description of the 32-bit packer of Visual C++ 2005 fits this compiler as well. 899 functions from a random generator:

| Options | Right | Of |
|---|---:|---:|
| `/O2` | 899 | 899 |
| `/O2 /GS-` | 899 | 899 |
| `/O1` | 899 | 899 |
| `/O1 /GS-` | 899 | 899 |
| `/O2 /Oy-` | 899 | 899 |
| `/O2 /Oy- /GS-` | 899 | 899 |

"Right" means every slot, their order and every offset. Which locals conflict was taken from the recording, not predicted. `/Od` is right for 899 of 899 as well, but shares nothing. Not in these functions: `_alloca`, `__declspec(align)`,
exception handling. As in section 1 the scripts are outside this repository; a pair of small functions shows each limit (`slots|..`, with the offsets of the listing in `frame`; they count from the return address, so the first parameter is at 8 and
locals are negative).

### 2.2 The list

As on x64 (`StackPack::AddStackElement` 50e7c050): smaller size first, inside a size more uses first, on a tie the one that reached that number first. The order of declaration does not count. A use is one place in the code, inside a loop or not
(`slots|loop_use|a`: two places after the loop beat one in it; `|b`).

### 2.3 Which slot a local gets

`StackPack::ColorStackElements` 50e2e070, `StackPack::colorElemental` 50e2e860. As on x64, the slot of a parameter is tried first, then the slots made so far from the newest back, with the same limit: the local is at most twice as large as the slot is
at that moment, and no two of its users are alive at once. So a `char` and an `int` in two blocks need two slots, and with a `short` in a third block all three share one: `slots|share_twice|a` (8 bytes) and `|b` (4 bytes).

Slots of parameters:

- The local must not be larger than the parameter. A `double` fits an `__int64` parameter, not an `int`.
- None is used in a function with a security cookie (`slots|cookie_parameter|a` and `|b`).
- **Not in the x64 notes: in a frame without `ebp` all of them are given up when the slots of the locals add up to 112 bytes or more**, and the locals are placed again without them. Beside an `int[27]` a local sits in the slot of the parameter, beside an `int[28]`
  it does not: `slots|parameter_112|a` and `|b`. With `/Oy-` both stay there.

### 2.4 The order in the frame

Up to 128 bytes and without a cookie the slots keep the order in which they were made. Otherwise `StackPack::QSortColors` 50eee060 sorts them by `uses * 1000 / size`, as on x64, buffers apart from the rest:
`slots|sorted_128|a` (128 bytes: `int`, `double`, array) and `|b` (132 bytes: the `double` with five uses comes first).

Different from x64:

1. The sum that is compared with 128 (and with 112) counts every slot rounded up to 4 bytes, on x64 to 16. So the sort begins later here.
2. The first slot is the one nearest `esp`. In a function with an `ebp` frame it is the one nearest `ebp`, so the order of the addresses is turned round.

### 2.5 What the frame says about the source

- Two locals of one size swapped: the number of places where they are used differs, or the order in which they reach it (2.2).
- A local in the slot of a parameter on one side only: the other locals are at 112 bytes on one side and below on the other, or one side has a cookie (2.3). See also 1.6.
- A larger frame with fewer locals: one of a size in between is missing (2.3).

### 2.6 Open

`StackPack::TryEbpAdjust` 50f0f3c0, which moves `ebp` in frames over 128 bytes; how the conflicts are found; the routine that decides which parameters may be used (1.6).

## 3. The scheduler, 2026-12-29

### 3.1 How it was checked, and what is scheduled

`Schedule` 50db8150 runs once, after the registers are fixed. A stretch ends at a jump, a switch or a label and after 81 tuples (`SchBlockTail` 50db8410), and needs two instructions (`SchNeedSchedule` 50db83b0). A call does not end it, but nothing crosses it.

The nodes, their dependences with delays, and the order that came out were recorded, and the choice of 3.2 to 3.4 replayed on them. 720 functions from a random generator, 360 for the last row but one:

| Options | Stretches right | Of |
|---|---:|---:|
| `/O2` | 2,142 | 2,142 |
| `/O1` | 2,193 | 2,193 |
| `/O2 /Oy-` | 2,138 | 2,138 |
| `/O2 /arch:IA32` | 2,167 | 2,167 |
| `/O2 /arch:AVX` | 2,155 | 2,155 |
| `/O2 /fp:fast` | 2,141 | 2,141 |
| `/O2 /EHsc`, an object with a destructor in every function | 1,090 | 1,090 |
| `/O2 /favor:ATOM` | 1,013 | 2,142 |

The priorities were right for every instruction, in the last row too (compared without the 1 for a `float` store in 3.2, which was only read). `/favor:ATOM` chooses in a way of its own that was not read. The dependences are input here: how `DagBuildGraph` 50ded830 makes them, and so which two memory accesses may pass each
other, was not read.

**Functions with exception handling are scheduled.** The x64 notes say (section 2) that they never are. Here all 360 functions of that row have a handler, and the store of the unwind state moves like any other store: in `sched|unwind|state`
(compiled with `/O2 /EHsc`) three loads come in front of it. The test before the call of `Schedule` in `dop2_PreEncode` lets a function out for one flag of the function, and for a second one only when a third is missing; what sets them was not read.

### 3.2 The priority

`SchComputeStaticPriority` 50db8670:

`2^23` if the instruction sets the flags for the jump at the end `+ 2^15` if it reads memory `+ 1024 * (height + number of successors)`, and, as on x64, 1 more for the store of a `float` or `double`. Height is 1 plus the largest (height of a successor + delay). Ties go to the instruction
that comes first in the list.

On x64 the height counts 32 and a successor 1024, so one successor more outweighs 31 levels. Here both count the same, and the critical path adds nothing.

### 3.3 The choice in each cycle

`SchSelectInstrs` 50db9300 takes up to three instructions in a cycle, as on x64. What differs is what one of them needs:

- `SchmdGetP6FuncUnit` 50db9710 stands in the place of `SchmdGetK8FuncUnit`. A unit takes one instruction in a cycle and is full when three cycles of work are waiting. Integer and SSE instructions share one unit, so in most code one instruction is taken in a cycle;
  x87 instructions have their own, and `mul` and `imul` need all units free.
- `SchmdComputeDynamicPriority` 50db9820 only puts `rol`, `ror`, `rcl`, `rcr` and `bswap` in front of everything once their operands are ready. The extra weight that x64 gives to a pair for the decoder does not exist here.

### 3.4 The comparison and its jump

`SchmdShouldDelayForMacroFusion` 50db98d0, nearly the same rule as on x64: a comparison that the processor can join with the jump waits until only the jump is left. The x64 model leaves out an operand that is a global variable, and that
test is not here (read; none of the functions tried shows it). Memory against a constant is not joined, so another instruction can stand between the two.
`sched|compare|memory`: `cmp [ecx+4], 7`, the store, `je`; `sched|compare|register`: the store, the load, `cmp`, `je`.

### 3.5 What the order says about the source

- A store between `cmp` and the jump: the comparison was memory against a constant. With a `cmp reg, ..` right at the jump, the value was in a local or compared with something that is not constant (3.4).
- Two statements whose values are used up at once come out whole and in the order of the source, because both go through `eax` and the second has to wait: `sched|statements|a` and `|b`.
- A difference in the order around instruction 81 of a long stretch without jumps comes from further up: one store more at the top, and instructions around 58 to 85 change places while the rest stays (`sched|window|a` and `|b`).

### 3.6 Open

`DagBuildGraph`; `SchmdDepIsBreakable` 50db8870, which lets an address change pass an access when the distance is corrected (read, but taken from the recording in the replay); `/favor:ATOM`; the flags in front of `Schedule`.
